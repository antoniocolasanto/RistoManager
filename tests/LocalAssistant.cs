#:property PublishAot=false
#:project ../src/RistoManager.AI/RistoManager.AI.csproj

using System.Net;
using System.Text.Json;
using RistoManager.AI;
using RistoManager.Application.Management;

// Standalone adapter tests. No database or application host. Real local inference only with --local.
var brief = new AssistantBrief("Quale ingrediente è aumentato?", new(2026,1,1), new(2026,1,31),
    ["Farina: 2,40 €/kg, aumento del 20%."]);
if (args is ["--local", var name])
{
    using var local = DependencyInjection.CreateLocalClient();
    if (!(await local.ModelsAsync(default)).Contains(name)) throw new Exception("Modello locale assente.");
    var answer = await local.ExplainAsync(name, brief, default);
    Console.WriteLine(answer);
    if (!answer.Contains("farina", StringComparison.OrdinalIgnoreCase)) throw new Exception("Risposta non pertinente.");
    return;
}

using var client = new OllamaClient(new HttpClient(new Stub()));
var models = await client.ModelsAsync(default);
if (models.Contains("x:cloud") || models.Contains("remote") || !models.Contains("test")) throw new Exception("Filtro modelli");
async Task Reject(string model)
{
    try { await client.ExplainAsync(model, brief, default); }
    catch (AssistantUnavailableException ex) when (!ex.Message.Contains("private")) { return; }
    throw new Exception("Modello o risposta accettati: " + model);
}
foreach (var model in new[] { "x:cloud", "remote", "missing", "alias", "broken", "huge", "redirect", "error", "truncated" })
    await Reject(model);
using var cancel = new CancellationTokenSource();
var pending = client.ExplainAsync("slow", brief, cancel.Token);
await Reject("test");
cancel.Cancel();
try { await pending; throw new Exception("Cancellazione ignorata"); }
catch (OperationCanceledException) { }
if (await client.ExplainAsync("test", brief, default) != "Farina") throw new Exception("Ripresa");
using var shortTimeout = new OllamaClient(new HttpClient(new Stub()) { Timeout = TimeSpan.FromMilliseconds(150) });
try
{
    await shortTimeout.ExplainAsync("slow", brief, default);
    throw new Exception("Timeout ignorato");
}
catch (AssistantUnavailableException ex) when (ex.Message.Contains("Tempo scaduto")) { }
Console.WriteLine("OK modelli, alias remoti, protocollo, limiti, errori, concorrenza, timeout, cancellazione e ripresa");

sealed class Stub : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.RequestUri?.GetLeftPart(UriPartial.Authority) != "http://127.0.0.1:11434")
            throw new Exception("Endpoint");
        HttpResponseMessage Reply(string value, HttpStatusCode code = HttpStatusCode.OK) => new(code) { Content = new StringContent(value) };
        if (request.RequestUri.AbsolutePath == "/api/tags")
        {
            var names = new[] { "test", "x:cloud", "remote", "alias", "broken", "huge", "redirect", "error", "truncated", "slow" };
            return Reply(JsonSerializer.Serialize(new { models = names.Select(name =>
                new { name, size = 123, details = new { format = "gguf" }, remote_host = name == "remote" ? "private" : null }) },
                new JsonSerializerOptions { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull }));
        }
        using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
        var root = json.RootElement;
        var model = root.GetProperty("model").GetString();
        if (request.RequestUri.AbsolutePath == "/api/show")
        {
            if (root.TryGetProperty("messages", out _)) throw new Exception("Invio anticipato");
            return Reply(model == "alias" ? """{"remote_model":"private","details":{"format":"gguf"},"model_info":{"a":1}}"""
                : """{"details":{"format":"gguf"},"model_info":{"a":1}}""");
        }
        if (request.RequestUri.AbsolutePath != "/api/chat" || model is "alias" or "missing" or "remote" or "x:cloud"
            || root.GetProperty("stream").GetBoolean() || root.GetProperty("messages").GetArrayLength() != 2)
            throw new Exception("Richiesta inattesa");
        if (model == "slow") await Task.Delay(Timeout.Infinite, token);
        return model switch
        {
            "redirect" => Reply("private", HttpStatusCode.Redirect),
            "error" => Reply("private", HttpStatusCode.InternalServerError),
            "broken" => Reply("private"),
            "huge" => Reply(new string('x', 50000)),
            "truncated" => Reply("""{"done":true,"done_reason":"length","message":{"role":"assistant","content":"private"}}"""),
            _ => Reply("""{"done":true,"message":{"role":"assistant","content":"Farina"}}""")
        };
    }
}

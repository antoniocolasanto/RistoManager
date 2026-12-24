using System.Diagnostics;
using System.Text.Json;

namespace RistoManager.Documents;

internal sealed record ExtractedText(string Text, string Status, string? Error = null);

/// <summary>Separate the native Windows PDF renderer lifetime from WPF. No document paths on the command line.</summary>
public static class PdfWorker
{
    public const string Switch = "--read-invoice-pdf";

    public static async Task<int> RunAsync(Stream input, Stream output)
    {
        try
        {
            using var header = new BinaryReader(input);
            var length = header.ReadInt32();
            var forceOcr = header.ReadBoolean();
            if (length is < 5 or > LocalInvoiceReader.MaxBytes) return 2;
            var bytes = new byte[length];
            await input.ReadExactlyAsync(bytes);
            if (!bytes.AsSpan().StartsWith("%PDF-"u8)) return 2;
            ExtractedText result;
            try
            {
                result = await LocalInvoiceReader.ExtractTextAsync(bytes, ".pdf", forceOcr, CancellationToken.None);
            }
            catch (InvalidDataException error) { result = new("", "", error.Message); }
            await JsonSerializer.SerializeAsync(output, result);
            await output.FlushAsync();
            return 0;
        }
        catch (Exception) { return 1; }
    }

    internal static async Task<ExtractedText> ReadAsync(string path, byte[] bytes, bool forceOcr, CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        var ct = limit.Token;
        var start = new ProcessStartInfo(path)
        {
            ArgumentList = { Switch },
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true
        };
        try
        {
            using var process = Process.Start(start) ?? throw new IOException();
            try
            {
                var response = JsonSerializer.DeserializeAsync<ExtractedText>(process.StandardOutput.BaseStream,
                    cancellationToken: ct).AsTask();
                using (var writer = new BinaryWriter(process.StandardInput.BaseStream))
                {
                    writer.Write(bytes.Length);
                    writer.Write(forceOcr);
                    await writer.BaseStream.WriteAsync(bytes, ct);
                }
                var result = await response;
                await process.WaitForExitAsync(ct);
                if (process.ExitCode != 0 || result is null) throw new IOException();
                if (result.Error is not null) throw new InvalidDataException(result.Error);
                return result;
            }
            finally
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidDataException) { throw; }
        catch (Exception)
        {
            token.ThrowIfCancellationRequested();
            return new("", limit.IsCancellationRequested ? "Tempo esaurito. Compilare a mano." :
                "Lettura PDF non riuscita. Compilare i campi a mano.");
        }
    }
}

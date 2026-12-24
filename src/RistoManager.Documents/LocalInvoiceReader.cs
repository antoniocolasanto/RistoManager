using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RistoManager.Application.Management;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using TextPdf = UglyToad.PdfPig.PdfDocument;

namespace RistoManager.Documents;

public sealed class LocalInvoiceReader(string? pdfWorkerPath = null) : IInvoiceReader
{
    private const int MaxPages = 15;
    internal const int MaxBytes = 20 * 1024 * 1024;

    public Task<InvoiceImport> ReadAsync(string path, bool forceOcr, CancellationToken token) =>
        Task.Run(() => ExtractAsync(path, forceOcr, token), token);

    public async Task ExportAsync(string destination, byte[] bytes, CancellationToken token)
    {
        if (!MatchesExtension(Path.GetExtension(destination).ToLowerInvariant(), bytes))
            throw new InvalidOperationException("Conservare il formato originale del documento.");
        await using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await file.WriteAsync(bytes, token);
    }

    private static bool MatchesExtension(string extension, ReadOnlySpan<byte> bytes) => extension switch
    {
        ".pdf" => bytes.StartsWith("%PDF-"u8),
        ".png" => bytes.StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }),
        ".jpeg" or ".jpg" => bytes.StartsWith(new byte[] { 255, 216, 255 }),
        _ => false
    };

    private async Task<InvoiceImport> ExtractAsync(string path, bool forceOcr, CancellationToken token)
    {
        await using var input = File.OpenRead(path);
        if (input.Length is <= 0 or > MaxBytes)
            throw new InvalidDataException("Scegliere un file non vuoto di massimo 20 MB.");
        var bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes, token);
        var extension = Path.GetExtension(path).ToLowerInvariant();
        if (!MatchesExtension(extension, bytes))
            throw new InvalidDataException("Formato non riconosciuto. Usare PDF, JPEG o PNG.");
        var result = extension == ".pdf" && pdfWorkerPath is not null
            ? await PdfWorker.ReadAsync(pdfWorkerPath, bytes, forceOcr, token)
            : await ExtractTextAsync(bytes, extension, forceOcr, token);
        token.ThrowIfCancellationRequested();
        InvoiceFields fields;
        var status = result.Status;
        try { fields = InvoiceParser.Parse(result.Text); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            fields = InvoiceParser.Parse("");
            status += " Compilare i campi a mano.";
        }
        return new InvoiceImport(Path.GetFileName(path), bytes, result.Text, status, fields);
    }

    internal static async Task<ExtractedText> ExtractTextAsync(byte[] bytes, string extension, bool forceOcr, CancellationToken token)
    {
        var content = new StringBuilder();
        var direct = 0;
        var ocr = 0;
        var failures = 0;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(2));
        var ct = timeout.Token;
        string status;
        try
        {
            // Give Windows decoders a native stream rather than a managed COM callback at shutdown.
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream))
            {
                writer.WriteBytes(bytes);
                await writer.StoreAsync().AsTask(ct);
                writer.DetachStream();
            }
            stream.Seek(0);
            if (extension == ".pdf")
            {
                using var pdf = forceOcr ? null : TryOpen(bytes);
                PdfDocument? raster = null;
                var count = pdf?.NumberOfPages ?? checked((int)(raster = await PdfDocument.LoadFromStreamAsync(stream).AsTask(ct)).PageCount);
                if (count > MaxPages) throw new InvalidDataException("Massimo 15 pagine. Usare l'inserimento manuale per documenti più lunghi.");
                for (var index = 0; index < count; index++)
                {
                    ct.ThrowIfCancellationRequested();
                    var text = DirectText(pdf, index + 1);
                    if (text.Count(char.IsLetterOrDigit) >= 15 && text.Any(char.IsDigit) && !text.Contains('\uFFFD'))
                        direct++;
                    else
                    {
                        try
                        {
                            raster ??= await PdfDocument.LoadFromStreamAsync(stream).AsTask(ct);
                            using var page = raster.GetPage((uint)index);
                            using var image = new InMemoryRandomAccessStream();
                            var scale = Math.Min(2.5, 2800 / Math.Max(page.Size.Width, page.Size.Height));
                            var options = new PdfPageRenderOptions
                            {
                                DestinationWidth = (uint)Math.Max(1, page.Size.Width * scale),
                                DestinationHeight = (uint)Math.Max(1, page.Size.Height * scale)
                            };
                            await page.RenderToStreamAsync(image, options).AsTask(ct);
                            image.Seek(0);
                            using var rendered = image.AsStreamForRead();
                            var recognized = await RecognizeAsync(rendered, ct);
                            if (string.IsNullOrWhiteSpace(recognized)) failures++;
                            else { text = recognized; ocr++; }
                        }
                        catch (Exception) when (!ct.IsCancellationRequested) { failures++; }
                    }
                    content.AppendLine(text);
                    if (content.Length > 200_000) throw new InvalidDataException("Testo troppo lungo. Dividere il documento.");
                }
            }
            else
            {
                var decoder = await BitmapDecoder.CreateAsync(stream).AsTask(ct);
                if ((long)decoder.PixelWidth * decoder.PixelHeight > 25_000_000)
                    throw new InvalidDataException("Immagine oltre 25 megapixel. Ridurre la risoluzione.");
                content.Append(await RecognizeAsync(new MemoryStream(bytes, false), ct));
                ocr++;
            }
            status = $"Pagine con testo diretto: {direct}. OCR: {ocr}. Pagine non lette: {failures}.";
        }
        catch (InvalidDataException) { throw; }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            status = timeout.IsCancellationRequested ? "Tempo di lettura esaurito." : "Lettura incompleta o OCR non disponibile.";
        }
        token.ThrowIfCancellationRequested();
        var raw = content.ToString().Trim();
        if (raw.Length > 200_000) throw new InvalidDataException("Testo troppo lungo.");
        if (raw.Length == 0) status += " Nessun testo. Completare a mano.";
        return new ExtractedText(raw, status);
    }

    private static TextPdf? TryOpen(byte[] bytes)
    {
        try { return TextPdf.Open(bytes); }
        catch (Exception) { return null; }
    }

    private static string DirectText(TextPdf? pdf, int page)
    {
        try { return pdf is null ? "" : ContentOrderTextExtractor.GetText(pdf.GetPage(page)); }
        catch (Exception) { return ""; }
    }

    private static async Task<string> RecognizeAsync(Stream image, CancellationToken token)
    {
        var root = AppContext.BaseDirectory;
        var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var exe = Path.Combine(root, "runtimes", "win-" + arch, "native", "tesseract.exe");
        if (!File.Exists(exe)) exe = Path.Combine(root, "tesseract.exe");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            ArgumentList = { "stdin", "stdout", "--tessdata-dir", Path.Combine(root, "tessdata"), "-l", "ita", "--psm", "6" }
        };
        start.Environment["OMP_THREAD_LIMIT"] = "2";
        using var process = Process.Start(start) ?? throw new InvalidOperationException();
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(token);
            var errors = process.StandardError.ReadToEndAsync(token);
            await image.CopyToAsync(process.StandardInput.BaseStream, token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            await errors;
            if (process.ExitCode != 0) throw new InvalidOperationException("Errore di riconoscimento.");
            return await output;
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }
}

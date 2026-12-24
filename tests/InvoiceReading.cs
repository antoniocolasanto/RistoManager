#:property TargetFramework=net10.0-windows10.0.19041.0
#:property PublishAot=false
#:project ../src/RistoManager.Documents/RistoManager.Documents.csproj

using RistoManager.Documents;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

// Standalone Windows smoke test. No host, SQLite, real invoices or runtime downloads.
// Optional path to the built executable exercises the same process boundary as WPF.
var reader = new LocalInvoiceReader(args.Length == 1 ? Path.GetFullPath(args[0]) : null);
var root = Directory.CreateTempSubdirectory("RistoManager-InvoiceSmoke-");
try
{
    var builder = new PdfDocumentBuilder();
    var font = builder.AddStandard14Font(Standard14Font.Helvetica);
    var page = builder.AddPage(600, 410);
    string[] lines = ["Fornitore: Mulino Test", "Fattura n. 123", "Data: 23/12/2026",
        "P. IVA: 12345678901", "Farina 2 kg 5,00 10,00 10%", "Imponibile 10,00", "IVA 1,00", "Totale fattura 11,00"];
    for (var i = 0; i < lines.Length; i++)
        page.AddText(lines[i], 20, new PdfPoint(40, 355 - i * 45), font);

    var pdf = builder.Build();
    await Check("test.pdf", pdf, false);
    await Check("forced.pdf", pdf, true, true);
    using var stream = new MemoryStream(pdf).AsRandomAccessStream();
    var document = await PdfDocument.LoadFromStreamAsync(stream);
    using var source = document.GetPage(0);
    foreach (var jpeg in new[] { false, true })
    {
        using var buffer = new InMemoryRandomAccessStream();
        var options = new PdfPageRenderOptions
        {
            DestinationWidth = 1200, DestinationHeight = 820,
            BitmapEncoderId = jpeg ? BitmapEncoder.JpegEncoderId : BitmapEncoder.PngEncoderId
        };
        await source.RenderToStreamAsync(buffer, options);
        buffer.Seek(0);
        using var image = new MemoryStream();
        await buffer.AsStreamForRead().CopyToAsync(image);
        await Check(jpeg ? "test.jpg" : "test.png", image.ToArray(), true);
        if (!jpeg) continue;

        var scan = new PdfDocumentBuilder();
        scan.AddPage(600, 410).AddJpeg(image.ToArray(), new PdfRectangle(0, 0, 600, 410));
        await Check("scan.pdf", scan.Build(), true);
        using var original = UglyToad.PdfPig.PdfDocument.Open(pdf);
        var combined = new PdfDocumentBuilder();
        combined.AddPage(original, 1);
        combined.AddPage(600, 410).AddJpeg(image.ToArray(), new PdfRectangle(0, 0, 600, 410));
        var mixed = Path.Combine(root.FullName, "mixed.pdf");
        await File.WriteAllBytesAsync(mixed, combined.Build());
        var result = await reader.ReadAsync(mixed, false, CancellationToken.None);
        if (!result.Status.Contains("testo diretto: 1. OCR: 1.") || result.Fields.Rows.Count != 2)
            throw new InvalidDataException(result.Status);
        Console.WriteLine("PDF misto OK");
    }

    var invalid = Path.Combine(root.FullName, "invalid.pdf");
    await File.WriteAllTextAsync(invalid, "non PDF");
    try
    {
        await reader.ReadAsync(invalid, false, CancellationToken.None);
        throw new Exception("Formato errato accettato.");
    }
    catch (InvalidDataException) { Console.WriteLine("Formato errato rifiutato"); }

    try
    {
        await reader.ReadAsync(invalid, false, new CancellationToken(true));
        throw new Exception("Cancellazione ignorata.");
    }
    catch (OperationCanceledException) { Console.WriteLine("Cancellazione prima della lettura OK"); }

    async Task Check(string name, byte[] bytes, bool expectOcr, bool force = false)
    {
        var path = Path.Combine(root.FullName, name);
        await File.WriteAllBytesAsync(path, bytes);
        var result = await reader.ReadAsync(path, force, CancellationToken.None);
        var fields = result.Fields;
        if (!result.Status.Contains(expectOcr ? "OCR: 1." : "testo diretto: 1.") ||
            fields.Number != "123" || fields.Date != "23/12/2026" || fields.Total != "11,00" ||
            fields.Supplier != "Mulino Test" || fields.Tax != "1,00" || fields.Net != "10,00" ||
            fields.Rows.Count != 1 || fields.Rows[0].Amount != "10,00" || !bytes.SequenceEqual(result.Bytes))
            throw new InvalidDataException($"{name} — {result.Status}\n{result.Text}");
        Console.WriteLine($"{name} OK — {result.Status}");
    }
}
finally
{
    root.Delete(recursive: true);
}

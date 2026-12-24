using RistoManager.Documents;

namespace RistoManager.UI;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // PDF rendering must not start WPF, logging, backups or the database host.
        if (args is [PdfWorker.Switch])
            return PdfWorker.RunAsync(Console.OpenStandardInput(), Console.OpenStandardOutput()).GetAwaiter().GetResult();

        return new App().Run();
    }
}

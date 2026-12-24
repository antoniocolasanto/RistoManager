// Built with the Windows .NET Framework compiler. Only this bootstrapper requires elevation.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: AssemblyTitle("Installazione RistoManager")]
[assembly: AssemblyProduct("RistoManager")]
[assembly: AssemblyVersion("VERSION_VALUE.0")]

internal sealed class Setup : Form
{
    private const string Release = "VERSION_VALUE";
    private const string UpgradeCode = "{78FFD75E-37C4-489C-BBDE-DB80763C6B1E}";
    private readonly TextBox account = new TextBox();
    private readonly Button install = new Button();
    private readonly Label status = new Label();
    private bool busy;

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (Environment.OSVersion.Version < new Version(10, 0, 19041))
        {
            MessageBox.Show("Serve Windows x64 build 19041 o successiva.", "RistoManager");
            return;
        }
        Application.Run(new Setup());
    }

    private Label Caption(string text, int top, int height)
    {
        var label = new Label { Text = text, ForeColor = Color.FromArgb(27, 53, 74) };
        label.SetBounds(28, top, 530, height);
        Controls.Add(label);
        return label;
    }

    private Setup()
    {
        Text = "RistoManager   |   Configurazione " + Release;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.White;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(590, 480);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        Caption("RistoManager", 20, 48).Font = new Font("Segoe UI", 21, FontStyle.Bold);
        Caption("Chi potrà usare i dati del ristorante?", 77, 32).Font = new Font("Segoe UI", 13, FontStyle.Bold);
        Caption("Inserisci un utente Windows esistente, ad esempio " + Environment.MachineName + @"\utente oppure DOMINIO\utente.", 115, 51);
        account.SetBounds(28, 165, 528, 32);
        account.AccessibleName = "Account Windows da autorizzare";
        account.MaxLength = 180;
        Controls.Add(account);
        Caption("L’utente entrerà nel gruppo locale RistoManagerDataUsers e potrà modificare dati e log. Gli altri membri restano autorizzati. Non inserire password.", 208, 63);
        Caption("Il programma verrà installato in Program Files insieme al runtime Microsoft Visual C++ x64 per l’OCR. Prima di aggiornare, chiudi RistoManager e salva un backup su un supporto esterno.", 276, 83);
        status.SetBounds(28, 363, 530, 52);
        status.ForeColor = Color.FromArgb(22, 88, 94);
        status.Text = "Dati, fatture e backup resteranno sul PC anche dopo la disinstallazione.";
        Controls.Add(status);
        install.SetBounds(315, 420, 241, 40);
        install.Text = "Installa o aggiorna";
        install.BackColor = Color.FromArgb(21, 79, 94);
        install.ForeColor = Color.White;
        install.FlatStyle = FlatStyle.Flat;
        install.Click += Install;
        Controls.Add(install);
        AcceptButton = install;
        FormClosing += delegate(object sender, FormClosingEventArgs args) { args.Cancel = busy; };
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LookupAccountName(string system, string name, byte[] sid, ref int bytes,
        StringBuilder domain, ref int chars, out int type);

    private static string ResolveUser(string name)
    {
        var sid = new byte[68];
        var domain = new StringBuilder(256);
        int bytes = sid.Length, chars = domain.Capacity, type;
        if (!name.Contains(@"\") || name.Contains("\"") || name.StartsWith("-") ||
            !LookupAccountName(null, name, sid, ref bytes, domain, ref chars, out type) || type != 1)
            throw new InvalidOperationException(@"Account non riconosciuto. Usa NOMEPC\utente o DOMINIO\utente. I gruppi non sono ammessi.");
        var account = new SecurityIdentifier(sid, 0);
        var canonical = account.Translate(typeof(NTAccount)).Value;
        if (!account.IsAccountSid() || canonical.Contains("\"") || canonical.StartsWith("-"))
            throw new InvalidOperationException("Scegli un account personale Windows.");
        return canonical;
    }

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiEnumRelatedProducts(string upgradeCode, int reserved, int index, StringBuilder product);

    [DllImport("msi.dll", CharSet = CharSet.Unicode)]
    private static extern uint MsiGetProductInfo(string product, string property, StringBuilder value, ref int size);

    private static bool CheckVersion()
    {
        bool repair = false;
        for (int i = 0; ; ++i)
        {
            var product = new StringBuilder(39);
            var result = MsiEnumRelatedProducts(UpgradeCode, 0, i, product);
            if (result == 259) return repair;
            if (result != 0) throw new InvalidOperationException("Impossibile verificare la versione installata.");
            var value = new StringBuilder(80);
            int size = value.Capacity;
            if (MsiGetProductInfo(product.ToString(), "VersionString", value, ref size) != 0)
                throw new InvalidOperationException("Versione installata non leggibile.");
            int comparison = new Version(value.ToString()).CompareTo(new Version(Release));
            if (comparison > 0) throw new InvalidOperationException("Sul PC è già presente una versione più recente.");
            repair |= comparison == 0;
        }
    }

    private static int Run(string exe, string args, string directory, bool hidden)
    {
        var info = new ProcessStartInfo(exe, args) { WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = hidden };
        using (var process = Process.Start(info))
        {
            process.WaitForExit();
            return process.ExitCode;
        }
    }

    private static string Extract(string resource, string folder)
    {
        string path = Path.Combine(folder, resource);
        using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            source.CopyTo(file);
        return path;
    }

    private static void RequireClosed()
    {
        if (Process.GetProcessesByName("RistoManager.UI").Length != 0)
            throw new InvalidOperationException("Chiudi RistoManager in tutte le sessioni Windows e riprova.");
    }

    private static bool Deploy(string user, IProgress<string> progress)
    {
        RequireClosed();
        var repair = CheckVersion();
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "RistoManager-Setup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var msi = Extract("RistoManager.msi", folder);
            var script = Extract("Set-RistoManagerDataAccess.ps1", folder);
            var runtime = Extract("vc_redist.x64.exe", folder);
            progress.Report("Verifica di Microsoft Visual C++ per il riconoscimento delle fatture…");
            int vc = Run(runtime, "/install /passive /norestart", folder, false);
            if (vc != 0 && vc != 3010 && vc != 1638)
                throw new InvalidOperationException("Installazione di Visual C++ non riuscita. Codice " + vc);
            RequireClosed();
            progress.Report("Configurazione dell’accesso ai dati del ristorante…");
            int acl = Run(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoLogo -NoProfile -NonInteractive -ExecutionPolicy RemoteSigned -File \"" + script + "\" -Member \"" + user + "\"", folder, true);
            if (acl != 0)
                throw new InvalidOperationException("Configurazione dei permessi non completata. Verifica account, gruppo, criteri PowerShell e cartelle dati con l’amministratore.");
            progress.Report("Installazione di RistoManager " + Release + "…");
            int result = Run(Path.Combine(Environment.SystemDirectory, "msiexec.exe"),
                "/i \"" + msi + "\" /passive /norestart RM_SETUP=1" + (repair ? " REINSTALL=ALL REINSTALLMODE=vomus" : ""), folder, false);
            if (result != 0 && result != 3010)
                throw new InvalidOperationException("Windows Installer ha restituito il codice " + result +
                    ". I permessi e Visual C++ possono essere già configurati. Verifica il registro eventi di Windows.");
            return vc == 3010 || result == 3010;
        }
        finally
        {
            foreach (string file in new[] { "RistoManager.msi", "Set-RistoManagerDataAccess.ps1", "vc_redist.x64.exe" })
            {
                try { File.Delete(Path.Combine(folder, file)); } catch (IOException) { }
            }
            try { Directory.Delete(folder); } catch (IOException) { }
        }
    }

    private async void Install(object sender, EventArgs args)
    {
        if (busy) return;
        busy = true;
        account.Enabled = install.Enabled = false;
        bool completed = false;
        try
        {
            string input = account.Text.Trim();
            status.Text = "Verifica dell’account Windows…";
            string user = await Task.Run(() => ResolveUser(input));
            if (MessageBox.Show(this, "Autorizzare " + user + " e procedere con l’installazione?",
                Text, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                status.Text = "Installazione annullata.";
                return;
            }
            IProgress<string> progress = new Progress<string>(value => status.Text = value);
            var reboot = await Task.Run(() => Deploy(user, progress));
            completed = true;
            MessageBox.Show(this, (reboot ? "Riavvia Windows." : "Disconnetti la sessione Windows e accedi di nuovo.") +
                " Accedi come " + user + " e apri RistoManager dal menu Start.", "Installazione completata");
        }
        catch (Exception ex)
        {
            status.Text = "Installazione non completata.";
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            busy = false;
            account.Enabled = install.Enabled = true;
            if (completed) Close();
        }
    }
}

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LookerSetup;

/// <summary>
/// Installateur de Looker, sans droits administrateur :
///  - installe dans %LOCALAPPDATA%\Programs\Looker, crée les raccourcis (menu Démarrer + bureau),
///  - s'inscrit dans « Applications installées » de Windows (boutons Modifier et Désinstaller),
///  - répare (recopie les fichiers et recrée raccourcis/inscription) ou désinstalle.
/// Arguments : /repair, /uninstall (utilisés par Windows), /quiet (sans fenêtre).
/// </summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool quiet = args.Any(a => a.Equals("/quiet", StringComparison.OrdinalIgnoreCase));
        string mode = args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) ? "uninstall"
                    : args.Any(a => a.Equals("/repair", StringComparison.OrdinalIgnoreCase)) ? "repair" : null;
        if (quiet)
        {
            try
            {
                if (mode == "uninstall") Installer.Uninstall(false, _ => { });
                else Installer.Install(true, _ => { });
                if (args.Any(a => a.Equals("/relaunch", StringComparison.OrdinalIgnoreCase)) && File.Exists(Installer.Exe))
                    Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = true });
                return 0;
            }
            catch { return 1; }
        }
        Application.Run(new SetupForm(mode));
        return 0;
    }
}

static class Installer
{
    public const string AppName = "Looker";
    public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";
    public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    public static string Exe => Path.Combine(Dir, "Looker.exe");
    static string Uninstaller => Path.Combine(Dir, "LookerSetup.exe");
    static readonly string StartMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Looker.lnk");
    static readonly string DesktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Looker.lnk");
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Looker";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Looker");

    public static bool IsInstalled => File.Exists(Exe);

    public static string InstalledVersion
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            return k?.GetValue("DisplayVersion") as string;
        }
    }

    /// <summary>Le .NET Desktop Runtime 6 ou plus récent est-il présent ? (nécessaire pour lancer Looker)</summary>
    public static bool RuntimeOk()
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.WindowsDesktop.App");
            return Directory.Exists(root) && Directory.GetDirectories(root).Any(d => int.TryParse(Path.GetFileName(d).Split('.')[0], out var major) && major >= 6);
        }
        catch { return false; }
    }

    static void CloseLooker(Action<string> log)
    {
        foreach (var p in Process.GetProcessesByName("Looker"))
        {
            try { log("Fermeture de Looker…"); p.Kill(); p.WaitForExit(5000); } catch { }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Installation ou réparation : les deux font la même chose (tout est recopié et réinscrit).</summary>
    public static void Install(bool desktopShortcut, Action<string> log)
    {
        CloseLooker(log);
        Directory.CreateDirectory(Dir);

        log("Copie des fichiers…");
        var asm = Assembly.GetExecutingAssembly();
        foreach (var name in asm.GetManifestResourceNames().Where(n => n.StartsWith("app/")))
        {
            using var src = asm.GetManifestResourceStream(name);
            using var dst = File.Create(Path.Combine(Dir, name[4..]));
            src.CopyTo(dst);
        }
        // Une copie de l'installateur sert de désinstallateur / réparateur
        var self = Environment.ProcessPath;
        if (self != null && !string.Equals(Path.GetFullPath(self), Path.GetFullPath(Uninstaller), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, Uninstaller, true);

        log("Création des raccourcis…");
        Shortcut(StartMenuLnk);
        if (desktopShortcut) Shortcut(DesktopLnk);

        log("Inscription dans Windows…");
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "Alexis");
            k.SetValue("DisplayIcon", Exe + ",0");
            k.SetValue("InstallLocation", Dir);
            k.SetValue("UninstallString", $"\"{Uninstaller}\" /uninstall");
            k.SetValue("QuietUninstallString", $"\"{Uninstaller}\" /uninstall /quiet");
            k.SetValue("ModifyPath", $"\"{Uninstaller}\" /repair");
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(DirSize(Dir) / 1024), RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
        // Si l'ouverture automatique avec Valorant était activée, elle pointe maintenant vers la version installée
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true))
            if (run?.GetValue(AppName) != null) run.SetValue(AppName, $"\"{Exe}\" --background");

        log("Terminé.");
    }

    public static void Uninstall(bool deleteData, Action<string> log)
    {
        CloseLooker(log);
        log("Suppression des raccourcis…");
        TryDelete(StartMenuLnk);
        TryDelete(DesktopLnk);
        log("Désinscription de Windows…");
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue(AppName, false);
        if (deleteData)
        {
            log("Suppression de tes données…");
            try { Directory.Delete(DataDir, true); } catch { }
        }
        log("Suppression des fichiers…");
        foreach (var f in Directory.Exists(Dir) ? Directory.GetFiles(Dir) : Array.Empty<string>())
            if (!string.Equals(Path.GetFullPath(f), Path.GetFullPath(Environment.ProcessPath ?? ""), StringComparison.OrdinalIgnoreCase))
                TryDelete(f);
        // L'installateur ne peut pas se supprimer lui-même pendant qu'il tourne : on laisse Windows finir après sa fermeture.
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c timeout /t 2 /nobreak >nul & rmdir /s /q \"{Dir}\"")
        { CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden });
        log("Looker est désinstallé.");
    }

    static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

    static long DirSize(string d) => Directory.GetFiles(d).Sum(f => new FileInfo(f).Length);

    static void Shortcut(string lnk)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(t);
        try
        {
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = Exe;
            sc.WorkingDirectory = Dir;
            sc.IconLocation = Exe + ",0";
            sc.Description = "Looker - tracker Valorant";
            sc.Save();
            Marshal.FinalReleaseComObject(sc);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}

/// <summary>Fenêtre de l'installateur, aux couleurs de Looker.</summary>
sealed class SetupForm : Form
{
    static readonly Color Bg = Color.FromArgb(15, 25, 35), Surface = Color.FromArgb(25, 37, 49), Red = Color.FromArgb(255, 70, 85),
        Text1 = Color.FromArgb(236, 232, 225), Muted = Color.FromArgb(139, 151, 163), Green = Color.FromArgb(61, 217, 179);
    static readonly Font Title = new(FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI", 20f, FontStyle.Bold);
    static readonly Font Body = new("Segoe UI", 10f), Bold = new("Segoe UI Semibold", 10f);

    readonly Label _status = new() { AutoSize = false, Height = 44, ForeColor = Muted, Font = Body, Dock = DockStyle.Bottom, TextAlign = ContentAlignment.MiddleLeft };
    readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Bottom, Height = 50, BackColor = Bg, FlowDirection = FlowDirection.RightToLeft };
    readonly CheckBox _desktop = new() { Text = "Créer un raccourci sur le bureau", Checked = true, AutoSize = true, ForeColor = Text1, Font = Body };
    readonly CheckBox _wipe = new() { Text = "Supprimer aussi mes données (historique, réglages)", AutoSize = true, ForeColor = Text1, Font = Body };
    readonly Label _info = new() { AutoSize = false, Dock = DockStyle.Fill, ForeColor = Text1, Font = Body, Padding = new Padding(0, 6, 0, 0) };
    readonly Image _logo;

    public SetupForm(string mode)
    {
        Text = "Installation de Looker";
        Size = new Size(660, 410); MinimumSize = Size; MaximizeBox = false; FormBorderStyle = FormBorderStyle.FixedSingle;
        StartPosition = FormStartPosition.CenterScreen; BackColor = Bg; ForeColor = Text1; Font = Body;
        Padding = new Padding(28, 96, 28, 16);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath); } catch { }
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")) _logo = s == null ? null : new Bitmap(s);

        var options = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, BackColor = Bg };
        Controls.Add(_info);
        Controls.Add(options);
        Controls.Add(_buttons);
        Controls.Add(_status);

        bool installed = Installer.IsInstalled;
        if (mode == "uninstall") ShowUninstall(options);
        else if (installed) ShowInstalled(options, mode == "repair");
        else ShowFresh(options);

        if (!Installer.RuntimeOk())
            _status.Text = "Attention : Looker a besoin du « .NET Desktop Runtime » (version 6 ou plus). Windows proposera de l'installer au premier lancement.";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); } catch { }
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        if (_logo != null) g.DrawImage(_logo, 28, 24, 52, 52);
        TextRenderer.DrawText(g, "LOOKER", Title, new Point(92, 22), Text1);
        TextRenderer.DrawText(g, $"Tracker Valorant · version {Installer.Version}", Body, new Point(95, 56), Muted);
    }

    void ShowFresh(FlowLayoutPanel options)
    {
        _info.Text = $"Looker va être installé pour ton compte Windows, sans droits administrateur :\n\n" +
                     $"• dossier : {Installer.Dir}\n• raccourci dans le menu Démarrer (recherche Windows)\n• inscription dans « Applications installées » pour le réparer ou le désinstaller.";
        options.Controls.Add(_desktop);
        Button("Installer", true, () => Run(log => Installer.Install(_desktop.Checked, log), done: true));
        Button("Annuler", false, Close);
    }

    void ShowInstalled(FlowLayoutPanel options, bool repairAsked)
    {
        var v = Installer.InstalledVersion ?? "?";
        _info.Text = $"Looker est déjà installé (version {v}).\n\n" +
                     "• Réparer / mettre à jour : recopie l'appli et recrée les raccourcis\n   (ton historique et tes réglages sont gardés).\n" +
                     "• Désinstaller : retire l'appli, ses raccourcis et son inscription dans Windows.";
        options.Controls.Add(_desktop);
        Button(repairAsked ? "Réparer" : "Réparer / mettre à jour", true, () => Run(log => Installer.Install(_desktop.Checked, log), done: true));
        Button("Désinstaller", false, () => { Controls.Clear(); Controls.Add(_info); var o = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 36, BackColor = Bg }; Controls.Add(o); Controls.Add(_buttons); Controls.Add(_status); ShowUninstall(o); });
    }

    void ShowUninstall(FlowLayoutPanel options)
    {
        _buttons.Controls.Clear();
        options.Controls.Clear();
        _info.Text = "Désinstaller Looker ?\n\nL'appli, ses raccourcis et son inscription dans Windows seront retirés. " +
                     "Coche la case ci-dessous si tu veux aussi effacer ton historique et tes réglages.";
        options.Controls.Add(_wipe);
        Button("Désinstaller", true, () => Run(log => Installer.Uninstall(_wipe.Checked, log), done: false));
        Button("Annuler", false, Close);
    }

    void Button(string text, bool primary, Action click)
    {
        var b = new Button
        {
            Text = text, AutoSize = true, Padding = new Padding(14, 4, 14, 4), FlatStyle = FlatStyle.Flat, Font = Bold, Cursor = Cursors.Hand,
            BackColor = primary ? Red : Surface, ForeColor = primary ? Color.White : Text1, Margin = new Padding(8, 6, 0, 0)
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (_, _) => click();
        _buttons.Controls.Add(b);
    }

    void Run(Action<Action<string>> work, bool done)
    {
        foreach (Control c in _buttons.Controls) c.Enabled = false;
        void Log(string s) { _status.ForeColor = Muted; _status.Text = s; _status.Refresh(); }
        try
        {
            work(Log);
            _status.ForeColor = Green;
            _buttons.Controls.Clear();
            if (done)
            {
                _status.Text = "Looker est installé. Tu le trouves dans le menu Démarrer.";
                Button("Lancer Looker", true, () => { Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = true }); Close(); });
                Button("Fermer", false, Close);
            }
            else
            {
                _status.Text = "Looker est désinstallé.";
                Button("Fermer", true, Close);
            }
        }
        catch (Exception ex)
        {
            _status.ForeColor = Red;
            _status.Text = "Erreur : " + ex.Message;
            foreach (Control c in _buttons.Controls) c.Enabled = true;
        }
    }
}

using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LookerSetup;

/// <summary>
/// Installateur de Looker, sans droits administrateur.
///  - Installe dans le dossier choisi (par défaut %LOCALAPPDATA%\Programs\Looker), crée les raccourcis,
///  - s'inscrit dans « Applications installées » (boutons Modifier et Désinstaller),
///  - répare / met à jour au même endroit, ou désinstalle.
/// Arguments : /repair, /uninstall (utilisés par Windows), /quiet (sans fenêtre), /relaunch (relance Looker après).
/// </summary>
static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool Has(string a) => args.Any(x => x.Equals(a, StringComparison.OrdinalIgnoreCase));
        string mode = Has("/uninstall") ? "uninstall" : Has("/repair") ? "repair" : null;
        if (Has("/quiet"))
        {
            int code = 0;
            bool update = Has("/relaunch");   // mise à jour lancée depuis Looker : quelqu'un est devant l'écran
            try
            {
                if (mode == "uninstall") Installer.Uninstall(false, (_, _) => { });
                else
                {
                    if (!DotnetRuntime.Installed && (!update || !AskRuntime()))
                        throw new InvalidOperationException(".NET 10 est obligatoire pour cette version de Looker.");
                    var dirArg = args.FirstOrDefault(a => a.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase));
                    var dir = dirArg != null ? Installer.Normalize(dirArg[5..]) : Installer.InstalledDir ?? Installer.DefaultDir;
                    Installer.Install(dir, Installer.InstalledDir == null || Installer.HasDesktopShortcut, (_, _) => { });
                }
            }
            catch (Exception ex)
            {
                code = 1;
                // Mise à jour demandée depuis Looker : on explique pourquoi elle n'a pas eu lieu
                if (update)
                    MessageBox.Show(ex.Message + "\n\nTa version actuelle de Looker reste installée. .NET 10 peut aussi être installé à la main :\n" + DotnetRuntime.ManualPage,
                        "Mise à jour de Looker", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            // Même si la mise à jour a échoué, on rouvre Looker (il a été fermé pour l'installation).
            try { if (update && File.Exists(Installer.Exe)) Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = true }); }
            catch { code = 1; }
            return code;
        }
        Application.Run(new Wizard(mode));
        return 0;
    }

    static bool AskRuntime() => MessageBox.Show(
        "La nouvelle version de Looker a besoin de .NET 10, et il n'est pas encore installé sur ce PC.\n\n" +
        "L'installer maintenant ? C'est gratuit et officiel (Microsoft). Windows te demandera une autorisation.",
        ".NET 10 est obligatoire", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes;
}

static class Installer
{
    public const string AppName = "Looker";
    public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "?";
    public static readonly string DefaultDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);
    const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Looker";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static readonly string StartMenuLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Looker.lnk");
    static readonly string DesktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Looker.lnk");
    public static readonly string DataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Looker");
    static readonly string[] AppFiles = { "Looker.exe", "Looker.dll", "Looker.runtimeconfig.json", "Looker.deps.json", "LookerSetup.exe" };

    /// <summary>Dossier où Looker est installé (lu dans l'inscription Windows), ou null.</summary>
    public static string InstalledDir
    {
        get
        {
            using var k = Registry.CurrentUser.OpenSubKey(UninstallKey);
            var d = k?.GetValue("InstallLocation") as string;
            if (d != null && File.Exists(Path.Combine(d, "Looker.exe"))) return d;
            return File.Exists(Path.Combine(DefaultDir, "Looker.exe")) ? DefaultDir : null;
        }
    }

    public static string Dir => InstalledDir ?? DefaultDir;
    public static string Exe => Path.Combine(Dir, "Looker.exe");
    public static bool IsInstalled => InstalledDir != null;
    public static bool HasDesktopShortcut => File.Exists(DesktopLnk);

    public static string InstalledVersion
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(UninstallKey); return k?.GetValue("DisplayVersion") as string; }
    }

    /// <summary>Le dossier choisi : on installe toujours dans un sous-dossier « Looker » (jamais en vrac dans un dossier existant).</summary>
    public static string Normalize(string chosen)
    {
        var full = Path.GetFullPath(chosen.Trim().Trim('"'));
        return string.Equals(Path.GetFileName(full.TrimEnd('\\')), AppName, StringComparison.OrdinalIgnoreCase) ? full : Path.Combine(full, AppName);
    }

    /// <summary>Vérifie qu'on peut écrire dans le dossier (sans droits administrateur).</summary>
    public static string CheckWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, ".looker-test");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return null;
        }
        catch (UnauthorizedAccessException) { return "Ce dossier demande des droits administrateur. Choisis un dossier personnel (Documents, AppData, un autre disque…)."; }
        catch (Exception ex) { return "Dossier inutilisable : " + ex.Message; }
    }

    static void CloseLooker()
    {
        foreach (var p in Process.GetProcessesByName("Looker"))
        {
            try { p.Kill(); p.WaitForExit(5000); } catch { }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Installation / réparation / mise à jour. progress(étape, fraction 0..1).</summary>
    public static void Install(string dir, bool desktopShortcut, Action<string, double> progress)
    {
        // D'abord .NET 10 : s'il ne peut pas être installé, la version déjà en place n'est pas touchée.
        DotnetRuntime.Ensure(progress);
        progress("Préparation…", 0.18);
        CloseLooker();
        var old = InstalledDir;
        Directory.CreateDirectory(dir);

        progress("Copie des fichiers…", 0.2);
        var asm = Assembly.GetExecutingAssembly();
        var res = asm.GetManifestResourceNames().Where(n => n.StartsWith("app/")).ToList();
        for (int i = 0; i < res.Count; i++)
        {
            // Copie à côté puis remplacement : un fichier de l'appli n'est jamais laissé à moitié écrit
            var target = Path.Combine(dir, res[i][4..]);
            var tmp = target + ".new";
            try
            {
                using (var src = asm.GetManifestResourceStream(res[i]))
                using (var dst = File.Create(tmp)) src.CopyTo(dst);
                if (File.Exists(target)) File.Replace(tmp, target, null); else File.Move(tmp, target);
            }
            finally { TryDelete(tmp); }
            progress("Copie des fichiers…", 0.2 + 0.4 * (i + 1) / res.Count);
        }
        var uninstaller = Path.Combine(dir, "LookerSetup.exe");
        var self = Application.ExecutablePath;
        if (self != null && !string.Equals(Path.GetFullPath(self), Path.GetFullPath(uninstaller), StringComparison.OrdinalIgnoreCase))
            File.Copy(self, uninstaller, true);

        // Changement de dossier : on retire l'ancienne copie
        if (old != null && !string.Equals(Path.GetFullPath(old), Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
            RemoveAppFiles(old);

        progress("Création des raccourcis…", 0.7);
        var exe = Path.Combine(dir, "Looker.exe");
        Shortcut(StartMenuLnk, exe, dir);
        if (desktopShortcut) Shortcut(DesktopLnk, exe, dir); else TryDelete(DesktopLnk);

        progress("Inscription dans Windows…", 0.85);
        using (var k = Registry.CurrentUser.CreateSubKey(UninstallKey))
        {
            k.SetValue("DisplayName", AppName);
            k.SetValue("DisplayVersion", Version);
            k.SetValue("Publisher", "Alexis");
            k.SetValue("DisplayIcon", exe + ",0");
            k.SetValue("InstallLocation", dir);
            k.SetValue("UninstallString", $"\"{uninstaller}\" /uninstall");
            k.SetValue("QuietUninstallString", $"\"{uninstaller}\" /uninstall /quiet");
            k.SetValue("ModifyPath", $"\"{uninstaller}\" /repair");
            k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            k.SetValue("EstimatedSize", (int)(Directory.GetFiles(dir).Sum(f => new FileInfo(f).Length) / 1024), RegistryValueKind.DWord);
            k.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true))
            if (run?.GetValue(AppName) != null) run.SetValue(AppName, $"\"{exe}\" --background");
        progress("Terminé", 1);
    }

    public static void Uninstall(bool deleteData, Action<string, double> progress)
    {
        var dir = InstalledDir ?? DefaultDir;
        progress("Fermeture de Looker…", 0.1);
        CloseLooker();
        progress("Suppression des raccourcis…", 0.3);
        TryDelete(StartMenuLnk);
        TryDelete(DesktopLnk);
        progress("Désinscription de Windows…", 0.5);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey, true)) run?.DeleteValue(AppName, false);
        if (deleteData)
        {
            progress("Suppression de tes données…", 0.65);
            try { Directory.Delete(DataDir, true); } catch { }
        }
        progress("Suppression des fichiers…", 0.85);
        RemoveAppFiles(dir);
        progress("Terminé", 1);
    }

    /// <summary>Retire uniquement les fichiers de Looker (jamais d'autres fichiers d'un dossier choisi), puis le dossier s'il est vide.</summary>
    static void RemoveAppFiles(string dir)
    {
        if (!Directory.Exists(dir)) return;
        var self = Path.GetFullPath(Application.ExecutablePath);
        bool selfInside = false;
        foreach (var name in AppFiles.Concat(new[] { "Looker.exe.old", "Looker.dll.old", "Looker.pdb" }))
        {
            var f = Path.Combine(dir, name);
            if (string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase)) { selfInside = true; continue; }
            TryDelete(f);
        }
        if (selfInside)
        {
            // L'installateur ne peut pas s'effacer pendant qu'il tourne : Windows s'en charge juste après.
            // Chemins passés en variables (jamais collés dans la commande) et lancement depuis System32 :
            // aucun faux cmd.exe ou timeout.exe posé à côté ne peut être exécuté, et le dossier n'est pas « en cours d'utilisation ».
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /c timeout /t 2 /nobreak >nul & del /f /q \"%LOOKER_SELF%\" & rmdir \"%LOOKER_DIR%\"")
            { CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Environment.SystemDirectory };
            psi.Environment["LOOKER_SELF"] = self;
            psi.Environment["LOOKER_DIR"] = dir;
            Process.Start(psi);
        }
        else try { if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
    }

    static void TryDelete(string f) { try { if (File.Exists(f)) File.Delete(f); } catch { } }

    static void Shortcut(string lnk, string exe, string dir)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell");
        dynamic shell = Activator.CreateInstance(t);
        try
        {
            dynamic sc = shell.CreateShortcut(lnk);
            sc.TargetPath = exe;
            sc.WorkingDirectory = dir;
            sc.IconLocation = exe + ",0";
            sc.Description = "Looker - tracker Valorant";
            sc.Save();
            Marshal.FinalReleaseComObject(sc);
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}

using System.Diagnostics;
using System.Net;

namespace LookerSetup;

/// <summary>.NET 10 Desktop Runtime : vérifie sa présence et l'installe depuis Microsoft s'il manque.</summary>
static class DotnetRuntime
{
    const int Major = 10;
    // Version et empreinte publiées par Microsoft (github.com/dotnet/core, release-notes/10.0/releases.json) : à changer ensemble
    const string Url = "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/10.0.16/windowsdesktop-runtime-10.0.16-win-x64.exe";
    const string Sha512 = "1e4789b5cae57483bf4f2f1e8fe7580e0fec466fb440eefd39230765b2eed77f32bcbe661ca3bc68450446ffb082798c3e628a0388f53096a738a464bf13d58d";
    public const string ManualPage = "https://dotnet.microsoft.com/download/dotnet/10.0/runtime/desktop";

    public static bool Installed => HasRuntime(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.WindowsDesktop.App"));

    internal static bool HasRuntime(string root)
    {
        try
        {
            // les préversions (« 10.0.0-rc… ») ne comptent pas
            return Directory.Exists(root) && Directory.GetDirectories(root).Any(d => Version.TryParse(Path.GetFileName(d), out var v) && v.Major >= Major);
        }
        catch { return false; }
    }

    /// <summary>Installe le runtime s'il manque (Windows demande alors une autorisation). Lève une erreur claire en cas d'échec.</summary>
    public static void Ensure(Action<string, double> progress)
    {
        if (Installed) return;
        var dir = Path.Combine(Path.GetTempPath(), "LookerRuntime-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "windowsdesktop-runtime.exe");
            try
            {
                Download(file, progress);
                if (!HasHash(file, Sha512)) throw new InvalidOperationException("fichier différent de celui publié par Microsoft");
            }
            catch (Exception ex) { throw new InvalidOperationException("Looker a besoin de .NET 10, mais son téléchargement a échoué (" + ex.Message + ")."); }

            progress("Installation de .NET 10 (Microsoft)…", 0.15);
            int code;
            try
            {
                using var p = Process.Start(new ProcessStartInfo(file, "/install /passive /norestart") { UseShellExecute = true });
                p.WaitForExit();
                code = p.ExitCode;
            }
            catch (System.ComponentModel.Win32Exception) { throw new InvalidOperationException("Looker a besoin de .NET 10, et son installation a été refusée."); }
            if (!Installed) throw new InvalidOperationException($"L'installation de .NET 10 n'a pas abouti (code {code}).");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    internal static bool HasHash(string file, string sha512)
    {
        using var sha = System.Security.Cryptography.SHA512.Create();
        using var fs = File.OpenRead(file);
        return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").Equals(sha512, StringComparison.OrdinalIgnoreCase);
    }

    static void Download(string file, Action<string, double> progress)
    {
        progress("Téléchargement de .NET 10 (Microsoft)…", 0.01);
        var req = (HttpWebRequest)WebRequest.Create(Url);
        req.Timeout = req.ReadWriteTimeout = 30000;
        using var res = req.GetResponse();
        if (res.ResponseUri.Scheme != Uri.UriSchemeHttps) throw new InvalidOperationException("adresse non sécurisée");
        using var src = res.GetResponseStream();
        using var dst = File.Create(file);
        var buffer = new byte[81920];
        long total = res.ContentLength, done = 0;
        int shown = 0;
        for (int n; (n = src.Read(buffer, 0, buffer.Length)) > 0;)
        {
            dst.Write(buffer, 0, n);
            done += n;
            int pct = total > 0 ? (int)(100 * done / total) : 0;
            if (pct < shown + 5) continue;
            shown = pct;
            progress($"Téléchargement de .NET 10 (Microsoft)… {pct} %", 0.01 + 0.13 * pct / 100);
        }
        if (total > 0 && done != total) throw new InvalidOperationException("téléchargement interrompu");
    }
}

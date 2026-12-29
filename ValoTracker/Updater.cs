using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace ValoTracker;

/// <summary>
/// Mise à jour depuis la dernière Release GitHub : une requête (au plus une fois par jour au lancement,
/// ou à la demande dans Réglages), puis téléchargement de LookerSetup.exe et installation silencieuse.
/// </summary>
public static class Updater
{
    public const string Repo = "Alexis-bergantino/looker";
    public const string ReleasesPage = "https://github.com/" + Repo + "/releases/latest";
    static readonly HttpClient Http = CreateHttp();

    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("Looker-updater");
        h.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return h;
    }

    public static Version Current =>
        Environment.GetEnvironmentVariable("LOOKER_FAKE_VERSION") is { } fake && Version.TryParse(fake, out var fv) ? fv   // pour tester la fenêtre
        : Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    public enum State { UpToDate, Available, Private, Error }

    public sealed record Result(State State, Version Latest, string SetupUrl, string Message, List<(Version version, string notes)> Changes = null, string Sha256 = null);

    public static async Task<Result> CheckAsync()
    {
        if (Program.Essai) return new Result(State.UpToDate, Current, null, $"Version d'essai {Current} : pas de mise à jour automatique.");
        try
        {
            using var res = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases?per_page=15");
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new Result(State.Private, null, null, "Impossible de vérifier : le dépôt GitHub est privé.");
            if (!res.IsSuccessStatusCode)
                return new Result(State.Error, null, null, $"GitHub ne répond pas ({(int)res.StatusCode}). Réessaie plus tard.");
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            // Versions publiées (hors brouillons et préversions), de la plus récente à la plus ancienne
            var releases = new List<(Version v, string notes, string url, string sha)>();
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.GetProperty("draft").GetBoolean() || r.GetProperty("prerelease").GetBoolean()) continue;
                if (!Version.TryParse((r.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V'), out var v)) continue;
                v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));
                string url = null, sha = null;
                foreach (var a in r.GetProperty("assets").EnumerateArray())
                    if (a.GetProperty("name").GetString() == "LookerSetup.exe")
                    {
                        url = a.GetProperty("browser_download_url").GetString();
                        sha = a.TryGetProperty("digest", out var dg) ? dg.GetString() : null;   // "sha256:…", calculé par GitHub
                    }
                releases.Add((v, r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "", url, sha));
            }
            if (releases.Count == 0) return new Result(State.Error, null, null, "Aucune version publiée sur GitHub.");
            var latest = releases.OrderByDescending(r => r.v).First();
            if (latest.v <= Current) return new Result(State.UpToDate, latest.v, latest.url, $"Looker est à jour (version {Current}).");
            if (latest.url == null) return new Result(State.Error, latest.v, null, $"La version {latest.v} existe mais sans installateur joint.");
            var changes = releases.Where(r => r.v > Current).OrderByDescending(r => r.v).Select(r => (r.v, r.notes)).ToList();
            return new Result(State.Available, latest.v, latest.url, $"Nouvelle version disponible : {latest.v} (tu as la {Current}).", changes, latest.sha);
        }
        catch (Exception ex) { return new Result(State.Error, null, null, "Pas de connexion à GitHub : " + ex.Message); }
    }

    /// <summary>
    /// Découpe les notes d'une Release en lignes typées : "new" (section Nouveautés), "fix" (Correctifs), "info" (le reste).
    /// La partie « Installer » est ignorée.
    /// </summary>
    public static List<(string kind, string text)> ParseNotes(string md)
    {
        var list = new List<(string, string)>();
        string kind = "info"; bool skip = false;
        foreach (var raw in (md ?? "").Replace("\r", "").Split('\n'))
        {
            var l = raw.Trim();
            if (l.StartsWith("#"))
            {
                var title = l.TrimStart('#', ' ').ToLowerInvariant();
                skip = title.StartsWith("install");
                kind = title.Contains("correct") || title.Contains("fix") ? "fix" : title.Contains("nouv") ? "new" : "info";
                continue;
            }
            if (skip || !(l.StartsWith("- ") || l.StartsWith("* "))) continue;
            list.Add((kind, l[2..].Replace("**", "").Replace("`", "").Trim()));
        }
        return list;
    }

    /// <summary>Vrai si le contenu correspond à l'empreinte "sha256:…" publiée par GitHub.</summary>
    internal static bool Matches(byte[] content, string digest) =>
        digest != null && digest.Equals("sha256:" + Convert.ToHexString(SHA256.HashData(content)), StringComparison.OrdinalIgnoreCase);

    /// <summary>Télécharge l'installateur, le lance en silencieux (il ferme Looker, installe, puis relance Looker).</summary>
    public static async Task DownloadAndInstallAsync(Result r, Action<string> progress)
    {
        if (r?.SetupUrl == null || !r.SetupUrl.StartsWith("https://github.com/" + Repo + "/releases/download/"))
            throw new InvalidOperationException("Lien de téléchargement inattendu.");
        progress("Téléchargement de la mise à jour…");
        CleanOldDownloads();
        var bytes = await Http.GetByteArrayAsync(r.SetupUrl);
        if (!Matches(bytes, r.Sha256))
            throw new InvalidOperationException("le fichier téléchargé ne correspond pas à celui publié. Réessaie plus tard.");
        // Dossier neuf à chaque fois : l'installateur ne peut pas charger une DLL déposée dans le dossier temporaire
        var dir = Path.Combine(Path.GetTempPath(), TempPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, "LookerSetup.exe");
        await File.WriteAllBytesAsync(file, bytes);
        progress("Installation… Looker va redémarrer.");
        Process.Start(new ProcessStartInfo(file, "/quiet /relaunch") { UseShellExecute = true });
    }

    const string TempPrefix = "LookerUpdate-";

    /// <summary>Efface les installateurs laissés par les mises à jour précédentes.</summary>
    static void CleanOldDownloads()
    {
        try
        {
            var tmp = Path.GetTempPath();
            foreach (var d in Directory.GetDirectories(tmp, TempPrefix + "*")) try { Directory.Delete(d, true); } catch { }
            foreach (var f in Directory.GetFiles(tmp, "LookerSetup-*.exe")) try { File.Delete(f); } catch { }
        }
        catch { }
    }

    public static void OpenReleasesPage() =>
        Process.Start(new ProcessStartInfo(ReleasesPage) { UseShellExecute = true });
}

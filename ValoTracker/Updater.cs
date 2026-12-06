using System.Diagnostics;
using System.Reflection;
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

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(0, 0, 0);

    public enum State { UpToDate, Available, Private, Error }

    public sealed record Result(State State, Version Latest, string SetupUrl, string Message);

    public static async Task<Result> CheckAsync()
    {
        try
        {
            using var res = await Http.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                return new Result(State.Private, null, null, "Impossible de vérifier : le dépôt GitHub est privé (ou n'a pas encore de version publiée).");
            if (!res.IsSuccessStatusCode)
                return new Result(State.Error, null, null, $"GitHub ne répond pas ({(int)res.StatusCode}). Réessaie plus tard.");
            using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
            var tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest))
                return new Result(State.Error, null, null, "Numéro de version illisible sur GitHub.");
            latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
            string url = null;
            foreach (var a in doc.RootElement.GetProperty("assets").EnumerateArray())
                if (a.GetProperty("name").GetString() == "LookerSetup.exe") url = a.GetProperty("browser_download_url").GetString();
            if (latest <= Current) return new Result(State.UpToDate, latest, url, $"Looker est à jour (version {Current}).");
            if (url == null) return new Result(State.Error, latest, null, $"La version {latest} existe mais sans installateur joint.");
            return new Result(State.Available, latest, url, $"Nouvelle version disponible : {latest} (tu as la {Current}).");
        }
        catch (Exception ex) { return new Result(State.Error, null, null, "Pas de connexion à GitHub : " + ex.Message); }
    }

    /// <summary>Télécharge l'installateur, le lance en silencieux (il ferme Looker, installe, puis relance Looker).</summary>
    public static async Task DownloadAndInstallAsync(Result r, Action<string> progress)
    {
        if (r?.SetupUrl == null || !r.SetupUrl.StartsWith("https://github.com/" + Repo + "/releases/download/"))
            throw new InvalidOperationException("Lien de téléchargement inattendu.");
        progress("Téléchargement de la mise à jour…");
        var file = Path.Combine(Path.GetTempPath(), $"LookerSetup-{r.Latest}.exe");
        var bytes = await Http.GetByteArrayAsync(r.SetupUrl);
        await File.WriteAllBytesAsync(file, bytes);
        progress("Installation… Looker va redémarrer.");
        Process.Start(new ProcessStartInfo(file, "/quiet /relaunch") { UseShellExecute = true });
    }

    public static void OpenReleasesPage() =>
        Process.Start(new ProcessStartInfo(ReleasesPage) { UseShellExecute = true });
}

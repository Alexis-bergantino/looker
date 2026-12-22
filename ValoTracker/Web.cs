using System.Net;

namespace ValoTracker;

/// <summary>Téléchargements publics (valorant-api.com). Aucun jeton Riot ne passe jamais par ici.</summary>
static class Web
{
    public static readonly HttpClient Http = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>Télécharge un fichier d'un seul bloc : une coupure ne laisse jamais de fichier à moitié écrit.</summary>
    public static async Task DownloadAsync(string url, string file)
    {
        var bytes = await Http.GetByteArrayAsync(url);
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        var tmp = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllBytesAsync(tmp, bytes);
            File.Move(tmp, file, true);
        }
        catch
        {
            try { File.Delete(tmp); } catch { }
            throw;
        }
    }

    /// <summary>Image sur disque, téléchargée si elle manque ou si le fichier est abîmé.</summary>
    public static async Task<Image> LoadOrDownloadAsync(string url, string file, Func<string, Image> load)
    {
        var im = File.Exists(file) ? load(file) : null;
        if (im != null) return im;
        await DownloadAsync(url, file);
        return load(file) ?? throw new InvalidDataException("image illisible");
    }

    /// <summary>Après un échec, autorise un nouvel essai une minute plus tard (et pas à chaque dessin).</summary>
    public static void RetryLater(HashSet<string> pending, object gate, string key) =>
        _ = Task.Delay(TimeSpan.FromMinutes(1)).ContinueWith(_ => { lock (gate) pending.Remove(key); });
}

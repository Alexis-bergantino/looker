using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Icônes des agents, téléchargées une seule fois depuis le CDN de valorant-api.com
/// puis gardées sur disque (%APPDATA%\Looker\agents) et en mémoire en petite taille (~3 Ko chacune).
/// </summary>
public static class AgentIcons
{
    public const int Size = 26;
    static readonly string Dir = Path.Combine(Store.Dir, "agents");
    static readonly Dictionary<string, Image> Cache = new();
    static readonly HashSet<string> Pending = new();
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Déclenché (hors thread UI) quand une nouvelle icône est disponible.</summary>
    public static event Action Updated;

    public static Image Get(string agentId)
    {
        if (!Guid.TryParse(agentId, out var guid)) return null;
        var id = guid.ToString("D");
        lock (Cache) if (Cache.TryGetValue(id, out var img)) return img;

        var file = Path.Combine(Dir, id + ".png");
        if (File.Exists(file))
        {
            var im = Load(file);
            if (im != null) { lock (Cache) Cache[id] = im; return im; }
        }

        lock (Cache) if (!Pending.Add(id)) return null;
        _ = Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var bytes = await Http.GetByteArrayAsync($"https://media.valorant-api.com/agents/{id}/displayicon.png");
                await File.WriteAllBytesAsync(file, bytes);
                var im = Load(file);
                if (im != null) { lock (Cache) Cache[id] = im; Updated?.Invoke(); }
            }
            catch (Exception ex) { Store.Log($"icône {id} : {ex.Message}"); /* on affichera le nom à la place */ }
        });
        return null;
    }

    static Image Load(string file)
    {
        try
        {
            using var fs = File.OpenRead(file);
            using var src = Image.FromStream(fs);
            var bmp = new Bitmap(Size, Size);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, 0, 0, Size, Size);
            return bmp;
        }
        catch { return null; }
    }
}

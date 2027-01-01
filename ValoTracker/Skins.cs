using System.Drawing.Drawing2D;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ValoTracker;

/// <summary>Skin équipé par un joueur sur une arme.</summary>
public sealed class SkinInfo
{
    public string Weapon;      // nom de l'arme (Vandal, Phantom…)
    public string Name;        // nom du skin
    public string Icon;        // image (couleur/chroma équipée si connue)
    public Color TierColor;    // couleur de l'édition (Sélect, Deluxe, Premium, Exclusive, Ultra)
    public string TierName;
    public int TierRank = -1;  // -1 = skin de base
    public bool IsDefault => TierRank < 0;
}

/// <summary>Catalogue des skins (valorant-api.com), téléchargé une fois puis rafraîchi chaque semaine.</summary>
public sealed class SkinCatalog
{
    public DateTime Updated { get; set; }
    /// <summary>À augmenter quand la lecture du catalogue change : l'ancien fichier est alors retéléchargé.</summary>
    public const int CurrentFormat = 2;
    public int Format { get; set; }
    public Dictionary<string, SkinEntry> Skins { get; set; } = new();
    public Dictionary<string, string> Chromas { get; set; } = new();   // chroma → image
    public Dictionary<string, string> Sold { get; set; } = new();      // identifiant vendu en boutique (niveau 1) → skin
    public Dictionary<string, TierEntry> Tiers { get; set; } = new();
    public Dictionary<string, string> Weapons { get; set; } = new();   // toutes les armes : uuid → nom

    public sealed class SkinEntry { public string Weapon { get; set; } public string Name { get; set; } public string Icon { get; set; } public string Tier { get; set; } }
    public sealed class TierEntry { public string Name { get; set; } public string Color { get; set; } public int Rank { get; set; } }

    // Armes montrées en premier ; les autres suivent, des skins les plus rares aux plus courants
    static readonly (string id, string label)[] Main =
    {
        ("9c82e19d-4575-0200-1a81-3eacf00cf872", "Vandal"),
        ("ee8e8d15-496b-07ac-e5f6-8fae5d4c7b1a", "Phantom"),
        ("a03b24d3-4319-996d-0f8c-94bbfba1dfc7", "Operator"),
        ("e336c6b8-418d-9340-d77f-7a9e4cfe0702", "Sheriff"),
        ("2f59173c-4bed-b6c3-2191-dea9b58be9c7", "Couteau"),
    };

    const string SkinSocket = "bcef87d6-209b-46c6-8b19-fbe40bd95abc";
    const string ChromaSocket = "3ad1b2b2-acdb-4524-852f-954a76ddae0a";

    static string Get(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static async Task<SkinCatalog> DownloadAsync()
    {
        var cat = new SkinCatalog { Updated = DateTime.UtcNow, Format = CurrentFormat };
        using (var tiers = JsonDocument.Parse(await Web.Http.GetStringAsync("https://valorant-api.com/v1/contenttiers?language=fr-FR")))
            foreach (var t in tiers.RootElement.GetProperty("data").EnumerateArray())
                cat.Tiers[Get(t, "uuid")] = new TierEntry
                {
                    Name = Get(t, "displayName"), Color = Get(t, "highlightColor"),
                    Rank = t.TryGetProperty("rank", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt32() : 0
                };
        using (var weapons = JsonDocument.Parse(await Web.Http.GetStringAsync("https://valorant-api.com/v1/weapons?language=fr-FR")))
            foreach (var w in weapons.RootElement.GetProperty("data").EnumerateArray())
            {
                var wid = Get(w, "uuid");
                cat.Weapons[wid] = Get(w, "displayName");
                if (!w.TryGetProperty("skins", out var skins)) continue;
                foreach (var s in skins.EnumerateArray())
                {
                    // « fullRender » d'abord : pour certains skins (Royal, skins de base), « displayIcon » est une croix de remplacement
                    string icon = null;
                    if (s.TryGetProperty("chromas", out var ch))
                        foreach (var c in ch.EnumerateArray())
                        {
                            var ci = Get(c, "fullRender") ?? Get(c, "displayIcon");
                            if (ci != null) cat.Chromas[Get(c, "uuid")] = ci;
                            icon ??= ci;
                        }
                    icon ??= Get(s, "displayIcon");
                    if (s.TryGetProperty("levels", out var levels) && levels.GetArrayLength() > 0 && Get(levels[0], "uuid") is { } sold) cat.Sold[sold] = Get(s, "uuid");
                    cat.Skins[Get(s, "uuid")] = new SkinEntry { Weapon = wid, Name = Get(s, "displayName"), Icon = icon, Tier = Get(s, "contentTierUuid") };
                }
            }
        return cat;
    }

    /// <summary>Skin vendu en boutique, ou null s'il n'est pas dans le catalogue.</summary>
    public ShopOffer Describe(string id)
    {
        if (!Skins.ContainsKey(id) && !Sold.TryGetValue(id, out id)) return null;
        var s = Skins[id];
        var tier = s.Tier == null ? null : Tiers.GetValueOrDefault(s.Tier);
        return new ShopOffer { Skin = id, Name = s.Name, Icon = s.Icon, Tier = tier?.Name, Color = tier?.Color };
    }

    /// <summary>Passe à true si un skin absent du catalogue a été rencontré (nouveau bundle).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool UnknownSeen;

    /// <summary>Lit le loadout d'un joueur (core-game/…/loadouts) et renvoie ses skins sur toutes les armes, dans l'ordre d'affichage.</summary>
    public List<SkinInfo> Read(JsonElement items)
    {
        var list = new List<SkinInfo>();
        foreach (var (wid, label) in Main.Concat(Weapons.Where(w => Main.All(m => m.id != w.Key)).Select(w => (w.Key, w.Value))))
        {
            if (!items.TryGetProperty(wid, out var item) || !item.TryGetProperty("Sockets", out var sockets)) continue;
            string skinId = null, chromaId = null;
            if (sockets.TryGetProperty(SkinSocket, out var sk) && sk.TryGetProperty("Item", out var ski)) skinId = Get(ski, "ID");
            if (sockets.TryGetProperty(ChromaSocket, out var cr) && cr.TryGetProperty("Item", out var cri)) chromaId = Get(cri, "ID");
            if (skinId == null) continue;
            if (!Skins.TryGetValue(skinId, out var entry)) { UnknownSeen = true; continue; }
            var info = new SkinInfo { Weapon = label, Name = entry.Name, Icon = (chromaId != null && Chromas.TryGetValue(chromaId, out var ci) ? ci : null) ?? entry.Icon };
            if (entry.Tier != null && Tiers.TryGetValue(entry.Tier, out var tier))
            {
                info.TierRank = tier.Rank; info.TierName = tier.Name;
                info.TierColor = ParseColor(tier.Color);
            }
            list.Add(info);
        }
        // tri stable : les armes principales gardent leur ordre
        return list.OrderBy(s => Main.All(m => m.label != s.Weapon)).ThenByDescending(s => Main.Any(m => m.label == s.Weapon) ? 0 : s.TierRank).ToList();
    }

    public static Color ParseColor(string rrggbbaa)
    {
        try { return Color.FromArgb(Convert.ToInt32(rrggbbaa[..2], 16), Convert.ToInt32(rrggbbaa[2..4], 16), Convert.ToInt32(rrggbbaa[4..6], 16)); }
        catch { return Theme.Muted; }
    }
}

/// <summary>Insignes de rang officiels.</summary>
public static class RankIcons
{
    // Jeu d'insignes de l'épisode 5, le dernier publié (Ascendant compris)
    const string Set = "https://media.valorant-api.com/competitivetiers/03621f52-342b-cf4e-4f86-9350a49c6d04/";

    /// <summary>Insigne du rang, ou null (non classé, inconnu ou pas encore téléchargé).</summary>
    public static Image Get(int tier, int size) => tier is < 3 or > 27 ? null : WebImages.Get($"{Set}{tier}/smallicon.png", size, size);
}

/// <summary>Petites images web (skins, cartes, insignes) : téléchargées une fois, gardées sur disque et en mémoire en petit format.</summary>
public static class WebImages
{
    static readonly string Dir = Path.Combine(Store.Dir, "img");
    static readonly Dictionary<string, Image> Cache = new();
    static readonly HashSet<string> Pending = new();
    public static event Action Updated;

    static string Key(string url) => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(url)))[..16];

    /// <summary>Image ajustée dans w×h (proportions gardées), ou null si elle n'est pas encore là.</summary>
    public static Image Get(string url, int w, int h) => Get(url, w, h, "", Load);

    /// <summary>Image recadrée pour remplir w×h, en transparence et en fondu vers la gauche : fond de ligne.</summary>
    public static Image Banner(string url, int w, int h) => Get(url, w, h, "b", LoadBanner);

    /// <summary>Grande image, hors du cache en mémoire : à libérer par l'appelant.</summary>
    public static Task<Image> LoadAsync(string url, int w, int h) => url?.StartsWith("https://media.valorant-api.com/") != true ? Task.FromResult<Image>(null)
        : Task.Run(() => Web.LoadOrDownloadAsync(url, Path.Combine(Dir, Key(url) + ".png"), f => Load(f, w, h)));

    static Image Get(string url, int w, int h, string kind, Func<string, int, int, Image> load)
    {
        if (string.IsNullOrEmpty(url) || !url.StartsWith("https://media.valorant-api.com/")) return null;
        var key = Key(url) + $"_{w}x{h}{kind}";
        lock (Cache)
        {
            if (Cache.TryGetValue(key, out var img)) return img;
            if (Pending.Contains(key)) return null;
        }
        var file = Path.Combine(Dir, Key(url) + ".png");
        if (File.Exists(file))
        {
            var im = load(file, w, h);
            if (im != null) { lock (Cache) Cache[key] = im; return im; }
        }
        lock (Cache) if (!Pending.Add(key)) return null;
        _ = Task.Run(async () =>
        {
            try
            {
                var im = await Web.LoadOrDownloadAsync(url, file, f => load(f, w, h));
                lock (Cache) Cache[key] = im;
                Updated?.Invoke();
            }
            catch (Exception ex) { Store.Log("image " + url + " : " + ex.Message); Web.RetryLater(Pending, Cache, key); }
        });
        return null;
    }

    static Image LoadBanner(string file, int w, int h)
    {
        try
        {
            using var fs = File.OpenRead(file);
            using var src = Image.FromStream(fs);
            float k = 1.02f * Math.Max((float)w / src.Width, (float)h / src.Height);   // un peu plus grand : pas de liseré au bord
            float dw = src.Width * k, dh = src.Height * k;
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, (w - dw) / 2, (h - dh) / 2, dw, dh);
            }
            AgentBanners.FadeLeft(bmp, 0.55);
            return bmp;
        }
        catch { return null; }
    }

    static Image Load(string file, int w, int h)
    {
        try
        {
            using var fs = File.OpenRead(file);
            using var src = Image.FromStream(fs);
            float k = Math.Min((float)w / src.Width, (float)h / src.Height);
            int dw = Math.Max(1, (int)(src.Width * k)), dh = Math.Max(1, (int)(src.Height * k));
            var bmp = new Bitmap(w, h);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, (w - dw) / 2, (h - dh) / 2, dw, dh);
            return bmp;
        }
        catch { return null; }
    }
}

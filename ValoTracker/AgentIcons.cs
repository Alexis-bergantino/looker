using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Icônes des agents, téléchargées une seule fois depuis le CDN de valorant-api.com
/// puis gardées sur disque (%APPDATA%\Looker\agents) et en mémoire en petite taille (~9 Ko chacune).
/// </summary>
public static class AgentIcons
{
    const int Size = 48;      // affichées jusqu'à 40 px : jamais agrandies, donc nettes
    static readonly string Dir = Path.Combine(Store.Dir, "agents");
    static readonly Dictionary<string, Image> Cache = new();
    static readonly HashSet<string> Pending = new();

    /// <summary>Déclenché (hors thread UI) quand une nouvelle icône est disponible.</summary>
    public static event Action Updated;

    public static Image Get(string agentId)
    {
        if (!Guid.TryParse(agentId, out var guid)) return null;
        var id = guid.ToString("D");
        lock (Cache)
        {
            if (Cache.TryGetValue(id, out var img)) return img;
            if (Pending.Contains(id)) return null;
        }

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
                var im = await Web.LoadOrDownloadAsync($"https://media.valorant-api.com/agents/{id}/displayicon.png", file, Load);
                lock (Cache) Cache[id] = im;
                Updated?.Invoke();
            }
            catch (Exception ex) { Store.Log($"icône {id} : {ex.Message}"); Web.RetryLater(Pending, Cache, id); /* en attendant, on affiche le nom */ }
        });
        return null;
    }

    /// <summary>Charge en arrière-plan les icônes déjà sur disque (aucune lecture de fichier ensuite sur le thread de l'interface).</summary>
    public static void PreloadAsync() => Task.Run(() =>
    {
        try
        {
            if (!Directory.Exists(Dir)) return;
            foreach (var file in Directory.EnumerateFiles(Dir, "*.png"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!Guid.TryParse(name, out var guid)) continue;      // ignore les portraits *_kf
                var id = guid.ToString("D");
                lock (Cache) if (Cache.ContainsKey(id)) continue;
                var im = Load(file);
                if (im != null) lock (Cache) Cache.TryAdd(id, im);
            }
        }
        catch { }
    });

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


/// <summary>
/// Bannières d'agent pour les lignes de joueurs : dégradé aux couleurs officielles de l'agent
/// et portrait (killfeed, 128×64) en fondu sur la droite de la carte.
/// Couleurs et portraits téléchargés une seule fois depuis valorant-api.com, gardés sur disque
/// (%APPDATA%\Looker\agents) et en mémoire déjà mis à la bonne taille et en transparence.
/// </summary>
public static class AgentBanners
{
    static readonly string Dir = Path.Combine(Store.Dir, "agents");
    static readonly string ColorsFile = Path.Combine(Dir, "colors.json");
    static readonly Dictionary<string, Image> Portraits = new();
    static readonly HashSet<string> Pending = new();
    static readonly object ColorsLock = new();
    static Dictionary<string, string> _colors;
    static bool _colorsFetched;

    /// <summary>Déclenché (hors thread UI) quand une couleur ou un portrait devient disponible.</summary>
    public static event Action Updated;

    /// <summary>Dessine la bannière de l'agent dans la carte (sous le texte).</summary>
    public static void Draw(Graphics g, string agentId, RectangleF card, float radius)
    {
        if (!Guid.TryParse(agentId, out var guid)) return;
        var id = guid.ToString("D");
        var color = ColorOf(id);
        var portrait = Portrait(id, (int)card.Height);
        if (color == null && portrait == null) return;

        var st = g.Save();
        using (var clip = Theme.Round(card, radius)) g.SetClip(clip, CombineMode.Intersect);
        if (color is Color c)
        {
            // dégradé depuis la gauche, qui s'efface avant les stats
            var left = new RectangleF(card.X, card.Y, card.Width * 0.55f, card.Height);
            using (var lg = new LinearGradientBrush(new RectangleF(left.X - 1, left.Y, left.Width + 2, left.Height), Theme.Alpha(c, 200), Theme.Alpha(c, 0), 0f))
                g.FillRectangle(lg, left);
            // lueur plus discrète derrière le portrait
            var right = new RectangleF(card.Right - 220, card.Y, 220, card.Height);
            using (var rg = new LinearGradientBrush(new RectangleF(right.X - 1, right.Y, right.Width + 2, right.Height), Theme.Alpha(c, 0), Theme.Alpha(c, 110), 0f))
                g.FillRectangle(rg, right);
        }
        if (portrait != null) g.DrawImageUnscaled(portrait, (int)(card.Right - portrait.Width), (int)card.Y);
        g.Restore(st);
    }

    static Color? ColorOf(string id)
    {
        lock (ColorsLock)
        {
            _colors ??= ReadColors();
            if (_colors.TryGetValue(id, out var hex) && TryParse(hex, out var c)) return c;
            if (_colorsFetched) return null;
            _colorsFetched = true;   // une seule tentative par lancement (nouvel agent, fichier absent)
        }
        _ = Task.Run(async () =>
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(await Web.Http.GetStringAsync("https://valorant-api.com/v1/agents?isPlayableCharacter=true"));
                var map = new Dictionary<string, string>();
                foreach (var a in doc.RootElement.GetProperty("data").EnumerateArray())
                    if (a.TryGetProperty("backgroundGradientColors", out var cols) && cols.ValueKind == System.Text.Json.JsonValueKind.Array && cols.GetArrayLength() > 0)
                        map[a.GetProperty("uuid").GetString()!.ToLowerInvariant()] = cols[0].GetString();
                if (map.Count == 0) return;
                Directory.CreateDirectory(Dir);
                await File.WriteAllTextAsync(ColorsFile, System.Text.Json.JsonSerializer.Serialize(map));
                lock (ColorsLock) _colors = map;
                Updated?.Invoke();
            }
            catch (Exception ex) { Store.Log("couleurs agents : " + ex.Message); }
        });
        return null;
    }

    static Dictionary<string, string> ReadColors()
    {
        try { if (File.Exists(ColorsFile)) return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(ColorsFile)) ?? new(); }
        catch { }
        return new();
    }

    static bool TryParse(string rrggbbaa, out Color c)
    {
        c = default;
        if (rrggbbaa == null || rrggbbaa.Length < 6) return false;
        try { c = Color.FromArgb(Convert.ToInt32(rrggbbaa[..2], 16), Convert.ToInt32(rrggbbaa[2..4], 16), Convert.ToInt32(rrggbbaa[4..6], 16)); return true; }
        catch { return false; }
    }

    static Image Portrait(string id, int h)
    {
        var key = $"{id}_{h}";
        var file = Path.Combine(Dir, id + "_kf.png");
        lock (Portraits)
        {
            if (Portraits.TryGetValue(key, out var img)) return img;
            if (Pending.Contains(key)) return null;
            if (File.Exists(file)) { var im = Bake(file, h); if (im != null) { Portraits[key] = im; return im; } }
            Pending.Add(key);
        }
        _ = Task.Run(async () =>
        {
            try
            {
                var im = await Web.LoadOrDownloadAsync($"https://media.valorant-api.com/agents/{id}/killfeedportrait.png", file, f => Bake(f, h));
                lock (Portraits) Portraits[key] = im;
                Updated?.Invoke();
            }
            catch (Exception ex) { Store.Log($"portrait {id} : {ex.Message}"); Web.RetryLater(Pending, Portraits, key); }
        });
        return null;
    }

    /// <summary>Portrait mis à la hauteur de la carte, déjà rendu semi-transparent avec un fondu vers la gauche.</summary>
    static Image Bake(string file, int h)
    {
        try
        {
            using var fs = File.OpenRead(file);
            using var src = Image.FromStream(fs);
            int w = Math.Max(1, src.Width * h / Math.Max(1, src.Height));
            var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(src, 0, 0, w, h);
            }
            FadeLeft(bmp, 0.55);
            return bmp;
        }
        catch { return null; }
    }

    /// <summary>Rend l'image semi-transparente : invisible à gauche, opacité max à droite.</summary>
    internal static void FadeLeft(Bitmap bmp, double max)
    {
        int w = bmp.Width, h = bmp.Height;
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        var px = new byte[data.Stride * h];
        System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
        for (int x = 0; x < w; x++)
        {
            double k = (double)x / Math.Max(1, w - 1);
            double a = max * k * k * (3 - 2 * k);
            for (int y = 0; y < h; y++) { int i = y * data.Stride + x * 4 + 3; px[i] = (byte)(px[i] * a); }
        }
        System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
        bmp.UnlockBits(data);
    }
}
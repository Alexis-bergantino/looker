using System.Drawing.Drawing2D;
using System.Globalization;

namespace ValoTracker;

/// <summary>Image d'une partie à coller sur Discord : tes stats seulement, aucun pseudo d'un autre joueur.</summary>
public static class ShareImage
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    public static async Task<Bitmap> RenderAsync(Store store, string me, MatchRecord m)
    {
        var p = m.Find(me);
        const int W = 900, H = 420;
        using var banner = await Try(() => WebImages.LoadAsync(store.MapImage(m.MapId), W, W * 100 / 456));
        // Dessinée en 96 ppp : même taille quelle que soit l'échelle de l'écran
        var bmp = new Bitmap(W, H);
        bmp.SetResolution(96, 96);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.Clear(Theme.Bg);
        if (banner != null)
        {
            float k = 1.02f * Math.Max((float)W / banner.Width, 150f / banner.Height);   // un peu plus grand : pas de liseré au bord
            g.SetClip(new Rectangle(0, 0, W, 150));
            g.DrawImage(banner, (W - banner.Width * k) / 2, (150 - banner.Height * k) / 2, banner.Width * k, banner.Height * k);
            g.ResetClip();
        }
        using (var shade = new LinearGradientBrush(new Rectangle(0, -1, W, 152), Color.FromArgb(110, Theme.Bg), Theme.Bg, 90f)) g.FillRectangle(shade, 0, 0, W, 151);

        using var huge = new Font(Theme.Big.FontFamily, 46, FontStyle.Bold, GraphicsUnit.Pixel);
        using var big = new Font(Theme.Big.FontFamily, 36, FontStyle.Bold, GraphicsUnit.Pixel);
        using var text = new Font("Segoe UI Semibold", 19, GraphicsUnit.Pixel);
        using var small = new Font("Segoe UI", 16, GraphicsUnit.Pixel);
        using var right = new StringFormat { Alignment = StringAlignment.Far };
        void Write(string s, Font f, Color c, float x, float y, StringFormat sf = null) { using var b = new SolidBrush(c); g.DrawString(s, f, b, x, y, sf ?? StringFormat.GenericDefault); }

        bool draw = m.WinningTeam == null, won = p.TeamId == m.WinningTeam;
        m.RoundsWon.TryGetValue(p.TeamId ?? "", out var mine);
        var theirs = m.RoundsWon.Where(x => x.Key != p.TeamId).Select(x => x.Value).DefaultIfEmpty(0).Max();
        var color = draw ? Theme.Text : won ? Theme.Win : Theme.Loss;
        Write($"{(draw ? "ÉGALITÉ" : won ? "VICTOIRE" : "DÉFAITE")}  {mine}-{theirs}", huge, color, 32, 34);
        Write($"{store.Map(m.MapId)}  ·  {Labels.Queue(m.Queue)}  ·  {m.Start.ToString("d MMMM yyyy", Fr)}", text, Theme.Text, 36, 94);

        float ix = 36;
        if (AgentIcons.Get(p.Agent) is { } icon)
        {
            var r = new RectangleF(36, 160, 84, 84);
            using (var clip = Theme.Round(r, 20)) { g.SetClip(clip); g.DrawImage(icon, r); g.ResetClip(); }
            ix = 138;
        }
        var name = store.Players.TryGetValue(me, out var known) && !string.IsNullOrEmpty(known.Name) ? known.Name.Split('#')[0] : store.Agent(p.Agent);
        Write(name, big, Theme.Text, ix, 164);
        int place = m.Players.OrderByDescending(x => x.Acs).ToList().IndexOf(p) + 1;
        var line = store.Agent(p.Agent) + (place == 1 ? "  ·  MVP de la partie" : $"  ·  {place}e sur {m.Players.Count}");
        Write(line, text, Theme.Muted, ix + 2, 210);
        if (store.Rr.Find(x => x.MatchId == m.MatchId) is { } rr && m.Queue == "competitive")
        {
            int gained = rr.Shield && rr.Earned < 0 ? 0 : rr.Earned;
            Write($"{(gained > 0 ? "+" : "")}{gained} RR", big, gained > 0 ? Theme.Win : gained < 0 ? Theme.Loss : Theme.Text, W - 32, 164, right);
            Write($"{Labels.Tier(rr.Tier)} · {rr.Rr} RR", text, Theme.TierColor(rr.Tier), W - 36, 210, right);
        }

        var stats = new[]
        {
            ("K / D / A", $"{p.Kills}/{p.Deaths}/{p.Assists}"), ("K/D", (p.Deaths > 0 ? (double)p.Kills / p.Deaths : p.Kills).ToString("0.00", Fr)),
            ("ACS", p.Acs.ToString("0")), ("ADR", p.Adr.ToString("0")), ("HEADSHOTS", $"{p.HsPct:0} %")
        };
        for (int i = 0; i < stats.Length; i++)
        {
            float x = 32 + i * 169;
            Theme.FillRound(g, Theme.Surface, new RectangleF(x, 268, 160, 96), 16);
            Write(stats[i].Item1, small, Theme.Muted, x + 12, 278);
            Write(stats[i].Item2, big, Theme.Text, x + 9, 306);
        }
        if (Brand.Logo != null) g.DrawImage(Brand.Logo, 34, 379, 24, 24);
        Write("Looker", small, Theme.Muted, 62, 380);
        return bmp;
    }

    static async Task<Image> Try(Func<Task<Image>> load) { try { return await load(); } catch { return null; } }
}

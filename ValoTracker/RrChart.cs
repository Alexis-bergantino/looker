using System.Drawing.Drawing2D;
using System.Globalization;

namespace ValoTracker;

/// <summary>Courbe du RR dessinée à la main : bandes de rang, ligne, points verts/rouges, info au survol.</summary>
public sealed class RrChart : Control
{
    List<RrPoint> _pts = new();
    int _hover = -1;
    public Func<string, string> MapName = m => m;
    /// <summary>Résultat réel de la partie (true = victoire, false = défaite, null = inconnu).</summary>
    public Func<RrPoint, bool?> ResultOf = p => p.Earned > 0 ? true : p.Earned < 0 || p.Shield ? false : null;
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");

    static readonly Color Line = Color.FromArgb(120, 165, 210);   // neutre : le vert et le rouge sont pour les résultats

    public RrChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
    }

    public void SetPoints(List<RrPoint> pts) { _pts = pts; _hover = -1; Invalidate(); }

    Rectangle Plot => new(112, 24, Math.Max(10, Width - 112 - 30), Math.Max(10, Height - 24 - 44));

    (int min, int max) Range()
    {
        int min = _pts.Min(p => p.Value), max = _pts.Max(p => p.Value);
        min = (int)Math.Floor((min - 15) / 50.0) * 50;
        max = (int)Math.Ceiling((max + 15) / 50.0) * 50;
        if (max - min < 100) max = min + 100;
        return (min, max);
    }

    PointF Pos(int i, int min, int max)
    {
        var r = Plot;
        float x = _pts.Count == 1 ? r.Left + r.Width / 2f : r.Left + r.Width * i / (float)(_pts.Count - 1);
        float y = r.Bottom - r.Height * (_pts[i].Value - min) / (float)(max - min);
        return new PointF(x, y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pts.Count == 0) return;
        var (min, max) = Range();
        int best = -1; float bestD = 30;
        for (int i = 0; i < _pts.Count; i++)
        {
            var d = Math.Abs(Pos(i, min, max).X - e.X);
            if (d < bestD) { bestD = d; best = i; }
        }
        if (best != _hover) { _hover = best; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, Height - 1), 16);

        if (_pts.Count < 2)
        {
            TextRenderer.DrawText(g, "Joue quelques parties classées (Valorant ouvert) : ta courbe de RR apparaîtra ici.",
                Theme.Body, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        var r = Plot;
        var (min, max) = Range();

        // Bandes de rang : une ligne par palier, le nom du rang dans sa couleur
        for (int t = min / 100; t <= max / 100; t++)
        {
            float y0 = r.Bottom - r.Height * (t * 100 - min) / (float)(max - min);
            if (y0 >= r.Top - 1 && y0 <= r.Bottom + 1)
                using (var pen = new Pen(Theme.Border, 1) { DashStyle = DashStyle.Dash })
                    g.DrawLine(pen, r.Left, y0, r.Right, y0);
            float mid = r.Bottom - r.Height * (t * 100 + 50 - min) / (float)(max - min);
            if (mid <= r.Top || mid >= r.Bottom || t < 3) continue;
            var icon = RankIcons.Get(t, 20);
            if (icon != null) g.DrawImage(icon, 8, (int)mid - 10, 20, 20);
            TextRenderer.DrawText(g, Labels.Tier(t), Theme.SmallBold, new Rectangle(icon != null ? 32 : 12, (int)mid - 9, 80, 18), Theme.TierColor(t), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        }

        var pts = Enumerable.Range(0, _pts.Count).Select(i => Pos(i, min, max)).ToArray();

        // Aire sous la courbe
        using (var area = new GraphicsPath())
        {
            area.AddLines(pts);
            area.AddLine(pts[^1].X, pts[^1].Y, pts[^1].X, r.Bottom);
            area.AddLine(pts[^1].X, r.Bottom, pts[0].X, r.Bottom);
            area.CloseFigure();
            using var br = new LinearGradientBrush(new RectangleF(r.Left, r.Top - 1, r.Width, r.Height + 2), Theme.Alpha(Line, 60), Theme.Alpha(Line, 0), 90f);
            g.FillPath(br, area);
        }
        using (var pen = new Pen(Line, 2.5f) { LineJoin = LineJoin.Round })
            g.DrawLines(pen, pts);

        for (int i = 0; i < pts.Length; i++)
        {
            var res = ResultOf(_pts[i]);
            var c = res == true ? Theme.Win : res == false ? Theme.Loss : Theme.Muted;
            float rad = i == _hover ? 6 : 4;
            using var b = new SolidBrush(c);
            g.FillEllipse(b, pts[i].X - rad, pts[i].Y - rad, rad * 2, rad * 2);
        }

        // Dates aux extrémités
        TextRenderer.DrawText(g, Date(_pts[0].StartMs), Theme.Small, new Rectangle(r.Left - 10, r.Bottom + 10, 140, 18), Theme.Muted, TextFormatFlags.Left);
        TextRenderer.DrawText(g, Date(_pts[^1].StartMs), Theme.Small, new Rectangle(r.Right - 130, r.Bottom + 10, 140, 18), Theme.Muted, TextFormatFlags.Right);

        // Info-bulle au survol
        if (_hover >= 0)
        {
            var p = _pts[_hover];
            var lines = new[]
            {
                $"{(ResultOf(p) == true ? "Victoire" : ResultOf(p) == false ? "Défaite" : "Égalité")}  ·  {(p.RealDelta ?? p.Earned) switch { var d => (d >= 0 ? "+" : "") + d + " RR" }}{(p.Shield ? " (bouclier)" : "")}  ·  {MapName(p.Map)}",
                $"{Labels.Tier(p.Tier)} · {p.Rr} RR  ·  {Date(p.StartMs)}"
            };
            int w = lines.Max(l => TextRenderer.MeasureText(l, Theme.SmallBold).Width) + 24;
            var at = pts[_hover];
            var box = new RectangleF(Math.Min(at.X + 12, Width - w - 8), Math.Max(8, at.Y - 54), w, 46);
            Theme.FillRound(g, Theme.SurfaceHi, box, 10);
            TextRenderer.DrawText(g, lines[0], Theme.SmallBold, new Rectangle((int)box.X + 12, (int)box.Y + 6, w, 18), ResultOf(p) == false ? Theme.Loss : ResultOf(p) == true ? Theme.Win : Theme.Text, TextFormatFlags.Left);
            TextRenderer.DrawText(g, lines[1], Theme.Small, new Rectangle((int)box.X + 12, (int)box.Y + 24, w, 18), Theme.Text, TextFormatFlags.Left);
        }
    }

    static string Date(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("d MMM, HH:mm", Fr);
}

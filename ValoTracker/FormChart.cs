using System.Drawing.Drawing2D;
using System.Globalization;

namespace ValoTracker;

/// <summary>Courbe d'une stat partie après partie : un point par partie, la tendance sur 5 parties et ta moyenne en pointillés.</summary>
public sealed class FormChart : Control
{
    public sealed record Point(double Value, string Text, bool? Won);

    static readonly Color Trend = Color.FromArgb(120, 165, 210);
    const int Window = 5;
    List<Point> _pts = new();
    string _format = "0", _unit = "";
    int _hover = -1;

    public FormChart()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Dock = DockStyle.Fill;
    }

    /// <param name="pts">De la plus ancienne à la plus récente.</param>
    public void Set(List<Point> pts, string format, string unit) { _pts = pts; _format = format; _unit = unit; _hover = -1; Invalidate(); }

    string Show(double v) => v.ToString(_format, CultureInfo.GetCultureInfo("fr-FR")) + _unit;
    Rectangle Plot => new(70, 24, Math.Max(10, Width - 100), Math.Max(10, Height - 68));
    float X(int i) => Plot.Left + Plot.Width * i / (float)Math.Max(1, _pts.Count - 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int best = _pts.Count < 2 ? -1 : Math.Clamp((int)Math.Round((e.X - Plot.Left) * (_pts.Count - 1) / (float)Plot.Width), 0, _pts.Count - 1);
        if (best != _hover) { _hover = best; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, Height - 1), 16);
        if (_pts.Count < Window)
        {
            TextRenderer.DrawText(g, $"Ta courbe apparaît à partir de {Window} parties.", Theme.Body, ClientRectangle, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        var r = Plot;
        double min = _pts.Min(p => p.Value), max = _pts.Max(p => p.Value), pad = Math.Max((max - min) * 0.1, 0.05);
        min = Math.Max(0, min - pad); max += pad;
        float Y(double v) => (float)(r.Bottom - r.Height * (v - min) / (max - min));

        using (var grid = new Pen(Theme.Border, 1))
            for (int i = 0; i <= 3; i++)
            {
                double v = min + (max - min) * i / 3;
                g.DrawLine(grid, r.Left, Y(v), r.Right, Y(v));
                TextRenderer.DrawText(g, Show(v), Theme.Small, new Rectangle(8, (int)Y(v) - 9, 54, 18), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
            }
        double mean = _pts.Average(p => p.Value);
        using (var dash = new Pen(Theme.Muted, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawLine(dash, r.Left, Y(mean), r.Right, Y(mean));

        var trend = Enumerable.Range(Window - 1, _pts.Count - Window + 1)
            .Select(i => new PointF(X(i), Y(_pts.Skip(i - Window + 1).Take(Window).Average(p => p.Value)))).ToArray();
        if (trend.Length > 1) using (var pen = new Pen(Trend, 3f) { LineJoin = LineJoin.Round }) g.DrawLines(pen, trend);

        for (int i = 0; i < _pts.Count; i++)
        {
            var c = _pts[i].Won switch { true => Theme.Win, false => Theme.Loss, null => Theme.Muted };
            float rad = i == _hover ? 6 : 3.5f;
            using var b = new SolidBrush(i == _hover ? c : Theme.Alpha(c, 170));
            g.FillEllipse(b, X(i) - rad, Y(_pts[i].Value) - rad, rad * 2, rad * 2);
        }
        TextRenderer.DrawText(g, $"Trait plein : tendance sur {Window} parties   ·   pointillés : moyenne ({Show(mean)})   ·   vert : victoire, rouge : défaite",
            Theme.Small, new Rectangle(r.Left, r.Bottom + 14, r.Width, 18), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);

        if (_hover < 0) return;
        var p = _pts[_hover];
        int w = Math.Max(TextRenderer.MeasureText(Show(p.Value), Theme.BodyBold).Width, TextRenderer.MeasureText(p.Text, Theme.Small).Width) + 24;
        var box = new RectangleF(Math.Min(X(_hover) + 12, Width - w - 8), Math.Max(8, Y(p.Value) - 54), w, 46);
        Theme.FillRound(g, Theme.SurfaceHi, box, 10);
        TextRenderer.DrawText(g, Show(p.Value), Theme.BodyBold, new Rectangle((int)box.X + 12, (int)box.Y + 4, w, 20), Theme.Text, TextFormatFlags.Left);
        TextRenderer.DrawText(g, p.Text, Theme.Small, new Rectangle((int)box.X + 12, (int)box.Y + 25, w, 18), Theme.Muted, TextFormatFlags.Left);
    }
}

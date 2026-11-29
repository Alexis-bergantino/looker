using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Animation d'ouverture (~2,7 s, un clic la passe) : le logo apparaît, un balayage radar tourne autour,
/// "LOOKER" se dévoile lettre par lettre, puis tout s'efface. Le minuteur s'arrête dès la fin.
/// </summary>
public sealed class Splash : Form
{
    const double Duration = 2.7;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    readonly DateTime _start = DateTime.UtcNow;
    readonly Image _logo = Brand.Logo;
    static readonly Font Word = new(Theme.Title.FontFamily, 34f, FontStyle.Bold);

    public Splash()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(480, 320);
        BackColor = Theme.Bg;
        ShowInTaskbar = false;
        TopMost = true;
        Opacity = 0;
        Icon = Brand.AppIcon;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _timer.Tick += (_, _) =>
        {
            var t = T;
            Opacity = t < 0.3 ? t / 0.3 : t > Duration - 0.45 ? Math.Max(0, (Duration - t) / 0.45) : 1;
            Invalidate();
            if (t >= Duration) Finish();
        };
        Click += (_, _) => Finish();
    }

    public double? FixedT;
    double T => FixedT ?? (DateTime.UtcNow - _start).TotalSeconds;

    void Finish() { _timer.Stop(); Close(); }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(this); _timer.Start(); }

    static Color Lerp(Color a, Color b, double k) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

    static double EaseOut(double x) => 1 - Math.Pow(1 - Math.Clamp(x, 0, 1), 3);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        var t = T;
        float cx = Width / 2f, cy = 118;

        // Halo et balayage radar
        float ring = 74;
        double sweep = EaseOut((t - 0.15) / 0.5);
        using (var p = new Pen(Theme.Alpha(Theme.Red, 45), 2))
            g.DrawEllipse(p, cx - ring, cy - ring, ring * 2, ring * 2);
        if (sweep > 0)
        {
            float angle = (float)(t * 320 % 360);
            using var p = new Pen(Theme.Red, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(p, cx - ring, cy - ring, ring * 2, ring * 2, angle, (float)(90 * sweep));
            using var p2 = new Pen(Theme.Alpha(Theme.Red, 90), 2) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(p2, cx - ring - 10, cy - ring - 10, (ring + 10) * 2, (ring + 10) * 2, -angle * 0.7f, (float)(50 * sweep));
        }

        // Logo qui grossit avec un léger rebond
        double s = EaseOut(t / 0.55);
        float size = (float)(96 * (0.55 + 0.45 * s + 0.06 * Math.Sin(Math.Clamp((t - 0.4) / 0.4, 0, 1) * Math.PI)));
        if (_logo != null) g.DrawImage(_logo, cx - size / 2, cy - size / 2, size, size);

        // Mot "LOOKER" qui se dévoile de gauche à droite
        const string word = "LOOKER";
        var ws = TextRenderer.MeasureText(word, Word);
        double reveal = EaseOut((t - 0.55) / 0.6);
        var wr = new Rectangle((int)(cx - ws.Width / 2f), 210, ws.Width, ws.Height);
        if (reveal > 0)
        {
            g.SetClip(new Rectangle(wr.X, wr.Y, (int)(wr.Width * reveal), wr.Height));
            TextRenderer.DrawText(g, word, Word, wr, Theme.Text, TextFormatFlags.NoPadding);
            g.ResetClip();
        }

        // Trait rouge + sous-titre
        double line = EaseOut((t - 0.9) / 0.5);
        if (line > 0)
        {
            float lw = (float)(150 * line);
            Theme.FillRound(g, Theme.Red, new RectangleF(cx - lw / 2, 266, lw, 4), 2);
        }
        double sub = Math.Clamp((t - 1.2) / 0.4, 0, 1);
        if (sub > 0)
            TextRenderer.DrawText(g, "TES STATS VALORANT, EN DIRECT", Theme.SmallBold, new Rectangle(0, 278, Width, 22),
                Lerp(Theme.Bg, Theme.Muted, sub), TextFormatFlags.HorizontalCenter);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Logo et icône de l'appli, chargés une seule fois.</summary>
public static class Brand
{
    public static readonly Image Logo = LoadLogo();
    public static readonly Icon AppIcon = LoadIcon();

    static Image LoadLogo()
    {
        try
        {
            using var s = typeof(Brand).Assembly.GetManifestResourceStream("ValoTracker.Assets.looker.png");
            return s == null ? null : new Bitmap(s);
        }
        catch { return null; }
    }

    static Icon LoadIcon()
    {
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; }
        catch { return SystemIcons.Application; }
    }
}

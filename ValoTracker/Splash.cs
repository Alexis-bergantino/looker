using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Animation d'ouverture (~3,2 s, un clic la passe) :
///  1. l'œil du logo s'ouvre,
///  2. le viseur de l'iris se met à tourner de plus en plus vite,
///  3. la caméra plonge dans la pupille (zoom + traînées de vitesse),
///  4. dans le noir de la pupille, "LOOKER" apparaît, puis tout s'efface sur l'appli.
/// L'œil est dessiné en vectoriel : il reste net même zoomé 60 fois. Le minuteur s'arrête dès la fin.
/// </summary>
public sealed class Splash : Form
{
    const double Duration = 3.2;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    readonly DateTime _start = DateTime.UtcNow;
    static readonly Font Word = new(Theme.Title.FontFamily, 36f, FontStyle.Bold);
    static readonly Color Pupil = Color.FromArgb(10, 16, 23);

    public Splash()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        // Taille et dessin adaptés à la mise à l'échelle de l'écran (125 %, 150 %…), sans déformation
        Size = new Size((int)(560 * Dpi), (int)(360 * Dpi));
        BackColor = Theme.Bg;
        ShowInTaskbar = false;
        TopMost = true;
        Opacity = 0;
        Icon = Brand.AppIcon;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _timer.Tick += (_, _) =>
        {
            var t = T;
            Opacity = t < 0.25 ? t / 0.25 : t > Duration - 0.4 ? Math.Max(0, (Duration - t) / 0.4) : 1;
            Invalidate();
            if (t >= Duration) Finish();
        };
        Click += (_, _) => Finish();
    }

    public double? FixedT;
    static float Dpi { get { using var g = Graphics.FromHwnd(IntPtr.Zero); return g.DpiX / 96f; } }
    readonly float _k = Dpi;
    double T => FixedT ?? (DateTime.UtcNow - _start).TotalSeconds;

    void Finish() { _timer.Stop(); Close(); }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(this); _timer.Start(); }

    static double Clamp01(double x) => Math.Clamp(x, 0, 1);
    static double EaseOut(double x) => 1 - Math.Pow(1 - Clamp01(x), 3);
    static double EaseIn(double x) => Math.Pow(Clamp01(x), 3);
    static double EaseInOut(double x) { x = Clamp01(x); return x < 0.5 ? 4 * x * x * x : 1 - Math.Pow(-2 * x + 2, 3) / 2; }

    static Color Lerp(Color a, Color b, double k) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        var t = T;
        float cx = Width / 2f, cy = Height / 2f;

        // 1. ouverture de l'œil
        double open = EaseOut(t / 0.45);
        // 2. rotation de l'iris : démarre doucement puis s'emballe
        double spin = 40 * t + 900 * EaseIn((t - 0.3) / 1.6);
        // 3. plongée dans la pupille
        double dive = EaseInOut((t - 1.35) / 1.15);
        float scale = (float)Math.Pow(70, dive);

        if (dive < 1)
        {
            DrawEye(g, cx, cy, scale * _k, (float)open, (float)spin);
            if (dive > 0) DrawSpeedLines(g, cx, cy, dive, spin);
        }
        else g.Clear(Pupil);

        // 4. le mot apparaît dans le noir de la pupille
        double word = Clamp01((t - 2.35) / 0.35);
        if (word > 0)
        {
            var ws = TextRenderer.MeasureText("LOOKER", Word);
            var wr = new Rectangle((int)(cx - ws.Width / 2f), (int)(cy - ws.Height / 2f) - 8, ws.Width, ws.Height);
            TextRenderer.DrawText(g, "LOOKER", Word, wr, Lerp(Pupil, Theme.Text, word), TextFormatFlags.NoPadding);
            float lw = (float)(140 * _k * EaseOut(word));
            Theme.FillRound(g, Lerp(Pupil, Theme.Red, word), new RectangleF(cx - lw / 2, wr.Bottom + 6 * _k, lw, 4 * _k), 2 * _k);
        }
    }

    /// <summary>Dessine l'œil du logo (version vectorielle) centré en (cx, cy).</summary>
    static void DrawEye(Graphics g, float cx, float cy, float s, float open, float spinDeg)
    {
        // Mesures relevées sur le logo 1024 px (u = taille d'un pixel du logo). Contour : 794 × 335.
        float u = s * 340f / 794f;
        float w = 794 * u, h = 335 * u;
        // L'œil garde toujours ses proportions : il s'ouvre comme des paupières (découpe qui s'agrandit), sans être écrasé
        var lids = g.Save();
        if (open < 1)
        {
            using var band = new GraphicsPath();
            float bh = h * 1.5f * Math.Max(0.02f, open);
            band.AddEllipse(cx - w * 0.6f, cy - bh / 2, w * 1.2f, bh);
            g.SetClip(band);
        }
        using var red = new SolidBrush(Theme.Red);
        using var dark = new SolidBrush(Theme.Bg);
        using var white = new SolidBrush(Theme.Text);

        // Contour rouge en amande, avec ses quatre pointes
        using (var outer = Almond(cx, cy, w, h)) g.FillPath(red, outer);
        foreach (var sp in Spikes)
            g.FillPolygon(red, Array.ConvertAll(sp, p => new PointF(cx + p.X * u, cy + p.Y * u)));
        using var inner = Almond(cx, cy, 670 * u, 262 * u);
        g.FillPath(dark, inner);
        using (var sclera = Almond(cx, cy, 610 * u, 215 * u)) g.FillPath(white, sclera);

        // Iris : anneaux rouge et blanc, viseur qui tourne, point rouge
        var saved = g.Save();
        g.SetClip(inner, CombineMode.Intersect);
        Disc(g, dark, cx, cy, 188 * u);
        Disc(g, red, cx, cy, 158 * u);
        Disc(g, white, cx, cy, 125 * u);
        Disc(g, dark, cx, cy, 100 * u);

        g.TranslateTransform(cx, cy);
        g.RotateTransform(spinDeg);
        for (int k = 0; k < 4; k++)
        {
            g.FillRectangle(white, 60 * u, -12 * u, 108 * u, 24 * u);
            g.RotateTransform(90);
        }
        g.ResetTransform();

        Disc(g, red, cx, cy, 24 * u);
        using (var p = new SolidBrush(Pupil)) Disc(g, p, cx, cy, 13 * u); // pupille : la caméra plonge dedans
        g.Restore(saved);
        g.Restore(lids);
    }

    /// <summary>Pointes du contour (coordonnées en pixels du logo, depuis le centre).</summary>
    static readonly PointF[][] Spikes =
    {
        new PointF[] { new(-320, -205), new(-300, -140), new(-215, -185) },
        new PointF[] { new(200, -280), new(130, -215), new(40, -238) },
        new PointF[] { new(320, 205), new(300, 140), new(215, 185) },
        new PointF[] { new(-200, 280), new(-130, 215), new(-40, 238) },
    };

    static void Disc(Graphics g, Brush b, float cx, float cy, float r) => g.FillEllipse(b, cx - r, cy - r, 2 * r, 2 * r);

    /// <summary>Forme d'œil en amande (deux courbes de Bézier).</summary>
    static GraphicsPath Almond(float cx, float cy, float w, float h)
    {
        var p = new GraphicsPath();
        float l = cx - w / 2, r = cx + w / 2;
        p.AddBezier(l, cy, cx - w * 0.22f, cy - h * 0.95f, cx + w * 0.22f, cy - h * 0.95f, r, cy);
        p.AddBezier(r, cy, cx + w * 0.22f, cy + h * 0.95f, cx - w * 0.22f, cy + h * 0.95f, l, cy);
        p.CloseFigure();
        return p;
    }

    /// <summary>Traînées rouges qui partent du centre pendant la plongée.</summary>
    static void DrawSpeedLines(Graphics g, float cx, float cy, double dive, double spin)
    {
        int alpha = (int)(160 * Math.Sin(Math.PI * Clamp01(dive)));
        if (alpha <= 4) return;
        using var pen = new Pen(Color.FromArgb(alpha, Theme.Red), 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float maxR = (float)Math.Sqrt(cx * cx + cy * cy);
        for (int k = 0; k < 28; k++)
        {
            double a = k * Math.PI * 2 / 28 + spin * Math.PI / 1800;
            float r0 = (float)(maxR * (0.25 + 0.6 * dive) * (0.8 + 0.4 * ((k * 37) % 10) / 10.0));
            float r1 = r0 + (float)(maxR * 0.35 * dive);
            g.DrawLine(pen, cx + (float)Math.Cos(a) * r0, cy + (float)Math.Sin(a) * r0, cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1);
        }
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

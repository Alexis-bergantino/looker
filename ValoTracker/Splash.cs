using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Animation d'ouverture (~3,2 s, un clic la passe) :
///  1. l'œil du logo s'ouvre,
///  2. l'iris (la boussole) se met à tourner de plus en plus vite,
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
        // L'œil garde toujours ses proportions : il s'ouvre comme des paupières (découpe qui s'agrandit), sans être écrasé
        // h = paramètre des courbes : la hauteur réelle de l'amande vaut ~1,43 × h (ratio du logo ≈ 1,7)
        float w = 340 * s, h = 140 * s;
        var lids = g.Save();
        if (open < 1)
        {
            using var band = new GraphicsPath();
            float bh = h * 1.5f * Math.Max(0.02f, open);
            band.AddEllipse(cx - w * 0.6f, cy - bh / 2, w * 1.2f, bh);
            g.SetClip(band);
        }
        using var outer = Almond(cx, cy, w, h);
        using var inner = Almond(cx, cy, w * 0.84f, h * 0.66f);

        using (var red = new SolidBrush(Theme.Red)) g.FillPath(red, outer);
        using (var dark = new SolidBrush(Theme.Bg)) g.FillPath(dark, inner);

        // L'iris tourne, découpé par la forme de l'œil
        var saved = g.Save();
        g.SetClip(inner);
        float R = 58 * s;
        using (var red = new SolidBrush(Theme.Red)) g.FillEllipse(red, cx - R, cy - R, 2 * R, 2 * R);
        using (var ring = new Pen(Theme.Bg, R * 0.10f)) g.DrawEllipse(ring, cx - R * 0.72f, cy - R * 0.72f, R * 1.44f, R * 1.44f);

        g.TranslateTransform(cx, cy);
        g.RotateTransform(spinDeg);
        using (var star = Star(R))
        {
            using var red = new SolidBrush(Theme.Red);
            using var edge = new Pen(Theme.Bg, Math.Max(1f, R * 0.05f)) { LineJoin = LineJoin.Miter };
            g.FillPath(red, star);
            g.DrawPath(edge, star);
        }
        // petits crans sur l'anneau, pour bien voir la rotation
        using (var notch = new Pen(Theme.Bg, Math.Max(1f, R * 0.06f)))
            for (int k = 0; k < 12; k++)
            {
                double a = k * Math.PI / 6;
                g.DrawLine(notch, (float)(Math.Cos(a) * R * 0.8), (float)(Math.Sin(a) * R * 0.8), (float)(Math.Cos(a) * R * 0.95), (float)(Math.Sin(a) * R * 0.95));
            }
        g.ResetTransform();

        float pr = R * 0.13f;
        using (var p = new SolidBrush(Pupil)) g.FillEllipse(p, cx - pr, cy - pr, 2 * pr, 2 * pr);
        g.Restore(saved);
        g.Restore(lids);
    }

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

    /// <summary>Étoile de boussole à 8 branches (4 longues, 4 courtes), centrée sur l'origine.</summary>
    static GraphicsPath Star(float R)
    {
        var pts = new List<PointF>();
        for (int k = 0; k < 8; k++)
        {
            double a = -Math.PI / 2 + k * Math.PI / 4;
            float len = k % 2 == 0 ? R * 1.55f : R * 0.92f;
            pts.Add(new PointF((float)(Math.Cos(a) * len), (float)(Math.Sin(a) * len)));
            double b = a + Math.PI / 8;
            pts.Add(new PointF((float)(Math.Cos(b) * R * 0.30f), (float)(Math.Sin(b) * R * 0.30f)));
        }
        var p = new GraphicsPath();
        p.AddPolygon(pts.ToArray());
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

using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;

namespace LookerSetup;

static class UI
{
    public static readonly Color Bg = Color.FromArgb(15, 25, 35), Surface = Color.FromArgb(25, 37, 49), SurfaceHi = Color.FromArgb(36, 51, 66),
        Border = Color.FromArgb(42, 57, 72), Red = Color.FromArgb(255, 70, 85), RedHi = Color.FromArgb(255, 100, 112),
        Text = Color.FromArgb(236, 232, 225), Muted = Color.FromArgb(139, 151, 163), Green = Color.FromArgb(61, 217, 179);
    static readonly string Display = FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";
    public static readonly Font Title = new(Display, 22f, FontStyle.Bold), H2 = new(Display, 12f, FontStyle.Bold),
        Body = new("Segoe UI", 10f), Bold = new("Segoe UI Semibold", 10f), Small = new("Segoe UI", 8.75f), Brand = new(Display, 16f, FontStyle.Bold);

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d < 1) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90); p.CloseFigure(); return p;
    }
    public static void Fill(Graphics g, Color c, RectangleF r, float rad) { using var p = Round(r, rad); using var b = new SolidBrush(c); g.FillPath(b, p); }
    public static Color Mix(Color a, Color b, double k) { k = UI.Clamp(k, 0, 1); return Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k)); }
    public static double Clamp(double x, double min, double max) => Math.Max(min, Math.Min(max, x));
    public static float Clamp(float x, float min, float max) => Math.Max(min, Math.Min(max, x));
    public static double EaseOut(double x) => 1 - Math.Pow(1 - UI.Clamp(x, 0, 1), 3);
    public static void Smooth(Graphics g) { g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality; }

    /// <summary>Viseur de l'œil Looker (tourne pendant l'installation). R = longueur des branches.</summary>
    public static void Crosshair(Graphics g, float cx, float cy, float R, float angle, Color c)
    {
        float v = R / 168f; // mesures du logo 1024 px
        var state = g.Save();
        g.TranslateTransform(cx, cy);
        using (var ring = new Pen(c, 33 * v)) g.DrawEllipse(ring, -141.5f * v, -141.5f * v, 283 * v, 283 * v);
        using (var ring = new Pen(Text, 25 * v)) g.DrawEllipse(ring, -112.5f * v, -112.5f * v, 225 * v, 225 * v);
        g.RotateTransform(angle);
        using (var arm = new SolidBrush(Text))
            for (int k = 0; k < 4; k++) { g.FillRectangle(arm, 60 * v, -12 * v, 108 * v, 24 * v); g.RotateTransform(90); }
        using (var dot = new SolidBrush(c)) g.FillEllipse(dot, -24 * v, -24 * v, 48 * v, 48 * v);
        g.Restore(state);
    }
}

/// <summary>Bouton arrondi avec survol animé.</summary>
sealed class RButton : Control
{
    public bool Primary = true;
    float _hover;
    bool _in;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    public RButton(string text, bool primary = true)
    {
        Text = text; Primary = primary; Font = UI.Bold; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
        Size = new Size(TextRenderer.MeasureText(text, Font).Width + 44, 40);
        _t.Tick += (_, _) => { _hover += _in ? 0.15f : -0.15f; if (_hover <= 0 || _hover >= 1) { _hover = UI.Clamp(_hover, 0, 1); _t.Stop(); } Invalidate(); };
    }
    protected override void OnMouseEnter(EventArgs e) { _in = true; _t.Start(); }
    protected override void OnMouseLeave(EventArgs e) { _in = false; _t.Start(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? UI.Bg); UI.Smooth(g);
        var c = !Enabled ? UI.Border : Primary ? UI.Mix(UI.Red, UI.RedHi, _hover) : UI.Mix(UI.Surface, UI.SurfaceHi, _hover);
        float lift = _hover * 2;
        UI.Fill(g, c, new RectangleF(0.5f, 0.5f + 2 - lift, Width - 1.5f, Height - 3.5f), (Height - 3) / 2f);
        var r = new Rectangle(0, (int)(2 - lift), Width, Height - 3);
        TextRenderer.DrawText(g, Text, Font, r, Primary || !Enabled ? Color.White : UI.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
    protected override void Dispose(bool d) { if (d) _t.Dispose(); base.Dispose(d); }
}

/// <summary>Interrupteur animé avec libellé.</summary>
sealed class Switch : Control
{
    bool _on; float _pos;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    public bool On { get => _on; set { _on = value; _t.Start(); } }
    public Switch(string text, bool on)
    {
        Text = text; _on = on; _pos = on ? 1 : 0; Font = UI.Body; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Size = new Size(60 + TextRenderer.MeasureText(text, Font).Width, 30);
        _t.Tick += (_, _) => { var target = _on ? 1f : 0f; _pos += Math.Sign(target - _pos) * 0.2f; if (Math.Abs(_pos - target) < 0.2f) { _pos = target; _t.Stop(); } Invalidate(); };
        Click += (_, _) => On = !On;
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(Parent?.BackColor ?? UI.Bg); UI.Smooth(g);
        var track = new RectangleF(1, (Height - 22) / 2f, 42, 22);
        UI.Fill(g, UI.Mix(UI.Border, UI.Green, _pos), track, 11);
        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, track.X + 3 + _pos * 20, track.Y + 3, 16, 16);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(54, 0, Width - 54, Height), _on ? UI.Text : UI.Muted, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
    protected override void Dispose(bool d) { if (d) _t.Dispose(); base.Dispose(d); }
}

/// <summary>Grande carte cliquable (choix Réparer / Désinstaller).</summary>
sealed class Card : Control
{
    public string Sub; public Action<Graphics, RectangleF> Icon; public bool Danger;
    float _hover; bool _in;
    readonly System.Windows.Forms.Timer _t = new() { Interval = 15 };
    public Card(string title, string sub, bool danger, Action<Graphics, RectangleF> icon)
    {
        Text = title; Sub = sub; Danger = danger; Icon = icon; Cursor = Cursors.Hand; Size = new Size(480, 84);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _t.Tick += (_, _) => { _hover += _in ? 0.15f : -0.15f; if (_hover <= 0 || _hover >= 1) { _hover = UI.Clamp(_hover, 0, 1); _t.Stop(); } Invalidate(); };
    }
    protected override void OnMouseEnter(EventArgs e) { _in = true; _t.Start(); }
    protected override void OnMouseLeave(EventArgs e) { _in = false; _t.Start(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; g.Clear(UI.Bg); UI.Smooth(g);
        var accent = Danger ? UI.Red : UI.Green;
        var r = new RectangleF(0.5f + _hover * 4, 0.5f, Width - 1.5f - _hover * 4, Height - 1.5f);
        UI.Fill(g, UI.Mix(UI.Surface, UI.SurfaceHi, _hover), r, 16);
        using (var p = UI.Round(r, 16)) using (var pen = new Pen(UI.Mix(UI.Border, accent, _hover), 1.5f)) g.DrawPath(pen, p);
        UI.Fill(g, Color.FromArgb(40, accent), new RectangleF(r.X + 18, 20, 44, 44), 12);
        Icon?.Invoke(g, new RectangleF(r.X + 18, 20, 44, 44));
        TextRenderer.DrawText(g, Text, UI.H2, new Point((int)r.X + 78, 20), UI.Text);
        TextRenderer.DrawText(g, Sub, UI.Small, new Rectangle((int)r.X + 78, 44, Width - 100, 22), UI.Muted, TextFormatFlags.EndEllipsis);
        // flèche qui glisse au survol
        using var arrow = new Pen(UI.Mix(UI.Muted, accent, _hover), 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float ax = Width - 34 + _hover * 6, ay = Height / 2f;
        g.DrawLines(arrow, new[] { new PointF(ax - 5, ay - 7), new PointF(ax + 2, ay), new PointF(ax - 5, ay + 7) });
    }
    protected override void Dispose(bool d) { if (d) _t.Dispose(); base.Dispose(d); }
}

/// <summary>Assistant d'installation animé, aux couleurs de Looker.</summary>
sealed class Wizard : Form
{
    readonly string _mode;
    readonly bool _installed;
    string[] _steps;
    int _step;
    Panel _page;
    double _pageT0;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    readonly Image _logo;
    double T => _clock.Elapsed.TotalSeconds;

    // état de l'installation
    string _dir = Installer.Dir;
    readonly Switch _desktop = new("Créer un raccourci sur le bureau", !Installer.IsInstalled || Installer.HasDesktopShortcut);
    readonly Switch _launch = new("Lancer Looker maintenant", true);
    readonly Switch _wipe = new("Effacer aussi mon historique et mes réglages", false);
    double _progress, _shownProgress; string _progressText = ""; bool _working; string _error;

    public Wizard(string mode)
    {
        _mode = mode; _installed = Installer.IsInstalled;
        Text = "Installation de Looker";
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(780, 480); BackColor = UI.Bg; ForeColor = UI.Text; Font = UI.Body;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")) _logo = s == null ? null : new Bitmap(s);

        // Barre de titre maison : déplacer, réduire, fermer
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left && e.Y < 44) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };
        var close = new RButton("✕", false) { Size = new Size(38, 34), Location = new Point(Width - 50, 10), Font = UI.Body };
        close.Click += (_, _) => { if (!_working) Close(); };
        var min = new RButton("–", false) { Size = new Size(38, 34), Location = new Point(Width - 94, 10), Font = UI.Body };
        min.Click += (_, _) => WindowState = FormWindowState.Minimized;
        Controls.Add(close); Controls.Add(min);

        _anim.Tick += (_, _) =>
        {
            _shownProgress += (_progress - _shownProgress) * 0.12;
            Invalidate(new Rectangle(0, 0, 230, Height));      // rail des étapes
            _page?.Invalidate();
        };
        _anim.Start();

        var preview = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("/preview="))?[9..];
        if (preview == "options") { _steps = new[] { "Bienvenue", "Emplacement", "Installation", "Terminé" }; _step = 1; Show(OptionsPage()); }
        else if (preview == "done") { _steps = new[] { "Bienvenue", "Emplacement", "Installation", "Terminé" }; _step = 3; Show(DonePage(false)); }
        else if (preview == "progress") { _steps = new[] { "Bienvenue", "Emplacement", "Installation", "Terminé" }; _step = 2; _progress = 0.45; _progressText = "Copie des fichiers…"; _working = true; Show(ProgressPage(false)); }
        else if (preview == "runtime") { _steps = new[] { "Bienvenue", "Emplacement", "Installation", "Terminé" }; _step = 1; Show(RuntimePage()); }
        else if (preview == "choice") { _steps = new[] { "Choix", "Opération", "Terminé" }; Show(ChoicePage()); }
        else if (mode == "uninstall") { _steps = new[] { "Confirmation", "Désinstallation", "Terminé" }; Show(UninstallPage()); }
        else if (_installed) { _steps = new[] { "Choix", "Opération", "Terminé" }; Show(ChoicePage()); }
        else { _steps = new[] { "Bienvenue", "Emplacement", "Installation", "Terminé" }; Show(WelcomePage()); }
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        try { int round = 2; DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch { }
    }

    protected override void OnFormClosing(FormClosingEventArgs e) { if (_working) e.Cancel = true; base.OnFormClosing(e); }

    // ---------- Rail des étapes (à gauche) ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; UI.Smooth(g);
        using (var b = new SolidBrush(UI.Surface)) g.FillRectangle(b, 0, 0, 230, Height);
        if (_logo != null) g.DrawImage(_logo, 26, 28, 40, 40);
        TextRenderer.DrawText(g, "LOOKER", UI.Brand, new Point(74, 28), UI.Text);
        TextRenderer.DrawText(g, $"Installateur · v{Installer.Version}", UI.Small, new Point(76, 52), UI.Muted);

        float x = 40, y0 = 130, gap = 58;
        for (int i = 0; i < _steps.Length; i++)
        {
            float y = y0 + i * gap;
            if (i < _steps.Length - 1)
            {
                using var bg = new Pen(UI.Border, 2); g.DrawLine(bg, x, y + 12, x, y + gap - 12);
                double fill = i < _step ? 1 : 0;
                if (fill > 0) { using var red = new Pen(UI.Red, 2); g.DrawLine(red, x, y + 12, x, y + gap - 12); }
            }
            if (i < _step)
            {
                UI.Fill(g, UI.Red, new RectangleF(x - 11, y - 11, 22, 22), 11);
                using var ck = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLines(ck, new[] { new PointF(x - 5, y), new PointF(x - 1, y + 4), new PointF(x + 5, y - 4) });
            }
            else if (i == _step)
            {
                float pulse = (float)(0.5 + 0.5 * Math.Sin(T * 4));
                using (var halo = new SolidBrush(Color.FromArgb((int)(40 + 50 * pulse), UI.Red))) g.FillEllipse(halo, x - 15 - pulse * 2, y - 15 - pulse * 2, 30 + pulse * 4, 30 + pulse * 4);
                using var ring = new Pen(UI.Red, 2.5f); g.DrawEllipse(ring, x - 10, y - 10, 20, 20);
                using var dot = new SolidBrush(UI.Red); g.FillEllipse(dot, x - 4, y - 4, 8, 8);
            }
            else { using var ring = new Pen(UI.Border, 2); g.DrawEllipse(ring, x - 10, y - 10, 20, 20); }
            TextRenderer.DrawText(g, _steps[i], i == _step ? UI.Bold : UI.Body, new Point((int)x + 24, (int)y - 10), i <= _step ? UI.Text : UI.Muted);
        }
        TextRenderer.DrawText(g, "Dans ton compte Windows", UI.Small, new Point(26, Height - 40), UI.Muted);
    }

    // ---------- Pages ----------

    sealed class Page : Panel
    {
        public Action<Graphics, double> Draw;
        public Page() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); BackColor = UI.Bg; }
        public double Age;
        protected override void OnPaint(PaintEventArgs e) { UI.Smooth(e.Graphics); Draw?.Invoke(e.Graphics, Age); base.OnPaint(e); }
    }

    Page NewPage(Action<Graphics, double> draw)
    {
        var p = new Page { Size = new Size(Width - 270, Height - 70), Draw = draw };
        p.Paint += (_, _) => p.Age = T - _pageT0;
        return p;
    }

    void Show(Panel page)
    {
        if (_page != null) { Controls.Remove(_page); _page.Dispose(); }
        _page = page;
        _pageT0 = T;
        page.Location = new Point(270, 54);
        Controls.Add(page);
        // Glissement d'entrée
        int targetX = 254, startX = 290;
        page.Left = startX;
        var slide = new System.Windows.Forms.Timer { Interval = 15 };
        var t0 = T;
        slide.Tick += (_, _) =>
        {
            var k = UI.EaseOut((T - t0) / 0.28);
            if (!page.IsDisposed) page.Left = (int)(startX + (targetX - startX) * k);
            if (k >= 1) { slide.Stop(); slide.Dispose(); }
        };
        slide.Start();
        Invalidate();
    }

    static void Title(Graphics g, string text, double age, int y = 6)
    {
        var k = UI.EaseOut(age / 0.4);
        TextRenderer.DrawText(g, text, UI.Title, new Point(0, y + (int)(10 * (1 - k))), UI.Mix(UI.Bg, UI.Text, k));
    }

    static void Lines(Graphics g, string[] lines, double age, int y, int gap = 30, double delay = 0.15)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            var k = UI.EaseOut((age - delay - i * 0.08) / 0.35);
            if (k <= 0) continue;
            int x = (int)(12 * (1 - k));
            using (var dot = new SolidBrush(UI.Mix(UI.Bg, UI.Red, k))) g.FillEllipse(dot, x + 2, y + i * gap + 7, 7, 7);
            TextRenderer.DrawText(g, lines[i], UI.Body, new Point(x + 20, y + i * gap), UI.Mix(UI.Bg, UI.Text, k));
        }
    }

    Panel Buttons(Panel page, params RButton[] buttons)
    {
        int x = page.Width;
        foreach (var b in buttons.Reverse())
        {
            x -= b.Width;
            b.Location = new Point(x, page.Height - 52);
            page.Controls.Add(b);
            x -= 10;
        }
        return page;
    }

    Panel WelcomePage()
    {
        var page = NewPage((g, age) =>
        {
            Title(g, "Bienvenue", age);
            TextRenderer.DrawText(g, "Looker suit tes stats Valorant et celles des joueurs de tes parties, sans ralentir ton jeu.", UI.Body,
                new Rectangle(0, 58, 470, 44), UI.Muted, TextFormatFlags.WordBreak);
            Lines(g, new[]
            {
                "Rang, win rate, agents et skins des joueurs en partie",
                "Tes 10 dernières parties, ta courbe de RR, tes stats par carte",
                "Récap de session, mises à jour depuis GitHub",
                "Léger : environ 25 Mo de RAM, presque rien en partie",
            }, age, 120);
        });
        var next = new RButton("Suivant");
        next.Click += (_, _) => { _step = 1; Show(OptionsPage()); };
        return Buttons(page, next);
    }

    Panel OptionsPage()
    {
        Label err = null;
        var page = NewPage((g, age) =>
        {
            Title(g, "Où installer Looker ?", age);
            TextRenderer.DrawText(g, "Tu peux garder l'emplacement proposé ou en choisir un autre.", UI.Body, new Point(0, 58), UI.Muted);
            TextRenderer.DrawText(g, "OPTIONS", UI.Small, new Point(0, 196), UI.Muted);
        });
        var box = new Panel { Location = new Point(0, 96), Size = new Size(350, 40), BackColor = UI.Surface, Padding = new Padding(12, 10, 10, 6) };
        var path = new TextBox { Text = _dir, BorderStyle = BorderStyle.None, BackColor = UI.Surface, ForeColor = UI.Text, Font = UI.Body, Dock = DockStyle.Fill };
        box.Controls.Add(path);
        box.Paint += (_, e) => { UI.Smooth(e.Graphics); using var pen = new Pen(path.Focused ? UI.Red : UI.Border, 1.5f); using var p = UI.Round(new RectangleF(0.5f, 0.5f, box.Width - 1.5f, box.Height - 1.5f), 10); e.Graphics.DrawPath(pen, p); };
        path.GotFocus += (_, _) => box.Invalidate(); path.LostFocus += (_, _) => box.Invalidate();
        var browse = new RButton("Parcourir…", false) { Location = new Point(362, 96), Height = 40 };
        browse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog { Description = "Choisis où installer Looker (un dossier « Looker » sera créé dedans)", SelectedPath = ParentDir(path.Text) };
            if (dlg.ShowDialog(this) == DialogResult.OK) path.Text = Installer.Normalize(dlg.SelectedPath);
        };
        var hint = new Label { Text = "Un dossier « Looker » est créé s'il n'existe pas. Rien d'autre dans ce dossier n'est touché.", ForeColor = UI.Muted, Font = UI.Small, AutoSize = true, Location = new Point(0, 144), BackColor = UI.Bg };
        err = new Label { ForeColor = UI.Red, Font = UI.Small, AutoSize = true, Location = new Point(0, 164), BackColor = UI.Bg };
        _desktop.Location = new Point(0, 220);
        _desktop.BackColor = UI.Bg;
        page.Controls.AddRange(new Control[] { box, browse, hint, err, _desktop });

        var back = new RButton("Retour", false);
        back.Click += (_, _) => { _step = 0; page.Controls.Remove(_desktop); Show(WelcomePage()); };
        var go = new RButton("Installer");
        go.Click += (_, _) =>
        {
            string dir;
            try { dir = Installer.Normalize(path.Text); } catch { err.Text = "Chemin invalide."; return; }
            var problem = Installer.CheckWritable(dir);
            if (problem != null) { err.Text = problem; return; }
            _dir = dir;
            page.Controls.Remove(_desktop);
            InstallOrAskRuntime();
        };
        return Buttons(page, back, go);
    }

    /// <summary>Sans .NET 10, Looker ne démarre pas : on le dit et on propose de l'installer avant de continuer.</summary>
    void InstallOrAskRuntime()
    {
        if (DotnetRuntime.Installed) Run(false); else Show(RuntimePage());
    }

    Panel RuntimePage()
    {
        var page = NewPage((g, age) =>
        {
            Title(g, ".NET 10 est obligatoire", age);
            TextRenderer.DrawText(g, "Looker ne peut pas démarrer sans .NET 10, et il n'est pas encore installé sur ce PC.", UI.Body,
                new Rectangle(0, 58, 480, 44), UI.Muted, TextFormatFlags.WordBreak);
            Lines(g, new[]
            {
                "Composant gratuit et officiel de Microsoft",
                "Téléchargé puis installé automatiquement",
                "Windows te demandera une autorisation",
            }, age, 120);
        });
        var cancel = new RButton("Annuler", false);
        cancel.Click += (_, _) => Close();
        var web = new RButton("Site Microsoft", false);
        web.Click += (_, _) => { try { Process.Start(new ProcessStartInfo(DotnetRuntime.ManualPage) { UseShellExecute = true }); } catch { } };
        var go = new RButton("Installer .NET 10");
        go.Click += (_, _) => Run(false);
        return Buttons(page, cancel, web, go);
    }

    static string ParentDir(string path)
    {
        try { return Path.GetDirectoryName(path) ?? ""; } catch { return ""; }
    }

    Panel ChoicePage()
    {
        var page = NewPage((g, age) =>
        {
            Title(g, "Looker est déjà installé", age);
            TextRenderer.DrawText(g, $"Version {Installer.InstalledVersion ?? "?"} dans {Installer.Dir}", UI.Small, new Rectangle(0, 58, 480, 20), UI.Muted, TextFormatFlags.PathEllipsis);
        });
        var repair = new Card("Réparer / mettre à jour", $"Réinstalle la v{Installer.Version} au même endroit, historique gardé.", false, (g, r) =>
        {
            using var pen = new Pen(UI.Green, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.ArrowAnchor };
            g.DrawArc(pen, r.X + 12, r.Y + 12, 20, 20, (float)(T * 120 % 360), 280);
        }) { Location = new Point(0, 100) };
        var remove = new Card("Désinstaller", "Retire l'appli, ses raccourcis et son inscription dans Windows.", true, (g, r) =>
        {
            using var pen = new Pen(UI.Red, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, r.X + 14, r.Y + 15, r.X + 30, r.Y + 15);
            g.DrawLine(pen, r.X + 19, r.Y + 12, r.X + 25, r.Y + 12);
            g.DrawRectangle(pen, r.X + 16, r.Y + 17, 12, 15);
        }) { Location = new Point(0, 200) };
        _desktop.Location = new Point(4, 300); _desktop.BackColor = UI.Bg;
        repair.Click += (_, _) => { page.Controls.Remove(_desktop); InstallOrAskRuntime(); };
        remove.Click += (_, _) => { page.Controls.Remove(_desktop); Show(UninstallPage()); };
        page.Controls.AddRange(new Control[] { repair, remove, _desktop });
        var cancel = new RButton("Fermer", false);
        cancel.Click += (_, _) => Close();
        return Buttons(page, cancel);
    }

    Panel UninstallPage()
    {
        var page = NewPage((g, age) =>
        {
            Title(g, "Désinstaller Looker ?", age);
            TextRenderer.DrawText(g, "L'appli, ses raccourcis et son inscription dans Windows seront retirés.\nTes parties restent sur ton PC, sauf si tu coches la case ci-dessous.",
                UI.Body, new Rectangle(0, 58, 480, 50), UI.Muted, TextFormatFlags.WordBreak);
        });
        _wipe.Location = new Point(0, 130); _wipe.BackColor = UI.Bg;
        page.Controls.Add(_wipe);
        var cancel = new RButton("Annuler", false);
        cancel.Click += (_, _) => { if (_mode == "uninstall") Close(); else { page.Controls.Remove(_wipe); Show(ChoicePage()); } };
        var go = new RButton("Désinstaller");
        go.Click += (_, _) => { page.Controls.Remove(_wipe); Run(true); };
        return Buttons(page, cancel, go);
    }

    /// <summary>Page de progression animée (viseur qui tourne + barre).</summary>
    Panel ProgressPage(bool uninstall)
    {
        return NewPage((g, age) =>
        {
            Title(g, uninstall ? "Désinstallation…" : "Installation…", age);
            float cx = 70, cy = 160;
            // viseur qui tourne (comme l'œil de Looker)
            float speed = _working ? 260 : 40;
            using (var halo = new SolidBrush(Color.FromArgb(30, UI.Red))) g.FillEllipse(halo, cx - 52, cy - 52, 104, 104);
            UI.Crosshair(g, cx, cy, 40, (float)(T * speed % 360), UI.Red);
            TextRenderer.DrawText(g, _progressText, UI.Bold, new Point(140, 130), UI.Text);
            TextRenderer.DrawText(g, $"{_shownProgress * 100:0} %", UI.H2, new Point(140, 156), UI.Muted);
            var bar = new RectangleF(0, 240, 480, 10);
            UI.Fill(g, UI.Surface, bar, 5);
            if (_shownProgress > 0.01)
            {
                var fill = new RectangleF(bar.X, bar.Y, (float)(bar.Width * _shownProgress), bar.Height);
                using var lg = new LinearGradientBrush(new RectangleF(bar.X - 1, bar.Y, bar.Width + 2, bar.Height), UI.Red, UI.RedHi, 0f);
                using var p = UI.Round(fill, 5); g.FillPath(lg, p);
                // reflet qui court sur la barre
                float sx = (float)((T * 300) % (fill.Width + 60)) - 30;
                using var shine = new LinearGradientBrush(new RectangleF(sx - 30, 0, 60, 10), Color.FromArgb(0, Color.White), Color.FromArgb(90, Color.White), 0f) { WrapMode = WrapMode.TileFlipX };
                var st = g.Save(); g.SetClip(p); g.FillRectangle(shine, sx - 30, bar.Y, 60, bar.Height); g.Restore(st);
            }
            if (_error != null) TextRenderer.DrawText(g, _error, UI.Body, new Rectangle(0, 262, 480, 60), UI.Red, TextFormatFlags.WordBreak);
        });
    }

    /// <summary>Lance l'opération en arrière-plan avec une page de progression animée.</summary>
    void Run(bool uninstall)
    {
        _step = _steps.Length - 2;
        _progress = _shownProgress = 0; _progressText = "Préparation…"; _working = true; _error = null;
        var page = ProgressPage(uninstall);
        Show(page);

        Task.Run(() =>
        {
            void Progress(string s, double p)
            {
                BeginInvoke(new Action(() => { _progressText = s; _progress = p; }));
                Thread.Sleep(220);   // laisse le temps de voir chaque étape
            }
            try
            {
                if (uninstall) Installer.Uninstall(_wipe.On, Progress);
                else Installer.Install(_dir, _desktop.On, Progress);
                Thread.Sleep(350);
                BeginInvoke(new Action(() => { _working = false; _step = _steps.Length - 1; Show(DonePage(uninstall)); }));
            }
            catch (Exception ex)
            {
                BeginInvoke(new Action(() =>
                {
                    _working = false; _error = "Échec : " + ex.Message;
                    var close = new RButton("Fermer", false); close.Click += (_, _) => Close();
                    Buttons(page, close);
                }));
            }
        });
    }

    Panel DonePage(bool uninstalled)
    {
        var page = NewPage((g, age) =>
        {
            float cx = 60, cy = 110, R = 44;
            var k1 = UI.EaseOut(age / 0.35);
            using (var halo = new SolidBrush(Color.FromArgb((int)(40 * k1), uninstalled ? UI.Muted : UI.Green))) g.FillEllipse(halo, cx - R * 1.3f * (float)k1, cy - R * 1.3f * (float)k1, R * 2.6f * (float)k1, R * 2.6f * (float)k1);
            using (var circle = new SolidBrush(uninstalled ? UI.SurfaceHi : UI.Green)) g.FillEllipse(circle, cx - R * (float)k1, cy - R * (float)k1, 2 * R * (float)k1, 2 * R * (float)k1);
            // coche qui se dessine
            var k2 = UI.EaseOut((age - 0.25) / 0.4);
            if (k2 > 0)
            {
                var a = new PointF(cx - 18, cy + 1); var b = new PointF(cx - 5, cy + 14); var c = new PointF(cx + 20, cy - 13);
                using var pen = new Pen(Color.White, 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                if (k2 < 0.4) { var t = (float)(k2 / 0.4); g.DrawLine(pen, a, new PointF(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t)); }
                else { var t = (float)((k2 - 0.4) / 0.6); g.DrawLines(pen, new[] { a, b, new PointF(b.X + (c.X - b.X) * t, b.Y + (c.Y - b.Y) * t) }); }
            }
            var k3 = UI.EaseOut((age - 0.4) / 0.4);
            TextRenderer.DrawText(g, uninstalled ? "Looker est désinstallé" : "C'est prêt !", UI.Title, new Point(130, 70 + (int)(8 * (1 - k3))), UI.Mix(UI.Bg, UI.Text, k3));
            TextRenderer.DrawText(g, uninstalled ? "À bientôt sur la faille… euh, sur Ascent." : "Looker est installé. Tu le trouves dans le menu Démarrer.", UI.Body, new Point(132, 112), UI.Mix(UI.Bg, UI.Muted, k3));
            if (!uninstalled)
                TextRenderer.DrawText(g, _dir, UI.Small, new Rectangle(132, 134, 360, 20), UI.Mix(UI.Bg, UI.Muted, k3), TextFormatFlags.PathEllipsis);
        });
        if (uninstalled)
        {
            var bye = new RButton("Fermer");
            bye.Click += (_, _) => Close();
            return Buttons(page, bye);
        }
        // Case « Lancer Looker maintenant » (cochée par défaut) + Terminer
        _launch.Location = new Point(132, 168); _launch.BackColor = UI.Bg; _launch.On = true;
        page.Controls.Add(_launch);
        var finish = new RButton("Terminer");
        finish.Click += (_, _) =>
        {
            if (_launch.On) try { Process.Start(new ProcessStartInfo(Installer.Exe) { UseShellExecute = true }); } catch { }
            Close();
        };
        return Buttons(page, finish);
    }
    protected override void Dispose(bool d) { if (d) _anim.Dispose(); base.Dispose(d); }
}

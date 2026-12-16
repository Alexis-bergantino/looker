using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ValoTracker;

/// <summary>Palette et contrôles dessinés à la main dans l'esprit de l'interface Valorant.</summary>
public static class Theme
{
    public static readonly Color Bg = Color.FromArgb(15, 25, 35);        // #0F1923
    public static readonly Color Surface = Color.FromArgb(25, 37, 49);
    public static readonly Color SurfaceHi = Color.FromArgb(33, 48, 63);
    public static readonly Color Hover2 = Color.FromArgb(44, 60, 76);
    public static readonly Color Border = Color.FromArgb(38, 52, 66);
    public static readonly Color Red = Color.FromArgb(255, 70, 85);      // #FF4655
    public static readonly Color Text = Color.FromArgb(236, 232, 225);   // #ECE8E1
    public static readonly Color Muted = Color.FromArgb(139, 151, 163);
    public static readonly Color Ally = Color.FromArgb(61, 217, 179);
    public static readonly Color Enemy = Red;
    public static readonly Color Win = Color.FromArgb(61, 217, 179);
    public static readonly Color Loss = Red;

    static readonly string Display = FontFamily.Families.Any(f => f.Name == "Bahnschrift") ? "Bahnschrift" : "Segoe UI";
    public static readonly Font Body = new("Segoe UI", 9.75f);
    public static readonly Font BodyBold = new("Segoe UI Semibold", 10.25f);
    public static readonly Font Small = new("Segoe UI", 8.25f);
    public static readonly Font SmallBold = new("Segoe UI Semibold", 8.25f);
    public static readonly Font Nav = new(Display, 10.5f, FontStyle.Bold);
    public static readonly Font Title = new(Display, 17f, FontStyle.Bold);
    public static readonly Font Section = new(Display, 10f, FontStyle.Bold);
    public static readonly Font Big = new(Display, 22f, FontStyle.Bold);
    public static readonly Font Huge = new(Display, 30f, FontStyle.Bold);

    public static Color TierColor(int t) => t switch
    {
        <= 2 => Muted,
        <= 5 => Color.FromArgb(150, 150, 150),
        <= 8 => Color.FromArgb(200, 145, 90),
        <= 11 => Color.FromArgb(200, 210, 215),
        <= 14 => Color.FromArgb(235, 190, 75),
        <= 17 => Color.FromArgb(70, 195, 210),
        <= 20 => Color.FromArgb(195, 145, 245),
        <= 23 => Color.FromArgb(70, 205, 130),
        <= 26 => Color.FromArgb(240, 85, 110),
        _ => Color.FromArgb(255, 240, 170)
    };

    public static Color Alpha(Color c, int a) => Color.FromArgb(a, c);

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0.5f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = Round(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    /// <summary>Petite étiquette arrondie colorée (rang, résultat, win rate…).</summary>
    public static int Pill(Graphics g, string text, Font f, Color c, int x, int centerY)
    {
        var size = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
        var r = new Rectangle(x, centerY - 12, size.Width + 18, 24);
        FillRound(g, Alpha(c, 40), r, 12);
        TextRenderer.DrawText(g, text, f, r, c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        return r.Width;
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr hwnd, string app, string id);
    [DllImport("psapi.dll")] static extern bool EmptyWorkingSet(IntPtr hProcess);

    /// <summary>Barre de titre sombre et coins arrondis (Windows 11).</summary>
    public static void DarkTitleBar(Form f)
    {
        try
        {
            int on = 1; DwmSetWindowAttribute(f.Handle, 20, ref on, 4);
            int color = Bg.R | (Bg.G << 8) | (Bg.B << 16); DwmSetWindowAttribute(f.Handle, 35, ref color, 4);
        }
        catch { }
    }

    public static void RoundCorners(Form f)
    {
        try { int round = 2; DwmSetWindowAttribute(f.Handle, 33, ref round, 4); } catch { }
    }

    /// <summary>Rend au système la mémoire inutilisée (après le démarrage, et quand l'appli passe en arrière-plan).</summary>
    public static void TrimMemory()
    {
        try
        {
            GC.Collect(2, GCCollectionMode.Optimized, false);
            using var p = System.Diagnostics.Process.GetCurrentProcess();
            EmptyWorkingSet(p.Handle);
        }
        catch { }
    }
}

// ================== Liste de "cartes" ==================

public sealed class Cell
{
    public string Text = "";
    public string Sub;                 // 2e ligne grise sous le texte
    public Color? Color;
    public bool Pill;
    public bool Bold;
    public List<(string agent, string name, string suffix)> Icons;
    public int IconSize = 26;
    public string Badge;               // petite pastille après le texte (ex. groupe)
    public Color BadgeColor;
    public List<SkinInfo> Skins;       // vignettes de skins
    public string Tooltip;             // texte affiché au survol de la cellule
    public string Badge2;              // 2e pastille sans maillon (ex. smurf)
    public Color Badge2Color;

    public static implicit operator Cell(string s) => new() { Text = s ?? "" };
}

public sealed class CardRow
{
    public Cell[] Cells;
    public Color Accent = Color.Empty;
    public bool Strong;
    public object Tag;
    public string Section;             // si renseigné : ligne de titre de section
    public string Banner;              // agent (uuid) : bannière à ses couleurs + portrait en fond de carte
    public CardRow(params Cell[] cells) { Cells = cells; }
    public static CardRow Heading(string text, Color accent) => new() { Section = text, Accent = accent };
}

/// <summary>Liste verticale de cartes arrondies, dessinée à la main (aucun contrôle Windows par ligne).</summary>
public sealed class CardList : Panel
{
    readonly (string label, int width)[] _cols;
    List<CardRow> _rows = new();
    int _hover = -1;
    public int RowHeight { get; set; } = 54;
    public int Gap { get; set; } = 6;
    const int HeaderH = 28, SectionH = 38;

    public event Action<CardRow> RowActivated;
    readonly ToolTip _tip = DarkTip();

    /// <summary>Infobulle aux couleurs de Looker (fond sombre, bord rouge, texte clair).</summary>
    static ToolTip DarkTip()
    {
        var tip = new ToolTip { InitialDelay = 250, ReshowDelay = 100, AutoPopDelay = 15000, OwnerDraw = true, BackColor = Theme.Surface, ForeColor = Theme.Text };
        const int pad = 12, lineH = 22;
        tip.Popup += (_, e) =>
        {
            var lines = (tip.GetToolTip(e.AssociatedControl) ?? "").Split('\n');
            int w = lines.Max(l => TextRenderer.MeasureText(l, Theme.BodyBold).Width) + pad * 2;
            e.ToolTipSize = new Size(w, lines.Length * lineH + pad * 2 - 6);
        };
        tip.Draw += (_, e) =>
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(Theme.Surface)) g.FillRectangle(bg, e.Bounds);
            using (var border = new Pen(Theme.Red)) g.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            using (var accent = new SolidBrush(Theme.Red)) g.FillRectangle(accent, 0, 0, 3, e.Bounds.Height);
            int y = pad - 3;
            foreach (var line in e.ToolTipText.Split('\n'))
            {
                // "Arme : Nom du skin  (Édition)" -> arme en gris, skin en clair
                int sep = line.IndexOf(" : ", StringComparison.Ordinal);
                int x = pad;
                if (sep > 0)
                {
                    var head = line[..(sep + 3)];
                    TextRenderer.DrawText(g, head, Theme.Body, new Point(x, y), Theme.Muted, TextFormatFlags.NoPadding);
                    x += TextRenderer.MeasureText(g, head, Theme.Body, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(g, line[(sep + 3)..], Theme.BodyBold, new Point(x, y), Theme.Text, TextFormatFlags.NoPadding);
                }
                else TextRenderer.DrawText(g, line, Theme.BodyBold, new Point(x, y), Theme.Text, TextFormatFlags.NoPadding);
                y += 22;
            }
        };
        return tip;
    }
    string _tipText;
    public string Empty { get; set; } = "";

    public CardList(params (string label, int width)[] cols)
    {
        _cols = cols;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Bg; Dock = DockStyle.Fill; AutoScroll = true;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.SetWindowTheme(Handle, "DarkMode_Explorer", null);
    }

    public void SetRows(List<CardRow> rows)
    {
        _rows = rows;
        _hover = -1;
        int h = HeaderH + rows.Sum(r => r.Section != null ? SectionH : RowHeight + Gap) + 8;
        AutoScrollMinSize = new Size(0, h);
        Invalidate();
    }

    public void Repaint() => Invalidate();

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

    int RowTop(int index)
    {
        int y = HeaderH;
        for (int i = 0; i < index; i++) y += _rows[i].Section != null ? SectionH : RowHeight + Gap;
        return y + AutoScrollPosition.Y;
    }

    int HitTest(int mouseY)
    {
        if (mouseY < HeaderH) return -1;
        int y = HeaderH + AutoScrollPosition.Y;
        for (int i = 0; i < _rows.Count; i++)
        {
            int h = _rows[i].Section != null ? SectionH : RowHeight + Gap;
            if (mouseY >= y && mouseY < y + h) return _rows[i].Section != null ? -1 : i;
            y += h;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = HitTest(e.Y);
        string tip = null;
        if (h >= 0)
        {
            var xs = ColumnX(ClientSize.Width);
            for (int c = 0; c < _cols.Length && c < _rows[h].Cells.Length; c++)
                if (e.X >= xs[c] && e.X < xs[c + 1]) { tip = _rows[h].Cells[c]?.Tooltip; break; }
        }
        if (tip != _tipText) { _tipText = tip; _tip.SetToolTip(this, tip ?? ""); }
        if (h != _hover) { _hover = h; Invalidate(); Cursor = h >= 0 && RowActivated != null && _rows[h].Tag != null ? Cursors.Hand : Cursors.Default; }
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover != -1) { _hover = -1; Invalidate(); } }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var h = HitTest(e.Y);
        if (h >= 0) RowActivated?.Invoke(_rows[h]);
    }

    int[] ColumnX(int width)
    {
        var xs = new int[_cols.Length + 1];
        int x = 18;
        for (int i = 0; i < _cols.Length; i++) { xs[i] = x; x += _cols[i].width; }
        xs[^1] = Math.Max(x, width - 12);
        return xs;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        int w = ClientSize.Width;
        var xs = ColumnX(w);
        const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        // Zone vide : grand œil en filigrane (+ le message s'il n'y a aucune ligne)
        int used = HeaderH + _rows.Sum(r => r.Section != null ? SectionH : RowHeight + Gap) + AutoScrollPosition.Y;
        int free = Height - Math.Max(used, HeaderH);
        if ((_rows.Count == 0 && Empty.Length > 0) || free > 230)
        {
            int top = Math.Max(used, HeaderH);
            bool msg = _rows.Count == 0 && Empty.Length > 0;
            var eye = Watermark.Get(Math.Min(300, Math.Max(160, w / 4)));
            int ey = top + Math.Max(10, (free - eye.Height - (msg ? 60 : 0)) / 2);
            g.DrawImageUnscaled(eye, (w - eye.Width) / 2, ey);
            if (msg)
                TextRenderer.DrawText(g, Empty, Theme.Body, new Rectangle(40, ey + eye.Height + 14, w - 80, 44), Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak);
        }

        int y = HeaderH + AutoScrollPosition.Y;
        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.Section != null)
            {
                if (y + SectionH > 0 && y < Height)
                {
                    Theme.FillRound(g, row.Accent, new RectangleF(4, y + 16, 8, 8), 4);
                    TextRenderer.DrawText(g, row.Section, Theme.Section, new Rectangle(20, y + 8, w - 40, 24), Theme.Text, L);
                }
                y += SectionH;
                continue;
            }
            if (y + RowHeight > 0 && y < Height)
            {
                var card = new RectangleF(0, y, w - 1, RowHeight);
                Theme.FillRound(g, i == _hover ? Theme.SurfaceHi : Theme.Surface, card, 12);
                if (row.Banner != null) AgentBanners.Draw(g, row.Banner, card, 12);
                if (row.Accent != Color.Empty) Theme.FillRound(g, row.Accent, new RectangleF(6, y + 12, 4, RowHeight - 24), 2);

                for (int c = 0; c < row.Cells.Length && c < _cols.Length; c++)
                {
                    var cell = row.Cells[c];
                    if (cell == null) continue;
                    var r = new Rectangle(xs[c], y, xs[c + 1] - xs[c] - 10, RowHeight);
                    DrawCell(g, cell, r, row.Strong, L);
                }
            }
            y += RowHeight + Gap;
        }

        // En-tête collé en haut
        { var st = g.Save(); g.SetClip(new Rectangle(0, 0, w, HeaderH)); Backdrop.Fill(g, this); g.Restore(st); }
        for (int c = 0; c < _cols.Length; c++)
            TextRenderer.DrawText(g, _cols[c].label.ToUpperInvariant(), Theme.SmallBold, new Rectangle(xs[c], 0, xs[c + 1] - xs[c], HeaderH - 6), Theme.Muted, L);
    }

    static void DrawCell(Graphics g, Cell cell, Rectangle r, bool strong, TextFormatFlags L)
    {
        var color = cell.Color ?? Theme.Text;
        int cy = r.Top + r.Height / 2;

        if (cell.Skins != null)
        {
            int x = r.X;
            foreach (var s in cell.Skins)
            {
                if (x + 64 > r.Right) break;
                var box = new RectangleF(x, cy - 16, 64, 32);
                Theme.FillRound(g, Theme.SurfaceHi, box, 8);
                var img = WebImages.Get(s.Icon, 58, 24);
                if (img != null) g.DrawImage(img, x + 3, cy - 14);
                else TextRenderer.DrawText(g, s.Weapon, Theme.Small, Rectangle.Round(box), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.FillRound(g, s.TierColor.IsEmpty ? Theme.Border : s.TierColor, new RectangleF(x + 10, cy + 13, 44, 3), 1.5f);
                x += 70;
            }
            if (cell.Skins.Count == 0)
                TextRenderer.DrawText(g, "skins de base", Theme.Small, r, Theme.Muted, L);
            return;
        }

        if (cell.Icons != null)
        {
            int x = r.X;
            foreach (var (agent, name, suffix) in cell.Icons)
            {
                if (x > r.Right - 10) break;
                var img = AgentIcons.Get(agent);
                if (img != null)
                {
                    var ir = new Rectangle(x, cy - cell.IconSize / 2, cell.IconSize, cell.IconSize);
                    using (var clip = Theme.Round(ir, cell.IconSize / 3f)) { g.SetClip(clip); g.DrawImage(img, ir); g.ResetClip(); }
                    x += cell.IconSize + 5;
                }
                else if (!string.IsNullOrEmpty(name))
                {
                    var tw = TextRenderer.MeasureText(g, name, Theme.Body, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(g, name, Theme.Body, new Rectangle(x, r.Top, tw + 2, r.Height), Theme.Text, L);
                    x += tw + 4;
                }
                if (!string.IsNullOrEmpty(suffix))
                {
                    var tw = TextRenderer.MeasureText(g, suffix, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width;
                    TextRenderer.DrawText(g, suffix, Theme.SmallBold, new Rectangle(x, r.Top, tw + 2, r.Height), cell.Color ?? Theme.Muted, L);
                    x += tw;
                }
                x += 14;
            }
            return;
        }

        if (cell.Pill && cell.Text.Length > 0 && cell.Text != "–")
        {
            int py = cell.Sub != null ? cy - 9 : cy;
            Theme.Pill(g, cell.Text, Theme.SmallBold, color, r.X, py);
            if (cell.Sub != null)
                TextRenderer.DrawText(g, cell.Sub, Theme.Small, new Rectangle(r.X + 4, py + 13, r.Width, 18), Theme.Muted, L);
            return;
        }

        var font = cell.Bold || strong ? Theme.BodyBold : Theme.Body;
        var badges = new List<(string text, Color color, bool link)>();
        if (cell.Badge != null) badges.Add((cell.Badge, cell.BadgeColor, true));
        if (cell.Badge2 != null) badges.Add((cell.Badge2, cell.Badge2Color, false));
        int badgeW = badges.Sum(b => TextRenderer.MeasureText(g, b.text, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width + (b.link ? 30 : 22));
        int textW = Math.Min(TextRenderer.MeasureText(g, cell.Text, font, Size.Empty, TextFormatFlags.NoPadding).Width + 2, Math.Max(20, r.Width - badgeW));
        int lineY = cell.Sub != null ? cy - 9 : cy;
        if (cell.Sub != null)
        {
            TextRenderer.DrawText(g, cell.Text, font, new Rectangle(r.X, cy - 19, textW, 20), color, L);
            TextRenderer.DrawText(g, cell.Sub, Theme.Small, new Rectangle(r.X, cy + 1, r.Width, 18), Theme.Muted, L);
        }
        else TextRenderer.DrawText(g, cell.Text, font, new Rectangle(r.X, r.Y, textW, r.Height), color, L);
        int bx = r.X + textW + 8;
        foreach (var (text, bc, link) in badges)
        {
            var size = TextRenderer.MeasureText(g, text, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding);
            int pad = link ? 18 : 9;
            var br = new Rectangle(bx, lineY - 10, size.Width + pad + 9, 20);
            Theme.FillRound(g, Theme.Alpha(bc, 50), br, 10);
            if (link)
                using (var pen = new Pen(bc, 1.4f))
                {
                    // petit maillon : deux anneaux entrelacés
                    g.DrawEllipse(pen, bx + 5, lineY - 3, 6, 6);
                    g.DrawEllipse(pen, bx + 9, lineY - 3, 6, 6);
                }
            TextRenderer.DrawText(g, text, Theme.SmallBold, new Rectangle(bx + pad, br.Y, size.Width + 4, br.Height), bc,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            bx += br.Width + 6;
        }    }
}

// ================== Navigation, tuiles, boutons ==================

/// <summary>
/// Pastille rouge commune aux onglets : elle glisse d'un onglet à l'autre (~220 ms, ease-out,
/// position et largeur interpolées). Le minuteur ne tourne que pendant le glissement.
/// </summary>
public sealed class NavGroup
{
    public const int Gap = 4;                    // espace entre deux pastilles (dessiné par les onglets eux-mêmes)
    const double Duration = 0.22;
    readonly List<NavButton> _buttons = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
    readonly System.Diagnostics.Stopwatch _clock = new();
    NavButton _target;
    RectangleF _from;
    /// <summary>Test : fige l'avancement du glissement (0 à 1).</summary>
    public double? FixedProgress;

    public NavGroup() { _timer.Tick += (_, _) => { if (Progress >= 1) _timer.Stop(); Repaint(); }; }

    public void Add(NavButton b) { _buttons.Add(b); b.Group = this; }
    public NavButton Target => _target;

    double Progress => FixedProgress ?? (_clock.IsRunning ? Math.Min(1, _clock.Elapsed.TotalSeconds / Duration) : 1);

    static RectangleF PillOf(NavButton b) => new(b.Left + 2, 13, b.Width - Gap - 4, 34);

    /// <summary>Pastille actuelle, en coordonnées du conteneur des onglets.</summary>
    public RectangleF? Current
    {
        get
        {
            if (_target == null) return null;
            var to = PillOf(_target);
            double p = Progress;
            if (p >= 1) return to;
            float k = (float)(1 - Math.Pow(1 - p, 3));   // ease-out
            return new RectangleF(_from.X + (to.X - _from.X) * k, to.Y, _from.Width + (to.Width - _from.Width) * k, to.Height);
        }
    }

    public void Select(NavButton b, bool animate = true)
    {
        if (b == _target) return;
        if (animate && _target != null && _target.IsHandleCreated)
        {
            _from = Current ?? PillOf(_target);
            _clock.Restart();
            _timer.Start();
        }
        else _clock.Reset();
        _target = b;
        Repaint();
    }

    public void Repaint() { foreach (var b in _buttons) b.Invalidate(); }
}

/// <summary>Onglet en forme de pilule (la pastille active est dessinée par son NavGroup).</summary>
public sealed class NavButton : Control
{
    bool _hover;
    public NavGroup Group;
    public bool Active => Group?.Target == this;

    public NavButton(string text)
    {
        Text = text; Font = Theme.Nav; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        // les onglets se touchent : l'écart entre pastilles est inclus dans la largeur, pour que la pastille glisse sans trou
        Size = new Size(TextRenderer.MeasureText(Text, Font).Width + 30 + NavGroup.Gap, 60);
        Margin = Padding.Empty;
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SetClip(ClientRectangle);               // la pastille ne déborde jamais sur l'onglet voisin
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var own = new RectangleF(2, 13, Width - NavGroup.Gap - 4, 34);
        if (_hover && !Active) Theme.FillRound(g, Theme.Surface, own, 17);
        float cover = 0;
        if (Group?.Current is RectangleF cur)
        {
            var local = new RectangleF(cur.X - Left, cur.Y, cur.Width, cur.Height);
            Theme.FillRound(g, Theme.Red, local, 17);
            cover = Math.Clamp((Math.Min(local.Right, own.Right) - Math.Max(local.Left, own.Left)) / own.Width, 0, 1);
        }
        var baseColor = _hover ? Theme.Text : Theme.Muted;
        var c = Color.FromArgb((int)(baseColor.R + (255 - baseColor.R) * cover), (int)(baseColor.G + (255 - baseColor.G) * cover), (int)(baseColor.B + (255 - baseColor.B) * cover));
        TextRenderer.DrawText(g, Text, Font, Rectangle.Round(own), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Interrupteur à glisser (remplace une case à cocher), avec une courte animation.</summary>
public sealed class Toggle : Control
{
    bool _checked, _hover;
    float _pos;                                   // 0 = éteint, 1 = allumé
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    public event EventHandler CheckedChanged;

    public bool Checked
    {
        get => _checked;
        set { if (_checked == value) return; _checked = value; _anim.Start(); CheckedChanged?.Invoke(this, EventArgs.Empty); }
    }

    public Toggle()
    {
        Font = Theme.Body; Cursor = Cursors.Hand; BackColor = Theme.Bg;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        _anim.Tick += (_, _) =>
        {
            float target = _checked ? 1 : 0;
            _pos += Math.Sign(target - _pos) * 0.2f;
            if (Math.Abs(_pos - target) < 0.2f) { _pos = target; _anim.Stop(); }
            Invalidate();
        };
        Height = 30;
    }

    /// <summary>État initial sans animation ni événement.</summary>
    public bool Initial { set { _checked = value; _pos = value ? 1 : 0; Invalidate(); } }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = 56 + TextRenderer.MeasureText(Text, Font).Width + 4;
    }

    protected override void OnClick(EventArgs e) { base.OnClick(e); Checked = !Checked; }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }

    static Color Mix(Color a, Color b, float k) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var track = new RectangleF(1, (Height - 22) / 2f, 42, 22);
        var off = _hover ? Theme.SurfaceHi : Theme.Border;
        Theme.FillRound(g, Mix(off, Theme.Red, _pos), track, 11);
        float kx = track.X + 3 + _pos * (track.Width - 22);
        using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, track.Y + 3, 16, 16);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(54, 0, Width - 54, Height), _checked ? Theme.Text : Theme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Sélecteur en pastilles (remplace une liste déroulante Windows).</summary>
public sealed class ChipBar : FlowLayoutPanel
{
    public event Action<int> Changed;
    public int Selected { get; private set; }
    readonly List<Chip> _chips = new();

    public ChipBar(params string[] options)
    {
        AutoSize = true; WrapContents = false; BackColor = Theme.Bg; Margin = new Padding(0);
        for (int i = 0; i < options.Length; i++)
        {
            int idx = i;
            var c = new Chip(options[i]) { Active = i == 0, Margin = new Padding(0, 4, 8, 0) };
            c.Click += (_, _) => Select(idx);
            _chips.Add(c);
            Controls.Add(c);
        }
    }

    public void Select(int index)
    {
        if (index == Selected) return;
        Selected = index;
        for (int i = 0; i < _chips.Count; i++) _chips[i].Active = i == index;
        Changed?.Invoke(index);
    }

    sealed class Chip : Control
    {
        bool _active, _hover;
        public bool Active { get => _active; set { _active = value; Invalidate(); } }
        public Chip(string text)
        {
            Text = text; Font = Theme.SmallBold; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            Size = new Size(TextRenderer.MeasureText(text, Font).Width + 28, 30);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Backdrop.Fill(g, this);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (_active) Theme.FillRound(g, Theme.Alpha(Theme.Red, 46), r, 15);
            else Theme.FillRound(g, _hover ? Theme.SurfaceHi : Theme.Surface, r, 15);
            if (_active) using (var p = Theme.Round(r, 15)) using (var pen = new Pen(Theme.Red, 1.2f)) g.DrawPath(pen, p);
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, _active ? Theme.Text : _hover ? Theme.Text : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}

/// <summary>Tuile de statistique arrondie : libellé, grande valeur, sous-texte.</summary>
public sealed class StatTile : Control
{
    public string Label { get; set; }
    public string Value { get; set; } = "–";
    public string Sub { get; set; } = "";
    public Color ValueColor { get; set; } = Theme.Text;
    public string IconAgent { get; set; }

    public StatTile(string label, int width = 190)
    {
        Label = label;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(width, 104); Margin = new Padding(0, 0, 12, 12);
    }

    public void Set(string value, string sub = "", Color? color = null)
    {
        Value = value; Sub = sub; ValueColor = color ?? Theme.Text; Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, Height - 1), 16);
        Theme.FillRound(g, ValueColor == Theme.Text ? Theme.Red : ValueColor, new RectangleF(18, 19, 6, 6), 3);
        TextRenderer.DrawText(g, Label, Theme.SmallBold, new Rectangle(30, 12, Width - 40, 20), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        int vx = 16;
        var icon = AgentIcons.Get(IconAgent);
        if (icon != null)
        {
            var ir = new Rectangle(18, 38, 34, 34);
            using (var clip = Theme.Round(ir, 10)) { g.SetClip(clip); g.DrawImage(icon, ir); g.ResetClip(); }
            vx = 58;
        }
        TextRenderer.DrawText(g, Value, Theme.Big, new Rectangle(vx, 34, Width - vx - 8, 42), ValueColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(18, 76, Width - 26, 18), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Bouton arrondi rouge.</summary>
public sealed class VButton : Control
{
    bool _hover;
    /// <summary>Bouton secondaire (gris) au lieu de rouge.</summary>
    public bool Secondary;
    public VButton(string text)
    {
        Text = text; Font = Theme.SmallBold; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Size = new Size(TextRenderer.MeasureText(text, Font).Width + 36, 32);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        var pb = Parent?.BackColor ?? Theme.Bg;
        if (pb.A < 255 || pb == Theme.Bg) Backdrop.Fill(g, this); else g.Clear(pb);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var c = !Enabled ? Theme.Border : Secondary ? (_hover ? Theme.Hover2 : Theme.Surface) : _hover ? Color.FromArgb(255, 100, 112) : Theme.Red;
        Theme.FillRound(g, c, new RectangleF(0, 0, Width - 1, Height - 1), 16);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Menu contextuel sombre (icône de notification).</summary>
public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = true; }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2);
        if (e.Item.Selected) Theme.FillRound(g, Theme.SurfaceHi, r, 8);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.ForeColor;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using var p = new Pen(Theme.Border);
        int y = e.Item.Height / 2;
        e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
    }

    sealed class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Theme.Surface;
        public override Color MenuBorder => Theme.Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Theme.SurfaceHi;
        public override Color ImageMarginGradientBegin => Theme.Surface;
        public override Color ImageMarginGradientMiddle => Theme.Surface;
        public override Color ImageMarginGradientEnd => Theme.Surface;
    }
}


/// <summary>
/// Décor de fond de la fenêtre principale, dans l'esprit Valorant : léger dégradé, lueur rouge dans un coin,
/// fines lignes diagonales, coins de viseur type HUD, grille de points et l'œil du logo en filigrane.
/// Dessiné une seule fois par taille de fenêtre dans un bitmap, puis simplement recopié. Aucun minuteur.
/// </summary>
public static class Backdrop
{
    public static Form Host;
    static Bitmap _bmp;

    /// <summary>Peint le fond sous un contrôle : le décor si le contrôle est dans la fenêtre principale, sinon la couleur unie.</summary>
    public static void Fill(Graphics g, Control c)
    {
        var f = Host;
        if (f == null || f.IsDisposed || c.FindForm() != f || !c.IsHandleCreated) { g.Clear(Theme.Bg); return; }
        var bmp = For(f.ClientSize);
        if (bmp == null) { g.Clear(Theme.Bg); return; }
        var o = f.PointToClient(c.PointToScreen(Point.Empty));
        g.DrawImageUnscaled(bmp, -o.X, -o.Y);
    }

    public static Bitmap For(Size s)
    {
        if (s.Width <= 0 || s.Height <= 0) return null;
        if (_bmp != null && _bmp.Size == s) return _bmp;
        var old = _bmp;
        _bmp = Render(s);
        old?.Dispose();
        return _bmp;
    }

    static Color Mix(Color a, Color b, float k) => Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

    static Bitmap Render(Size s)
    {
        int w = s.Width, h = s.Height;
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // 1. dégradé : bleu nuit un peu plus clair en haut
        using (var lg = new LinearGradientBrush(new Rectangle(0, 0, w, h + 1), Mix(Theme.Bg, Color.FromArgb(40, 62, 82), 0.45f), Theme.Bg, 90f))
        {
            lg.SetBlendTriangularShape(0f, 1f);
            lg.Blend = new Blend { Positions = new[] { 0f, 0.55f, 1f }, Factors = new[] { 0f, 1f, 1f } };
            g.FillRectangle(lg, 0, 0, w, h);
        }

        // 2. lueur rouge très douce en haut à droite
        float gr = Math.Max(w, h) * 0.55f;
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(w - gr, -gr, gr * 2, gr * 2);
            using var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(34, Theme.Red), SurroundColors = new[] { Color.FromArgb(0, Theme.Red) } };
            pg.Blend = new Blend { Positions = new[] { 0f, 0.5f, 1f }, Factors = new[] { 0f, 0.35f, 1f } };
            g.FillPath(pg, path);
        }

        // 3. fines lignes diagonales en bas à gauche
        using (var pen = new Pen(Color.FromArgb(14, 236, 232, 225), 1f))
            for (int i = 0; i < 9; i++)
            {
                float x0 = -h * 0.2f + i * 26;
                g.DrawLine(pen, x0, h, x0 + h * 0.55f, h * 0.45f);
            }
        using (var pen = new Pen(Color.FromArgb(22, Theme.Red), 2f))
            g.DrawLine(pen, w * 0.08f, h, w * 0.08f + h * 0.30f, h * 0.70f);

        // 4. grille de points en haut à droite, qui s'efface
        for (int y = 14; y < 200; y += 18)
            for (int x = w - 14; x > w - 300; x -= 18)
            {
                float fade = (1 - (y - 14) / 186f) * (1 - (w - 14 - x) / 286f);
                if (fade <= 0.05f) continue;
                using var b = new SolidBrush(Color.FromArgb((int)(26 * fade), 236, 232, 225));
                g.FillEllipse(b, x - 1, y - 1, 2.2f, 2.2f);
            }

        // 5. coins de viseur type HUD
        using (var pen = new Pen(Color.FromArgb(20, 236, 232, 225), 1.5f))
        {
            void Corners(float x, float y, float cw, float ch, float l)
            {
                g.DrawLines(pen, new[] { new PointF(x, y + l), new PointF(x, y), new PointF(x + l, y) });
                g.DrawLines(pen, new[] { new PointF(x + cw - l, y), new PointF(x + cw, y), new PointF(x + cw, y + l) });
                g.DrawLines(pen, new[] { new PointF(x, y + ch - l), new PointF(x, y + ch), new PointF(x + l, y + ch) });
                g.DrawLines(pen, new[] { new PointF(x + cw - l, y + ch), new PointF(x + cw, y + ch), new PointF(x + cw, y + ch - l) });
            }
            Corners(10, 10, w - 20, h - 20, 22);
        }
        // chevrons discrets à mi-hauteur sur la droite
        using (var pen = new Pen(Color.FromArgb(24, Theme.Red), 2f))
            for (int i = 0; i < 3; i++)
            {
                float x = w - 30 - i * 11, y = h * 0.5f;
                g.DrawLines(pen, new[] { new PointF(x, y - 7), new PointF(x - 6, y), new PointF(x, y + 7) });
            }

        // 6. l'œil du logo en grand filigrane en bas à droite (~4 %)
        float eye = Math.Min(w * 0.42f, 520);
        using (var layer = new Bitmap((int)(eye * 1.1f), (int)(eye * 0.62f), System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            using (var lgx = Graphics.FromImage(layer))
            {
                lgx.SmoothingMode = SmoothingMode.AntiAlias;
                Splash.DrawEye(lgx, layer.Width / 2f, layer.Height / 2f, eye / 340f, 1, 1, 1, 0, 0);   // échelle 1 = œil de 340 px
            }
            var cm = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.035f };
            using var ia = new System.Drawing.Imaging.ImageAttributes();
            ia.SetColorMatrix(cm);
            g.DrawImage(layer, new Rectangle((int)(w - layer.Width * 0.82f), (int)(h - layer.Height * 0.80f), layer.Width, layer.Height), 0, 0, layer.Width, layer.Height, GraphicsUnit.Pixel, ia);
        }
        return bmp;
    }
}

/// <summary>L'œil du logo en filigrane pour les zones vides (rendu une fois par taille, ~8 % d'opacité).</summary>
public static class Watermark
{
    static Bitmap _bmp;
    public static Bitmap Get(int width)
    {
        if (_bmp != null && _bmp.Width == width) return _bmp;
        int h = (int)(width * 0.62f);
        using var layer = new Bitmap(width, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(layer))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Splash.DrawEye(g, width / 2f, h / 2f, width * 0.85f / 340f, 1, 1, 1, 0, 0);
        }
        var bmp = new Bitmap(width, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            using var ia = new System.Drawing.Imaging.ImageAttributes();
            ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.10f });
            g.DrawImage(layer, new Rectangle(0, 0, width, h), 0, 0, width, h, GraphicsUnit.Pixel, ia);
        }
        _bmp?.Dispose();
        return _bmp = bmp;
    }
}
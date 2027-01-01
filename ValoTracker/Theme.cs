using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ValoTracker;

/// <summary>Palette et contrôles dessinés à la main dans l'esprit de l'interface Valorant.</summary>
public static class Theme
{
    public static readonly Color Bg = Color.FromArgb(15, 25, 35);        // #0F1923
    public static readonly Color Surface = Color.FromArgb(25, 37, 49);
    public static readonly Color SurfaceHi = Color.FromArgb(33, 48, 63);
    public static readonly Color SurfaceMe = Color.FromArgb(38, 55, 70);   // ta ligne dans une liste
    public static readonly Color Hover2 = Color.FromArgb(44, 60, 76);
    public static readonly Color Border2 = Color.FromArgb(58, 76, 94);
    public static readonly Color Border = Color.FromArgb(38, 52, 66);
    public static readonly Color Red = Color.FromArgb(255, 70, 85);      // #FF4655
    /// <summary>Couleurs de Looker au choix : onglet actif et décor. Le rouge des défaites et des adversaires ne change pas.</summary>
    public static readonly (string name, Color color)[] Accents =
    {
        ("Rouge", Red), ("Orange", Color.FromArgb(226, 112, 38)), ("Rose", Color.FromArgb(222, 72, 148)),
        ("Violet", Color.FromArgb(146, 92, 236)), ("Bleu", Color.FromArgb(58, 124, 240)), ("Turquoise", Color.FromArgb(18, 146, 150))
    };
    public static Color Accent { get; private set; } = Red;
    public static void SetAccent(int index) { Accent = Accents[Math.Clamp(index, 0, Accents.Length - 1)].color; Backdrop.Reset(); }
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

    public static Color Mix(Color a, Color b, float k) => Color.FromArgb(
        (int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));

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
    public static int Pill(Graphics g, string text, Font f, Color c, int x, int centerY, int height = 24)
    {
        var size = TextRenderer.MeasureText(g, text, f, Size.Empty, TextFormatFlags.NoPadding);
        var r = new Rectangle(x, centerY - height / 2, size.Width + 18, height);
        FillRound(g, Alpha(c, 40), r, height / 2f);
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
    public int Rank;                   // insigne de ce rang devant la pastille (0 = aucun)
    public bool Bold;
    public float? Bar;                 // barre de 0 à 1 sous le texte, avec un repère à la moitié
    public string Image;               // petite image web (arme) à la place du texte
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
    public string MapImage;            // image de la carte (adresse) en fondu à droite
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
    /// <summary>Resserre les lignes (jusqu'à MinRowH) pour que toute la liste tienne sans défiler.</summary>
    public bool FitRows { get; set; }
    const int HeaderH = 28, MinRowH = 42;
    int _rowH = 54, _gap = 6, _sectionH = 38;      // tailles réelles, voir MeasureRows
    readonly HashSet<int> _hidden = new();

    public event Action<CardRow> RowActivated;
    readonly ToolTip _tip = DarkTip();

    /// <summary>Infobulle aux couleurs de Looker (fond sombre, liseré vert, texte clair).</summary>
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
            using (var border = new Pen(Theme.Border2)) g.DrawRectangle(border, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
            using (var accent = new SolidBrush(Theme.Win)) g.FillRectangle(accent, 0, 0, 3, e.Bounds.Height);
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
    SkinPopup _skinPopup, _skinPanel;      // aperçu au survol, panneau épinglé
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
        MeasureRows();
        Invalidate();
    }

    /// <summary>Hauteur pour tout montrer sans défiler.</summary>
    public int FullHeight => HeaderH + RowsHeight + 8;

    int RowsHeight => _rows.Sum(r => r.Section != null ? _sectionH : _rowH + _gap);

    void MeasureRows()
    {
        _rowH = RowHeight; _gap = 6; _sectionH = 38;
        int avail = ClientSize.Height - HeaderH - 4;
        if (FitRows && avail > 0 && RowsHeight > avail)
        {
            int sections = _rows.Count(r => r.Section != null), cards = _rows.Count - sections;
            _gap = 4; _sectionH = 28;
            if (cards > 0) _rowH = Math.Clamp((avail - sections * _sectionH) / cards - _gap, MinRowH, RowHeight);
        }
        AutoScrollMinSize = new Size(0, HeaderH + RowsHeight + 4);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); MeasureRows(); }

    /// <summary>Montre ou cache une colonne ; les autres se partagent la place.</summary>
    public void ShowColumn(int index, bool show)
    {
        if (show ? _hidden.Remove(index) : _hidden.Add(index)) Invalidate();
    }

    bool Clickable(CardRow r) => RowActivated != null && r.Tag != null;

    public void Repaint() => Invalidate();

    protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

    int HitTest(int mouseY)
    {
        if (mouseY < HeaderH) return -1;
        int y = HeaderH + AutoScrollPosition.Y;
        for (int i = 0; i < _rows.Count; i++)
        {
            int h = _rows[i].Section != null ? _sectionH : _rowH + _gap;
            if (mouseY >= y && mouseY < y + h) return _rows[i].Section != null ? -1 : i;
            y += h;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = HitTest(e.Y);
        var cell = CellAt(h, e.X);
        var tip = cell?.Tooltip;
        bool skins = cell?.Skins is { Count: > 0 };
        ShowSkins(cell, e.Location);
        if (tip != _tipText) { _tipText = tip; _tip.SetToolTip(this, tip ?? ""); }
        if (h != _hover) { _hover = h; Invalidate(); }
        Cursor = skins || h >= 0 && Clickable(_rows[h]) ? Cursors.Hand : Cursors.Default;
    }

    Cell CellAt(int row, int mouseX)
    {
        if (row < 0) return null;
        var xs = ColumnX(ClientSize.Width);
        for (int c = 0; c < _cols.Length && c < _rows[row].Cells.Length; c++)
            if (mouseX >= xs[c] && mouseX < xs[c + 1]) return _rows[row].Cells[c];
        return null;
    }

    /// <summary>Aperçu des skins du joueur survolé, sauf si un panneau est déjà épinglé.</summary>
    void ShowSkins(Cell cell, Point at)
    {
        if (cell?.Skins is not { Count: > 0 } || _skinPanel is { Visible: true }) { _skinPopup?.Hide(); return; }
        _skinPopup ??= new SkinPopup(false);
        _skinPopup.ShowFor(FindForm(), cell.Text, cell.Skins, PointToScreen(at));
    }

    /// <summary>Clic sur des skins : épingle leur panneau ; un second clic sur les mêmes le ferme.</summary>
    void PinSkins(Cell cell, Point at)
    {
        _skinPopup?.Hide();
        _skinPanel ??= new SkinPopup(true);
        if (_skinPanel.Visible && _skinPanel.Shows(cell.Text, cell.Skins)) { _skinPanel.Hide(); return; }
        _skinPanel.ShowFor(FindForm(), cell.Text, cell.Skins, PointToScreen(at));
    }

    protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); if (!Visible) _skinPopup?.Hide(); if (FindForm() is { Visible: false }) _skinPanel?.Hide(); }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _skinPopup?.Hide(); if (_hover != -1) { _hover = -1; Invalidate(); } }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var h = HitTest(e.Y);
        if (CellAt(h, e.X) is { Skins.Count: > 0 } cell) { PinSkins(cell, e.Location); return; }
        if (h >= 0 && Clickable(_rows[h])) RowActivated(_rows[h]);
    }

    int[] ColumnX(int width)
    {
        var xs = new int[_cols.Length + 1];
        // La place restante est partagée entre les colonnes (les petites colonnes d'icône gardent leur taille).
        const int left = 18, right = 34;      // à droite : la flèche des lignes cliquables
        bool Fixed(int i) => _cols[i].width <= 64;
        int total = 0, fixedW = 0;
        for (int i = 0; i < _cols.Length; i++)
            if (!_hidden.Contains(i)) { total += _cols[i].width; if (Fixed(i)) fixedW += _cols[i].width; }
        float k = total > fixedW ? Math.Max(0.6f, (width - left - right - fixedW) / (float)(total - fixedW)) : 1;
        float x = left;
        for (int i = 0; i < _cols.Length; i++)
        {
            xs[i] = (int)x;
            if (!_hidden.Contains(i)) x += Fixed(i) ? _cols[i].width : _cols[i].width * k;
        }
        xs[^1] = (int)x;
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
        int used = HeaderH + RowsHeight + AutoScrollPosition.Y;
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
                if (y + _sectionH > 0 && y < Height)
                {
                    int mid = y + _sectionH - 16;
                    Theme.FillRound(g, row.Accent, new RectangleF(4, mid - 4, 8, 8), 4);
                    TextRenderer.DrawText(g, row.Section, Theme.Section, new Rectangle(20, mid - 12, w - 40, 24), Theme.Text, L);
                }
                y += _sectionH;
                continue;
            }
            if (y + _rowH > 0 && y < Height)
            {
                var card = new RectangleF(0, y, w - 1, _rowH);
                bool hover = i == _hover && (RowActivated == null || row.Tag != null);
                Theme.FillRound(g, hover ? Theme.SurfaceHi : row.Strong ? Theme.SurfaceMe : Theme.Surface, card, 12);
                if (row.Banner != null) AgentBanners.Draw(g, row.Banner, card, 12);
                if (row.MapImage != null && WebImages.Banner(row.MapImage, Math.Min(440, w / 2), _rowH) is { } map)
                {
                    var st = g.Save();
                    using (var clip = Theme.Round(card, 12)) g.SetClip(clip, CombineMode.Intersect);
                    g.DrawImageUnscaled(map, (int)card.Right - map.Width, y);
                    g.Restore(st);
                }
                if (row.Strong)      // ta ligne : contour clair
                    using (var outline = Theme.Round(new RectangleF(0.75f, y + 0.75f, w - 2.5f, _rowH - 1.5f), 12))
                    using (var pen = new Pen(Theme.Alpha(Theme.Text, 150), 1.5f)) g.DrawPath(pen, outline);
                if (row.Accent != Color.Empty) Theme.FillRound(g, row.Accent, new RectangleF(6, y + 10, 4, _rowH - 20), 2);
                if (hover && Clickable(row))
                    using (var pen = new Pen(Theme.Text, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    {
                        float ax = w - 20, ay = y + _rowH / 2f;
                        g.DrawLines(pen, new[] { new PointF(ax, ay - 5), new PointF(ax + 5, ay), new PointF(ax, ay + 5) });
                    }

                for (int c = 0; c < row.Cells.Length && c < _cols.Length; c++)
                {
                    var cell = row.Cells[c];
                    if (cell == null || _hidden.Contains(c)) continue;
                    var r = new Rectangle(xs[c], y, xs[c + 1] - xs[c] - 10, _rowH);
                    DrawCell(g, cell, r, row, L);
                }
            }
            y += _rowH + _gap;
        }

        // En-tête collé en haut
        { var st = g.Save(); g.SetClip(new Rectangle(0, 0, w, HeaderH)); Backdrop.Fill(g, this); g.Restore(st); }
        for (int c = 0; c < _cols.Length; c++)
            if (!_hidden.Contains(c)) TextRenderer.DrawText(g, _cols[c].label.ToUpperInvariant(), Theme.SmallBold, new Rectangle(xs[c], 0, xs[c + 1] - xs[c], HeaderH - 6), Theme.Muted, L);
    }

    static void DrawCell(Graphics g, Cell cell, Rectangle r, CardRow row, TextFormatFlags L)
    {
        var color = cell.Color ?? Theme.Text;
        int cy = r.Top + r.Height / 2;
        var sub = row.Banner != null || row.MapImage != null ? Theme.Mix(Theme.Muted, Theme.Text, 0.6f) : Theme.Muted;   // lisible sur la couleur de l'agent

        if (cell.Skins != null)
        {
            const int skinW = 43, step = skinW + 4, moreW = 30;
            int x = r.X, n = cell.Skins.Count;
            int fit = (r.Width + 4) / step;
            if (n > fit) fit = Math.Max(1, (r.Width - moreW) / step);      // place pour « +N »
            foreach (var s in cell.Skins.Take(fit))
            {
                var box = new RectangleF(x, cy - 16, skinW, 32);
                Theme.FillRound(g, Theme.SurfaceHi, box, 8);
                var img = WebImages.Get(s.Icon, 37, 22);
                if (img != null) g.DrawImage(img, x + 3, cy - 13);
                else TextRenderer.DrawText(g, s.Weapon, Theme.Small, Rectangle.Round(box), Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                Theme.FillRound(g, s.TierColor.IsEmpty ? Theme.Border : s.TierColor, new RectangleF(x + 8, cy + 13, skinW - 16, 3), 1.5f);
                x += step;
            }
            if (n > fit) TextRenderer.DrawText(g, $"+{n - fit}", Theme.SmallBold, new Rectangle(x + 2, r.Top, moreW, r.Height), sub, L);
            if (cell.Skins.Count == 0)
                TextRenderer.DrawText(g, "skins de base", Theme.Small, r, Theme.Muted, L);
            return;
        }

        if (cell.Image != null && WebImages.Get(cell.Image, 84, 28) is { } picture)
        {
            g.DrawImage(picture, r.X, cy - 14, 84, 28);
            return;
        }

        if (cell.Bar is { } level)
        {
            int bw = Math.Min(120, r.Width - 4);
            TextRenderer.DrawText(g, cell.Text, Theme.BodyBold, new Rectangle(r.X, cy - 20, r.Width, 20), color, L);
            var track = new RectangleF(r.X, cy + 5, bw, 8);
            Theme.FillRound(g, Theme.Border2, track, 4);
            if (level > 0) Theme.FillRound(g, cell.Color ?? Theme.Muted, new RectangleF(track.X, track.Y, Math.Max(8, bw * Math.Min(1, level)), 8), 4);
            using var half = new Pen(Theme.Text, 1.5f);
            g.DrawLine(half, r.X + bw / 2f, track.Y - 3, r.X + bw / 2f, track.Bottom + 3);
            return;
        }

        if (cell.Icons != null)
        {
            int x = r.X, size = Math.Min(cell.IconSize, r.Height - 6);
            foreach (var (agent, name, suffix) in cell.Icons)
            {
                if (x > r.X && x + size > r.Right) break;      // plus de place : jamais par-dessus la colonne suivante
                var img = AgentIcons.Get(agent);
                if (img != null)
                {
                    var ir = new Rectangle(x, cy - size / 2, size, size);
                    using (var clip = Theme.Round(ir, size / 3f)) { g.SetClip(clip); g.DrawImage(img, ir); g.ResetClip(); }
                    x += size + 5;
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
            bool tight = r.Height < 50;
            int py = cell.Sub != null ? cy - 9 : cy, ph = tight ? 20 : 24;
            const int iconSize = 26;
            var icon = RankIcons.Get(cell.Rank, iconSize);
            int pillW = TextRenderer.MeasureText(g, cell.Text, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width + 18;
            if (icon != null && pillW + iconSize + 4 <= r.Width + 8)      // colonne trop étroite : le nom seul
            {
                g.DrawImage(icon, r.X, cy - iconSize / 2, iconSize, iconSize);
                r.X += iconSize + 4; r.Width -= iconSize + 4;
            }
            Theme.Pill(g, cell.Text, Theme.SmallBold, color, r.X, py, ph);
            if (cell.Sub != null)
                TextRenderer.DrawText(g, cell.Sub, Theme.Small, new Rectangle(r.X + 4, py + ph / 2 + 1, r.Width, tight ? 16 : 18), sub, L);
            return;
        }

        var font = cell.Bold || row.Strong ? Theme.BodyBold : Theme.Body;
        var badges = new List<(string text, Color color, bool link)>();
        if (cell.Badge != null) badges.Add((cell.Badge, cell.BadgeColor, true));
        if (cell.Badge2 != null) badges.Add((cell.Badge2, cell.Badge2Color, false));
        int badgeW = badges.Sum(b => TextRenderer.MeasureText(g, b.text, Theme.SmallBold, Size.Empty, TextFormatFlags.NoPadding).Width + (b.link ? 30 : 22));
        int textW = Math.Min(TextRenderer.MeasureText(g, cell.Text, font, Size.Empty, TextFormatFlags.NoPadding).Width + 2, Math.Max(20, r.Width - badgeW));
        int lineY = cell.Sub != null ? cy - 9 : cy;
        if (cell.Sub != null)
        {
            TextRenderer.DrawText(g, cell.Text, font, new Rectangle(r.X, cy - 19, textW, 20), color, L);
            TextRenderer.DrawText(g, cell.Sub, Theme.Small, new Rectangle(r.X, cy + 1, r.Width, 18), sub, L);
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
        }
    }

    protected override void Dispose(bool disposing) { if (disposing) { _tip.Dispose(); _skinPopup?.Dispose(); _skinPanel?.Dispose(); } base.Dispose(disposing); }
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

    public NavGroup() { _timer.Tick += (_, _) => { if (Progress >= 1) _timer.Stop(); Repaint(); }; }

    public void Add(NavButton b) { _buttons.Add(b); b.Group = this; }
    public NavButton Target => _target;

    double Progress => _clock.IsRunning ? Math.Min(1, _clock.Elapsed.TotalSeconds / Duration) : 1;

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

    public void Select(NavButton b)
    {
        if (b == _target) return;
        if (_target != null && _target.IsHandleCreated)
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

    const int Padding0 = 30, PaddingMin = 4;

    /// <summary>Resserre les onglets quand la fenêtre est trop étroite pour les montrer tous.</summary>
    public static void Fit(IReadOnlyCollection<NavButton> buttons, int available)
    {
        if (buttons.Count == 0) return;
        int text = buttons.Sum(b => b._textWidth + NavGroup.Gap);
        int pad = Math.Clamp((available - text) / buttons.Count, PaddingMin, Padding0);
        foreach (var b in buttons) b.Width = b._textWidth + pad + NavGroup.Gap;
    }
    readonly int _textWidth;

    public NavButton(string text)
    {
        Text = text; Font = Theme.Nav; Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        // les onglets se touchent : l'écart entre pastilles est inclus dans la largeur, pour que la pastille glisse sans trou
        _textWidth = TextRenderer.MeasureText(Text, Font).Width;
        Size = new Size(_textWidth + Padding0 + NavGroup.Gap, 60);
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
            Theme.FillRound(g, Theme.Accent, local, 17);
            cover = Math.Clamp((Math.Min(local.Right, own.Right) - Math.Max(local.Left, own.Left)) / own.Width, 0, 1);
        }
        var baseColor = _hover ? Theme.Text : Theme.Muted;
        var c = Color.FromArgb((int)(baseColor.R + (255 - baseColor.R) * cover), (int)(baseColor.G + (255 - baseColor.G) * cover), (int)(baseColor.B + (255 - baseColor.B) * cover));
        TextRenderer.DrawText(g, Text, Font, Rectangle.Round(own), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>
/// Ligne de Réglages : titre, explication courte et, à droite, un interrupteur ou des contrôles (boutons, pastilles).
/// Avec un interrupteur, toute la ligne est cliquable.
/// </summary>
public sealed class SettingRow : Control
{
    public const int CardH = 58, Gap = 6;
    readonly Action<bool> _changed;               // null = pas d'interrupteur
    readonly Control _right;
    bool _on, _hover;
    float _pos;                                   // 0 = éteint, 1 = allumé
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    string _sub = "";
    Color _subColor = Theme.Muted;

    public string Sub { get => _sub; set { _sub = value ?? ""; Invalidate(); } }
    public Color SubColor { get => _subColor; set { _subColor = value; Invalidate(); } }

    SettingRow(string title, string sub)
    {
        Text = title; _sub = sub; Dock = DockStyle.Top; Height = CardH + Gap;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>Ligne avec interrupteur.</summary>
    public SettingRow(string title, string sub, bool on, Action<bool> changed) : this(title, sub)
    {
        _on = on; _pos = on ? 1 : 0; _changed = changed; Cursor = Cursors.Hand;
        _anim.Tick += (_, _) =>
        {
            float target = _on ? 1 : 0;
            _pos += Math.Sign(target - _pos) * 0.2f;
            if (Math.Abs(_pos - target) < 0.2f) { _pos = target; _anim.Stop(); }
            Invalidate();
        };
    }

    /// <summary>Ligne avec un ou plusieurs contrôles à droite.</summary>
    public SettingRow(string title, string sub, params Control[] right) : this(title, sub)
    {
        if (right.Length == 0) return;
        if (right.Length == 1) _right = right[0];
        else
        {
            _right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
            foreach (var c in right) { c.Margin = new Padding(8, 0, 0, 0); _right.Controls.Add(c); }
        }
        if (_right is FlowLayoutPanel f) f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        _right.SizeChanged += (_, _) => PlaceRight();
        Controls.Add(_right);
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); PlaceRight(); }

    void PlaceRight()
    {
        if (_right != null) _right.Location = new Point(Width - 18 - _right.Width, (CardH - _right.Height) / 2);
    }

    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_changed == null) return;
        _on = !_on; _anim.Start(); _changed(_on);
    }
    protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool hover = _hover && _changed != null;
        Theme.FillRound(g, hover ? Theme.SurfaceHi : Theme.Surface, new RectangleF(0, 0, Width - 1, CardH), 12);

        int right = _right != null ? _right.Left - 12 : _changed != null ? Width - 76 : Width - 18;
        const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        bool two = _sub.Length > 0;
        TextRenderer.DrawText(g, Text, Theme.BodyBold, new Rectangle(18, two ? 9 : 0, right - 18, two ? 21 : CardH), Theme.Text, L);
        if (two) TextRenderer.DrawText(g, _sub, Theme.Body, new Rectangle(18, 30, right - 18, 20), _subColor, L);

        if (_changed == null) return;
        var track = new RectangleF(Width - 60, (CardH - 22) / 2f, 42, 22);
        Theme.FillRound(g, Theme.Mix(Theme.Hover2, Theme.Win, _pos), track, 11);
        using var b = new SolidBrush(Color.White);
        g.FillEllipse(b, track.X + 3 + _pos * 20, track.Y + 3, 16, 16);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _anim.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>
/// Objectif de rang : insigne actuel, barre qui se remplit avec le RR (un trait par rang à passer), insigne visé, boutons.
/// Sans objectif, seulement le titre et l'explication.
/// </summary>
public sealed class GoalCard : Control
{
    const int CardH = 84;
    readonly FlowLayoutPanel _buttons = new() { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, BackColor = Theme.Bg, Margin = Padding.Empty };
    string _sub = "";
    Color _subColor = Theme.Muted;
    int _tier, _goal, _from, _value;
    float? _progress;

    public GoalCard(params Control[] buttons)
    {
        Dock = DockStyle.Top; Height = CardH + 6;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        foreach (var b in buttons) { b.Margin = new Padding(8, 0, 0, 0); _buttons.Controls.Add(b); }
        _buttons.SizeChanged += (_, _) => { PlaceButtons(); Invalidate(); };
        Controls.Add(_buttons);
    }

    public void Set(string title, string sub, Color? subColor = null)
    {
        Text = title; _sub = sub; _subColor = subColor ?? Theme.Muted; _goal = 0; _progress = null; Invalidate();
    }

    /// <summary>Barre simple, de 0 à 1, sans insignes de rang.</summary>
    public void SetProgress(double value) { _progress = (float)Math.Clamp(value, 0, 1); Invalidate(); }

    /// <summary>Barre de from à goal × 100, remplie jusqu'à value (mêmes unités que RrPoint.Value).</summary>
    public void SetBar(int tier, int goal, int from, int value)
    {
        _tier = tier; _goal = goal; _from = from; _value = value; Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); PlaceButtons(); }
    void PlaceButtons() => _buttons.Location = new Point(Width - 18 - _buttons.Width, (CardH - _buttons.Height) / 2);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, CardH), 16);
        const TextFormatFlags L = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        const int icon = 44;
        int left = 18, right = _buttons.Left - 12;
        bool bar = _goal > 0 && _goal * 100 > _from;
        if (bar && RankIcons.Get(_tier, icon) is { } now) { g.DrawImage(now, 16, (CardH - icon) / 2, icon, icon); left = 16 + icon + 14; }
        if (bar && RankIcons.Get(_goal, icon) is { } aim) { g.DrawImage(aim, right - icon, (CardH - icon) / 2, icon, icon); right -= icon + 14; }

        int top = bar || _progress != null ? 8 : 20;
        TextRenderer.DrawText(g, Text, Theme.BodyBold, new Rectangle(left, top, right - left, 21), Theme.Text, L);
        TextRenderer.DrawText(g, _sub, Theme.Body, new Rectangle(left, top + 22, right - left, 20), _subColor, L);
        if (!bar && _progress == null || right - left < 40) return;

        var track = new RectangleF(left, 61, right - left, 8);
        Theme.FillRound(g, Theme.Hover2, track, 4);
        if (!bar)
        {
            if (_progress > 0) Theme.FillRound(g, _progress >= 1 ? Theme.Win : Color.FromArgb(120, 165, 210), track with { Width = Math.Max(8, track.Width * _progress.Value) }, 4);
            return;
        }
        float k = Math.Clamp((_value - _from) / (float)(_goal * 100 - _from), 0, 1);
        if (k > 0)
        {
            var done = new RectangleF(track.X, track.Y, Math.Max(8, track.Width * k), 8);
            using var path = Theme.Round(done, 4);
            using var br = new LinearGradientBrush(new RectangleF(track.X - 1, track.Y, track.Width + 2, 8), Theme.TierColor(_tier), Theme.TierColor(_goal), 0f);
            g.FillPath(br, path);
        }
        using var pen = new Pen(Theme.Surface, 2);
        for (int v = _from / 100 * 100 + 100; v < _goal * 100; v += 100)
        {
            float x = track.X + track.Width * (v - _from) / (_goal * 100 - _from);
            g.DrawLine(pen, x, track.Y, x, track.Bottom);
        }
    }
}

/// <summary>Page défilante qui reste où elle est quand un bouton prend le focus (sinon elle saute toute seule).</summary>
public sealed class ScrollPage : Panel
{
    public ScrollPage() { AutoScroll = true; }
    // le décor de fond ne défile pas : on redessine tout
    protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(true); }
    protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(true); }
    protected override Point ScrollToControl(Control activeControl) => DisplayRectangle.Location;
    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.SetWindowTheme(Handle, "DarkMode_Explorer", null); }
}

/// <summary>Tuiles réparties en colonnes de même largeur, sur toute la largeur disponible.</summary>
public sealed class TileGrid : Panel
{
    readonly int _columns;
    const int Space = 12;

    public TileGrid(int columns, params StatTile[] tiles)
    {
        _columns = columns; Dock = DockStyle.Top; BackColor = Theme.Bg;
        Controls.AddRange(tiles);
        Height = 6 + (tiles.Length + columns - 1) / columns * (StatTile.TileH + Space);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        float w = (ClientSize.Width - Space * (_columns - 1)) / (float)_columns;
        if (w <= 0) return;
        for (int i = 0; i < Controls.Count; i++)
        {
            int col = i % _columns, x = (int)(col * (w + Space));
            Controls[i].SetBounds(x, 6 + i / _columns * (StatTile.TileH + Space), (int)((col + 1) * (w + Space)) - Space - x, StatTile.TileH);
        }
    }
}

/// <summary>Sélecteur en pastilles (remplace une liste déroulante Windows).</summary>
public sealed class ChipBar : FlowLayoutPanel
{
    public event Action<int> Changed;
    public int Selected { get; private set; }
    readonly List<Chip> _chips = new();

    /// <summary>Pastilles indépendantes : chacune s'allume et s'éteint seule.</summary>
    public static ChipBar Multi(string[] options, Func<int, bool> isOn, Action<int, bool> toggled)
    {
        var bar = new ChipBar(options) { _toggled = toggled };
        for (int i = 0; i < options.Length; i++) bar._chips[i].Active = isOn(i);
        return bar;
    }
    Action<int, bool> _toggled;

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
        if (_toggled != null) { var c = _chips[index]; c.Active = !c.Active; _toggled(index, c.Active); return; }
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
            if (_active) Theme.FillRound(g, Theme.Alpha(Theme.Win, 46), r, 15);
            else Theme.FillRound(g, _hover ? Theme.SurfaceHi : Theme.Surface, r, 15);
            if (_active) using (var p = Theme.Round(r, 15)) using (var pen = new Pen(Theme.Win, 1.2f)) g.DrawPath(pen, p);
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
    public int IconRank { get; set; }
    public const int TileH = 96;

    public StatTile(string label)
    {
        Label = label;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Height = TileH;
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
        Theme.FillRound(g, ValueColor == Theme.Text ? Theme.Muted : ValueColor, new RectangleF(18, 19, 6, 6), 3);
        TextRenderer.DrawText(g, Label, Theme.SmallBold, new Rectangle(30, 12, Width - 40, 20), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        int vx = 16;
        var icon = AgentIcons.Get(IconAgent);
        if (icon != null)
        {
            var ir = new Rectangle(18, 38, 34, 34);
            using (var clip = Theme.Round(ir, 10)) { g.SetClip(clip); g.DrawImage(icon, ir); g.ResetClip(); }
            vx = 58;
        }
        if (RankIcons.Get(IconRank, 40) is { } rank)
        {
            g.DrawImage(rank, 15, 35, 40, 40);
            vx = 58;
        }
        // une valeur trop longue pour la tuile (« Ascendant 3 ») passe en plus petit au lieu d'être coupée
        var font = TextRenderer.MeasureText(g, Value, Theme.Big).Width > Width - vx - 8 ? Theme.Title : Theme.Big;
        TextRenderer.DrawText(g, Value, font, new Rectangle(vx, 34, Width - vx - 8, 42), ValueColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, Sub, Theme.Small, new Rectangle(18, 76, Width - 26, 18), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Tes derniers résultats en pastilles, du plus ancien au plus récent.</summary>
public sealed class FormStrip : Control
{
    List<bool?> _results = new();
    public FormStrip()
    {
        Dock = DockStyle.Top; Height = 38;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    /// <summary>true = victoire, false = défaite, null = égalité.</summary>
    public void Set(List<bool?> results) { _results = results; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        if (_results.Count == 0) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const TextFormatFlags C = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;
        int x = 4, cy = Height / 2;
        for (int i = 0; i < _results.Count; i++)
        {
            var c = _results[i] switch { true => Theme.Win, false => Theme.Loss, _ => Theme.Muted };
            var r = new Rectangle(x, cy - 12, 24, 24);
            Theme.FillRound(g, c, r, 12);
            TextRenderer.DrawText(g, _results[i] switch { true => "V", false => "D", _ => "N" }, Theme.SmallBold, r, Theme.Bg, C);
            x += 30;
        }
        TextRenderer.DrawText(g, "la plus récente à droite", Theme.Small, new Rectangle(x + 6, 0, 200, Height), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Conseil d'agent à droite du titre de Partie en cours : icône et phrase.</summary>
public sealed class AgentTip : Control
{
    string _agent;
    public AgentTip()
    {
        Dock = DockStyle.Right; Visible = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Set(string agent, string text) { _agent = agent; Text = text; Width = TextRenderer.MeasureText(text, Theme.Body).Width + 72; Visible = true; Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, 40), 12);
        int x = 16;
        if (AgentIcons.Get(_agent) is { } icon) { g.DrawImage(icon, 12, 5, 30, 30); x = 52; }
        TextRenderer.DrawText(g, Text, Theme.Body, new Rectangle(x, 0, Width - x - 12, 40), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Choix d'une couleur : une pastille par couleur, un anneau autour de celle choisie.</summary>
public sealed class Swatches : Control
{
    readonly Color[] _colors;
    int _selected;
    public event Action<int> Changed;

    public Swatches(Color[] colors, int selected)
    {
        _colors = colors; _selected = Math.Clamp(selected, 0, colors.Length - 1); Cursor = Cursors.Hand;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Size = new Size(colors.Length * 36, 34);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        int i = Math.Clamp(e.X / 36, 0, _colors.Length - 1);
        if (i == _selected) return;
        _selected = i; Invalidate(); Changed?.Invoke(i);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        Backdrop.Fill(g, this);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        for (int i = 0; i < _colors.Length; i++)
        {
            Theme.FillRound(g, _colors[i], new RectangleF(i * 36 + 8, 7, 20, 20), 10);
            if (i == _selected) using (var pen = new Pen(Theme.Text, 2f)) g.DrawEllipse(pen, i * 36 + 4, 3, 28, 28);
        }
    }
}

/// <summary>Bouton arrondi : vert pour l'action principale, gris sinon.</summary>
public sealed class VButton : Control
{
    bool _hover;
    /// <summary>Bouton secondaire (gris) au lieu de vert.</summary>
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
        var c = !Enabled ? Theme.Border : Secondary ? (_hover ? Theme.Border2 : Theme.Hover2) : _hover ? Color.FromArgb(110, 232, 203) : Theme.Win;
        Theme.FillRound(g, c, new RectangleF(0, 0, Width - 1, Height - 1), 16);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? Theme.Muted : Secondary ? Color.White : Theme.Bg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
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
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p is SettingRow or GoalCard) { g.Clear(Theme.Surface); return; }     // bouton ou pastille posé sur une ligne de Réglages
        var f = Host;
        if (f == null || f.IsDisposed || c.FindForm() != f || !c.IsHandleCreated) { g.Clear(Theme.Bg); return; }
        var bmp = For(f.ClientSize);
        if (bmp == null) { g.Clear(Theme.Bg); return; }
        var o = f.PointToClient(c.PointToScreen(Point.Empty));
        g.DrawImageUnscaled(bmp, -o.X, -o.Y);
    }

    /// <summary>Oublie le décor : il sera redessiné (changement de couleur).</summary>
    public static void Reset() { _bmp?.Dispose(); _bmp = null; }

    public static Bitmap For(Size s)
    {
        if (s.Width <= 0 || s.Height <= 0) return null;
        if (_bmp != null && _bmp.Size == s) return _bmp;
        var old = _bmp;
        _bmp = Render(s);
        old?.Dispose();
        return _bmp;
    }

    static Bitmap Render(Size s)
    {
        int w = s.Width, h = s.Height;
        var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // 1. dégradé : bleu nuit un peu plus clair en haut
        using (var lg = new LinearGradientBrush(new Rectangle(0, 0, w, h + 1), Theme.Mix(Theme.Bg, Color.FromArgb(40, 62, 82), 0.45f), Theme.Bg, 90f))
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
            using var pg = new PathGradientBrush(path) { CenterColor = Color.FromArgb(34, Theme.Accent), SurroundColors = new[] { Color.FromArgb(0, Theme.Accent) } };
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
        using (var pen = new Pen(Color.FromArgb(22, Theme.Accent), 2f))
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
        using (var pen = new Pen(Color.FromArgb(24, Theme.Accent), 2f))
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
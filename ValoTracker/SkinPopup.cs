namespace ValoTracker;

/// <summary>
/// Skins d'un joueur : une image par arme, avec son nom et celui du skin.
/// Aperçu au survol de la colonne Skins, ou panneau épinglé par un clic : il reste ouvert, se déplace et se ferme avec ✕ ou Échap.
/// </summary>
public sealed class SkinPopup : Form
{
    const int Cols = 5, CellW = 158, CellH = 92, Pad = 12, Gap = 6, HeadH = 34, HintH = 20;
    readonly bool _pinned;
    List<SkinInfo> _skins = new();
    string _player = "";
    Point _grab;
    bool _placed, _hoverClose;

    /// <summary>Déjà ces skins à l'écran ? (la liste est refaite à chaque actualisation, pas son contenu)</summary>
    public bool Shows(string player, List<SkinInfo> skins) => player == _player && skins.SequenceEqual(_skins);

    public SkinPopup(bool pinned)
    {
        _pinned = pinned; KeyPreview = true;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; BackColor = Theme.Surface; DoubleBuffered = true;
        WebImages.Updated += OnImages;
    }

    // L'aperçu ne prend ni le focus ni la souris : la liste dessous continue de suivre le pointeur
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80; if (!_pinned) p.ExStyle |= 0x08000000 | 0x20; return p; }   // TOOLWINDOW ; aperçu : NOACTIVATE | TRANSPARENT
    }

    void OnImages()
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { if (Visible) Invalidate(); }); }
        catch (InvalidOperationException) { /* fenêtre en cours de fermeture */ }
    }

    public void ShowFor(Form owner, string player, List<SkinInfo> skins, Point cursor)
    {
        if (Visible && Shows(player, skins)) return;
        _skins = skins; _player = player;
        int cols = Math.Min(Cols, skins.Count), rows = (skins.Count + cols - 1) / cols;
        var size = new Size(Pad * 2 + cols * (CellW + Gap) - Gap, Top0 + rows * (CellH + Gap) - Gap + (_pinned ? Pad : HintH + Pad / 2));
        var area = Screen.FromPoint(cursor).WorkingArea;
        // À gauche du pointeur pour laisser les vignettes visibles, sans sortir de l'écran
        int x = cursor.X - size.Width - 24;
        if (x < area.Left) x = Math.Min(cursor.X + 24, area.Right - size.Width);
        int y = Math.Clamp(cursor.Y - size.Height / 2, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        // Panneau épinglé : il garde l'endroit où on l'a mis, sans sortir de l'écran
        if (_placed)
        {
            area = Screen.FromPoint(Location).WorkingArea;
            x = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - size.Width));
            y = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        }
        else if (_pinned) _placed = true;
        Bounds = new Rectangle(new Point(x, y), size);
        if (!Visible) Show(owner); else Invalidate();
    }

    int Top0 => _pinned ? Pad / 2 + HeadH : Pad;
    Rectangle CloseBox => new(Width - Pad - 26, 7, 26, 26);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (CloseBox.Contains(e.Location)) { Hide(); return; }
        _grab = e.Location;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && Capture) { Location = new Point(Left + e.X - _grab.X, Top + e.Y - _grab.Y); return; }
        SetHover(CloseBox.Contains(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); SetHover(false); }

    void SetHover(bool on)
    {
        if (on == _hoverClose) return;
        _hoverClose = on; Cursor = on ? Cursors.Hand : Cursors.Default; Invalidate(CloseBox);
    }

    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode == Keys.Escape) Hide(); }

    // Alt+F4 ferme seulement le panneau, qui peut être rouvert
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        const TextFormatFlags F = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        const TextFormatFlags Left = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (_pinned)
        {
            TextRenderer.DrawText(g, _player, Theme.BodyBold, new Rectangle(Pad, 4, CloseBox.X - Pad * 2, 32), Theme.Text, Left);
            if (_hoverClose) Theme.FillRound(g, Theme.SurfaceHi, CloseBox, 6);
            var c = CloseBox; c.Inflate(-8, -8);
            using var pen = new Pen(_hoverClose ? Theme.Text : Theme.Muted, 1.8f);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.DrawLine(pen, c.Left, c.Top, c.Right, c.Bottom); g.DrawLine(pen, c.Right, c.Top, c.Left, c.Bottom);
        }
        else TextRenderer.DrawText(g, "Clique pour garder ouvert", Theme.Small, new Rectangle(Pad, Height - HintH - 4, Width - Pad * 2, HintH), Theme.Muted, Left);
        for (int i = 0; i < _skins.Count; i++)
        {
            var s = _skins[i];
            var r = new Rectangle(Pad + i % Cols * (CellW + Gap), Top0 + i / Cols * (CellH + Gap), CellW, CellH);
            var tier = s.TierColor.IsEmpty ? Theme.Border : s.TierColor;
            Theme.FillRound(g, Theme.SurfaceHi, r, 8);
            var img = WebImages.Get(s.Icon, CellW - 24, 42);
            if (img != null) g.DrawImage(img, r.X + 12, r.Y + 7);
            TextRenderer.DrawText(g, s.Weapon, Theme.Small, new Rectangle(r.X + 4, r.Y + 50, r.Width - 8, 16), Theme.Muted, F);
            TextRenderer.DrawText(g, s.Name, Theme.SmallBold, new Rectangle(r.X + 4, r.Y + 66, r.Width - 8, 18), Theme.Text, F);
            Theme.FillRound(g, tier, new RectangleF(r.X + 40, r.Bottom - 5, r.Width - 80, 3), 1.5f);
        }
        using var border = new Pen(Theme.Border2);
        g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
    }

    protected override void Dispose(bool disposing) { if (disposing) WebImages.Updated -= OnImages; base.Dispose(disposing); }
}

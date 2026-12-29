namespace ValoTracker;

/// <summary>Panneau au survol de la colonne Skins : une image par arme, avec son nom et celui du skin.</summary>
public sealed class SkinPopup : Form
{
    const int Cols = 5, CellW = 158, CellH = 92, Pad = 12, Gap = 6;
    List<SkinInfo> _skins = new();

    public SkinPopup()
    {
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None; BackColor = Theme.Surface; DoubleBuffered = true;
        WebImages.Updated += OnImages;
    }

    // Ne prend ni le focus ni la souris : la liste dessous continue de suivre le pointeur
    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80 | 0x20; return p; }   // NOACTIVATE | TOOLWINDOW | TRANSPARENT
    }

    void OnImages()
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { if (Visible) Invalidate(); }); }
        catch (InvalidOperationException) { /* fenêtre en cours de fermeture */ }
    }

    public void ShowFor(Form owner, List<SkinInfo> skins, Point cursor)
    {
        if (Visible && ReferenceEquals(skins, _skins)) return;
        _skins = skins;
        int cols = Math.Min(Cols, skins.Count), rows = (skins.Count + cols - 1) / cols;
        var size = new Size(Pad * 2 + cols * (CellW + Gap) - Gap, Pad * 2 + rows * (CellH + Gap) - Gap);
        var area = Screen.FromPoint(cursor).WorkingArea;
        // À gauche du pointeur pour laisser les vignettes visibles, sans sortir de l'écran
        int x = cursor.X - size.Width - 24;
        if (x < area.Left) x = Math.Min(cursor.X + 24, area.Right - size.Width);
        int y = Math.Clamp(cursor.Y - size.Height / 2, area.Top, Math.Max(area.Top, area.Bottom - size.Height));
        Bounds = new Rectangle(new Point(x, y), size);
        if (!Visible) Show(owner); else Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        const TextFormatFlags F = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        for (int i = 0; i < _skins.Count; i++)
        {
            var s = _skins[i];
            var r = new Rectangle(Pad + i % Cols * (CellW + Gap), Pad + i / Cols * (CellH + Gap), CellW, CellH);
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

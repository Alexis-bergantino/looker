using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>
/// Petite carte en bas à droite de l'écran, qui se ferme seule ou au clic.
/// Elle ne prend jamais le clavier ni la souris au jeu, et une seule est affichée à la fois.
/// </summary>
public abstract class CornerCard : Form
{
    static CornerCard _current;
    readonly System.Windows.Forms.Timer _close = new();

    protected CornerCard(string title, int seconds)
    {
        Text = title;
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Theme.Bg;
        StartPosition = FormStartPosition.Manual;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Click += (_, _) => Close();
        _close.Interval = seconds * 1000;
        _close.Tick += (_, _) => Close();
        AgentIcons.Updated += Arrived;
        WebImages.Updated += Arrived;
    }

    /// <summary>Une image vient d'être téléchargée (depuis un autre fil).</summary>
    void Arrived()
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(Invalidate); }
        catch (InvalidOperationException) { /* carte fermée entre-temps */ }
    }

    protected void ShowInCorner(Size size)
    {
        CloseCurrent();
        _current = this;
        Size = size;
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - Width - 18, wa.Bottom - Height - 18);
        _close.Start();
        Show();
    }

    /// <summary>Retire la carte affichée, par exemple quand une partie commence.</summary>
    public static void CloseCurrent() => _current?.Close();

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            const int ToolWindow = 0x80, NoActivate = 0x08000000;   // hors d'Alt+Tab, et un clic ne sort pas du jeu
            var cp = base.CreateParams;
            cp.ExStyle |= ToolWindow | NoActivate;
            return cp;
        }
    }

    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(this); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        Draw(g);
    }

    protected abstract void Draw(Graphics g);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _close.Dispose();
            AgentIcons.Updated -= Arrived;
            WebImages.Updated -= Arrived;
            if (_current == this) _current = null;
        }
        base.Dispose(disposing);
    }
}

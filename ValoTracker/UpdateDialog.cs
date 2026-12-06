using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace ValoTracker;

/// <summary>
/// Fenêtre « Nouvelle version », dans le style de l'installateur : une carte par version,
/// chaque ajout avec un badge NOUVEAU / CORRECTIF, apparition animée, puis Mettre à jour / Plus tard.
/// </summary>
public sealed class UpdateDialog : Form
{
    public bool UpdateNow { get; private set; }

    static readonly Color New = Color.FromArgb(61, 217, 179), Fix = Color.FromArgb(255, 184, 77), Info = Color.FromArgb(139, 151, 163);
    readonly Updater.Result _r;
    readonly Stopwatch _clock = Stopwatch.StartNew();
    readonly System.Windows.Forms.Timer _anim = new() { Interval = 16 };
    readonly ChangesView _view;

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);

    public UpdateDialog(Updater.Result r, Icon icon)
    {
        _r = r;
        Text = "Mise à jour de Looker";
        FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.CenterParent;
        Size = new Size(640, 600); BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body; Icon = icon;
        ShowInTaskbar = false;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left && e.Y < 120) { ReleaseCapture(); SendMessage(Handle, 0xA1, 2, 0); } };

        var sections = (r.Changes ?? new()).Select(c => (c.version, items: Updater.ParseNotes(c.notes))).ToList();
        _view = new ChangesView(sections, () => _clock.Elapsed.TotalSeconds) { Location = new Point(28, 132), Size = new Size(Width - 56, Height - 132 - 84) };
        Controls.Add(_view);

        var now = new VButton("Mettre à jour maintenant") { Size = new Size(230, 40) };
        now.Location = new Point(Width - 28 - now.Width, Height - 64);
        now.Click += (_, _) => { UpdateNow = true; Close(); };
        var later = new VButton("Plus tard") { Secondary = true, Size = new Size(120, 40) };
        later.Location = new Point(now.Left - 10 - later.Width, now.Top);
        later.Click += (_, _) => Close();
        var web = new VButton("Voir sur GitHub") { Secondary = true, Size = new Size(150, 40), Location = new Point(28, now.Top) };
        web.Click += (_, _) => Updater.OpenReleasesPage();
        Controls.AddRange(new Control[] { now, later, web });

        _anim.Tick += (_, _) => { Invalidate(new Rectangle(0, 0, Width, 130)); _view.Invalidate(); if (_clock.Elapsed.TotalSeconds > 4) _anim.Interval = 50; };
        _anim.Start();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.RoundCorners(this); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias; g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        double t = _clock.Elapsed.TotalSeconds;
        var k = 1 - Math.Pow(1 - Math.Clamp(t / 0.45, 0, 1), 3);

        // En-tête : logo avec halo qui respire, titre, chips de version
        float pulse = (float)(0.5 + 0.5 * Math.Sin(t * 3));
        using (var halo = new SolidBrush(Color.FromArgb((int)(30 + 30 * pulse), Theme.Red))) g.FillEllipse(halo, 22 - pulse * 3, 22 - pulse * 3, 64 + pulse * 6, 64 + pulse * 6);
        if (Brand.Logo != null) g.DrawImage(Brand.Logo, 30, 30, 48, 48);
        int dy = (int)(10 * (1 - k));
        TextRenderer.DrawText(g, "NOUVELLE VERSION", Theme.SmallBold, new Point(96, 28 + dy), Theme.Red);
        TextRenderer.DrawText(g, $"Looker {_r.Latest}", Theme.Big, new Point(94, 44 + dy), Theme.Text);

        // Chips « ta version → nouvelle »
        int x = 98, y = 92;
        x += Chip(g, Updater.Current.ToString(), Theme.Muted, x, y) + 8;
        using (var arrow = new Pen(Theme.Red, 2f) { EndCap = LineCap.ArrowAnchor }) g.DrawLine(arrow, x, y + 11, x + 18 + 4 * pulse, y + 11);
        x += 30;
        Chip(g, _r.Latest.ToString(), New, x, y);

        // Bouton fermer
        var close = new Rectangle(Width - 46, 16, 30, 30);
        var mouse = PointToClient(MousePosition);
        if (close.Contains(mouse)) Theme.FillRound(g, Theme.Surface, close, 15);
        using (var pen = new Pen(Theme.Muted, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(pen, close.X + 10, close.Y + 10, close.Right - 10, close.Bottom - 10);
            g.DrawLine(pen, close.Right - 10, close.Y + 10, close.X + 10, close.Bottom - 10);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (new Rectangle(Width - 46, 16, 30, 30).Contains(e.Location)) Close();
    }

    static int Chip(Graphics g, string text, Color c, int x, int y)
    {
        var w = TextRenderer.MeasureText(text, Theme.SmallBold).Width + 14;
        Theme.FillRound(g, Color.FromArgb(45, c), new RectangleF(x, y, w, 22), 11);
        TextRenderer.DrawText(g, text, Theme.SmallBold, new Rectangle(x, y, w, 22), c, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return w;
    }

    protected override void Dispose(bool disposing) { if (disposing) _anim.Dispose(); base.Dispose(disposing); }

    /// <summary>Liste défilante des versions, dessinée à la main.</summary>
    sealed class ChangesView : Panel
    {
        readonly List<(Version version, List<(string kind, string text)> items)> _sections;
        readonly Func<double> _time;
        const int CardPad = 18, ItemH = 44, HeadH = 46, Gap = 14;

        public ChangesView(List<(Version, List<(string, string)>)> sections, Func<double> time)
        {
            _sections = sections; _time = time;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg; AutoScroll = true;
            int h = _sections.Sum(s => HeadH + Math.Max(1, s.Item2.Count) * ItemH + CardPad + Gap);
            AutoScrollMinSize = new Size(0, h);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.SetWindowTheme(Handle, "DarkMode_Explorer", null); }
        protected override void OnScroll(ScrollEventArgs se) { base.OnScroll(se); Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            double t = _time();
            int y = AutoScrollPosition.Y, w = ClientSize.Width - 2, index = 0;
            for (int s = 0; s < _sections.Count; s++)
            {
                var (version, items) = _sections[s];
                int h = HeadH + Math.Max(1, items.Count) * ItemH + CardPad;
                double k = 1 - Math.Pow(1 - Math.Clamp((t - 0.15 - s * 0.12) / 0.4, 0, 1), 3);
                int slide = (int)(16 * (1 - k));
                if (y + h > 0 && y < Height && k > 0)
                {
                    var card = new RectangleF(0, y + slide, w, h);
                    Theme.FillRound(g, Theme.Surface, card, 16);
                    Theme.FillRound(g, s == 0 ? Theme.Red : Theme.Border, new RectangleF(0, y + slide + 16, 4, h - 32), 2);
                    TextRenderer.DrawText(g, $"Version {version}", Theme.Section, new Point(CardPad, y + slide + 14), Theme.Text);
                    if (s == 0) Chip(g, "DERNIÈRE", Theme.Red, CardPad + TextRenderer.MeasureText($"Version {version}", Theme.Section).Width + 10, y + slide + 12);
                }
                int iy = y + HeadH;
                if (items.Count == 0 && k > 0)
                    TextRenderer.DrawText(g, "Pas de détail pour cette version.", Theme.Body, new Point(CardPad, iy + slide + 6), Theme.Muted);
                foreach (var (kind, text) in items)
                {
                    double ki = 1 - Math.Pow(1 - Math.Clamp((t - 0.3 - index * 0.05) / 0.35, 0, 1), 3);
                    index++;
                    if (iy + ItemH > 0 && iy < Height && ki > 0)
                    {
                        int ix = CardPad + (int)(14 * (1 - ki));
                        var (label, color) = kind switch { "new" => ("NOUVEAU", New), "fix" => ("CORRECTIF", Fix), _ => ("INFO", Info) };
                        int bw = TextRenderer.MeasureText(label, Theme.SmallBold).Width + 12;
                        Theme.FillRound(g, Color.FromArgb((int)(45 * ki), color), new RectangleF(ix, iy + 6 + slide, bw, 20), 10);
                        TextRenderer.DrawText(g, label, Theme.SmallBold, new Rectangle(ix, iy + 6 + slide, bw, 20), Mix(Theme.Surface, color, ki), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                        TextRenderer.DrawText(g, text, Theme.Body, new Rectangle(ix + 108, iy + slide + 5, w - ix - 120, ItemH - 6), Mix(Theme.Surface, Theme.Text, ki),
                            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                    }
                    iy += ItemH;
                }
                y += h + Gap;
            }
        }

        static Color Mix(Color a, Color b, double k) => Color.FromArgb((int)(a.R + (b.R - a.R) * k), (int)(a.G + (b.G - a.G) * k), (int)(a.B + (b.B - a.B) * k));
    }
}

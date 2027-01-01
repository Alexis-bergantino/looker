using System.Drawing.Drawing2D;

namespace ValoTracker;

/// <summary>Plan d'une carte avec les endroits où tu meurs et où tu fais tes kills.</summary>
public sealed class MapWindow : Form
{
    readonly List<(Fight fight, bool? attack)> _fights = new();
    readonly MapLayout _plan;
    readonly string _me;
    readonly int _games;
    readonly PlanView _view = new();
    readonly ChipBar _what = new("Morts", "Kills", "Les deux"), _side = new("Tous les rounds", "Attaque", "Défense");
    readonly Label _summary = new() { Dock = DockStyle.Top, Height = 32, Font = Theme.Body, ForeColor = Theme.Muted, TextAlign = ContentAlignment.MiddleLeft };
    readonly CardList _zones = new(("Zone", 210), ("Part", 80)) { RowHeight = 44, Empty = "Rien à montrer ici." };

    public MapWindow(Store store, string me, string mapId, IEnumerable<MatchRecord> matches, Icon icon)
    {
        _me = me;
        store.MapLayouts.TryGetValue(mapId, out _plan);
        foreach (var m in matches)
        {
            if (m.Log is not { Rounds.Count: > 0 } log || log.Puuid != me) continue;
            _games++;
            var sides = log.Rounds.ToDictionary(r => r.N, r => r.Atk);
            _fights.AddRange(log.Fights.Where(f => f.X != null).Select(f => (f, sides.GetValueOrDefault(f.R))));
        }
        Text = "Où tu meurs · " + store.Map(mapId);
        ClientSize = new Size(1000, 720); MinimumSize = new Size(820, 560);
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body; Icon = icon;
        StartPosition = FormStartPosition.CenterParent; Padding = new Padding(20, 12, 20, 14);

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _what.Margin = new Padding(0, 0, 28, 0);
        bar.Controls.Add(_what); bar.Controls.Add(_side);
        _what.Changed += _ => Fill(); _side.Changed += _ => Fill();
        var right = new Panel { Dock = DockStyle.Right, Width = 320, BackColor = Theme.Bg, Padding = new Padding(14, 0, 0, 0) };
        right.Controls.Add(_zones);
        Controls.Add(_view); Controls.Add(right); Controls.Add(_summary); Controls.Add(bar);
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
        Shown += async (_, _) =>
        {
            try { var im = await WebImages.LoadAsync(_plan?.Image, 1024, 1024); if (IsDisposed) im?.Dispose(); else _view.Plan = im; }
            catch (Exception ex) { if (!IsDisposed) _summary.Text = "Plan indisponible : " + ex.Message; }
        };
        Fill();
    }

    void Fill()
    {
        var shown = _fights.Where(f => _what.Selected == 2 || f.fight.Kill == (_what.Selected == 1))
            .Where(f => _side.Selected == 0 || f.attack == (_side.Selected == 1)).Select(f => f.fight).ToList();
        int deaths = shown.Count(f => !f.Kill), kills = shown.Count - deaths;
        static string N(int n, string word) => $"{n} {word}{(n > 1 ? "s" : "")}";
        _summary.Text = _games == 0
            ? "Les positions se remplissent quand Valorant est ouvert, dans les menus."
            : (_what.Selected == 0 ? N(deaths, "mort") : _what.Selected == 1 ? N(kills, "kill") : $"{N(deaths, "mort")} et {N(kills, "kill")}") + $" sur {N(_games, "partie")}"
              + (_what.Selected == 0 ? "" : ". Un kill est placé là où tu étais.");
        if (_plan == null) { _zones.SetRows(new()); return; }
        _view.Dots = shown.Select(f => (_plan.Place(f.X.Value, f.Y.Value), f.Kill)).ToList();
        var rows = new List<CardRow> { CardRow.Heading("ZONES LES PLUS FRÉQUENTES", Theme.Muted) };
        rows.AddRange(shown.GroupBy(f => _plan.Zone(f.X.Value, f.Y.Value)).Where(z => z.Key != null).OrderByDescending(z => z.Count()).Take(10)
            .Select(z => new CardRow(new Cell { Text = z.Key, Bold = true }, new Cell { Text = $"{100.0 * z.Count() / shown.Count:0} %", Tooltip = $"{z.Count()} sur {shown.Count}" })));
        _zones.SetRows(rows.Count > 1 ? rows : new());
    }

    sealed class PlanView : Control
    {
        Image _plan;
        List<((float x, float y) at, bool kill)> _dots = new();
        public Image Plan { set { _plan?.Dispose(); _plan = value; Invalidate(); } }
        public List<((float x, float y) at, bool kill)> Dots { set { _dots = value; Invalidate(); } }

        public PlanView()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Dock = DockStyle.Fill;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            Theme.FillRound(g, Theme.Surface, new RectangleF(0, 0, Width - 1, Height - 1), 16);
            float side = Math.Min(Width, Height) - 16, x0 = (Width - side) / 2, y0 = (Height - side) / 2;
            if (_plan != null) g.DrawImage(_plan, x0, y0, side, side);
            // Une tache large et légère par point : les endroits fréquents ressortent tout seuls
            foreach (var (at, kill) in _dots)
            {
                var c = kill ? Theme.Win : Theme.Loss;
                float x = x0 + at.x * side, y = y0 + at.y * side;
                using (var halo = new SolidBrush(Theme.Alpha(c, 34))) g.FillEllipse(halo, x - 15, y - 15, 30, 30);
                using (var dot = new SolidBrush(Theme.Alpha(c, 220))) g.FillEllipse(dot, x - 3.5f, y - 3.5f, 7, 7);
            }
        }

        protected override void Dispose(bool disposing) { if (disposing) { _plan?.Dispose(); _plan = null; } base.Dispose(disposing); }
    }
}

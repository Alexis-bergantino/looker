using System.Drawing.Drawing2D;
using System.Globalization;

namespace ValoTracker;

/// <summary>
/// Petite carte qui apparaît en bas à droite quand Valorant se ferme :
/// victoires/défaites de la session, RR gagné ou perdu, meilleure partie. Se ferme seule après 45 s ou au clic.
/// </summary>
public sealed class SessionRecap : Form
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    readonly System.Windows.Forms.Timer _close = new() { Interval = 45000 };
    readonly int _wins, _losses, _rr, _count;
    readonly bool _hasRr;
    readonly string _best, _bestSub, _bestAgent, _duration;

    public static bool TryShow(Store store, string me, long sessionStartMs)
    {
        var matches = store.Matches.Values.Where(m => m.StartMs >= sessionStartMs - 60_000 && m.Find(me) != null).OrderBy(m => m.StartMs).ToList();
        if (matches.Count == 0) return false;
        new SessionRecap(store, me, matches, sessionStartMs).Show();
        return true;
    }

    SessionRecap(Store store, string me, List<MatchRecord> matches, long sessionStartMs)
    {
        _count = matches.Count;
        foreach (var m in matches)
        {
            if (m.WinningTeam == null) continue;
            if (m.Find(me).TeamId == m.WinningTeam) _wins++; else _losses++;
        }
        var rrPts = store.Rr.Where(p => matches.Any(m => m.MatchId == p.MatchId)).ToList();
        _hasRr = rrPts.Count > 0;
        _rr = rrPts.Sum(p => p.Shield && p.Earned < 0 ? 0 : p.Earned);   // défaite absorbée par le bouclier : 0 RR
        var best = matches.OrderByDescending(m => m.Find(me).Acs).First();
        var bp = best.Find(me);
        _bestAgent = bp.Agent;
        _best = $"{store.Agent(bp.Agent)} sur {store.Map(best.MapId)}";
        _bestSub = $"{bp.Kills} / {bp.Deaths} / {bp.Assists}  ·  ACS {bp.Acs:0}  ·  {(bp.TeamId == best.WinningTeam ? "victoire" : best.WinningTeam == null ? "nul" : "défaite")}";
        var span = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeMilliseconds(sessionStartMs);
        _duration = span.TotalHours >= 1 ? $"{(int)span.TotalHours} h {span.Minutes:00}" : $"{span.Minutes} min";

        Text = "Récap Looker";
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        BackColor = Theme.Bg;
        Size = new Size(400, 250);
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea;
        Location = new Point(wa.Right - Width - 18, wa.Bottom - Height - 18);
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Click += (_, _) => Close();
        _close.Tick += (_, _) => Close();
        _close.Start();
    }

    protected override bool ShowWithoutActivation => true; // ne vole pas le focus

    protected override void OnShown(EventArgs e) { base.OnShown(e); Theme.RoundCorners(this); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        if (Brand.Logo != null) g.DrawImage(Brand.Logo, 20, 18, 26, 26);
        TextRenderer.DrawText(g, "RÉCAP DE TA SESSION", Theme.Section, new Rectangle(54, 18, 260, 26), Theme.Text, TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, $"{_count} partie{(_count > 1 ? "s" : "")} · {_duration}", Theme.Small, new Rectangle(Width - 170, 18, 150, 26), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

        // Deux blocs : bilan et RR
        var b1 = new RectangleF(20, 58, 175, 78);
        var b2 = new RectangleF(205, 58, 175, 78);
        Theme.FillRound(g, Theme.Surface, b1, 14);
        Theme.FillRound(g, Theme.Surface, b2, 14);
        TextRenderer.DrawText(g, "BILAN", Theme.SmallBold, new Rectangle(34, 66, 150, 18), Theme.Muted, TextFormatFlags.Left);
        var wl = $"{_wins} V  ·  {_losses} D";
        TextRenderer.DrawText(g, wl, Theme.Big, new Rectangle(32, 84, 160, 44), _wins > _losses ? Theme.Win : _wins < _losses ? Theme.Loss : Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, "RR DE LA SESSION", Theme.SmallBold, new Rectangle(219, 66, 160, 18), Theme.Muted, TextFormatFlags.Left);
        var rr = !_hasRr ? "–" : $"{(_rr >= 0 ? "+" : "")}{_rr}";
        TextRenderer.DrawText(g, rr, Theme.Big, new Rectangle(217, 84, 160, 44), !_hasRr ? Theme.Muted : _rr >= 0 ? Theme.Win : Theme.Loss, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

        // Meilleure partie
        var b3 = new RectangleF(20, 146, 360, 82);
        Theme.FillRound(g, Theme.Surface, b3, 14);
        TextRenderer.DrawText(g, "MEILLEURE PARTIE", Theme.SmallBold, new Rectangle(34, 154, 200, 18), Theme.Muted, TextFormatFlags.Left);
        int tx = 34;
        var icon = AgentIcons.Get(_bestAgent);
        if (icon != null)
        {
            var ir = new Rectangle(34, 176, 40, 40);
            using (var clip = Theme.Round(ir, 12)) { g.SetClip(clip); g.DrawImage(icon, ir); g.ResetClip(); }
            tx = 84;
        }
        TextRenderer.DrawText(g, _best, Theme.BodyBold, new Rectangle(tx, 176, 380 - tx, 20), Theme.Text, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, _bestSub, Theme.Small, new Rectangle(tx, 198, 380 - tx, 18), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _close.Dispose();
        base.Dispose(disposing);
    }
}

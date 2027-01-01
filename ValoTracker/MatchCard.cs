using System.Globalization;

namespace ValoTracker;

/// <summary>
/// Carte montrée au retour dans les menus : bilan de la partie comparé à ta moyenne,
/// et alerte pause après deux défaites d'affilée. Chaque partie se coupe dans Réglages.
/// </summary>
public sealed class MatchCard : CornerCard
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    static readonly Color Amber = Color.FromArgb(255, 184, 77);

    const int UsualGames = 20;   // parties précédentes du même mode qui font ta moyenne
    const int Seconds = 20;

    sealed record Tile(string Label, string Value, Color Color, string Sub);

    readonly bool _recap;
    readonly Moments.Pause _pause;
    readonly string _title, _place, _agent, _line, _usualNote;
    readonly Color _titleColor;
    readonly List<Tile> _tiles = new();
    float _scale = 1;

    public static bool TryShow(Store store, string me, MatchRecord m)
    {
        var cfg = store.Config;
        if (me == null || m.Find(me) == null) return false;
        var pause = cfg.PauseAlert ? Moments.PauseAfter(store.Matches.Values.Where(x => Store.StandardQueue(x.Queue) && x.Find(me) != null), me, m) : null;
        if (!cfg.MatchRecap && pause == null) return false;
        var card = new MatchCard(store, me, m, cfg.MatchRecap, pause);
        card._scale = card.DeviceDpi / 96f;
        int height = 18 + 26 + 12 + (card._recap ? 86 + 10 + 56 : 0) + (pause != null ? (card._recap ? 10 : 0) + 84 : 0) + 20;
        card.ShowInCorner(new Size(card.S(400), card.S(height)));
        return true;
    }

    MatchCard(Store store, string me, MatchRecord m, bool recap, Moments.Pause pause) : base("Bilan Looker", Seconds)
    {
        _recap = recap;
        _pause = pause;
        var p = m.Find(me);
        bool draw = m.WinningTeam == null, won = p.TeamId == m.WinningTeam;
        m.RoundsWon.TryGetValue(p.TeamId ?? "", out var mine);
        var theirs = m.RoundsWon.Where(x => x.Key != p.TeamId).Select(x => x.Value).DefaultIfEmpty(0).Max();
        _title = $"{(draw ? "ÉGALITÉ" : won ? "VICTOIRE" : "DÉFAITE")}  {mine}-{theirs}";
        _titleColor = draw ? Theme.Text : won ? Theme.Win : Theme.Loss;
        _place = $"{store.Map(m.MapId)} · {Labels.Queue(m.Queue)}";
        _agent = p.Agent;
        _line = $"{store.Agent(p.Agent)}  ·  {p.Kills} / {p.Deaths} / {p.Assists}";

        var before = store.Matches.Values.Where(x => x.Queue == m.Queue && x.StartMs < m.StartMs && x.Find(me) != null)
            .OrderByDescending(x => x.StartMs).Take(UsualGames);
        var usual = new Totals(before, me);
        bool known = usual.Games >= Moments.MinGames;
        _usualNote = known ? $"Moyenne de tes {usual.Games} parties d'avant dans ce mode" : $"Moyenne dès {Moments.MinGames} parties dans ce mode";

        Tile Compare(string label, double value, double average, string format) => new(label, value.ToString(format, Fr),
            !known || Math.Abs(value - average) < average * 0.03 ? Theme.Text : value > average ? Theme.Win : Theme.Loss,
            known ? "moyenne " + average.ToString(format, Fr) : "pas encore de moyenne");

        if (m.Queue == "competitive")
        {
            var rr = store.Rr.Find(x => x.MatchId == m.MatchId);
            int gained = rr == null || rr.Shield && rr.Earned < 0 ? 0 : rr.Earned;   // défaite absorbée par le bouclier : 0 RR
            _tiles.Add(rr == null
                ? new Tile("RR", "–", Theme.Muted, "pas encore connu")
                : new Tile("RR", gained > 0 ? "+" + gained : gained.ToString(), gained > 0 ? Theme.Win : gained < 0 ? Theme.Loss : Theme.Text, $"{Labels.Tier(rr.Tier)} · {rr.Rr} RR"));
        }
        else _tiles.Add(Compare("HEADSHOTS", p.HsPct, usual.HsPct, "0' %'"));
        _tiles.Add(Compare("K/D", p.Deaths > 0 ? (double)p.Kills / p.Deaths : p.Kills, usual.Kd, "0.00"));
        _tiles.Add(Compare("ACS", p.Acs, usual.Acs, "0"));
    }

    // Les polices suivent l'échelle de Windows : les cadres aussi.
    int S(float v) => (int)Math.Round(v * _scale);
    Rectangle R(float x, float y, float w, float h) => new(S(x), S(y), S(w), S(h));

    const TextFormatFlags Line = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

    protected override void Draw(Graphics g)
    {
        if (Brand.Logo != null) g.DrawImage(Brand.Logo, R(20, 18, 26, 26));
        TextRenderer.DrawText(g, _title, Theme.Section, R(54, 18, 160, 26), _titleColor, Line);
        TextRenderer.DrawText(g, _place, Theme.Small, R(214, 18, 166, 26), Theme.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        int y = 56;
        if (_recap)
        {
            for (int i = 0; i < _tiles.Count; i++)
            {
                var t = _tiles[i];
                int x = 20 + i * 123;
                Theme.FillRound(g, Theme.Surface, R(x, y, 114, 86), S(14));
                TextRenderer.DrawText(g, t.Label, Theme.SmallBold, R(x + 9, y + 7, 100, 18), Theme.Muted, Line);
                TextRenderer.DrawText(g, t.Value, Theme.Big, R(x + 7, y + 24, 104, 38), t.Color, Line);
                TextRenderer.DrawText(g, t.Sub, Theme.Small, R(x + 9, y + 62, 104, 18), Theme.Muted, Line);
            }
            y += 96;
            Theme.FillRound(g, Theme.Surface, R(20, y, 360, 56), S(14));
            int tx = 32;
            if (AgentIcons.Get(_agent) is { } icon)
            {
                var ir = R(30, y + 9, 38, 38);
                using (var clip = Theme.Round(ir, S(11))) { g.SetClip(clip); g.DrawImage(icon, ir); g.ResetClip(); }
                tx = 78;
            }
            TextRenderer.DrawText(g, _line, Theme.BodyBold, R(tx, y + 8, 372 - tx, 21), Theme.Text, Line);
            TextRenderer.DrawText(g, _usualNote, Theme.Small, R(tx, y + 29, 372 - tx, 18), Theme.Muted, Line);
            y += 66;
        }
        if (_pause == null) return;
        Theme.FillRound(g, Theme.Mix(Theme.Surface, Amber, 0.10f), R(20, y, 360, 84), S(14));
        TextRenderer.DrawText(g, _pause.Title, Theme.BodyBold, R(32, y + 9, 340, 22), Amber, Line);
        TextRenderer.DrawText(g, _pause.Advice, Theme.Body, R(32, y + 33, 340, 44), Theme.Text, TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }
}

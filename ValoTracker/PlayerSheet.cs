using System.Globalization;

namespace ValoTracker;

/// <summary>Fiche d'un joueur : ses 20 dernières parties classiques, ses agents et ses cartes.</summary>
public sealed class PlayerSheet : Form
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    const int Depth = 20;

    readonly Tracker _t;
    readonly string _puuid;
    readonly CancellationTokenSource _cts = new();

    readonly Label _title = new() { Font = Theme.Title, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.MiddleLeft };
    readonly Label _hint = new() { Font = Theme.Body, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 28, TextAlign = ContentAlignment.MiddleLeft };
    readonly StatTile _tRank = new("Rang actuel"), _tGames = new("Parties"), _tWr = new("Win rate"), _tKd = new("K/D"), _tAcs = new("ACS moyen");
    readonly CardList _agents = new(("", 52), ("Agent", 120), ("Parties", 80), ("Win rate", 100), ("K/D", 60)) { RowHeight = 46 };
    readonly CardList _maps = new(("Carte", 150), ("Parties", 80), ("Win rate", 100), ("K/D", 60)) { RowHeight = 46 };
    readonly CardList _games = new(("", 56), ("Carte", 210), ("Résultat", 140), ("K / D / A", 130), ("ACS", 80));

    public PlayerSheet(Tracker t, string puuid, string name, Icon icon)
    {
        _t = t; _puuid = puuid;
        Text = "Fiche joueur · " + name;
        Width = 1060; Height = 860; MinimumSize = new Size(900, 640);
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body; Icon = icon;
        StartPosition = FormStartPosition.CenterParent;
        Padding = new Padding(22, 10, 22, 14);
        _title.Text = name;

        var tiles = new TileGrid(5, _tRank, _tGames, _tWr, _tKd, _tAcs);

        var split = new TableLayoutPanel { Dock = DockStyle.Top, Height = 250, ColumnCount = 2, BackColor = Theme.Bg };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        split.Controls.Add(Titled("Agents", _agents), 0, 0);
        split.Controls.Add(Titled("Cartes", _maps), 1, 0);

        var gamesBox = Titled("Dernières parties", _games);
        gamesBox.Dock = DockStyle.Fill;
        Controls.Add(gamesBox);
        Controls.Add(split);
        Controls.Add(tiles);
        Controls.Add(_hint);
        Controls.Add(_title);

        HandleCreated += (_, _) => Theme.DarkTitleBar(this);
        Shown += async (_, _) => await LoadAsync();
        FormClosed += (_, _) => _cts.Cancel();
        Fill();
    }

    static Control Titled(string title, Control body)
    {
        var p = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(0, 0, 10, 0) };
        body.Dock = DockStyle.Fill;
        p.Controls.Add(body);
        p.Controls.Add(new Label { Text = title.ToUpperInvariant(), Font = Theme.Section, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 34, TextAlign = ContentAlignment.BottomLeft });
        return p;
    }

    async Task LoadAsync()
    {
        try
        {
            _hint.Text = _t.Api.Connected ? "Chargement des dernières parties…" : "Valorant est fermé : affichage des parties déjà connues.";
            var rank = await _t.GetRankAsync(_puuid);
            if (IsDisposed) return;
            if (rank is { } rk) { _tRank.IconRank = rk.now; _tRank.Set(Labels.Tier(rk.now), (rk.rr >= 0 && rk.now > 2 ? $"{rk.rr} RR  ·  " : "") + "pic " + Labels.Tier(rk.peak), Theme.TierColor(rk.now)); }
            if (_t.Api.Connected)
            {
                await _t.LoadRecentGamesAsync(_puuid, _cts.Token, Depth);
                await Task.Run(_t.Store.SaveGames);   // gros fichier : écrit hors du thread de l'interface
            }
            if (IsDisposed) return;
            Fill();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!IsDisposed) { _hint.Text = "Impossible de tout charger : " + ex.Message; _hint.Visible = true; } }
    }

    void Fill()
    {
        var games = _t.Store.RecentGames(_puuid, Depth);
        var stats = games.Where(g => g.HasStats).ToList();
        // Ligne d'état seulement s'il y a quelque chose à signaler (pas de texte explicatif une fois chargé)
        _hint.Text = _t.Api.Connected ? "Aucune partie classique récente trouvée." : "Aucune partie connue. Lance Valorant pour charger sa fiche.";
        _hint.Visible = games.Count == 0;
        if (_tRank.Value == "–" && _puuid == _t.Me && _t.MyRank is { } mine)
        {
            _tRank.IconRank = mine.Tier;
            _tRank.Set(Labels.Tier(mine.Tier), Labels.RankDetail(mine, !_t.Api.Connected), Theme.TierColor(mine.Tier));
        }
        else if (_tRank.Value == "–") _tRank.Set("–", _t.Api.Connected ? "" : "Valorant fermé");

        int w = games.Count(g => g.Won), decided = games.Count(g => !g.Draw);
        double wr = decided > 0 ? 100.0 * w / decided : 0;
        int k = stats.Sum(g => g.K), d = stats.Sum(g => g.D);
        double kd = d > 0 ? (double)k / d : k;
        _tGames.Set(games.Count.ToString(), $"{w} victoires");
        _tWr.Set(decided > 0 ? $"{wr:0} %" : "–", "", decided > 0 ? WrColor(wr) : null);
        _tKd.Set(stats.Count > 0 ? kd.ToString("0.00", Fr) : "–", stats.Count > 0 ? $"{k} kills · {d} morts" : "");
        _tAcs.Set(stats.Count > 0 ? ((double)stats.Sum(g => g.Score) / Math.Max(1, stats.Sum(g => g.Rounds))).ToString("0") : "–", "score / round");

        _agents.SetRows(games.GroupBy(g => g.Agent).OrderByDescending(g => g.Count()).Select(g =>
        {
            var s = g.Where(x => x.HasStats).ToList();
            return new CardRow(
                new Cell { Icons = new() { (g.Key, _t.Store.Agent(g.Key), "") }, IconSize = 32 },
                new Cell { Text = _t.Store.Agent(g.Key), Bold = true },
                g.Count().ToString(),
                WrCell(g),
                s.Count > 0 ? Kd(s.Sum(x => x.K), s.Sum(x => x.D)) : "–");
        }).ToList());

        _maps.SetRows(games.Where(g => g.Map != null).GroupBy(g => g.Map).OrderByDescending(g => g.Count()).Select(g =>
        {
            var s = g.Where(x => x.HasStats).ToList();
            return new CardRow(
                new Cell { Text = _t.Store.Map(g.Key), Bold = true },
                g.Count().ToString(),
                WrCell(g),
                s.Count > 0 ? Kd(s.Sum(x => x.K), s.Sum(x => x.D)) : "–");
        }).ToList());

        _games.SetRows(games.Select(g =>
        {
            var res = g.Draw ? Theme.Muted : g.Won ? Theme.Win : Theme.Loss;
            var date = DateTimeOffset.FromUnixTimeMilliseconds(g.StartMs).LocalDateTime.ToString("ddd d MMM, HH:mm", Fr);
            return new CardRow(
                new Cell { Icons = new() { (g.Agent, _t.Store.Agent(g.Agent), "") }, IconSize = 36 },
                new Cell { Text = g.Map != null ? _t.Store.Map(g.Map) : "?", Sub = $"{Labels.Queue(g.Queue)}  ·  {date}", Bold = true },
                new Cell { Text = g.Draw ? "NUL" : g.Won ? "VICTOIRE" : "DÉFAITE", Sub = g.HasStats ? $"{g.MyRounds} - {g.TheirRounds}" : null, Pill = true, Color = res },
                g.HasStats ? new Cell { Text = $"{g.K} / {g.D} / {g.A}", Sub = "K/D " + Kd(g.K, g.D) } : "–",
                g.HasStats ? ((double)g.Score / Math.Max(1, g.Rounds)).ToString("0") : "–")
            { Accent = res };
        }).ToList());
    }

    static Cell WrCell(IEnumerable<AgentGame> games)
    {
        var decided = games.Where(g => !g.Draw).ToList();
        if (decided.Count == 0) return "–";
        int w = decided.Count(g => g.Won);
        return new Cell { Text = $"{100.0 * w / decided.Count:0} %", Pill = true, Color = WrColor(100.0 * w / decided.Count) };
    }

    static string Kd(int k, int d) => (d > 0 ? (double)k / d : k).ToString("0.00", Fr);
    static Color WrColor(double wr) => wr >= 55 ? Theme.Win : wr <= 45 ? Theme.Loss : Theme.Text;
}

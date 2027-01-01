namespace ValoTracker;

/// <summary>Forme, objectifs de la semaine, battle pass, économie, semaine, boutique, et vues d'une partie.</summary>
public sealed partial class MainForm
{
    static StatTile[] Tiles(params string[] labels) => labels.Select(l => new StatTile(l)).ToArray();
    static string Signed(double v, string format, string unit = "") => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString(format, Fr) + unit;

    // ---------- Ta forme ----------

    const int FormGames = 40, FormRecent = 10;
    readonly StatTile[] _fTiles = Tiles("K/D", "ACS", "Headshots");
    readonly ChipBar _formStat = new("K/D", "ACS", "Headshots") { Margin = new Padding(0, 0, 28, 0) }, _formModes = new("Tous les modes", "Compétition");
    readonly FormChart _formChart = new();

    static readonly (Func<Totals, double> value, string format, string unit)[] FormStats =
        { (t => t.Kd, "0.00", ""), (t => t.Acs, "0", ""), (t => t.HsPct, "0", " %") };

    Panel FormPage()
    {
        _formStat.Changed += _ => RefreshForm();
        _formModes.Changed += _ => RefreshForm();
        var bar = Bar(_formStat);
        bar.Controls.Add(_formModes);
        return Stack(new TileGrid(3, _fTiles), bar, _formChart);
    }

    void RefreshForm()
    {
        var me = _t.Me;
        var games = MyMatches(_formModes.Selected == 1 ? "competitive" : null).Where(m => Store.StandardQueue(m.Queue)).Take(FormGames).ToList();
        var recent = new Totals(games.Take(FormRecent), me);
        var before = new Totals(games.Skip(FormRecent), me);
        for (int i = 0; i < FormStats.Length; i++)
        {
            var (value, format, unit) = FormStats[i];
            string F(double v) => v.ToString(format, Fr) + unit;
            if (recent.Games == 0) { _fTiles[i].Set("–"); continue; }
            double now = value(recent), old = value(before);
            bool compare = before.Games >= Moments.MinGames, same = Math.Abs(now - old) < old * 0.03;
            _fTiles[i].Set(F(now), compare ? $"{Plural(recent.Games, "dernière partie").Replace("dernière parties", "dernières parties")} · {F(old)} avant" : $"sur {Plural(recent.Games, "partie")}",
                !compare || same ? null : now > old ? Theme.Win : Theme.Loss);
        }
        var stat = FormStats[_formStat.Selected];
        _formChart.Set(Enumerable.Reverse(games).Select(m => new FormChart.Point(stat.value(new Totals(new[] { m }, me)),
            $"{_t.Store.Map(m.MapId)} · {m.Start.ToString("d MMM, HH:mm", Fr)}", m.WinningTeam == null ? null : m.Find(me).TeamId == m.WinningTeam)).ToList(), stat.format, stat.unit);
    }

    // ---------- Objectifs de la semaine ----------

    readonly Dictionary<string, (GoalCard card, VButton add, VButton down, VButton up, VButton remove)> _goals = new();

    Panel GoalsPage()
    {
        foreach (var k in PersonalGoals.All)
        {
            var add = new VButton("Ajouter") { Secondary = true };
            var down = new VButton("–") { Secondary = true }; var up = new VButton("+") { Secondary = true };
            var remove = new VButton("Retirer") { Secondary = true };
            _goals[k.Id] = (new GoalCard(add, down, up, remove), add, down, up, remove);
            void Set(double? target)
            {
                if (target is { } t) _t.Store.Config.WeekGoals[k.Id] = Math.Round(Math.Clamp(t, k.Min, k.Max), 2); else _t.Store.Config.WeekGoals.Remove(k.Id);
                _t.Store.SaveConfig();
                RefreshGoals();
            }
            add.Click += (_, _) => Set(PersonalGoals.Suggest(k, new Totals(StandardGames().Take(20), _t.Me)));
            down.Click += (_, _) => Set(_t.Store.Config.WeekGoals.GetValueOrDefault(k.Id) - k.Step);
            up.Click += (_, _) => Set(_t.Store.Config.WeekGoals.GetValueOrDefault(k.Id) + k.Step);
            remove.Click += (_, _) => Set(null);
        }
        var cards = _goals.Values.Select(g => (Control)g.card).ToArray();
        var scroll = new ScrollPage();
        StackIn(scroll, cards.Prepend(Hint("Du lundi au dimanche, tous modes classiques confondus.")).ToArray());
        scroll.AutoScrollMinSize = new Size(0, 36 + cards.Sum(c => c.Height));
        return scroll;
    }

    List<MatchRecord> StandardGames() => MyMatches().Where(m => Store.StandardQueue(m.Queue)).ToList();

    void RefreshGoals()
    {
        var week = new Totals(Weeks.Matches(StandardGames(), DateTime.Now, 0), _t.Me);
        _t.Store.Config.WeekGoals ??= new();
        foreach (var k in PersonalGoals.All)
        {
            var (card, add, down, up, remove) = _goals[k.Id];
            bool on = _t.Store.Config.WeekGoals.TryGetValue(k.Id, out var target);
            add.Visible = !on; down.Visible = up.Visible = remove.Visible = on;
            if (!on) { card.Set(k.Name, "Pas d'objectif cette semaine."); continue; }
            string F(double v) => v.ToString(k.Format, Fr) + k.Unit;
            double now = k.Value(week);
            bool done = week.Games > 0 && Math.Round(now, 2) >= target;
            card.Set($"{k.Name} : {F(target)}", week.Games == 0 ? "Aucune partie cette semaine pour l'instant."
                : done ? $"{(k.Average ? "Au-dessus" : "Atteint")} : {F(now)}{(k.Average ? $" sur {Plural(week.Games, "partie")}" : "")}"
                : $"{F(now)} pour l'instant{(k.Average ? $", sur {Plural(week.Games, "partie")}" : $", encore {F(target - now)}")}", done ? Theme.Win : null);
            card.SetProgress(target > 0 && week.Games > 0 ? now / target : 0);
        }
    }

    // ---------- Battle pass ----------

    readonly GoalCard _passCard = new();
    readonly StatTile[] _passTiles = Tiles("Niveau", "XP restante", "Fin de l'acte", "Rythme à tenir");

    Panel PassPage() => Stack(_passCard, new TileGrid(4, _passTiles));

    void RefreshPass()
    {
        var p = _t.Store.Extras.Pass;
        if (p == null || p.Puuid != _t.Me || p.Levels == 0)
        {
            _passCard.Set("Battle pass", "Ton avancée s'affiche une fois Valorant ouvert.");
            foreach (var t in _passTiles) t.Set("–");
            return;
        }
        var now = DateTime.UtcNow;
        double days = p.DaysLeft(now);
        bool over = p.EndMs > 0 && days <= 0, finished = p.Left == 0;
        int? reach = finished || over ? null : p.Projected(now);
        _passCard.Set(p.Name, finished ? "Terminé, bravo." : over ? "Cet acte est fini : ouvre Valorant pour voir le nouveau."
            : reach == null ? "Encore trop tôt pour estimer où tu finiras."
            : reach >= p.Levels ? "À ton rythme depuis le début de l'acte, tu le finis à temps."
            : $"À ton rythme depuis le début de l'acte, tu t'arrêtes au niveau {reach}.", finished || reach >= p.Levels ? Theme.Win : null);
        _passCard.SetProgress(p.Total > 0 ? 1 - (double)p.Left / p.Total : 0);
        _passTiles[0].Set($"{Math.Min(p.Level, p.Levels)} / {p.Levels}", "au " + p.AtUtc.ToLocalTime().ToString("d MMM, HH:mm", Fr));
        _passTiles[1].Set(p.Left.ToString("N0", Fr), "sans compter l'épilogue");
        _passTiles[2].Set(p.EndMs == 0 ? "–" : over ? "Fini" : Plural((int)Math.Ceiling(days), "jour"), p.EndMs == 0 ? "" : "le " + DateTimeOffset.FromUnixTimeMilliseconds(p.EndMs).LocalDateTime.ToString("d MMMM", Fr));
        _passTiles[3].Set(finished || days <= 0 ? "–" : Math.Ceiling(p.Left / Math.Max(1, days)).ToString("N0", Fr), finished || days <= 0 ? "" : "XP par jour pour le finir");
    }

    // ---------- Économie ----------

    readonly CardList _eco = new(("Achat", 280), ("Rounds", 100), ("Win rate", 130), ("Bilan", 130), ("Ton K/D", 100))
    { Empty = "L'économie se remplit quand Valorant est ouvert, dans les menus. Compétition, non classé et Premier seulement." };

    void ShowEconomy(List<MatchRecord> games, string me)
    {
        var (mine, foes, n) = Economy.Compute(games, me);
        var rows = new List<CardRow>();
        void Section(string title, Economy.Tally[] all)
        {
            rows.Add(CardRow.Heading(title, Theme.Muted));
            for (int i = 0; i < all.Length; i++)
            {
                var t = all[i];
                double wr = t.Rounds > 0 ? 100.0 * t.Won / t.Rounds : 0;
                var color = t.Rounds < 10 ? Theme.Muted : wr >= 53 ? Theme.Win : wr <= 47 ? Theme.Loss : Theme.Text;
                rows.Add(new CardRow(
                    new Cell { Text = Economy.Names[i], Sub = Economy.Hints[i], Bold = true }, t.Rounds.ToString(),
                    t.Rounds > 0 ? new Cell { Text = $"{wr:0} %", Pill = true, Color = color } : "–",
                    t.Rounds > 0 ? $"{t.Won} G - {t.Rounds - t.Won} P" : "–", t.Rounds > 0 ? Kd(t.Kills, t.Deaths) : "–")
                { Accent = color == Theme.Text ? Theme.Muted : color });
            }
        }
        if (n > 0)
        {
            Section($"QUAND TON ÉQUIPE EST EN… ({Plural(n, "partie").ToUpper(Fr)})", mine);
            Section("QUAND LES ADVERSAIRES SONT EN…", foes);
        }
        _eco.SetRows(rows);
    }

    // ---------- Semaine ----------

    readonly ChipBar _weekPick = new("Cette semaine", "Semaine dernière");
    readonly StatTile[] _wWeek = Tiles("Parties", "RR", "Win rate", "K/D", "ACS", "Headshots", "Meilleur agent", "Meilleure carte");

    Panel WeekPage()
    {
        _weekPick.Changed += _ => RefreshStats();
        return Stack(Bar(_weekPick), new TileGrid(4, _wWeek));
    }

    void ShowWeek(List<MatchRecord> games, string me)
    {
        int ago = _weekPick.Selected;
        List<MatchRecord> list = Weeks.Matches(games, DateTime.Now, ago), old = Weeks.Matches(games, DateTime.Now, ago + 1);
        Totals now = new(list, me), before = new(old, me);
        foreach (var t in _wWeek) { t.IconAgent = null; t.Set("–"); }
        _wWeek[0].Set(now.Games.ToString(), $"{now.Wins} V - {now.Losses} D · {before.Games} la semaine d'avant");
        if (now.Games == 0) return;

        int? Rr(List<MatchRecord> ms)
        {
            var ids = ms.Select(m => m.MatchId).ToHashSet();
            var pts = _t.Store.Rr.Where(p => ids.Contains(p.MatchId)).ToList();
            return pts.Count == 0 ? null : pts.Sum(p => p.Shield && p.Earned < 0 ? 0 : p.Earned);
        }
        if (Rr(list) is { } rr) _wWeek[1].Set(Signed(rr, "0"), Rr(old) is { } r ? $"{Signed(r, "0")} la semaine d'avant" : "en compétition", rr > 0 ? Theme.Win : rr < 0 ? Theme.Loss : null);
        void Line(int i, Func<Totals, double> value, string format, string unit)
        {
            double a = value(now), b = value(before);
            bool same = a.ToString(format, Fr) == b.ToString(format, Fr);
            _wWeek[i].Set(a.ToString(format, Fr) + unit, before.Games == 0 ? "" : $"{b.ToString(format, Fr)}{unit} la semaine d'avant", before.Games == 0 || same ? null : a > b ? Theme.Win : Theme.Loss);
        }
        if (now.Decided > 0) Line(2, t => t.WinRate, "0", " %");
        Line(3, t => t.Kd, "0.00", ""); Line(4, t => t.Acs, "0", ""); Line(5, t => t.HsPct, "0", " %");

        // Le plus de victoires d'abord : 1 partie gagnée sur 1 ne fait pas un meilleur agent
        (string key, Totals s)? Best(Func<MatchRecord, string> by) => list.Where(m => by(m) != null).GroupBy(by).Select(g => ((string, Totals s)?)(g.Key, new Totals(g, me)))
            .Where(x => x.Value.s.Wins > 0).OrderByDescending(x => x.Value.s.Wins - x.Value.s.Losses).ThenByDescending(x => x.Value.s.Wins).FirstOrDefault();
        if (Best(m => m.Find(me).Agent) is { } a) { _wWeek[6].IconAgent = a.key; _wWeek[6].Set(_t.Store.Agent(a.key), $"{a.s.Wins} V - {a.s.Losses} D"); }
        if (Best(m => m.MapId) is { } c) _wWeek[7].Set(_t.Store.Map(c.key), $"{c.s.Wins} V - {c.s.Losses} D");
    }

    // ---------- Boutique ----------

    readonly Label _shopHint = Hint(""), _nightHint = Hint("");
    readonly ShopGrid _shopDay = new(), _shopNight = new();
    readonly TextBox _skinSearch = new() { Width = 280, PlaceholderText = "Chercher un skin à surveiller…", BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
    readonly CardList _wishes = new(("", 130), ("Skin", 340), ("", 200)) { RowHeight = 50, Empty = "Aucun skin surveillé. Cherche un skin ci-dessus, ou clique sur un skin en vente." };
    SkinCatalog _catalog;
    ScrollPage _shopScroll;

    Control ShopPage()
    {
        _shopDay.Toggled += ToggleWish; _shopNight.Toggled += ToggleWish;
        _wishes.RowActivated += r => { if (r.Tag is ShopOffer o) ToggleWish(o); };
        var bar = Bar(_skinSearch);
        bar.Controls.Add(new Label { Text = "Looker te prévient quand un skin de ta liste est en vente.", AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(14, 6, 0, 0) });
        _skinSearch.TextChanged += async (_, _) =>
        {
            try { if (_skinSearch.Text.Trim().Length >= 2) _catalog ??= await _t.Store.SkinsAsync(); ShowWishes(); }
            catch (Exception ex) { Store.Log("recherche de skins : " + ex.Message); }
        };
        _wishes.Dock = DockStyle.Top;
        _shopScroll = new ScrollPage();
        _shopScroll.VisibleChanged += (_, _) => { if (_shopScroll.Visible) RefreshShop(); };   // la boutique a pu expirer depuis
        return StackIn(_shopScroll, Heading("Boutique du jour"), _shopHint, _shopDay, _nightHint, _shopNight, bar, _wishes);
    }

    bool Wished(string skin) => _t.Store.Config.Wishlist.Any(w => w.Id == skin);

    const int ShopPageIndex = 8;
    bool _shopTip;   // la dernière notification parlait de la boutique

    /// <summary>Notification Windows, même quand Looker est réduit. En jeu, Windows les cache : la carte de Looker la double.</summary>
    void NotifyShop(List<ShopOffer> found)
    {
        _shopTip = true;
        var title = found.Count == 1 ? "Un skin que tu veux est en vente" : $"{found.Count} skins que tu veux sont en vente";
        var text = string.Join("\n", found.Take(4).Select(o => $"{o.Name} : {ShopGrid.Vp(o.Price)}"));
        _tray.ShowBalloonTip(10000, title, text.Length > 250 ? text[..250] : text, ToolTipIcon.None);
        if (Tracker.ValorantRunning()) ShopCard.Show(found);
    }

    void ToggleWish(ShopOffer o)
    {
        var list = _t.Store.Config.Wishlist;
        bool added = list.RemoveAll(w => w.Id == o.Skin) == 0;
        if (added) list.Add(new WishedSkin { Id = o.Skin, Name = o.Name, Icon = o.Icon });
        _t.Store.SaveConfig();
        // déjà en vente au moment de l'ajout : la notification de ce jour est passée, on la donne tout de suite
        var (open, night) = ShopState();
        var shop = _t.Store.Extras.Shop;
        if (added && _t.Store.Config.ShopAlert && (open ? shop.Offers : new()).Concat(night ? shop.Night : new()).FirstOrDefault(x => x.Skin == o.Skin) is { } sale) NotifyShop(new() { sale });
        RefreshShop();
    }

    void RefreshShop()
    {
        _t.Store.Config.Wishlist ??= new();
        var shop = _t.Store.Extras.Shop;
        var (open, night) = ShopState();
        _shopHint.Text = open ? "Jusqu'à " + shop.EndsUtc.ToLocalTime().ToString("HH:mm", Fr) + ". Clique sur un skin pour le surveiller." : (shop != null && shop.Puuid == _t.Me ? "Ta boutique a changé. " : "") + "Ouvre le Riot Client, pas besoin de lancer le jeu : elle s'affiche ici en une minute environ.";
        _shopDay.Visible = open; _shopNight.Visible = _nightHint.Visible = night;
        if (open) _shopDay.Set(shop.Offers, Wished);
        if (night) { _nightHint.Text = "Marché nocturne, jusqu'au " + shop.NightEndsUtc.ToLocalTime().ToString("d MMMM", Fr); _shopNight.Set(shop.Night, Wished); }
        ShowWishes();
    }

    /// <summary>Boutique et marché nocturne encore valables pour ce compte.</summary>
    (bool open, bool night) ShopState()
    {
        var shop = _t.Store.Extras.Shop;
        bool mine = shop != null && shop.Puuid == _t.Me;
        return (mine && shop.EndsUtc > DateTime.UtcNow, mine && shop.Night.Count > 0 && shop.NightEndsUtc > DateTime.UtcNow);
    }

    void ShowWishes()
    {
        var s = _skinSearch.Text.Trim();
        var shop = _t.Store.Extras.Shop;
        var (open, night) = ShopState();
        bool OnSale(string id) => open && shop.Offers.Any(o => o.Skin == id) || night && shop.Night.Any(o => o.Skin == id);
        CardRow Row(ShopOffer o, string state, Color color) => new(
            new Cell { Image = o.Icon }, new Cell { Text = o.Name, Bold = true }, new Cell { Text = state, Color = color }) { Tag = o };
        if (s.Length >= 2 && _catalog != null)
            _wishes.SetRows(_catalog.Skins.Where(k => k.Value.Tier != null && k.Value.Name?.Contains(s, StringComparison.OrdinalIgnoreCase) == true)   // sans édition : skin de base, jamais en vente
                .OrderBy(k => k.Value.Name).Take(40)
                .Select(k => Row(_catalog.Describe(k.Key), Wished(k.Key) ? "♥ surveillé, clique pour retirer" : "clique pour surveiller", Wished(k.Key) ? Theme.Win : Theme.Muted)).ToList());
        else
            _wishes.SetRows(_t.Store.Config.Wishlist.Select(w => Row(new ShopOffer { Skin = w.Id, Name = w.Name, Icon = w.Icon },
                OnSale(w.Id) ? "en vente maintenant" : "surveillé, clique pour retirer", OnSale(w.Id) ? Theme.Win : Theme.Muted)).ToList());
        // toute la page défile, la liste n'a pas son propre ascenseur
        _wishes.Height = Math.Max(160, _wishes.FullHeight);
        _shopScroll.AutoScrollMinSize = new Size(0, 44 + 36 + (open ? _shopDay.Height : 0) + (night ? 36 + _shopNight.Height : 0) + 44 + _wishes.Height);
    }

    // ---------- Carte des morts ----------

    void OpenMap(string mapId)
    {
        string q = _mapModes.Selected switch { 1 => "competitive", 2 => "unrated", _ => null };
        using var f = new MapWindow(_t.Store, _t.Me, mapId, MyMatches(q).Where(m => m.MapId == mapId), Icon);
        f.ShowDialog(this);
    }

    // ---------- Une partie : rounds, duels, image ----------

    void AddMatchViews(Form f, CardList scores, MatchRecord m)
    {
        var rounds = new CardList(("#", 60), ("Score", 100), ("Résultat", 130), ("Fin du round", 190), ("Côté", 110), ("Équipement", 190), ("Toi", 190)) { RowHeight = 46, Empty = "Détail pas encore lu : il se remplit quand Valorant est ouvert, dans les menus." };
        var duels = new CardList(("", 60), ("Adversaire", 260), ("Tes kills", 100), ("Ses kills sur toi", 150), ("Bilan", 200)) { Empty = rounds.Empty };
        rounds.SetRows(RoundRows(m)); duels.SetRows(DuelRows(m));
        duels.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        var pages = new[] { scores, rounds, duels };
        foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = p == scores; f.Controls.Add(p); }
        var views = new ChipBar("Scores", "Round par round", "Tes duels") { Margin = new Padding(0, 0, 28, 0) };
        views.Changed += i => { for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i; };
        var copy = new VButton("Copier l'image") { Secondary = true, Margin = new Padding(0, 3, 0, 0), Visible = m.Find(_t.Me ?? "") != null };
        copy.Click += async (_, _) =>
        {
            copy.Enabled = false;
            try
            {
                using var bmp = await ShareImage.RenderAsync(_t.Store, _t.Me, m);
                Clipboard.SetImage(bmp);
                if (!copy.IsDisposed) copy.Text = "Copiée";
            }
            catch (Exception ex) { Store.Log("image : " + ex.Message); if (!copy.IsDisposed) copy.Text = "Copie impossible"; }
            finally { if (!copy.IsDisposed) copy.Enabled = true; }
        };
        var bar = Bar(views);
        bar.Controls.Add(copy);
        f.Controls.Add(bar);
        TestChip(views, 1);
    }

    List<CardRow> RoundRows(MatchRecord m)
    {
        int us = 0, them = 0;
        var rows = new List<CardRow>();
        if (m.Log?.Puuid != _t.Me) return rows;
        foreach (var r in m.Log.Rounds.OrderBy(r => r.N))
        {
            if (r.Won) us++; else them++;
            var color = r.Won ? Theme.Win : Theme.Loss;
            var site = r.Site == null ? "" : " en " + r.Site;
            rows.Add(new CardRow(
                new Cell { Text = (r.N + 1).ToString(), Color = Theme.Muted },
                new Cell { Text = $"{us} - {them}", Bold = true },
                new Cell { Text = r.Won ? "GAGNÉ" : "PERDU", Pill = true, Color = color },
                r.How switch { "Elimination" => "Élimination", "Detonate" => "Spike explosé" + site, "Defuse" => "Spike désamorcé" + site, _ => "Temps écoulé" },
                r.Atk switch { true => "Attaque", false => "Défense", null => "–" },
                r.Team > 0 ? new Cell { Text = r.Team.ToString("N0", Fr), Sub = $"contre {r.Foes.ToString("N0", Fr)}", Tooltip = "Valeur moyenne de l'équipement par joueur : ton équipe, puis les adversaires" } : "–",
                new Cell { Text = r.K == 0 && !r.Died ? "survécu" : (r.K > 0 ? Plural(r.K, "kill") : "") + (r.K > 0 && r.Died ? ", " : "") + (r.Died ? "mort" : ""), Color = r.K >= 3 ? Theme.Win : r.K == 0 ? Theme.Muted : Theme.Text, Bold = r.K >= 3 })
            { Accent = color });
        }
        return rows;
    }

    List<CardRow> DuelRows(MatchRecord m)
    {
        if (m.Log?.Puuid != _t.Me) return new();
        return m.Log.Duels().OrderByDescending(d => d.kills + d.deaths).ThenByDescending(d => d.kills).Select(d =>
        {
            var p = m.Find(d.foe);
            var name = _t.Store.Display(d.foe, p?.Name, _t.Me);
            int diff = d.kills - d.deaths;
            var color = diff > 0 ? Theme.Win : diff < 0 ? Theme.Loss : Theme.Muted;
            return new CardRow(
                new Cell { Icons = new() { (p?.Agent, _t.Store.Agent(p?.Agent), "") }, IconSize = 36 },
                new Cell { Text = name, Sub = _t.Store.Agent(p?.Agent), Bold = true },
                d.kills.ToString(), d.deaths.ToString(),
                new Cell { Text = diff > 0 ? "avantage pour toi" : diff < 0 ? "avantage adverse" : "à égalité", Color = color })
            { Accent = color, Tag = SheetTag(d.foe, name) };
        }).ToList();
    }

    // ---------- Captures de test ----------

    /// <summary>--chip1=, --chip2=, --chip3= : vue ouverte d'une partie, de Progression, de Stats.</summary>
    static void TestChip(ChipBar bar, int id)
    {
        if (TestMode && Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith($"--chip{id}=")) is { } a && int.TryParse(a[8..], out var i)) bar.Select(i);
    }

    void RunExtraTests()
    {
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--test-toast") && _t.Store.Extras.Shop is { } s) { _tray.Visible = true; NotifyShop(s.Offers.Take(2).ToList()); }
        var last = StandardGames().FirstOrDefault();
        if (last == null) return;
        if (args.Contains("--test-scores")) BeginInvoke(() => ShowScoreboard(last));
        if (args.Contains("--test-map")) BeginInvoke(() => OpenMap(last.MapId));
        if (args.Contains("--test-shop") && _t.Store.Extras.Shop is { } shop) ShopCard.Show(shop.Offers.Take(2).ToList());
        if (args.FirstOrDefault(a => a.StartsWith("--test-share=")) is { } path)
            BeginInvoke(async () => { using var b = await ShareImage.RenderAsync(_t.Store, _t.Me, last); b.Save(path[13..]); });
    }
}

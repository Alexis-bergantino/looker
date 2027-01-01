using System.Diagnostics;
using System.Globalization;

namespace ValoTracker;

public sealed partial class MainForm : Form
{
    static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    static readonly bool TestMode = Environment.GetCommandLineArgs().Contains("--test");
    /// <summary>Lancé au démarrage de Windows : reste caché dans la zone de notification jusqu'au lancement de Valorant.</summary>
    public static readonly bool Background = Environment.GetCommandLineArgs().Contains("--background");
    bool _startHidden = Background;

    protected override void SetVisibleCore(bool value)
    {
        if (_startHidden) { _startHidden = false; if (!IsHandleCreated) CreateHandle(); value = false; }
        base.SetVisibleCore(value);
    }

    readonly Tracker _t = new();
    readonly System.Windows.Forms.Timer _timer = new();
    readonly NotifyIcon _tray = new();
    readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 30, ForeColor = Theme.Muted, BackColor = Theme.Bg, Font = Theme.Small, Padding = new Padding(26, 0, 0, 4), TextAlign = ContentAlignment.MiddleLeft };

    readonly Panel _content = new() { Dock = DockStyle.Fill, BackColor = Theme.Bg, Padding = new Padding(26, 8, 26, 4) };
    readonly FlowLayoutPanel _nav = new();
    readonly NavGroup _navGroup = new();
    readonly List<(NavButton btn, Control page)> _pages = new();

    // Partie en cours
    readonly Label _liveTitle = Heading("Pas de partie en cours");
    readonly CardList _finished = new(("#", 54), ("", 60), ("Joueur", 250), ("K / D / A", 140), ("ACS", 90), ("ADR", 80), ("HS %", 70), ("Rang", 150)) { Visible = false, FitRows = true };
    readonly CardList _live = new(("", 60), ("Joueur", 240), ("Rang actuel", 128), ("Pic", 128), ("Win rate", 85), ("Top 3 agents", 190), ("Skins", 295)) { RowHeight = 60, FitRows = true };
    /// <summary>Colonnes de « Partie en cours » qu'on peut cacher : identifiant, nom, position dans la liste.</summary>
    static readonly (string id, string name, int index)[] LiveColumns = { ("peak", "Pic", 3), ("winrate", "Win rate", 4), ("agents", "Top 3 agents", 5), ("skins", "Skins", 6) };

    // 10 dernières
    readonly StatTile _tRank = new("Rang actuel"), _tWins = new("Victoires"), _tKd = new("K/D"), _tKda = new("K / D / A moyens"),
        _tAcs = new("ACS moyen"), _tAdr = new("ADR moyen"), _tHs = new("Headshots"), _tAgent = new("Agent favori");
    readonly CardList _last10 = MatchList();

    // Historique
    readonly ChipBar _modes = new("Tous les modes", "Compétition", "Non classé", "Vélocité", "Combat à mort", "Premier");
    readonly Label _histSummary = Hint("");
    readonly CardList _matches = MatchList();

    // Joueurs
    readonly TextBox _search = new() { Width = 280, PlaceholderText = "Rechercher un joueur…", BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
    // Progression
    readonly StatTile _pRank = new("Rang actuel"), _pDelta = new("RR sur la période"), _pRecord = new("Bilan classé"), _pBest = new("Meilleur rang atteint");
    readonly RrChart _chart = new();

    // Objectif de rang
    readonly VButton _goalSet = new("Choisir un rang"), _goalDown = new("–") { Secondary = true }, _goalUp = new("+") { Secondary = true }, _goalClear = new("Retirer") { Secondary = true };
    GoalCard _goalCard;

    // Meilleurs moments
    readonly ChipBar _momentModes = new("Tous les modes", "Compétition");
    readonly StatTile _mHour = new("Meilleur moment"), _mDay = new("Meilleur jour"), _mTilt = new("Après 2 défaites d'affilée");
    readonly CardList _moments = new(("Quand", 260), ("Parties", 90), ("Win rate", 130), ("Bilan", 120), ("K/D", 80), ("ACS", 80))
    { Empty = "Aucune partie enregistrée pour l'instant." };

    // Agents
    readonly ChipBar _agentModes = new("Tous les modes", "Compétition", "Non classé", "Vélocité");
    readonly CardList _agentsList = new(("", 64), ("Agent", 210), ("Parties", 80), ("Win rate", 110), ("Bilan", 110), ("K/D", 80), ("ACS", 80), ("ADR", 80), ("HS %", 70))
    { Empty = "Aucune partie enregistrée pour l'instant." };

    // Stats
    readonly ChipBar _statModes = new("Tous les modes", "Compétition");
    readonly StatTile _sFirst = new("Premiers kills"), _sFirstDeath = new("Premières morts"), _sClutch = new("Clutchs gagnés"), _sMulti = new("Multikills"),
        _sKills = new("Record de kills"), _sAcs = new("Record d'ACS"), _sStreak = new("Plus longue série"), _sAdr = new("Record d'ADR");
    readonly CardList _acts = new(("", 200), ("Cet acte", 150), ("Acte précédent", 150), ("Écart", 150)) { RowHeight = 46, FitRows = true };
    readonly CardList _weapons = new(("", 110), ("Arme", 200), ("Kills", 100), ("Part de tes kills", 140), ("HS % sur tes kills", 150))
    { Empty = "Tes armes s'affichent une fois tes parties relues, avec Valorant ouvert." };
    readonly CardList _duos = new(("Joueur", 240), ("Parties", 90), ("Win rate", 120), ("Bilan", 120), ("Ton K/D", 90), ("Ton ACS", 90))
    { Empty = "Aucune partie en groupe enregistrée pour l'instant." };

    readonly FormStrip _form = new();
    readonly AgentTip _agentTip = new();

    // Cartes
    readonly Label _sideSummary = Hint("");
    readonly ChipBar _mapModes = new("Tous les modes", "Compétition", "Non classé");
    readonly CardList _mapsList = new(("Carte", 220), ("Parties", 80), ("Win rate", 95), ("Attaque", 130), ("Défense", 130), ("Bilan", 110), ("K/D", 75), ("ACS", 75), ("HS %", 70))
    { Empty = "Aucune partie enregistrée pour l'instant." };

    readonly CardList _people = new(("Joueur", 240), ("Parties", 80), ("Avec moi", 120), ("Contre moi", 120), ("Win rate", 110), ("K/D", 80), ("ACS", 80), ("HS %", 70));

    bool _quitting;
    SettingRow _updateRow, _serverRow;
    readonly VButton _updateBtn = new("Rechercher une mise à jour") { Secondary = true };
    readonly VButton _releasesBtn = new("Ouvrir la page GitHub") { Secondary = true };
    Updater.Result _update;

    async Task UpdateClickAsync()
    {
        _updateBtn.Enabled = false;
        try
        {
            if (_update?.State != Updater.State.Available)
            {
                _updateRow.Sub = "Vérification sur GitHub…";
                ShowUpdate(await Updater.CheckAsync());
            }
            if (_update?.State == Updater.State.Available) await OfferUpdateAsync();
        }
        catch (Exception ex) { _updateRow.Sub = "Mise à jour impossible : " + ex.Message; }
        finally { if (!IsDisposed) _updateBtn.Enabled = true; }
    }

    /// <summary>Montre les nouveautés et propose d'installer ; l'installateur relance Looker ensuite.</summary>
    async Task OfferUpdateAsync()
    {
        using var dlg = new UpdateDialog(_update, Icon);
        dlg.ShowDialog(this);
        if (!dlg.UpdateNow) return;
        await Updater.DownloadAndInstallAsync(_update, s => { _updateRow.Sub = s; _status.Text = s; });
        _quitting = true;
        Close();
    }

    void ShowUpdate(Updater.Result r)
    {
        _update = r;
        if (r.State != Updater.State.Error)   // GitHub injoignable : on réessaiera au prochain lancement
        {
            _t.Store.Config.LastUpdateCheck = DateTime.UtcNow;
            _t.Store.SaveConfig();
        }
        _updateRow.Sub = r.Message;
        _updateRow.SubColor = r.State == Updater.State.Available ? Theme.Win : r.State == Updater.State.UpToDate ? Theme.Text : Theme.Muted;
        _updateBtn.Text = r.State == Updater.State.Available ? $"Installer la version {r.Latest}" : "Rechercher une mise à jour";
        _updateBtn.Secondary = r.State != Updater.State.Available;
        _updateBtn.Width = TextRenderer.MeasureText(_updateBtn.Text, _updateBtn.Font).Width + 36;
        _releasesBtn.Visible = r.State is Updater.State.Private or Updater.State.Error;
    }
    public bool SplashEnabled => _t.Store.Config.ShowSplash;

    public MainForm()
    {
        // Avant de construire les pages : Réglages lit et modifie cette configuration.
        _t.Store.Load();
        Theme.SetAccent(_t.Store.Config.Accent);
        _t.Store.Config.OpenWithValorant = AutoStart.IsEnabled() ?? _t.Store.Config.OpenWithValorant;

        Text = "Looker";
        Width = 1240; Height = 760;
        MinimumSize = new Size(1060, 560);
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
        Icon = Brand.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        RestoreWindow();
        if (TestMode && !Environment.GetCommandLineArgs().Contains("--onscreen")) { StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); }

        Controls.Add(_content);
        Controls.Add(BuildHeader());
        Controls.Add(_status);

        AddPage("Partie en cours", LivePage());
        AddPage("10 dernières", Last10Page());
        AddPage("Progression", ProgressPage());
        AddPage("Stats", StatsPage());
        AddPage("Cartes", MapsPage());
        AddPage("Agents", AgentsPage());
        AddPage("Historique", HistoryPage());
        AddPage("Joueurs", PeoplePage());
        AddPage("Boutique", ShopPage());
        AddPage("Réglages", SettingsPage());
        FitNav();
        // Décor de fond : les conteneurs unis deviennent transparents pour le laisser voir
        Backdrop.Host = this;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        _live.Empty = "En attente d'une partie…";
        MakeSeeThrough(this);
        var pageArg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--page="));
        ShowPage(pageArg != null && int.TryParse(pageArg[7..], out var pi) && pi >= 0 && pi < _pages.Count ? pi : StartPages[Math.Clamp(_t.Store.Config.StartPage, 0, StartPages.Length - 1)]);

        _tray.Icon = Brand.AppIcon;
        _tray.Text = "Looker";
        _tray.Visible = !TestMode;
        // Clic gauche = ouvrir Looker ; clic droit = petit menu (Ouvrir / Quitter) aux couleurs de l'appli.
        _tray.MouseUp += (_, e) => { if (e.Button == MouseButtons.Left) RestoreFromTray(); };
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false, Font = Theme.BodyBold, Padding = new Padding(4) };
        menu.Items.Add(new ToolStripMenuItem("Ouvrir Looker", null, (_, _) => RestoreFromTray()) { ForeColor = Theme.Text, Padding = new Padding(8, 6, 8, 6) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Quitter", null, (_, _) => { _quitting = true; Close(); }) { ForeColor = Theme.Red, Padding = new Padding(8, 6, 8, 6) });
        _tray.ContextMenuStrip = menu;

        _t.Status += s => Ui(() => _status.Text = s);
        _t.LiveChanged += (p, title) => Ui(() => ShowLive(p, title));
        _t.MatchesChanged += () => Ui(RefreshAll);
        _t.MatchFinished += m => Ui(() => ShowFinished(m));
        AgentIcons.Updated += () => Ui(RepaintIcons);
        WebImages.Updated += () => Ui(RepaintImages);
        AgentBanners.Updated += () => Ui(() => { _live.Repaint(); _finished.Repaint(); });
        _t.GameStarting += () => Ui(CornerCard.CloseCurrent);
        _t.MatchRecapReady += m => Ui(() => MatchCard.TryShow(_t.Store, _t.Me, m));
        _t.ExtrasChanged += () => Ui(() => { RefreshPass(); RefreshShop(); });
        _t.WishedOnSale += found => Ui(() => NotifyShop(found));
        _tray.BalloonTipClicked += (_, _) => { RestoreFromTray(); if (_shopTip) ShowPage(ShopPageIndex); };
        _t.SessionEnded += start => Ui(() => { if (_t.Store.Config.SessionRecap && _t.Me != null) SessionRecap.TryShow(_t.Store, _t.Me, start); });
        _t.ValorantStarted += () => Ui(() => { if (_t.Store.Config.OpenWithValorant && !Visible) RestoreFromTray(); });

        _t.Demo = Environment.GetCommandLineArgs().Contains("--demo");
        var di = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--demo-index="));
        if (di != null) int.TryParse(di[13..], out _t.DemoIndex);
        RefreshAll();

        _timer.Interval = 300; // premier tour rapide, ensuite l'intervalle est fixé par le Tracker
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await _t.TickAsync();
            _timer.Interval = _t.IntervalMs;
            _timer.Start();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.DarkTitleBar(this);
        // Pas avant : pendant l'animation d'ouverture la fenêtre n'existe pas encore, et Ui() perdrait ce que le Tracker annonce.
        _timer.Start();
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var bmp = Backdrop.For(ClientSize);
        if (bmp != null) e.Graphics.DrawImageUnscaled(bmp, 0, 0); else base.OnPaintBackground(e);
    }

    /// <summary>Crée d'avance les fenêtres Windows d'un onglet caché (lire Handle suffit).</summary>
    static void CreateHandles(Control c)
    {
        _ = c.Handle;
        foreach (Control child in c.Controls) CreateHandles(child);
    }

    /// <summary>Panneaux et textes au fond uni : transparents, pour laisser voir le décor de la fenêtre.</summary>
    static void MakeSeeThrough(Control parent)
    {
        foreach (Control c in parent.Controls)
        {
            if (c is Panel or Label && c is not CardList && c.BackColor == Theme.Bg) c.BackColor = Color.Transparent;
            MakeSeeThrough(c);
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _shown = true;
        // Une fois l'interface affichée, on rend au système la mémoire du démarrage.
        BeginInvoke(new Action(Theme.TrimMemory));
        if (!TestMode && _t.Store.Config.DailyUpdateCheck && (DateTime.UtcNow - _t.Store.Config.LastUpdateCheck).TotalHours >= 24)
            BeginInvoke(new Action(async () => await DailyUpdateCheckAsync()));
        // Préchauffage au repos : on prépare les onglets cachés un par un (fenêtres Windows, icônes d'agents),
        // pour que la première ouverture de chaque onglet soit instantanée. Un seul passage, puis plus rien.
        if (!Environment.GetCommandLineArgs().Contains("--no-warmup")) BeginInvoke(new Action(async () =>
        {
            AgentIcons.PreloadAsync();
            for (int i = 0; i < _pages.Count; i++)
            {
                await Task.Delay(40);
                if (IsDisposed) return;
                var pg = _pages[i].page;
                if (pg.Visible) continue;
                // affiché une fois sous l'onglet courant (donc invisible à l'écran) puis recaché :
                // la mise en page et la création des contrôles sont faites ici, pas au premier clic
                CreateHandles(pg);
                pg.SendToBack(); pg.Visible = true; pg.Visible = false;
            }
            Theme.TrimMemory();   // rend au système la mémoire temporaire du préchauffage
        }));
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-sheet") && _t.Me != null)
            BeginInvoke(new Action(() => OpenSheet(_t.Me, "Moi")));
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-finished") && (MyMatches().FirstOrDefault(m => m.Players.Count >= 10) ?? MyMatches().FirstOrDefault()) is { } lastM)
            ShowFinished(lastM);
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-update"))
            BeginInvoke(new Action(async () =>
            {
                var r = await Updater.CheckAsync();
                _update = r.State == Updater.State.Available ? r : r with { State = Updater.State.Available, Changes = new() { (r.Latest ?? new Version(0, 0, 0), "## Nouveau\n\n- **Exemple** de note") } };
                using var dlg = new UpdateDialog(_update, Icon) { StartPosition = FormStartPosition.Manual, Location = new Point(-4000, -4000) };
                dlg.ShowDialog(this);
            }));
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-match") && MyMatches().FirstOrDefault(m => Store.StandardQueue(m.Queue)) is { } justPlayed)
            MatchCard.TryShow(_t.Store, _t.Me, justPlayed);
        if (TestMode) RunExtraTests();
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-recap") && _t.Me != null)
        {
            var last = MyMatches().FirstOrDefault();
            if (last != null) SessionRecap.TryShow(_t.Store, _t.Me, last.StartMs - 3 * 3_600_000L);
        }
    }

    // ---------- Place de la fenêtre ----------

    bool _maximized;

    void RestoreWindow()
    {
        var w = _t.Store.Config.Window;
        if (!_t.Store.Config.KeepWindow || w == null) return;
        var r = new Rectangle(w.X, w.Y, Math.Max(w.Width, MinimumSize.Width), Math.Max(w.Height, MinimumSize.Height));
        // écran débranché depuis : on garde la position par défaut
        var title = new Rectangle(r.X, r.Y, r.Width, 40);
        if (!Screen.AllScreens.Any(s => Rectangle.Intersect(s.WorkingArea, title) is { Width: > 120, Height: > 20 })) return;
        StartPosition = FormStartPosition.Manual;
        Bounds = r;
        if (w.Maximized) { _maximized = true; WindowState = FormWindowState.Maximized; }
    }

    void SaveWindow()
    {
        if (TestMode || !_t.Store.Config.KeepWindow || !_shown) return;
        var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        _t.Store.Config.Window = new WindowPlace { X = r.X, Y = r.Y, Width = r.Width, Height = r.Height, Maximized = _maximized };
        try { _t.Store.SaveConfig(); } catch (Exception ex) { Store.Log("fenêtre : " + ex.Message); }
    }

    bool _shown;

    async Task DailyUpdateCheckAsync()
    {
        try
        {
            var r = await Updater.CheckAsync();
            if (IsDisposed) return;
            ShowUpdate(r);
            if (r.State != Updater.State.Available) return;
            _status.Text = $"Nouvelle version {r.Latest} disponible : Réglages > Installer la version {r.Latest}.";
            // Pas de fenêtre par-dessus le jeu : en partie ou caché, juste une notification
            if (Visible && !Tracker.ValorantRunning()) await OfferUpdateAsync();
            else { _shopTip = false; _tray.ShowBalloonTip(4000, "Looker", $"La version {r.Latest} est disponible : ouvre Looker > Réglages > Installer.", ToolTipIcon.None); }
        }
        catch (Exception ex)
        {
            Store.Log("mise à jour : " + ex.Message);
            if (!IsDisposed) _status.Text = _updateRow.Sub = "Mise à jour impossible : " + ex.Message;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        SaveWindow();
        if (!_quitting && _t.Store.Config.MinimizeToTray && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            _tray.ShowBalloonTip(2000, "Looker", "Toujours actif ici. Clic sur l'icône pour revenir, clic droit > Quitter pour fermer.", ToolTipIcon.None);
            Theme.TrimMemory();
            return;
        }
        _tray.Visible = false;
        base.OnFormClosing(e);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (WindowState == FormWindowState.Minimized) { Theme.TrimMemory(); return; }
        _maximized = WindowState == FormWindowState.Maximized;
        Invalidate(true);   // le décor de fond suit la taille de la fenêtre
    }

    public void ShowFromOtherInstance() => Ui(RestoreFromTray);

    void RestoreFromTray()
    {
        Show();
        if (WindowState == FormWindowState.Minimized) WindowState = _maximized ? FormWindowState.Maximized : FormWindowState.Normal;
        Activate();
    }

    void Ui(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke(a); else a();
    }

    void RepaintIcons()
    {
        _live.Repaint(); _finished.Repaint(); _last10.Repaint(); _matches.Repaint(); _agentsList.Repaint(); _agentTip.Invalidate(); _tAgent.Invalidate();
        foreach (Form f in OwnedForms) f.Invalidate(true);
    }

    /// <summary>Skins, images de cartes ou insignes de rang arrivés : seul l'onglet affiché se redessine vraiment.</summary>
    void RepaintImages()
    {
        foreach (var c in new Control[] { _live, _finished, _last10, _matches, _mapsList, _weapons, _chart, _goalCard, _shopDay, _shopNight, _wishes, _wWeek[6], _tRank, _pRank, _pBest }) c.Invalidate();
        foreach (Form f in OwnedForms) f.Invalidate(true);
    }

    // ---------- Structure ----------

    Control BuildHeader()
    {
        var header = new Panel { Dock = DockStyle.Top, Height = 72, BackColor = Theme.Bg, Padding = new Padding(22, 6, 22, 0) };
        var logo = new Panel { Width = 170, Dock = DockStyle.Left, BackColor = Theme.Bg };
        logo.Paint += (_, e) =>
        {
            e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            if (Brand.Logo != null) e.Graphics.DrawImage(Brand.Logo, 2, 14, 36, 36);
            TextRenderer.DrawText(e.Graphics, "LOOKER", Theme.Title, new Rectangle(46, 12, 130, 40), Theme.Text, TextFormatFlags.VerticalCenter);
        };
        _nav.Dock = DockStyle.Fill; _nav.BackColor = Theme.Bg; _nav.WrapContents = false; _nav.Padding = new Padding(8, 0, 0, 0);
        _nav.SizeChanged += (_, _) => FitNav();
        header.Controls.Add(_nav);
        header.Controls.Add(logo);
        return header;
    }

    void FitNav() => NavButton.Fit(_pages.Select(p => p.btn).ToList(), _nav.ClientSize.Width - _nav.Padding.Horizontal);

    void AddPage(string title, Control page)
    {
        var btn = new NavButton(title);
        _navGroup.Add(btn);
        int index = _pages.Count;
        btn.Click += (_, _) => ShowPage(index);
        _nav.Controls.Add(btn);
        page.Dock = DockStyle.Fill; page.Visible = false;
        _content.Controls.Add(page);
        _pages.Add((btn, page));
    }

    /// <summary>Onglet de chaque valeur de Config.StartPage : les anciennes gardent leur sens, les nouvelles s'ajoutent à la fin.</summary>
    static readonly int[] StartPages = { 0, 1, 2, 4, 6, 7, 5, 3, 8 };

    void ShowPage(int index)
    {
        _navGroup.Select(_pages[index].btn);
        for (int i = 0; i < _pages.Count; i++) _pages[i].page.Visible = i == index;
    }

    static Label Heading(string text) => new()
    {
        Text = text, Font = Theme.Title, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 44, TextAlign = ContentAlignment.BottomLeft
    };

    static Label Hint(string text) => new()
    {
        Text = text, Font = Theme.Body, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 36, TextAlign = ContentAlignment.MiddleLeft
    };

    static CardList MatchList() => new(("", 64), ("Carte", 210), ("Résultat", 150), ("K / D / A", 140), ("ACS", 90), ("ADR", 90), ("HS %", 70))
    { Empty = "Aucune partie pour l'instant. Lance Valorant : tes 20 dernières parties seront importées automatiquement." };

    static Panel Spacer(int h) => new() { Dock = DockStyle.Top, Height = h, BackColor = Theme.Bg };

    /// <summary>Empile des contrôles de haut en bas (le dernier remplit l'espace restant).</summary>
    static Panel Stack(params Control[] items) => StackIn(new Panel(), items);

    static Panel StackIn(Panel p, params Control[] items)
    {
        p.BackColor = Theme.Bg;
        for (int i = items.Length - 1; i >= 0; i--) p.Controls.Add(items[i]);
        return p;
    }

    Control LivePage()
    {
        _live.RowActivated += r => { if (r.Tag is LivePlayer p) OpenSheet(p.Puuid, p.Name); };
        _finished.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        // le conseil d'agent est sur la ligne du titre : il ne prend pas de place aux 10 joueurs
        var top = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = Theme.Bg };
        _liveTitle.Dock = DockStyle.Fill;
        top.Controls.Add(_liveTitle);
        top.Controls.Add(_agentTip);
        return Stack(top, Spacer(4), _finished, _live);
    }

    /// <summary>De quoi ouvrir la fiche d'un joueur, ou null s'il est masqué (la ligne n'est alors pas cliquable).</summary>
    object SheetTag(string puuid, string name) =>
        puuid == null || (puuid != _t.Me && _t.Store.Players.TryGetValue(puuid, out var k) && k.Incognito) ? null : (puuid, name);

    void OpenSheet(string puuid, string name)
    {
        if (SheetTag(puuid, name) == null) return; // on respecte le mode masqué
        using var f = new PlayerSheet(_t, puuid, string.IsNullOrEmpty(name) || name == "#" ? "Joueur" : name, Icon);
        f.ShowDialog(this);
    }

    Control Last10Page()
    {
        var tiles = new TileGrid(4, _tRank, _tWins, _tKd, _tKda, _tAcs, _tAdr, _tHs, _tAgent);
        _last10.RowActivated += r => { if (r.Tag is MatchRecord m) ShowScoreboard(m); };
        return Stack(Heading("Mes 10 dernières parties"), _form, tiles, _last10);
    }

    Control ProgressPage()
    {
        var tiles = new TileGrid(4, _pRank, _pDelta, _pRecord, _pBest);
        _chart.MapName = m => _t.Store.Map(m);
        _chart.ResultOf = RankedResult;
        var chartBox = new Panel { BackColor = Theme.Bg, Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
        chartBox.Controls.Add(_chart);
        _goalCard = new GoalCard(_goalSet, _goalDown, _goalUp, _goalClear);
        _goalSet.Click += (_, _) => SetGoal(LowestGoal);
        _goalDown.Click += (_, _) => SetGoal(_t.Store.Config.GoalTier - 1);
        _goalUp.Click += (_, _) => SetGoal(_t.Store.Config.GoalTier + 1);
        _goalClear.Click += (_, _) => SetGoal(0);
        var rr = Stack(tiles, _goalCard, chartBox);
        rr.Dock = DockStyle.Fill;

        var bar = Bar(_momentModes);
        _momentModes.Changed += _ => RefreshMoments();
        var moments = Stack(bar, new TileGrid(3, _mHour, _mDay, _mTilt), _moments);

        var pages = new Control[] { rr, FormPage(), moments, GoalsPage(), PassPage() };
        foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = p == rr; }
        var views = new ChipBar("Courbe de RR", "Ta forme", "Meilleurs moments", "Objectifs", "Battle pass");
        views.Changed += i => { for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i; };
        TestChip(views, 2);
        return Stack(pages.Prepend(Bar(views)).Prepend(Spacer(6)).Prepend(Heading("Progression")).ToArray());
    }

    Control StatsPage()
    {
        var summary = Stack(new TileGrid(4, _sFirst, _sFirstDeath, _sClutch, _sMulti, _sKills, _sAcs, _sStreak, _sAdr), _acts);
        var pages = new Control[] { summary, _weapons, _duos, _eco, WeekPage() };
        foreach (var p in pages) { p.Dock = DockStyle.Fill; p.Visible = p == summary; }
        var views = new ChipBar("Résumé", "Armes", "Duos", "Économie", "Semaine") { Margin = new Padding(0, 0, 28, 0) };
        views.Changed += i => { for (int k = 0; k < pages.Length; k++) pages[k].Visible = k == i; };
        TestChip(views, 3);
        _statModes.Changed += _ => RefreshStats();
        _duos.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        var bar = Bar(views);
        bar.Controls.Add(_statModes);
        return Stack(pages.Prepend(bar).Prepend(Spacer(6)).Prepend(Heading("Mes stats")).ToArray());
    }

    static FlowLayoutPanel Bar(Control c)
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        bar.Controls.Add(c);
        return bar;
    }

    Control AgentsPage()
    {
        _agentModes.Changed += _ => RefreshAgents();
        return Stack(Heading("Mes stats par agent"), Spacer(6), Bar(_agentModes), Spacer(4), _agentsList);
    }

    Control MapsPage()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _mapModes.Changed += _ => RefreshMaps();
        bar.Controls.Add(_mapModes);
        bar.Controls.Add(new Label { Text = "Clique sur une carte pour voir où tu meurs.", AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(14, 9, 0, 0) });
        _mapsList.RowActivated += r => { if (r.Tag is string map) OpenMap(map); };
        return Stack(Heading("Mes stats par carte"), Spacer(6), bar, _sideSummary, _mapsList);
    }

    Control HistoryPage()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _modes.Changed += _ => RefreshHistory();
        var sync = new VButton("Actualiser") { Secondary = true, Margin = new Padding(8, 3, 0, 0) };
        sync.Click += async (_, _) =>
        {
            if (!_t.Api.Connected) { _status.Text = "Lance Valorant pour récupérer l'historique."; return; }
            sync.Enabled = false;
            try { await _t.SyncHistoryAsync(20); }
            catch (Exception ex) { _status.Text = "Historique indisponible : " + ex.Message; }
            finally { sync.Enabled = true; }
        };
        bar.Controls.Add(_modes);
        bar.Controls.Add(sync);
        _matches.RowActivated += r => { if (r.Tag is MatchRecord m) ShowScoreboard(m); };
        return Stack(Heading("Historique"), Spacer(6), bar, _histSummary, _matches);
    }

    Control PeoplePage()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _search.TextChanged += (_, _) => RefreshPeople();
        bar.Controls.Add(_search);
        bar.Controls.Add(new Label { Text = "Les joueurs croisés au moins 2 fois dans ton historique.", AutoSize = true, ForeColor = Theme.Muted, Padding = new Padding(14, 6, 0, 0) });
        _people.Empty = "Personne croisé deux fois pour l'instant.";
        _people.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        return Stack(Heading("Joueurs rencontrés"), Spacer(6), bar, _people);
    }

    Control SettingsPage()
    {
        var cfg = _t.Store.Config;
        SettingRow Switch(string title, string sub, bool on, Action<bool> set) => new(title, sub, on, v => { set(v); _t.Store.SaveConfig(); });
        static Label Group(string text) => new()
        {
            Text = text, Font = Theme.Section, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(0, 0, 0, 8)
        };

        foreach (var c in LiveColumns) _live.ShowColumn(c.index, cfg.ShowsColumn(c.id));
        cfg.HiddenLiveColumns ??= new();
        var columns = ChipBar.Multi(LiveColumns.Select(c => c.name).ToArray(), i => cfg.ShowsColumn(LiveColumns[i].id), (i, on) =>
        {
            if (on) cfg.HiddenLiveColumns.Remove(LiveColumns[i].id); else cfg.HiddenLiveColumns.Add(LiveColumns[i].id);
            _live.ShowColumn(LiveColumns[i].index, on);
            _t.Store.SaveConfig();
        });

        var start = new ChipBar("En cours", "10 dernières", "Progression", "Cartes", "Historique", "Joueurs", "Agents", "Stats", "Boutique");
        start.Select(Math.Clamp(cfg.StartPage, 0, StartPages.Length - 1));
        start.Changed += i => { cfg.StartPage = i; _t.Store.SaveConfig(); };

        var colors = new Swatches(Theme.Accents.Select(a => a.color).ToArray(), cfg.Accent);
        colors.Changed += i => { cfg.Accent = i; _t.Store.SaveConfig(); Theme.SetAccent(i); Invalidate(true); };

        _updateBtn.Click += async (_, _) => await UpdateClickAsync();
        _releasesBtn.Click += (_, _) => Updater.OpenReleasesPage();
        _releasesBtn.Visible = false;
        _updateRow = new SettingRow("Version de Looker", $"Version installée : {Updater.Current}", _releasesBtn, _updateBtn);
        _serverRow = new SettingRow("Serveur", "");

        var open = new VButton("Ouvrir le dossier") { Secondary = true };
        open.Click += (_, _) => Process.Start(new ProcessStartInfo(Store.Dir) { UseShellExecute = true });
        var quit = new VButton("Quitter Looker") { Secondary = true };
        quit.Click += (_, _) => { _quitting = true; Close(); };

        var rows = new Control[]
        {
            Group("EN PARTIE"),
            Switch("Stats des autres joueurs", "Rang, win rate et agents. Pour un joueur masqué, seulement son rang.", cfg.ShowLiveRanks, v => cfg.ShowLiveRanks = v),
            new SettingRow("Colonnes affichées", "Dans l'onglet Partie en cours.", columns),
            Group("DÉMARRAGE"),
            Switch("Ouvrir avec Valorant", "Looker démarre caché avec Windows et s'affiche quand Valorant se lance.", cfg.OpenWithValorant, v => { cfg.OpenWithValorant = v; AutoStart.Set(v); }),
            Switch("Animation d'ouverture", "L'œil Looker au lancement. Un clic la passe.", cfg.ShowSplash, v => cfg.ShowSplash = v),
            new SettingRow("Onglet d'ouverture", "Affiché au lancement.", start),
            Group("APPARENCE"),
            new SettingRow("Couleur de Looker", "Onglet actif et décor de fond.", colors),
            Group("FENÊTRE"),
            Switch("Garder la taille et la position", "Looker se rouvre là où tu l'as laissé.", cfg.KeepWindow, v => cfg.KeepWindow = v),
            Switch("La croix réduit Looker", "Il reste près de l'horloge au lieu de se fermer.", cfg.MinimizeToTray, v => cfg.MinimizeToTray = v),
            Group("NOTIFICATIONS"),
            Switch("Bilan de partie", "RR, K/D et ACS comparés à ta moyenne, au retour dans les menus.", cfg.MatchRecap, v => cfg.MatchRecap = v),
            Switch("Alerte pause", "Après deux défaites d'affilée, avec ton win rate habituel dans ce cas.", cfg.PauseAlert, v => cfg.PauseAlert = v),
            Switch("Alerte boutique", "Une notification Windows quand un skin de ta liste est en vente.", cfg.ShopAlert, v => cfg.ShopAlert = v),
            Switch("Récap de session", "Victoires, RR et meilleure partie quand Valorant se ferme.", cfg.SessionRecap, v => cfg.SessionRecap = v),
            Group("MISES À JOUR"),
            Switch("Vérifier chaque jour", "Looker te propose les nouvelles versions.", cfg.DailyUpdateCheck, v => cfg.DailyUpdateCheck = v),
            _updateRow,
            Group("DONNÉES"),
            _serverRow,
            new SettingRow("Tes données", "Tout reste sur ce PC.", open, quit),
            new Label
            {
                Dock = DockStyle.Top, Height = 76, ForeColor = Theme.Muted, Font = Theme.Body, Padding = new Padding(0, 12, 0, 0),
                Text = "Looker lit les données que le client Riot déjà connecté sur ce PC met à disposition en local. " +
                       "Il ne demande aucun identifiant, ne lit pas la mémoire du jeu et n'envoie tes données nulle part. " +
                       "Outil non officiel, non approuvé par Riot Games."
            }
        };
        // Page défilante : tout reste accessible même sur une petite fenêtre
        var scroll = StackIn(new ScrollPage { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 8, 0) }, rows);
        scroll.AutoScrollMinSize = new Size(0, rows.Sum(r => r.Height));
        return Stack(Heading("Réglages"), scroll);
    }

    // ---------- Partie en cours ----------

    void ShowLive(List<LivePlayer> players, string title)
    {
        _liveTitle.Text = title;
        ShowAgentTip();
        _finished.Visible = false; _live.Visible = true;
        var myTeam = players.FirstOrDefault(p => p.IsMe)?.TeamId;
        var showOthers = _t.Store.Config.ShowLiveRanks;
        var rows = new List<CardRow>();
        foreach (var group in players.GroupBy(p => p.TeamId == myTeam).OrderByDescending(g => g.Key))
        {
            bool ally = group.Key;
            if (players.Any(p => p.TeamId != myTeam))
                rows.Add(CardRow.Heading(ally ? "TON ÉQUIPE" : "ADVERSAIRES", ally ? Theme.Ally : Theme.Enemy));
            foreach (var p in group.OrderByDescending(p => p.RankNow))
            {
                bool hidden = !p.IsMe && (p.Incognito || !showOthers);
                var subParts = new List<string>();
                if (!p.HideLevel && p.Level > 0) subParts.Add($"Niv. {p.Level}");
                if (!p.IsMe && !p.Incognito) { var enc = _t.EncounterSummary(p.Puuid); if (enc.Length > 0) subParts.Add("déjà croisé " + enc); }

                Cell wr = hidden ? "–" : p.Games < 0 ? new Cell { Text = "chargement…", Color = Theme.Muted } :
                    p.Games == 0 ? "–" : new Cell { Text = $"{100.0 * p.Wins / p.Games:0} %", Sub = $"{p.Wins} V sur {p.Games}", Pill = true, Color = WrColor(100.0 * p.Wins / p.Games) };
                Cell top3 = hidden ? "–" : p.Games < 0 ? new Cell { Text = "…", Color = Theme.Muted } : p.TopAgents.Count == 0 ? "–" :
                    new Cell { Icons = p.TopAgents.Select(a => (a.agent, _t.Store.Agent(a.agent), $"{a.wins}V")).ToList(), IconSize = 30, Color = Theme.Text };

                rows.Add(new CardRow(
                    new Cell { Icons = new() { (p.AgentId, _t.Store.Agent(p.AgentId), "") }, IconSize = 40 },
                    new Cell { Text = (p.Name ?? "?") + (p.IsMe ? "  (toi)" : ""), Sub = subParts.Count > 0 ? string.Join("  ·  ", subParts) : null, Bold = true, Badge = p.PartyGroup > 0 ? PartyLabel(p.PartySize) : null, BadgeColor = PartyColor(p.PartyGroup) },
                    // joueur masqué : son rang actuel, rien de plus
                    RankCell(p.RankNow, hidden ? -1 : p.Rr),
                    RankCell(hidden ? -1 : p.RankPeak, -1),
                    wr,
                    top3,
                    SkinsCell(p))
                { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.IsMe, Tag = p.IsMe || !p.Incognito ? p : null, Banner = p.AgentId });
                if (p.Smurf && !hidden)
                {
                    rows[^1].Cells[1].Badge2 = "SMURF ?";
                    rows[^1].Cells[1].Badge2Color = Theme.Red;
                }
            }
        }
        _live.SetRows(rows);
    }

    /// <summary>Ton meilleur agent sur la carte de la partie affichée.</summary>
    void ShowAgentTip()
    {
        var map = _t.LiveMap;
        if (map == null || _t.Me is not { } me) { _agentTip.Visible = false; return; }
        var games = MyMatches().Where(m => m.MapId == map && Store.StandardQueue(m.Queue)).ToList();
        if (Bests.Agent(games, me) is { } best)
            _agentTip.Set(best.agent, $"Ton meilleur agent ici : {_t.Store.Agent(best.agent)}, {best.stats.WinRate:0} % sur {best.stats.Decided} parties");
        else _agentTip.Visible = false;   // moins de 3 parties avec un même agent
    }

    /// <summary>Fin de partie : les 10 joueurs classés selon leur ACS dans la partie.</summary>
    void ShowFinished(MatchRecord m)
    {
        var me = _t.Me;
        var mine = m.Find(me);
        if (mine == null) return;
        bool draw = m.WinningTeam == null, won = mine.TeamId == m.WinningTeam;
        m.RoundsWon.TryGetValue(mine.TeamId ?? "", out var a);
        var b = m.RoundsWon.Where(x => x.Key != mine.TeamId).Select(x => x.Value).DefaultIfEmpty(0).Max();
        _liveTitle.Text = $"Fin de partie · {_t.Store.Map(m.MapId)} · {(draw ? "Égalité" : won ? "Victoire" : "Défaite")} {a}-{b}";

        var ranked = m.Players.OrderByDescending(p => p.Acs).ThenByDescending(p => p.Kills).ToList();
        var otherBest = ranked.FirstOrDefault(p => p.TeamId != ranked[0].TeamId);
        var rows = new List<CardRow>();
        for (int i = 0; i < ranked.Count; i++)
        {
            var p = ranked[i];
            bool ally = p.TeamId == mine.TeamId;
            bool party = mine.PartyId != null && p.PartyId == mine.PartyId;
            var name = _t.Store.Display(p.Puuid, p.Name, me, party);
            var nameCell = new Cell { Text = name + (p.Puuid == me ? "  (toi)" : ""), Bold = true, Sub = ally ? "ton équipe" : "adversaire" };
            if (i == 0) { nameCell.Badge2 = "MVP"; nameCell.Badge2Color = Color.FromArgb(255, 200, 80); }
            else if (p == otherBest) { nameCell.Badge2 = "MVP ÉQUIPE"; nameCell.Badge2Color = Color.FromArgb(200, 210, 220); }
            rows.Add(new CardRow(
                new Cell { Text = $"#{i + 1}", Bold = true, Color = i < 3 ? Color.FromArgb(255, 200, 80) : Theme.Muted },
                new Cell { Icons = new() { (p.Agent, _t.Store.Agent(p.Agent), "") }, IconSize = 38 },
                nameCell,
                new Cell { Text = $"{p.Kills} / {p.Deaths} / {p.Assists}", Sub = $"K/D {Kd(p.Kills, p.Deaths)}" },
                new Cell { Text = p.Acs.ToString("0"), Bold = true },
                p.Adr.ToString("0"),
                p.HsPct.ToString("0") + " %",
                m.IsRanked ? RankCell(p.Tier, -1) : "–")
            { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.Puuid == me, Tag = SheetTag(p.Puuid, name), Banner = p.Agent });
        }
        _finished.SetRows(rows);
        _agentTip.Visible = false;
        _live.Visible = false; _finished.Visible = true;
    }

    static readonly Color[] PartyColors =
    {
        Color.FromArgb(255, 184, 77), Color.FromArgb(170, 130, 255), Color.FromArgb(90, 170, 255),
        Color.FromArgb(255, 120, 190), Color.FromArgb(160, 220, 90)
    };
    static Color PartyColor(int g) => g <= 0 ? Theme.Muted : PartyColors[(g - 1) % PartyColors.Length];
    static string PartyLabel(int size) => size switch { 2 => "DUO", 3 => "TRIO", 4 => "GROUPE DE 4", _ => $"GROUPE DE {size}" };

    /// <summary>Vignettes des skins (toutes les armes) ; le survol les montre en grand, un clic garde le panneau ouvert (SkinPopup).</summary>
    static Cell SkinsCell(LivePlayer p)
    {
        if (p.Skins == null) return new Cell { Text = "–", Color = Theme.Muted };
        var special = p.Skins.Where(s => !s.IsDefault).ToList();
        return new Cell { Text = p.Name ?? "?", Skins = special };
    }

    static Cell RankCell(int tier, int rr) => tier < 0 ? "–" : new Cell
    {
        Text = Labels.Tier(tier), Pill = true, Rank = tier, Color = Theme.TierColor(tier),
        Sub = rr >= 0 && tier > 2 ? $"{rr} RR" : null
    };

    static string RegionName(string r) => r switch
    {
        "eu" => "Europe", "na" => "Amérique du Nord", "ap" => "Asie-Pacifique", "kr" => "Corée",
        "latam" => "Amérique latine", "br" => "Brésil", _ => r.ToUpperInvariant()
    };

    static Color WrColor(double wr) => wr >= 55 ? Theme.Win : wr <= 45 ? Theme.Loss : Theme.Text;

    // ---------- Mes parties ----------

    void RefreshAll()
    {
        var region = _t.Api.Connected ? _t.Api.Region : _t.Store.Config.MyPuuid != null ? _t.Store.Config.Region : null;
        _serverRow.Sub = region == null ? "Détecté automatiquement au lancement de Valorant." : $"{RegionName(region)}, détecté automatiquement.";
        RefreshLast10();
        RefreshProgress();
        RefreshMoments();
        RefreshForm();
        RefreshGoals();
        RefreshPass();
        RefreshStats();
        RefreshMaps();
        RefreshAgents();
        RefreshHistory();
        RefreshPeople();
        RefreshShop();
    }

    List<MatchRecord> MyMatches(string queue = null)
    {
        var me = _t.Me;
        return _t.Store.Matches.Values
            .Where(m => me != null && m.Find(me) != null && (queue == null || m.Queue == queue))
            .OrderByDescending(m => m.StartMs).ToList();
    }

    List<CardRow> MatchRows(List<MatchRecord> list)
    {
        var me = _t.Me;
        var rows = new List<CardRow>();
        foreach (var m in list)
        {
            var p = m.Find(me);
            bool draw = m.WinningTeam == null, won = p.TeamId == m.WinningTeam;
            m.RoundsWon.TryGetValue(p.TeamId ?? "", out var mine);
            var theirs = m.RoundsWon.Where(x => x.Key != p.TeamId).Select(x => x.Value).DefaultIfEmpty(0).Max();
            var res = draw ? Theme.Muted : won ? Theme.Win : Theme.Loss;
            double kd = p.Deaths > 0 ? (double)p.Kills / p.Deaths : p.Kills;
            rows.Add(new CardRow(
                new Cell { Icons = new() { (p.Agent, _t.Store.Agent(p.Agent), "") }, IconSize = 38 },
                new Cell { Text = _t.Store.Map(m.MapId), Sub = $"{Labels.Queue(m.Queue)}  ·  {m.Start.ToString("ddd d MMM, HH:mm", Fr)}", Bold = true },
                new Cell { Text = draw ? "NUL" : won ? "VICTOIRE" : "DÉFAITE", Sub = $"{mine} - {theirs}", Pill = true, Color = res },
                new Cell { Text = $"{p.Kills} / {p.Deaths} / {p.Assists}", Sub = $"K/D {Kd(p.Kills, p.Deaths)}", Color = kd >= 1.1 ? Theme.Win : kd < 0.9 ? Theme.Loss : Theme.Text },
                p.Acs.ToString("0"),
                p.Adr.ToString("0"),
                p.HsPct.ToString("0") + " %")
            { Tag = m, Accent = res, MapImage = _t.Store.MapImage(m.MapId) });
        }
        return rows;
    }

    static string Kd(int k, int d) => (d > 0 ? (double)k / d : k).ToString("0.00", Fr);

    void RefreshLast10()
    {
        var me = _t.Me;
        var list = MyMatches().Take(10).ToList();
        _last10.SetRows(MatchRows(list));

        _form.Set(list.AsEnumerable().Reverse().Select(m => m.WinningTeam == null ? (bool?)null : m.Find(me).TeamId == m.WinningTeam).ToList());
        ShowMyRank(_tRank);

        if (list.Count == 0)
        {
            foreach (var t in new[] { _tWins, _tKd, _tKda, _tAcs, _tAdr, _tHs, _tAgent }) t.Set("–");
            return;
        }

        var ps = list.Select(m => (m, p: m.Find(me))).ToList();
        int w = ps.Count(x => x.m.WinningTeam != null && x.p.TeamId == x.m.WinningTeam);
        int decided = ps.Count(x => x.m.WinningTeam != null);
        int k = ps.Sum(x => x.p.Kills), d = ps.Sum(x => x.p.Deaths), a = ps.Sum(x => x.p.Assists);
        int score = ps.Sum(x => x.p.Score), rounds = ps.Sum(x => x.p.Rounds), dmg = ps.Sum(x => x.p.Damage);
        int head = ps.Sum(x => x.p.Head), shots = ps.Sum(x => x.p.Head + x.p.Body + x.p.Leg);
        double wr = decided > 0 ? 100.0 * w / decided : 0;
        var kd = d > 0 ? (double)k / d : k;

        _tWins.Set($"{w} / {list.Count}", $"{wr:0} % de victoires", WrColor(wr));
        _tKd.Set(Kd(k, d), $"{k} kills · {d} morts", kd >= 1.1 ? Theme.Win : kd < 0.9 ? Theme.Loss : Theme.Text);
        _tKda.Set($"{(double)k / list.Count:0} / {(double)d / list.Count:0} / {(double)a / list.Count:0}", "par partie");
        _tAcs.Set(rounds > 0 ? ((double)score / rounds).ToString("0") : "–", "score de combat / round");
        _tAdr.Set(rounds > 0 ? ((double)dmg / rounds).ToString("0") : "–", "dégâts / round");
        _tHs.Set(shots > 0 ? $"{100.0 * head / shots:0} %" : "–", $"{head} tirs à la tête");
        var fav = ps.GroupBy(x => x.p.Agent).OrderByDescending(g => g.Count()).First();
        int favW = fav.Count(x => x.p.TeamId == x.m.WinningTeam);
        _tAgent.IconAgent = fav.Key;
        _tAgent.Set(_t.Store.Agent(fav.Key), $"{fav.Count()} parties · {favW} victoires");
    }

    void ShowMyRank(StatTile tile)
    {
        tile.IconRank = _t.MyRank?.Tier ?? 0;
        if (_t.MyRank is { } r) tile.Set(Labels.Tier(r.Tier), Labels.RankDetail(r, !_t.Api.Connected), Theme.TierColor(r.Tier));
        else tile.Set("–", "s'affiche quand Valorant est lancé");
    }

    void RefreshProgress()
    {
        var pts = _t.Store.Rr.Where(p => p.Puuid == null || p.Puuid == _t.Me).OrderBy(p => p.StartMs).TakeLast(40).ToList();
        if (TestMode && Environment.GetCommandLineArgs().Contains("--fake-rr") && pts.Count == 0)
        {
            // Données fictives, uniquement pour tester l'affichage de la courbe.
            var rnd = new Random(4); int v = 1960; long t0 = DateTimeOffset.UtcNow.AddDays(-10).ToUnixTimeMilliseconds();
            pts = Enumerable.Range(0, 25).Select(i =>
            {
                int e = rnd.Next(0, 10) < 6 ? rnd.Next(14, 25) : -rnd.Next(10, 22); v += e;
                return new RrPoint { MatchId = "x" + i, StartMs = t0 + i * 3_600_000L * 9, Tier = v / 100, Rr = v % 100, Earned = e, Map = "/Game/Maps/Ascent/Ascent" };
            }).ToList();
        }
        _chart.SetPoints(pts);
        ShowMyRank(_pRank);
        if (pts.Count == 0) { _pDelta.Set("–"); _pRecord.Set("–"); _pBest.IconRank = 0; _pBest.Set("–"); ShowGoal(pts); return; }
        // Bouclier de rang : défaite annoncée par Riot mais rang et RR inchangés
        for (int i = 1; i < pts.Count; i++)
        {
            // Écart énorme avec le RR annoncé = nouvel acte ou parties manquantes entre les deux : on garde le chiffre de Riot
            int delta = pts[i].Value - pts[i - 1].Value;
            pts[i].RealDelta = Math.Abs(delta - pts[i].Earned) <= 50 ? delta : null;
            if (pts[i].Earned < 0 && pts[i].RealDelta > pts[i].Earned) pts[i].Shield = true;
        }
        int sum = pts[^1].Value - (pts[0].Value - (pts[0].Shield ? 0 : pts[0].Earned));
        _pDelta.Set($"{(sum >= 0 ? "+" : "")}{sum} RR", $"sur {pts.Count} parties classées", sum >= 0 ? Theme.Win : Theme.Loss);
        int w = pts.Count(p => RankedResult(p) == true), l = pts.Count(p => RankedResult(p) == false);
        _pRecord.Set($"{w} V  ·  {l} D", $"{(w + l > 0 ? 100.0 * w / (w + l) : 0):0} % de victoires", WrColor(w + l > 0 ? 100.0 * w / (w + l) : 0));
        var best = pts.OrderByDescending(p => p.Value).First();
        _pBest.IconRank = best.Tier;
        _pBest.Set(Labels.Tier(best.Tier), $"{best.Rr} RR · le {DateTimeOffset.FromUnixTimeMilliseconds(best.StartMs).LocalDateTime.ToString("d MMM", Fr)}", Theme.TierColor(best.Tier));
        ShowGoal(pts);
    }

    // ---------- Objectif de rang ----------

    /// <summary>Rang actuel, ou celui de la dernière partie classée si aucun n'a encore été lu.</summary>
    int CurrentTier => _t.MyRank?.Tier ?? 0;

    /// <summary>Premier rang au-dessus du tien.</summary>
    int LowestGoal => Math.Max(RankGoal.FirstTier, CurrentTier + 1);

    void SetGoal(int tier)
    {
        var cfg = _t.Store.Config;
        // la barre part du rang que tu avais en choisissant l'objectif, même si tu le changes ensuite
        if (cfg.GoalTier == 0 || tier == 0) cfg.GoalFrom = tier == 0 ? 0 : CurrentTier * 100;
        cfg.GoalTier = tier;
        _t.Store.SaveConfig();
        RefreshProgress();
    }

    void ShowGoal(List<RrPoint> pts)
    {
        int goal = _t.Store.Config.GoalTier, tier = CurrentTier;
        var title = goal > 0 ? "Objectif : " + Labels.Tier(goal) : "Objectif de rang";
        _goalSet.Visible = goal == 0 && tier < RankGoal.LastTier;
        _goalDown.Visible = goal > LowestGoal;
        _goalUp.Visible = goal > 0 && goal < RankGoal.LastTier;
        _goalClear.Visible = goal > 0;

        if (goal > 0 && tier >= goal) { _goalCard.Set(title, "Objectif atteint, bravo !", Theme.Win); _goalCard.SetBar(tier, goal, 0, goal * 100); return; }
        if (tier >= RankGoal.LastTier) { _goalCard.Set(title, "À partir d'Immortel, les paliers ne sont plus fixes : pas d'estimation possible."); return; }
        if (goal == 0) { _goalCard.Set(title, "Choisis un rang : Looker estime les victoires qu'il te manque."); return; }
        if (tier < 3) { _goalCard.Set(title, "L'estimation arrive dès que ton rang de l'acte en cours est connu."); return; }

        int value = tier * 100 + Math.Max(0, _t.MyRank.Rr);
        var e = RankGoal.Compute(value, goal, pts.Select(p => (RankedResult(p), p.RealDelta ?? p.Earned)).ToList());
        var text = $"Il manque {e.Missing} RR, soit {Plural(e.Straight, "victoire")} de suite" +
                   (e.Measured ? $" à {e.Gain:0} RR en moyenne." : $" en comptant {e.Gain:0} RR par victoire.");
        if (e.Games is { } games) text += $" À ton rythme actuel : environ {Plural(games, "partie")}, dont {Plural(e.Wins.Value, "victoire")}.";
        else if (e.Stuck) text += " À ton rythme actuel, ton RR n'avance pas.";
        _goalCard.Set(title, text);
        // redescendu sous le rang de départ (ou départ inconnu) : la barre repart du rang actuel
        int from = _t.Store.Config.GoalFrom;
        _goalCard.SetBar(tier, goal, from > 0 && from <= value ? from : tier * 100, value);
    }

    static string Plural(int n, string word) => $"{n} {word}{(n > 1 ? "s" : "")}";

    // ---------- Meilleurs moments ----------

    void RefreshMoments()
    {
        var me = _t.Me;
        var all = MyMatches().Where(m => Store.StandardQueue(m.Queue)).ToList();
        var games = _momentModes.Selected == 1 ? all.Where(m => m.Queue == "competitive").ToList() : all;
        var rows = new List<CardRow>();
        if (games.Count == 0)
        {
            foreach (var t in new[] { _mHour, _mDay, _mTilt }) t.Set("–");
            _moments.SetRows(rows);
            return;
        }

        void Section(string title, List<(string name, string sub, Totals stats)> lines)
        {
            rows.Add(CardRow.Heading(title, Theme.Muted));
            foreach (var (name, sub, s) in lines)
            {
                bool enough = s.Decided >= Moments.MinGames;
                var color = enough ? WrColor(s.WinRate) : Theme.Muted;
                rows.Add(new CardRow(
                    new Cell { Text = name, Sub = sub, Bold = true },
                    s.Games.ToString(),
                    s.Decided > 0 ? new Cell { Text = $"{s.WinRate:0} %", Pill = true, Color = color } : "–",
                    s.Decided > 0 ? $"{s.Wins} V - {s.Losses} D" : "–",
                    s.Games > 0 ? Kd(s.Kills, s.Deaths) : "–",
                    s.Games > 0 ? s.Acs.ToString("0") : "–")
                { Accent = color == Theme.Text ? Theme.Muted : color });
            }
        }
        static void Best(StatTile tile, List<(string name, string sub, Totals stats)> lines)
        {
            var known = lines.Where(l => l.stats.Decided >= Moments.MinGames).OrderByDescending(l => l.stats.WinRate).ThenByDescending(l => l.stats.Decided).ToList();
            if (known.Count < 2) { tile.Set("–", $"il faut {Moments.MinGames} parties sur 2 créneaux"); return; }
            tile.Set(known[0].name, $"{known[0].stats.WinRate:0} % de victoires sur {known[0].stats.Decided} parties", WrColor(known[0].stats.WinRate));
        }

        var hours = Moments.ByHour(games, me);
        var days = Moments.ByDay(games, me);
        var after = Moments.AfterTwoLosses(all, me);
        var tilt = new Totals(games.Where(m => after.Contains(m.MatchId)), me);
        var rest = new Totals(games.Where(m => !after.Contains(m.MatchId)), me);
        Best(_mHour, hours);
        Best(_mDay, days);
        if (tilt.Decided >= Moments.MinGames) _mTilt.Set($"{tilt.WinRate:0} %", $"de victoires, {rest.WinRate:0} % le reste du temps", WrColor(tilt.WinRate));
        else _mTilt.Set("–", $"{Plural(tilt.Decided, "partie")} sur {Moments.MinGames} nécessaires");

        Section("SELON L'HEURE", hours);
        Section("SELON LE JOUR", days);
        Section("APRÈS DEUX DÉFAITES", new() { ("Après 2 défaites d'affilée", "moins de 3 h après la précédente", tilt), ("Le reste du temps", null, rest) });
        _moments.SetRows(rows);
    }

    // ---------- Stats ----------

    void RefreshStats()
    {
        var me = _t.Me;
        var games = MyMatches(_statModes.Selected == 1 ? "competitive" : null).Where(m => Store.StandardQueue(m.Queue)).ToList();
        ShowRoundStats(games, me);
        ShowRecords(games, me);
        ShowActs(games, me);
        ShowDuos(games, me);
        ShowEconomy(games, me);
        ShowWeek(games, me);
    }

    void ShowRoundStats(List<MatchRecord> games, string me)
    {
        var (d, n) = RoundDetails.Sum(games, me);
        if (n == 0) foreach (var t in new[] { _sFirst, _sFirstDeath, _sClutch, _sMulti }) t.Set("–", "se remplit avec Valorant ouvert");
        else
        {
            _sFirst.Set(((double)d.FirstKills / n).ToString("0.0", Fr), $"par partie · {d.FirstKills} sur {Plural(n, "partie")}");
            _sFirstDeath.Set(((double)d.FirstDeaths / n).ToString("0.0", Fr), $"par partie · {d.FirstDeaths} au total");
            int wins = d.ClutchWins.Sum(), tries = d.ClutchTries.Sum();
            var best = string.Join(" · ", Enumerable.Range(0, 5).Where(i => d.ClutchWins[i] > 0).Select(i => $"{d.ClutchWins[i]} en 1v{i + 1}"));
            _sClutch.Set($"{wins} / {tries}", best.Length > 0 ? best : "seul contre un ou plusieurs");
            _sMulti.Set(d.Multi.Sum().ToString(), $"{d.Multi[0]} triples · {d.Multi[1]} quadruples · {d.Multi[2]} aces");
        }

        int total = d.Weapons.Values.Sum(w => w.Kills);
        _weapons.SetRows(d.Weapons.OrderByDescending(w => w.Value.Kills).Select(kv =>
        {
            var (id, w) = kv;
            bool gun = Guid.TryParse(id, out _);
            var name = id == RoundDetails.Ability ? "Compétences" : id == RoundDetails.Melee ? "Couteau" : _t.Store.WeaponNames.GetValueOrDefault(id, "Arme inconnue");
            return new CardRow(
                gun ? new Cell { Image = $"https://media.valorant-api.com/weapons/{id}/killstreamicon.png" } : "",
                new Cell { Text = name, Bold = true },
                w.Kills.ToString(),
                $"{100.0 * w.Kills / total:0} %",
                gun && w.Hits > 0 ? $"{100.0 * w.Head / w.Hits:0} %" : "–");
        }).ToList());
    }

    void ShowRecords(List<MatchRecord> games, string me)
    {
        string Where(MatchRecord m) => $"{_t.Store.Map(m.MapId)}, le {m.Start.ToString("d MMM", Fr)}";
        void Record(StatTile tile, Func<PlayerResult, double> value)
        {
            var best = games.MaxBy(m => value(m.Find(me)));
            if (best == null) tile.Set("–"); else tile.Set(value(best.Find(me)).ToString("0"), Where(best));
        }
        Record(_sKills, p => p.Kills);
        Record(_sAcs, p => p.Acs);
        Record(_sAdr, p => p.Adr);
        var (length, last) = Bests.WinStreak(games, me);
        _sStreak.Set(length > 0 ? Plural(length, "victoire") : "–", last != null ? "jusqu'au " + last.Start.ToString("d MMM", Fr) : "");
    }

    void ShowActs(List<MatchRecord> games, string me)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var acts = _t.Store.Acts.Where(a => a.StartMs <= now).TakeLast(2).ToList();
        if (acts.Count < 2) { _acts.SetRows(new()); return; }
        var cur = new Totals(games.Where(m => m.StartMs >= acts[1].StartMs), me);
        var old = new Totals(games.Where(m => m.StartMs >= acts[0].StartMs && m.StartMs < acts[1].StartMs), me);
        var rows = new List<CardRow> { CardRow.Heading($"{acts[1].Name} ({Plural(cur.Games, "partie")}) comparé à {acts[0].Name} ({Plural(old.Games, "partie")})".ToUpper(Fr), Theme.Muted) };
        void Line(string name, Func<Totals, double> value, string format, string unit)
        {
            double a = value(cur), b = value(old), diff = a - b;
            string F(double v) => v.ToString(format, Fr) + unit;
            bool both = cur.Games > 0 && old.Games > 0;
            bool same = F(Math.Abs(diff)) == F(0);
            rows.Add(new CardRow(
                new Cell { Text = name, Bold = true },
                cur.Games > 0 ? F(a) : "–",
                old.Games > 0 ? F(b) : "–",
                !both ? "–" : same ? new Cell { Text = "stable", Color = Theme.Muted } :
                    new Cell { Text = (diff > 0 ? "+" : "−") + F(Math.Abs(diff)), Color = diff > 0 ? Theme.Win : Theme.Loss }));
        }
        Line("Win rate", t => t.WinRate, "0", " %");
        Line("K/D", t => t.Kd, "0.00", "");
        Line("ACS", t => t.Acs, "0", "");
        Line("ADR", t => t.Adr, "0", "");
        Line("HS %", t => t.HsPct, "0", " %");
        _acts.SetRows(rows);
    }

    void ShowDuos(List<MatchRecord> games, string me)
    {
        var rows = games
            .SelectMany(m => m.Find(me) is { PartyId: not null } mine ? m.Players.Where(p => p.Puuid != me && p.PartyId == mine.PartyId).Select(p => (p.Puuid, p.Name, m)) : Enumerable.Empty<(string Puuid, string Name, MatchRecord m)>())
            .GroupBy(x => x.Puuid)
            .Select(g => (g.Key, name: _t.Store.Display(g.Key, g.First().Name, me, sameParty: true), s: new Totals(g.Select(x => x.m), me), last: g.Max(x => x.m.StartMs)))
            // les duos avec assez de parties d'abord : 1 victoire sur 1 ne fait pas un meilleur duo
            .OrderByDescending(x => x.s.Decided >= Moments.MinGames).ThenByDescending(x => x.s.WinRate).ThenByDescending(x => x.s.Games)
            .Take(50)
            .Select(x =>
            {
                bool enough = x.s.Decided >= Moments.MinGames;
                var color = enough ? WrColor(x.s.WinRate) : Theme.Muted;
                return new CardRow(
                    new Cell { Text = x.name, Sub = "dernière partie le " + DateTimeOffset.FromUnixTimeMilliseconds(x.last).LocalDateTime.ToString("d MMM", Fr), Bold = true },
                    x.s.Games.ToString(),
                    x.s.Decided > 0 ? new Cell { Text = $"{x.s.WinRate:0} %", Pill = true, Color = color } : "–",
                    $"{x.s.Wins} V - {x.s.Losses} D",
                    Kd(x.s.Kills, x.s.Deaths),
                    x.s.Acs.ToString("0"))
                { Accent = color == Theme.Text ? Theme.Muted : color, Tag = SheetTag(x.Key, x.name) };
            }).ToList();
        _duos.SetRows(rows);
    }

    // ---------- Agents ----------

    void RefreshAgents()
    {
        var me = _t.Me;
        string q = _agentModes.Selected switch { 1 => "competitive", 2 => "unrated", 3 => "swiftplay", _ => null };
        var rows = MyMatches(q).Where(m => Store.StandardQueue(m.Queue) && m.Find(me).Agent != null).GroupBy(m => m.Find(me).Agent)
            .Select(g => (agent: g.Key, s: new Totals(g, me), last: g.Max(m => m.StartMs)))
            .OrderByDescending(x => x.s.Games).ThenByDescending(x => x.s.WinRate)
            .Select(x =>
            {
                var s = x.s;
                var color = s.Decided > 0 ? WrColor(s.WinRate) : Theme.Muted;
                return new CardRow(
                    new Cell { Icons = new() { (x.agent, "", "") }, IconSize = 38 },
                    new Cell { Text = _t.Store.Agent(x.agent), Sub = "joué le " + DateTimeOffset.FromUnixTimeMilliseconds(x.last).LocalDateTime.ToString("d MMM", Fr), Bold = true },
                    s.Games.ToString(),
                    s.Decided > 0 ? new Cell { Text = $"{s.WinRate:0} %", Pill = true, Color = color } : "–",
                    $"{s.Wins} V - {s.Losses} D",
                    Kd(s.Kills, s.Deaths),
                    s.Acs.ToString("0"),
                    s.Adr.ToString("0"),
                    s.Shots > 0 ? $"{100.0 * s.Head / s.Shots:0} %" : "–")
                { Accent = color == Theme.Text ? Theme.Muted : color };
            }).ToList();
        _agentsList.SetRows(rows);
    }

    /// <summary>
    /// Vrai résultat d'une partie classée : d'après la partie enregistrée si on l'a,
    /// sinon d'après le RR (une défaite absorbée par le bouclier de rang donne 0 RR mais reste une défaite).
    /// </summary>
    bool? RankedResult(RrPoint p)
    {
        var me = _t.Me;
        if (p.MatchId != null && _t.Store.Matches.TryGetValue(p.MatchId, out var m) && m.Find(me) is { } mine)
            return m.WinningTeam == null ? null : mine.TeamId == m.WinningTeam;
        return p.Earned > 0 ? true : p.Earned < 0 || p.Shield ? false : null;
    }

    void RefreshMaps()
    {
        var me = _t.Me;
        string q = _mapModes.Selected switch { 1 => "competitive", 2 => "unrated", _ => null };
        var list = MyMatches(q).Where(m => m.MapId != null).ToList();
        var total = MySides(list, me);
        _sideSummary.Text = total.AtkPlayed + total.DefPlayed == 0
            ? "Attaque et défense : se remplit quand Valorant est ouvert."
            : $"Rounds gagnés  ·  {SideText("attaque", total.AtkWon, total.AtkPlayed)}  ·  {SideText("défense", total.DefWon, total.DefPlayed)}";
        var rows = list.GroupBy(m => m.MapId)
            .Select(g =>
            {
                var sides = MySides(g, me);
                var ps = g.Select(m => (m, p: m.Find(me))).ToList();
                int w = ps.Count(x => x.m.WinningTeam != null && x.p.TeamId == x.m.WinningTeam);
                int l = ps.Count(x => x.m.WinningTeam != null && x.p.TeamId != x.m.WinningTeam);
                double wr = w + l > 0 ? 100.0 * w / (w + l) : 0;
                int k = ps.Sum(x => x.p.Kills), d = ps.Sum(x => x.p.Deaths), head = ps.Sum(x => x.p.Head), shots = ps.Sum(x => x.p.Head + x.p.Body + x.p.Leg);
                double acs = (double)ps.Sum(x => x.p.Score) / Math.Max(1, ps.Sum(x => x.p.Rounds));
                var fav = ps.GroupBy(x => x.p.Agent).OrderByDescending(a => a.Count()).First().Key;
                return (games: g.Count(), wr, row: new CardRow(
                    new Cell { Text = _t.Store.Map(g.Key), Sub = "agent le plus joué : " + _t.Store.Agent(fav), Bold = true },
                    g.Count().ToString(),
                    w + l > 0 ? new Cell { Text = $"{wr:0} %", Pill = true, Color = WrColor(wr) } : "–",
                    SideCell(sides.AtkWon, sides.AtkPlayed),
                    SideCell(sides.DefWon, sides.DefPlayed),
                    $"{w} V - {l} D",
                    Kd(k, d),
                    acs.ToString("0"),
                    shots > 0 ? $"{100.0 * head / shots:0} %" : "–")
                { Accent = w + l == 0 ? Theme.Muted : WrColor(wr) == Theme.Text ? Theme.Muted : WrColor(wr), MapImage = _t.Store.MapImage(g.Key), Tag = g.Key });
            })
            .OrderByDescending(x => x.games).ThenByDescending(x => x.wr)
            .Select(x => x.row).ToList();
        _mapsList.SetRows(rows);
    }

    static SideTally MySides(IEnumerable<MatchRecord> matches, string me)
    {
        var sum = new SideTally();
        foreach (var m in matches)
            if (m.Sides != null && m.Find(me)?.TeamId is { } team && m.Sides.TryGetValue(team, out var s)) sum.Add(s);
        return sum;
    }

    static string SideText(string side, int won, int played) => played == 0 ? $"{side} –" : $"{side} {100.0 * won / played:0} % ({won} sur {played})";

    /// <summary>Un round se joue presque à pile ou face : les couleurs s'allument plus près de 50 % que pour les parties.</summary>
    static Cell SideCell(int won, int played)
    {
        if (played == 0) return "–";
        double pct = 100.0 * won / played;
        return new Cell { Text = $"{pct:0} %", Bar = (float)(pct / 100), Tooltip = $"{won} rounds gagnés sur {played}", Color = pct >= 53 ? Theme.Win : pct <= 47 ? Theme.Loss : Theme.Text };
    }

    string QueueFilterId() => _modes.Selected switch
    {
        1 => "competitive", 2 => "unrated", 3 => "swiftplay", 4 => "deathmatch", 5 => "premier", _ => null
    };

    void RefreshHistory()
    {
        var me = _t.Me;
        var list = MyMatches(QueueFilterId());
        _matches.SetRows(MatchRows(list));
        if (list.Count == 0) { _histSummary.Text = ""; return; }
        int w = 0, l = 0, k = 0, d = 0, score = 0, rounds = 0;
        foreach (var m in list)
        {
            var p = m.Find(me);
            if (m.WinningTeam != null) { if (p.TeamId == m.WinningTeam) w++; else l++; }
            k += p.Kills; d += p.Deaths; score += p.Score; rounds += p.Rounds;
        }
        _histSummary.Text = $"{list.Count} parties  ·  {w} victoires, {l} défaites ({(w + l > 0 ? 100.0 * w / (w + l) : 0):0} %)  ·  K/D {Kd(k, d)}  ·  ACS {(rounds > 0 ? (double)score / rounds : 0):0}";
    }

    // ---------- Joueurs ----------

    sealed class PersonAgg
    {
        public string Puuid, Name; public int Games, WithW, WithL, VsW, VsL, K, D, Score, Rounds, Head, Shots, Wins, Decided; public long Last;
    }

    void RefreshPeople()
    {
        var me = _t.Me;
        if (me == null) { _people.SetRows(new()); return; }
        var agg = new Dictionary<string, PersonAgg>();
        foreach (var m in _t.Store.Matches.Values)
        {
            var mine = m.Find(me);
            if (mine == null) continue;
            bool won = mine.TeamId == m.WinningTeam, draw = m.WinningTeam == null;
            foreach (var o in m.Players)
            {
                if (o.Puuid == me) continue;
                if (!agg.TryGetValue(o.Puuid, out var g)) agg[o.Puuid] = g = new PersonAgg();
                bool party = mine.PartyId != null && o.PartyId == mine.PartyId;
                g.Name = _t.Store.Display(o.Puuid, o.Name, me, party);
                g.Puuid = o.Puuid;
                g.Games++;
                if (!draw)
                {
                    g.Decided++;
                    if (o.TeamId == m.WinningTeam) g.Wins++;
                    if (o.TeamId == mine.TeamId) { if (won) g.WithW++; else g.WithL++; }
                    else { if (won) g.VsW++; else g.VsL++; }
                }
                g.K += o.Kills; g.D += o.Deaths; g.Score += o.Score; g.Rounds += o.Rounds;
                g.Head += o.Head; g.Shots += o.Head + o.Body + o.Leg;
                g.Last = Math.Max(g.Last, m.StartMs);
            }
        }
        var s = _search.Text.Trim();
        var rows = agg.Values
            .Where(g => s.Length > 0 ? g.Name.Contains(s, StringComparison.OrdinalIgnoreCase) : g.Games >= 2)
            .OrderByDescending(g => g.Games).ThenByDescending(g => g.Last).Take(300)
            .Select(g =>
            {
                double wr = g.Decided > 0 ? 100.0 * g.Wins / g.Decided : 0;
                return new CardRow(
                    new Cell { Text = g.Name, Sub = "vu le " + DateTimeOffset.FromUnixTimeMilliseconds(g.Last).LocalDateTime.ToString("d MMM yyyy", Fr), Bold = true },
                    g.Games.ToString(),
                    g.WithW + g.WithL > 0 ? new Cell { Text = $"{g.WithW} V - {g.WithL} D", Color = g.WithW >= g.WithL ? Theme.Win : Theme.Loss } : "–",
                    g.VsW + g.VsL > 0 ? new Cell { Text = $"{g.VsW} V - {g.VsL} D", Color = g.VsW >= g.VsL ? Theme.Win : Theme.Loss } : "–",
                    g.Decided > 0 ? new Cell { Text = $"{wr:0} %", Pill = true, Color = WrColor(wr) } : "–",
                    Kd(g.K, g.D),
                    (g.Rounds > 0 ? (double)g.Score / g.Rounds : 0).ToString("0"),
                    g.Shots > 0 ? $"{100.0 * g.Head / g.Shots:0} %" : "–") { Tag = SheetTag(g.Puuid, g.Name) };
            }).ToList();
        _people.SetRows(rows);
    }

    // ---------- Tableau des scores ----------

    void ShowScoreboard(MatchRecord m)
    {
        var me = _t.Me;
        var mine = m.Find(me);
        var f = new Form
        {
            Text = $"{_t.Store.Map(m.MapId)} · {Labels.Queue(m.Queue)} · {m.Start.ToString("dd/MM/yyyy HH:mm", Fr)}",
            Width = 1080, Height = 760, BackColor = Theme.Bg, ForeColor = Theme.Text, Font = Theme.Body,
            StartPosition = FormStartPosition.CenterParent, Icon = Icon, Padding = new Padding(20, 12, 20, 12)
        };
        f.HandleCreated += (_, _) => Theme.DarkTitleBar(f);
        var lv = new CardList(("", 60), ("Joueur", 240), ("Rang", 140), ("K / D / A", 130), ("ACS", 80), ("ADR", 80), ("HS %", 70), ("Déjà croisé", 200));
        var rows = new List<CardRow>();
        foreach (var team in m.Players.GroupBy(p => p.TeamId == mine?.TeamId).OrderByDescending(g => g.Key))
        {
            bool ally = team.Key;
            rows.Add(CardRow.Heading(ally ? "TON ÉQUIPE" : "ADVERSAIRES", ally ? Theme.Ally : Theme.Enemy));
            foreach (var p in team.OrderByDescending(p => p.Score))
            {
                bool party = mine?.PartyId != null && p.PartyId == mine.PartyId;
                rows.Add(new CardRow(
                    new Cell { Icons = new() { (p.Agent, _t.Store.Agent(p.Agent), "") }, IconSize = 36 },
                    new Cell { Text = _t.Store.Display(p.Puuid, p.Name, me, party) + (p.Puuid == me ? "  (toi)" : ""), Bold = true, Sub = party && p.Puuid != me ? "dans ton groupe" : null },
                    m.IsRanked ? RankCell(p.Tier, -1) : "–",
                    new Cell { Text = $"{p.Kills} / {p.Deaths} / {p.Assists}", Sub = $"K/D {Kd(p.Kills, p.Deaths)}" },
                    p.Acs.ToString("0"), p.Adr.ToString("0"), p.HsPct.ToString("0") + " %",
                    new Cell { Text = p.Puuid == me ? "" : _t.EncounterSummary(p.Puuid), Color = Theme.Muted })
                { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.Puuid == me, Tag = SheetTag(p.Puuid, _t.Store.Display(p.Puuid, p.Name, me, party)) });
            }
        }
        lv.SetRows(rows);
        lv.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        AddMatchViews(f, lv, m);
        f.ShowDialog(this);
        f.Dispose();
    }
}

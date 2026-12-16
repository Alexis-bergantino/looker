using System.Diagnostics;
using System.Globalization;

namespace ValoTracker;

public sealed class MainForm : Form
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
    readonly List<string> _warmup = new();
    readonly List<(NavButton btn, Control page)> _pages = new();

    // Partie en cours
    readonly Label _liveTitle = Heading("Pas de partie en cours");
    readonly Label _liveHint = Hint("Lance une partie : la liste se remplit dès la sélection d'agent, puis le win rate et les meilleurs agents de chacun arrivent joueur par joueur.");
    readonly CardList _finished = new(("#", 54), ("", 60), ("Joueur", 250), ("K / D / A", 140), ("ACS", 90), ("ADR", 80), ("HS %", 70), ("Rang", 150)) { Visible = false };
    readonly CardList _live = new(("", 60), ("Joueur", 220), ("Rang actuel", 140), ("Pic", 120), ("Win rate", 110), ("Top 3 agents", 200), ("Skins", 300)) { RowHeight = 60 };

    // 10 dernières
    readonly StatTile _tRank = new("Rang actuel", 230), _tWins = new("Victoires"), _tKd = new("K/D"), _tKda = new("K / D / A moyens", 220),
        _tAcs = new("ACS moyen"), _tAdr = new("ADR moyen"), _tHs = new("Headshots"), _tAgent = new("Agent favori", 230);
    readonly CardList _last10 = MatchList();

    // Historique
    readonly ChipBar _modes = new("Tous les modes", "Compétition", "Non classé", "Vélocité", "Combat à mort", "Premier");
    readonly Label _histSummary = Hint("");
    readonly CardList _matches = MatchList();

    // Joueurs
    readonly TextBox _search = new() { Width = 280, PlaceholderText = "Rechercher un joueur…", BackColor = Theme.Surface, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Body };
    // Progression
    readonly StatTile _pRank = new("Rang actuel", 230), _pDelta = new("RR sur la période", 210), _pRecord = new("Bilan classé", 190), _pBest = new("Meilleur rang atteint", 230);
    readonly RrChart _chart = new();

    // Cartes
    readonly ChipBar _mapModes = new("Tous les modes", "Compétition", "Non classé");
    readonly CardList _mapsList = new(("Carte", 220), ("Parties", 90), ("Win rate", 130), ("Bilan", 110), ("K/D", 80), ("ACS", 80), ("HS %", 70))
    { Empty = "Aucune partie enregistrée pour l'instant." };

    readonly CardList _people = new(("Joueur", 240), ("Parties", 80), ("Avec moi", 120), ("Contre moi", 120), ("Win rate", 110), ("K/D", 80), ("ACS", 80), ("HS %", 70));

    bool _quitting;
    readonly Label _updateLabel = new() { AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Body };
    readonly VButton _updateBtn = new("Rechercher une mise à jour");
    readonly VButton _releasesBtn = new("Ouvrir la page GitHub");
    Updater.Result _update;

    async Task UpdateClickAsync()
    {
        _updateBtn.Enabled = false;
        try
        {
            if (_update?.State != Updater.State.Available)
            {
                _updateLabel.Text = "Vérification sur GitHub…";
                ShowUpdate(await Updater.CheckAsync());
            }
            if (_update?.State == Updater.State.Available) await OfferUpdateAsync();
        }
        catch (Exception ex) { _updateLabel.Text = "Mise à jour impossible : " + ex.Message; }
        finally { if (!IsDisposed) _updateBtn.Enabled = true; }
    }

    /// <summary>Montre les nouveautés et propose d'installer ; l'installateur relance Looker ensuite.</summary>
    async Task OfferUpdateAsync()
    {
        using var dlg = new UpdateDialog(_update, Icon);
        dlg.ShowDialog(this);
        if (!dlg.UpdateNow) return;
        await Updater.DownloadAndInstallAsync(_update, s => { _updateLabel.Text = s; _status.Text = s; });
        _quitting = true;
        Close();
    }

    void ShowUpdate(Updater.Result r)
    {
        _update = r;
        _t.Store.Config.LastUpdateCheck = DateTime.UtcNow;
        _t.Store.SaveConfig();
        _updateLabel.Text = r.Message;
        _updateLabel.ForeColor = r.State == Updater.State.Available ? Theme.Win : r.State == Updater.State.UpToDate ? Theme.Text : Theme.Muted;
        _updateBtn.Text = r.State == Updater.State.Available ? $"Installer la version {r.Latest}" : "Rechercher une mise à jour";
        _updateBtn.Width = TextRenderer.MeasureText(_updateBtn.Text, _updateBtn.Font).Width + 36;
        _releasesBtn.Visible = r.State is Updater.State.Private or Updater.State.Error;
    }
    readonly Label _serverLabel = new() { AutoSize = true, ForeColor = Theme.Text, Font = Theme.BodyBold };
    public bool SplashEnabled => _t.Store.Config.ShowSplash;

    public MainForm()
    {
        Text = "Looker";
        Width = 1240; Height = 760;
        MinimumSize = new Size(980, 560);
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body;
        Icon = Brand.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        if (TestMode) { StartPosition = FormStartPosition.Manual; Location = new Point(-4000, -4000); }

        Controls.Add(_content);
        Controls.Add(BuildHeader());
        Controls.Add(_status);

        AddPage("Partie en cours", LivePage());
        AddPage("10 dernières", Last10Page());
        AddPage("Progression", ProgressPage());
        AddPage("Cartes", MapsPage());
        AddPage("Historique", HistoryPage());
        AddPage("Joueurs", PeoplePage());
        AddPage("Réglages", SettingsPage());
        // Décor de fond : les conteneurs unis deviennent transparents pour le laisser voir
        Backdrop.Host = this;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        _live.Empty = "En attente d'une partie…";
        MakeSeeThrough(this);
        var pageArg = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--page="));
        ShowPage(pageArg != null && int.TryParse(pageArg[7..], out var pi) && pi < _pages.Count ? pi : 0);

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
        WebImages.Updated += () => Ui(() => _live.Repaint());
        AgentBanners.Updated += () => Ui(() => { _live.Repaint(); _finished.Repaint(); });
        _t.SessionEnded += start => Ui(() => { if (_t.Store.Config.SessionRecap && _t.Me != null) SessionRecap.TryShow(_t.Store, _t.Me, start); });
        _t.ValorantStarted += () => Ui(() => { if (_t.Store.Config.OpenWithValorant && !Visible) RestoreFromTray(); });

        _t.Store.Load();
        _t.Demo = Environment.GetCommandLineArgs().Contains("--demo");
        var di = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--demo-index="));
        if (di != null) int.TryParse(di[13..], out _t.DemoIndex);
        RefreshAll();

        _timer.Interval = 1000; // premier tour rapide, ensuite l'intervalle est fixé par le Tracker
        _timer.Tick += async (_, _) =>
        {
            _timer.Stop();
            await _t.TickAsync();
            _timer.Interval = _t.IntervalMs;
            _timer.Start();
        };
        _timer.Start();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(this); }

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
        // Une fois l'interface affichée, on rend au système la mémoire du démarrage.
        BeginInvoke(new Action(Theme.TrimMemory));
        if (!TestMode && _t.Store.Config.DailyUpdateCheck && (DateTime.UtcNow - _t.Store.Config.LastUpdateCheck).TotalHours >= 24)
            BeginInvoke(new Action(async () =>
            {
                var r = await Updater.CheckAsync();
                if (IsDisposed) return;
                ShowUpdate(r);
                if (r.State == Updater.State.Available)
                {
                    _status.Text = $"Nouvelle version {r.Latest} disponible : Réglages > Installer la version {r.Latest}.";
                    // Pas de fenêtre par-dessus le jeu : en partie ou caché, juste une notification
                    bool inGame = System.Diagnostics.Process.GetProcessesByName("VALORANT-Win64-Shipping").Length > 0;
                    if (Visible && !inGame) await OfferUpdateAsync();
                    else _tray.ShowBalloonTip(4000, "Looker", $"La version {r.Latest} est disponible : ouvre Looker > Réglages > Installer.", ToolTipIcon.None);
                }
            }));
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
                var swW = Stopwatch.StartNew();
                CreateHandles(pg);
                pg.SendToBack(); pg.Visible = true; pg.Visible = false;
                _warmup.Add($"préchauffage onglet {i} : {swW.ElapsedMilliseconds} ms");
            }
            Theme.TrimMemory();   // rend au système la mémoire temporaire du préchauffage
        }));
        // Test : durée du premier affichage de chaque onglet (puis du deuxième), écrite dans un fichier
        var timeFile = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--time-pages="))?[13..];
        if (TestMode && timeFile != null)
            BeginInvoke(new Action(async () =>
            {
                await Task.Delay(1500);
                var lines = new List<string>();
                for (int pass = 1; pass <= 2; pass++)
                    for (int i = 0; i < _pages.Count; i++)
                    {
                        var sw = Stopwatch.StartNew();
                        ShowPage(i); var tShow = sw.ElapsedMilliseconds; Update();
                        lines.Add($"passe {pass} onglet {i} : {sw.ElapsedMilliseconds} ms (affichage {tShow} ms, dessin {sw.ElapsedMilliseconds - tShow} ms)");
                    }
                File.WriteAllLines(timeFile, lines.Concat(_warmup));
                _quitting = true; Close();
            }));
        // Test : images figées du glissement de la pastille (Partie en cours -> Historique)
        var navDir = Environment.GetCommandLineArgs().FirstOrDefault(a => a.StartsWith("--render-nav="))?[13..];
        if (TestMode && navDir != null)
            BeginInvoke(new Action(() =>
            {
                ShowPage(0);
                _navGroup.FixedProgress = null;
                ShowPage(4);
                foreach (var p in new[] { 0.0, 0.15, 0.3, 0.5, 0.75, 1.0 })
                {
                    _navGroup.FixedProgress = p;
                    using var bmp = new Bitmap(_nav.Width, _nav.Height);
                    _nav.DrawToBitmap(bmp, new Rectangle(0, 0, _nav.Width, _nav.Height));
                    bmp.Save(Path.Combine(navDir, $"nav_{p:0.00}.png"));
                }
                _quitting = true; Close();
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
        if (TestMode && Environment.GetCommandLineArgs().Contains("--test-recap") && _t.Me != null)
        {
            var last = MyMatches().FirstOrDefault();
            if (last != null) SessionRecap.TryShow(_t.Store, _t.Me, last.StartMs - 3 * 3_600_000L);
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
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
        if (WindowState == FormWindowState.Minimized) Theme.TrimMemory();
        else Invalidate(true);   // le décor de fond suit la taille de la fenêtre
    }

    public void ShowFromOtherInstance() => Ui(RestoreFromTray);

    void RestoreFromTray() { Show(); WindowState = FormWindowState.Normal; Activate(); }

    void Ui(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke(a); else a();
    }

    void RepaintIcons()
    {
        _live.Repaint(); _finished.Repaint(); _last10.Repaint(); _matches.Repaint(); _tAgent.Invalidate();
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
        header.Controls.Add(_nav);
        header.Controls.Add(logo);
        return header;
    }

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

    void ShowPage(int index)
    {
        _navGroup.Select(_pages[index].btn);
        for (int i = 0; i < _pages.Count; i++)
        {
            _pages[i].page.Visible = i == index;
        }
    }

    static Label Heading(string text) => new()
    {
        Text = text, Font = Theme.Title, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 44, TextAlign = ContentAlignment.BottomLeft
    };

    static Label Hint(string text) => new()
    {
        Text = text, Font = Theme.Body, ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 36, TextAlign = ContentAlignment.MiddleLeft
    };

    static ComboBox DarkCombo(int width) => new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = width, FlatStyle = FlatStyle.Flat,
        BackColor = Theme.Surface, ForeColor = Theme.Text, Font = Theme.Body, Margin = new Padding(0, 4, 0, 0)
    };

    static CardList MatchList() => new(("", 64), ("Carte", 210), ("Résultat", 150), ("K / D / A", 140), ("ACS", 90), ("ADR", 90), ("HS %", 70))
    { Empty = "Aucune partie pour l'instant. Lance Valorant : tes 20 dernières parties seront importées automatiquement." };

    static Panel Spacer(int h) => new() { Dock = DockStyle.Top, Height = h, BackColor = Theme.Bg };

    /// <summary>Empile des contrôles de haut en bas (le dernier remplit l'espace restant).</summary>
    static Panel Stack(params Control[] items)
    {
        var p = new Panel { BackColor = Theme.Bg };
        for (int i = items.Length - 1; i >= 0; i--) p.Controls.Add(items[i]);
        return p;
    }

    Control LivePage()
    {
        _live.RowActivated += r => { if (r.Tag is LivePlayer p && (p.IsMe || !p.Incognito)) OpenSheet(p.Puuid, p.Name); };
        _finished.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        return Stack(_liveTitle, Spacer(6), _finished, _live);
    }

    void OpenSheet(string puuid, string name)
    {
        if (puuid == null) return;
        if (puuid != _t.Me && _t.Store.Players.TryGetValue(puuid, out var k) && k.Incognito) return; // on respecte le mode masqué
        using var f = new PlayerSheet(_t, puuid, string.IsNullOrEmpty(name) || name == "#" ? "Joueur" : name, Icon);
        f.ShowDialog(this);
    }

    Control Last10Page()
    {
        var tiles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Bg, Padding = new Padding(0, 6, 0, 0) };
        tiles.Controls.AddRange(new Control[] { _tRank, _tWins, _tKd, _tKda, _tAcs, _tAdr, _tHs, _tAgent });
        _last10.RowActivated += r => { if (r.Tag is MatchRecord m) ShowScoreboard(m); };
        return Stack(Heading("Mes 10 dernières parties"), Spacer(6), tiles, Spacer(6), _last10);
    }

    Control ProgressPage()
    {
        var tiles = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Bg, Padding = new Padding(0, 6, 0, 0) };
        tiles.Controls.AddRange(new Control[] { _pRank, _pDelta, _pRecord, _pBest });
        _chart.MapName = m => _t.Store.Map(m);
        _chart.ResultOf = RankedResult;
        var chartBox = new Panel { BackColor = Theme.Bg, Dock = DockStyle.Fill, Padding = new Padding(0, 6, 0, 0) };
        chartBox.Controls.Add(_chart);
        return Stack(Heading("Progression du RR"), Spacer(6), tiles, chartBox);
    }

    Control MapsPage()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _mapModes.Changed += _ => RefreshMaps();
        bar.Controls.Add(_mapModes);
        return Stack(Heading("Mes stats par carte"), Spacer(6), bar, Spacer(4), _mapsList);
    }

    Control HistoryPage()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, BackColor = Theme.Bg, WrapContents = false };
        _modes.Changed += _ => RefreshHistory();
        var sync = new VButton("Actualiser") { Margin = new Padding(8, 3, 0, 0) };
        sync.Click += async (_, _) =>
        {
            if (!_t.Api.Connected) { _status.Text = "Lance Valorant pour récupérer l'historique."; return; }
            sync.Enabled = false; await _t.SyncHistoryAsync(20); sync.Enabled = true;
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
        var flow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Bg, Padding = new Padding(0, 10, 0, 0) };

        _serverLabel.Margin = new Padding(0, 4, 0, 0);
        flow.Controls.Add(_serverLabel);

        var ranks = new Toggle { Text = "Afficher le rang, le win rate et les agents des autres joueurs en partie (jamais pour les joueurs masqués)", AutoSize = true, Initial = cfg.ShowLiveRanks, Margin = new Padding(0, 18, 0, 0) };
        ranks.CheckedChanged += (_, _) => { cfg.ShowLiveRanks = ranks.Checked; _t.Store.SaveConfig(); };
        flow.Controls.Add(ranks);

        var tray = new Toggle { Text = "Fermer la fenêtre = réduire dans la zone de notification", AutoSize = true, Initial = cfg.MinimizeToTray, Margin = new Padding(0, 10, 0, 0) };
        tray.CheckedChanged += (_, _) => { cfg.MinimizeToTray = tray.Checked; _t.Store.SaveConfig(); };
        flow.Controls.Add(tray);

        var auto = new Toggle { Text = "Ouvrir Looker automatiquement quand Valorant se lance", AutoSize = true, Initial = cfg.OpenWithValorant, Margin = new Padding(0, 10, 0, 0) };
        auto.CheckedChanged += (_, _) => { cfg.OpenWithValorant = auto.Checked; _t.Store.SaveConfig(); AutoStart.Set(auto.Checked); };
        flow.Controls.Add(auto);
        flow.Controls.Add(new Label { Text = "Looker démarre caché avec Windows et ne s'affiche qu'au lancement de Valorant. En attendant, il ne fait qu'un petit test toutes les 15 s.", AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(18, 2, 0, 0) });

        var recap = new Toggle { Text = "Afficher un récap de session quand Valorant se ferme", AutoSize = true, Initial = cfg.SessionRecap, Margin = new Padding(0, 10, 0, 0) };
        recap.CheckedChanged += (_, _) => { cfg.SessionRecap = recap.Checked; _t.Store.SaveConfig(); };
        flow.Controls.Add(recap);

        var splash = new Toggle { Text = "Jouer l'animation d'ouverture", AutoSize = true, Initial = cfg.ShowSplash, Margin = new Padding(0, 10, 0, 0) };
        splash.CheckedChanged += (_, _) => { cfg.ShowSplash = splash.Checked; _t.Store.SaveConfig(); };
        flow.Controls.Add(splash);

        flow.Controls.Add(new Label { Text = "MISES À JOUR", Font = Theme.Section, ForeColor = Theme.Text, AutoSize = true, Margin = new Padding(0, 24, 0, 6) });
        _updateLabel.Text = $"Version installée : {Updater.Current}";
        var daily = new Toggle { Text = "Vérifier chaque jour s'il existe une nouvelle version et me la proposer", Initial = cfg.DailyUpdateCheck, Margin = new Padding(0, 0, 0, 6) };
        daily.CheckedChanged += (_, _) => { cfg.DailyUpdateCheck = daily.Checked; _t.Store.SaveConfig(); };
        flow.Controls.Add(daily);
        flow.Controls.Add(_updateLabel);
        var updRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 8, 0, 0) };
        _updateBtn.Click += async (_, _) => await UpdateClickAsync();
        _releasesBtn.Click += (_, _) => Updater.OpenReleasesPage();
        _releasesBtn.Visible = false;
        _releasesBtn.Margin = new Padding(10, 0, 0, 0);
        updRow.Controls.Add(_updateBtn);
        updRow.Controls.Add(_releasesBtn);
        flow.Controls.Add(updRow);

        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Bg, Margin = new Padding(0, 20, 0, 0) };
        var quit = new VButton("Quitter Looker") { Secondary = true, Margin = new Padding(0, 0, 10, 0) };
        quit.Click += (_, _) => { _quitting = true; Close(); };
        actions.Controls.Add(quit);

        var open = new VButton("Ouvrir le dossier des données") { Secondary = true, Margin = Padding.Empty };
        open.Click += (_, _) => Process.Start(new ProcessStartInfo("explorer.exe", Store.Dir) { UseShellExecute = true });
        actions.Controls.Add(open);
        flow.Controls.Add(actions);

        // Avertissement : hauteur calculée d'après le texte (un Label auto-dimensionné coupait la dernière ligne)
        const string disclaimer = "Looker lit les données que le client Riot déjà connecté sur ce PC met à disposition en local. " +
                   "Il ne demande aucun identifiant, ne lit pas la mémoire du jeu et n'envoie tes données nulle part : " +
                   "tout reste dans le dossier des données. Outil non officiel, non approuvé par Riot Games.";
        var textSize = TextRenderer.MeasureText(disclaimer, Theme.Body, new Size(760, 0), TextFormatFlags.WordBreak);
        flow.Controls.Add(new Label
        {
            AutoSize = false, Size = new Size(770, textSize.Height + 8), ForeColor = Theme.Muted, Font = Theme.Body, Margin = new Padding(0, 24, 0, 16),
            Text = disclaimer
        });
        // Page défilante : tout le texte reste lisible même sur une petite fenêtre
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, 24) };
        scroll.HandleCreated += (_, _) => Theme.SetWindowTheme(scroll.Handle, "DarkMode_Explorer", null);
        scroll.Controls.Add(flow);
        return Stack(Heading("Réglages"), scroll);
    }

    // ---------- Partie en cours ----------

    void ShowLive(List<LivePlayer> players, string title)
    {
        _liveTitle.Text = title;
        _finished.Visible = false; _live.Visible = true;
        _liveHint.Text = $"Win rate et meilleurs agents sur les 10 dernières parties classiques de chacun. « SMURF ? » = compte de niveau {Tracker.SmurfMaxLevel} ou moins avec de très grosses stats. Clique sur un joueur pour sa fiche.";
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
                    p.Games == 0 ? "–" : new Cell { Text = $"{100 * p.Wins / p.Games} %", Sub = $"{p.Wins} V sur {p.Games}", Pill = true, Color = WrColor(100.0 * p.Wins / p.Games) };
                Cell top3 = hidden ? "–" : p.Games < 0 ? new Cell { Text = "…", Color = Theme.Muted } : p.TopAgents.Count == 0 ? "–" :
                    new Cell { Icons = p.TopAgents.Select(a => (a.agent, _t.Store.Agent(a.agent), $"{a.wins}V")).ToList(), IconSize = 30, Color = Theme.Text };

                rows.Add(new CardRow(
                    new Cell { Icons = new() { (p.AgentId, _t.Store.Agent(p.AgentId), "") }, IconSize = 40 },
                    new Cell { Text = (p.Name ?? "?") + (p.IsMe ? "  (toi)" : ""), Sub = subParts.Count > 0 ? string.Join("  ·  ", subParts) : null, Bold = true, Badge = p.PartyGroup > 0 ? PartyLabel(p.PartySize) : null, BadgeColor = PartyColor(p.PartyGroup) },
                    RankCell(p.RankNow, p.Rr),
                    RankCell(p.RankPeak, -1),
                    wr,
                    top3,
                    SkinsCell(p))
                { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.IsMe, Tag = p, Banner = p.AgentId });
                if (p.Smurf && !hidden)
                {
                    rows[^1].Cells[1].Badge2 = "SMURF ?";
                    rows[^1].Cells[1].Badge2Color = Theme.Red;
                }
            }
        }
        _live.SetRows(rows);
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
        _liveHint.Text = "Classement des 10 joueurs selon leur ACS (score de combat moyen) dans cette partie. Clique sur un joueur pour sa fiche.";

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
            { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.Puuid == me, Tag = (p.Puuid, name), Banner = p.Agent });
        }
        _finished.SetRows(rows);
        _live.Visible = false; _finished.Visible = true;
    }

    static readonly Color[] PartyColors =
    {
        Color.FromArgb(255, 184, 77), Color.FromArgb(170, 130, 255), Color.FromArgb(90, 170, 255),
        Color.FromArgb(255, 120, 190), Color.FromArgb(160, 220, 90)
    };
    static Color PartyColor(int g) => g <= 0 ? Theme.Muted : PartyColors[(g - 1) % PartyColors.Length];
    static string PartyLabel(int size) => size switch { 2 => "DUO", 3 => "TRIO", 4 => "GROUPE DE 4", _ => $"GROUPE DE {size}" };

    /// <summary>Vignettes des skins les plus rares, détail complet au survol.</summary>
    static Cell SkinsCell(LivePlayer p)
    {
        if (p.Skins == null) return new Cell { Text = "–", Color = Theme.Muted };
        var special = p.Skins.Where(s => !s.IsDefault).OrderByDescending(s => s.TierRank).ToList();
        var tip = string.Join("\n", p.Skins.Select(s => $"{s.Weapon} : {s.Name}" + (s.IsDefault ? "" : $"  ({s.TierName})")));
        return new Cell { Skins = special, Tooltip = tip.Length > 0 ? tip : null };
    }

    static Cell RankCell(int tier, int rr) => tier < 0 ? "–" : new Cell
    {
        Text = Labels.Tier(tier), Pill = true, Color = Theme.TierColor(tier),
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
        _serverLabel.Text = region == null
            ? "Serveur : détecté automatiquement au lancement de Valorant"
            : $"Serveur : {RegionName(region)}  (détecté automatiquement)";
        RefreshLast10();
        RefreshProgress();
        RefreshMaps();
        RefreshHistory();
        RefreshPeople();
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
            { Tag = m, Accent = res });
        }
        return rows;
    }

    static string Kd(int k, int d) => (d > 0 ? (double)k / d : k).ToString("0.00", Fr);

    void RefreshLast10()
    {
        var me = _t.Me;
        var list = MyMatches().Take(10).ToList();
        _last10.SetRows(MatchRows(list));

        if (_t.MyRank >= 0)
            _tRank.Set(Labels.Tier(_t.MyRank), (_t.MyRr >= 0 && _t.MyRank > 2 ? $"{_t.MyRr} RR  ·  " : "") + "pic " + Labels.Tier(_t.MyPeak), Theme.TierColor(_t.MyRank));
        else _tRank.Set("–", "s'affiche quand Valorant est lancé");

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

    void RefreshProgress()
    {
        var pts = _t.Store.Rr.OrderBy(p => p.StartMs).TakeLast(40).ToList();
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
        if (_t.MyRank >= 0)
            _pRank.Set(Labels.Tier(_t.MyRank), _t.MyRr >= 0 && _t.MyRank > 2 ? $"{_t.MyRr} RR" : "", Theme.TierColor(_t.MyRank));
        else if (pts.Count > 0) _pRank.Set(Labels.Tier(pts[^1].Tier), $"{pts[^1].Rr} RR", Theme.TierColor(pts[^1].Tier));
        else _pRank.Set("–", "s'affiche quand Valorant est lancé");
        if (pts.Count == 0) { _pDelta.Set("–"); _pRecord.Set("–"); _pBest.Set("–"); return; }
        // Bouclier de rang : défaite annoncée par Riot mais rang et RR inchangés
        for (int i = 1; i < pts.Count; i++)
        {
            pts[i].RealDelta = pts[i].Value - pts[i - 1].Value;
            if (pts[i].Earned < 0 && pts[i].RealDelta > pts[i].Earned) pts[i].Shield = true;
        }
        int sum = pts[^1].Value - (pts[0].Value - (pts[0].Shield ? 0 : pts[0].Earned));
        _pDelta.Set($"{(sum >= 0 ? "+" : "")}{sum} RR", $"sur {pts.Count} parties classées", sum >= 0 ? Theme.Win : Theme.Loss);
        int w = pts.Count(p => RankedResult(p) == true), l = pts.Count(p => RankedResult(p) == false);
        _pRecord.Set($"{w} V  ·  {l} D", $"{(w + l > 0 ? 100.0 * w / (w + l) : 0):0} % de victoires", WrColor(w + l > 0 ? 100.0 * w / (w + l) : 0));
        var best = pts.OrderByDescending(p => p.Value).First();
        _pBest.Set(Labels.Tier(best.Tier), $"{best.Rr} RR · le {DateTimeOffset.FromUnixTimeMilliseconds(best.StartMs).LocalDateTime.ToString("d MMM", Fr)}", Theme.TierColor(best.Tier));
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
        var rows = MyMatches(q).Where(m => m.MapId != null).GroupBy(m => m.MapId)
            .Select(g =>
            {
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
                    $"{w} V - {l} D",
                    Kd(k, d),
                    acs.ToString("0"),
                    shots > 0 ? $"{100.0 * head / shots:0} %" : "–")
                { Accent = w + l == 0 ? Theme.Muted : WrColor(wr) == Theme.Text ? Theme.Muted : WrColor(wr) });
            })
            .OrderByDescending(x => x.games).ThenByDescending(x => x.wr)
            .Select(x => x.row).ToList();
        _mapsList.SetRows(rows);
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
                    (g.Shots > 0 ? 100.0 * g.Head / g.Shots : 0).ToString("0")) { Tag = (g.Puuid, g.Name) };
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
                { Accent = ally ? Theme.Ally : Theme.Enemy, Strong = p.Puuid == me, Tag = (p.Puuid, _t.Store.Display(p.Puuid, p.Name, me, party)) });
            }
        }
        lv.SetRows(rows);
        lv.RowActivated += r => { if (r.Tag is ValueTuple<string, string> t) OpenSheet(t.Item1, t.Item2); };
        f.Controls.Add(lv);
        f.ShowDialog(this);
        f.Dispose();
    }
}

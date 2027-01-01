using System.Diagnostics;
using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>
/// Boucle de suivi. Pensée pour coûter presque rien :
///  - Valorant fermé : un simple test de processus toutes les 15 s, aucune requête réseau.
///  - Valorant ouvert : lecture de la présence locale toutes les 5 s (requête sur 127.0.0.1 seulement).
///  - Les requêtes aux serveurs Riot ne partent que lors d'un changement d'état
///    (sélection d'agent, début de partie, fin de partie).
/// </summary>
public sealed class Tracker
{
    public RiotApi Api { get; } = new();
    public Store Store { get; } = new();

    public event Action<string> Status;
    public event Action<List<LivePlayer>, string> LiveChanged;   // joueurs, titre (carte / phase)
    public event Action MatchesChanged;
    /// <summary>Carte de la partie affichée, null hors des modes classiques.</summary>
    public string LiveMap { get; private set; }
    public event Action ValorantStarted;
    /// <summary>Valorant s'est fermé ; paramètre = début de la session (ms Unix).</summary>
    public event Action<long> SessionEnded;
    long _sessionStartMs;

    /// <summary>Récupère l'évolution du RR des 20 dernières parties classées.</summary>
    public async Task SyncRrAsync()
    {
        if (!Api.Connected) return;
        var j = await Api.RemoteGetAsync($"{Api.Pd}/mmr/v1/players/{Api.Puuid}/competitiveupdates?startIndex=0&endIndex=20&queue=competitive");
        if (j?["Matches"] is not System.Text.Json.Nodes.JsonArray arr) return;
        var pts = arr.Where(x => x != null).Select(x => new RrPoint
        {
            MatchId = (string)x["MatchID"],
            Puuid = Api.Puuid,
            StartMs = (long?)x["MatchStartTime"] ?? 0,
            Map = (string)x["MapID"],
            Tier = (int?)x["TierAfterUpdate"] ?? 0,
            Rr = (int?)x["RankedRatingAfterUpdate"] ?? 0,
            Earned = (int?)x["RankedRatingEarned"] ?? 0,
            Shield = (bool?)x["WasDerankProtected"] ?? false
        }).Where(p => p.Tier > 0);
        if (Store.MergeRr(pts)) MatchesChanged?.Invoke();
    }
    bool _wasRunning;

    string _state;
    string _liveMatchId;
    string _finishedMatchId;   // dernière partie suivie en live, en attente de ses stats finales

    /// <summary>Partie suivie en live terminée : ses stats finales sont disponibles.</summary>
    public event Action<MatchRecord> MatchFinished;

    /// <summary>Une sélection d'agent ou une partie commence.</summary>
    public event Action GameStarting;
    /// <summary>Retour dans les menus, stats finales et RR arrivés : le bilan de la partie peut s'afficher.</summary>
    public event Action<MatchRecord> MatchRecapReady;

    MatchRecord _recap;        // partie finie dont le bilan n'a pas encore été montré
    int _recapTries;
    DateTime _nextRecap;

    /// <summary>Annonce le bilan. Le RR arrive parfois après les stats : on l'attend un peu, sans insister.</summary>
    async Task AnnounceRecapAsync()
    {
        bool NoRr() => _recap.Queue == "competitive" && MyRank?.Tier > 2 && !Store.Rr.Any(p => p.MatchId == _recap.MatchId);
        if (NoRr() && _recapTries > 0)
        {
            await SyncRrAsync();
            if (!NoRr()) await RefreshMyRankAsync();   // le rang lu avant était celui d'avant la partie
        }
        if (NoRr() && ++_recapTries < 4) { _nextRecap = DateTime.UtcNow.AddSeconds(15); return; }
        var m = _recap;
        // Une sélection d'agent a pu commencer pendant les requêtes : rien par-dessus le jeu
        if (await Api.GetLoopStateAsync() is "PREGAME" or "INGAME") return;
        _recap = null;
        var later = DateTime.UtcNow.AddSeconds(25);   // une alerte boutique ne doit pas remplacer le bilan à l'écran
        if (_nextExtras < later) _nextExtras = later;
        MatchRecapReady?.Invoke(m);
    }

    // ---------- Boutique et battle pass ----------

    /// <summary>Boutique ou battle pass mis à jour.</summary>
    public event Action ExtrasChanged;
    /// <summary>Des skins que tu veux sont en vente.</summary>
    public event Action<List<ShopOffer>> WishedOnSale;
    DateTime _nextExtras;
    BattlePass _passDefinition;
    bool _passStale;           // une partie a pu faire avancer le battle pass

    /// <summary>Dans les menus seulement : la boutique une fois par jour, le battle pass à la connexion puis après chaque partie.</summary>
    async Task RefreshExtrasAsync()
    {
        _nextExtras = DateTime.UtcNow.AddMinutes(10);   // en cas d'échec
        var x = Store.Extras;
        bool shopDue = x.Shop?.Stale(Api.Puuid) != false, ok = true;
        if (shopDue) ok = await LoadShopAsync();
        if (_passStale) { if (await LoadPassAsync()) _passStale = false; else ok = false; }
        Store.SaveExtras();
        ExtrasChanged?.Invoke();
        if (ok) _nextExtras = x.Shop.EndsUtc.AddSeconds(30);
        AnnounceWishes();
    }

    DateTime _nextOfflineShop;

    /// <summary>
    /// Jeu fermé et boutique périmée : le client Riot seul suffit pour lire la nouvelle.
    /// Client fermé : rien ne part sur le réseau, on regarde de nouveau une minute plus tard.
    /// </summary>
    async Task ShopWithoutGameAsync()
    {
        _nextOfflineShop = DateTime.UtcNow.AddMinutes(1);
        Api.FallbackRegion = Store.Config.Region;
        try
        {
            if (!await Api.ConnectAsync()) return;
            _nextOfflineShop = DateTime.UtcNow.AddMinutes(10);   // les serveurs Riot ne sont pas relancés plus souvent
            if (Store.Config.MyPuuid != Api.Puuid) { Store.Config.MyPuuid = Api.Puuid; Store.SaveConfig(); MatchesChanged?.Invoke(); }
            if (!await LoadShopAsync()) return;
            Store.SaveExtras();
            ExtrasChanged?.Invoke();
            AnnounceWishes();
        }
        finally { Api.Reset(); }
    }

    async Task<bool> LoadShopAsync()
    {
        var j = await Api.GetShopAsync();
        if (j == null) return false;
        var cat = await Store.SkinsAsync();
        bool unknown = false;
        ShopOffer Describe(string id) { var o = cat?.Describe(id); unknown |= o == null; return o; }
        var shop = Shop.Parse(j, Api.Puuid, DateTime.UtcNow, Describe);
        if (unknown && cat != null && (DateTime.UtcNow - cat.Updated).TotalHours >= 6)   // skin sorti depuis le dernier catalogue
        {
            cat = await Store.SkinsAsync(force: true);
            shop = Shop.Parse(j, Api.Puuid, DateTime.UtcNow, Describe);
        }
        Theme.TrimMemory();
        if (shop == null) return false;
        if (cat != null)
        {
            foreach (var w in Store.Config.Wishlist) w.Icon = cat.Describe(w.Id)?.Icon ?? w.Icon;   // image changée depuis l'ajout
            Store.SaveConfig();
        }
        if (Store.Extras.Shop is { } old && old.Puuid == shop.Puuid && old.EndsUtc > DateTime.UtcNow) shop.Alerted = old.Alerted;   // mêmes offres, relues
        Store.Extras.Shop = shop;
        return true;
    }

    async Task<bool> LoadPassAsync()
    {
        if (_actId == null) return true;   // acte inconnu : rien à chercher
        var pass = _passDefinition ?? Store.Extras.Pass;
        if (pass?.ActId != _actId)
        {
            var catalog = await Api.PublicGetAsync("https://valorant-api.com/v1/contracts?language=fr-FR");   // gros fichier : une fois par acte
            if (catalog == null) return false;
            pass = _passDefinition = BattlePass.FromCatalog(catalog, _actId);
            if (pass == null) return true;   // pas encore publié : on reverra à la prochaine partie
        }
        if (!pass.Update(await Api.GetContractsAsync(), Api.Puuid, DateTime.UtcNow)) return false;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        pass.StartMs = Store.Acts.LastOrDefault(a => a.StartMs <= now)?.StartMs ?? 0;
        pass.EndMs = Store.Acts.FirstOrDefault(a => a.StartMs > now)?.StartMs ?? 0;
        Store.Extras.Pass = pass;
        return true;
    }

    void AnnounceWishes()
    {
        if (Store.Extras.Shop is not { Alerted: false } shop || shop.Puuid != Api.Puuid || !Store.Config.ShopAlert) return;
        var found = shop.Offers.Concat(shop.Night).Where(o => Store.Config.Wishlist.Any(w => w.Id == o.Skin)).ToList();
        if (found.Count == 0) return;
        shop.Alerted = true;
        Store.SaveExtras();
        WishedOnSale?.Invoke(found);
    }

    void CheckFinished()
    {
        if (_finishedMatchId != null && Store.Matches.TryGetValue(_finishedMatchId, out var m))
        {
            _finishedMatchId = null;
            if (_state is "PREGAME" or "INGAME") return;   // une nouvelle partie est déjà affichée
            _statsCts?.Cancel();                           // sinon l'ancienne liste pourrait revenir par-dessus
            if (Store.StandardQueue(m.Queue)) { _recap = m; _recapTries = 0; _nextRecap = DateTime.MinValue; }
            MatchFinished?.Invoke(m);
        }
    }
    bool _initialized;         // pseudo, acte et rang lus depuis la connexion
    bool _pregameLoaded;
    bool _historySynced;
    bool _pendingSync;
    int _syncAttempts;
    DateTime _nextSync = DateTime.MinValue;
    readonly Dictionary<string, (DateTime at, int now, int peak, int rr)> _mmrCache = new();
    bool _busy;
    string _actId;
    CancellationTokenSource _statsCts;
    readonly HashSet<string> _fetchedDetails = new();

    /// <summary>
    /// Ton rang (acte en cours), ton pic et tes RR : lus à la connexion et après chaque partie, puis gardés sur disque.
    /// Null si aucun rang n'a encore été vu pour ce compte.
    /// </summary>
    public KnownRank MyRank
    {
        get
        {
            if (Store.Config.LastRank is { } r && r.Puuid == Me) return r;
            // Ancienne version : pas de rang gardé, mais la courbe de RR en contient un
            var p = Store.Rr.Where(x => x.Puuid == null || x.Puuid == Me).MaxBy(x => x.StartMs);
            return p == null || Me == null ? null : new KnownRank { Puuid = Me, Tier = p.Tier, Rr = p.Rr, AtUtc = DateTimeOffset.FromUnixTimeMilliseconds(p.StartMs).UtcDateTime };
        }
    }

    /// <summary>Nombre de parties récentes examinées par joueur pour le win rate et les agents.</summary>
    public const int RecentGames = 10;

    public int IntervalMs { get; private set; } = 5000;

    /// <summary>PUUID du joueur local (connu même quand Valorant est fermé, une fois vu une fois).</summary>
    public string Me => Api.Puuid ?? Store.Config.MyPuuid;

    public static bool ValorantRunning()
    {
        var p = Process.GetProcessesByName("VALORANT-Win64-Shipping");
        var running = p.Length > 0;
        foreach (var x in p) x.Dispose();
        return running;
    }

    public async Task TickAsync()
    {
        if (_busy) return;
        _busy = true;
        try { await TickCore(); }
        catch (Exception ex) { Status?.Invoke("Erreur : " + ex.Message); }
        finally { _busy = false; }
    }

    async Task TickCore()
    {
        var running = ValorantRunning();
        if (running && !_wasRunning)
        {
            _sessionStartMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            ValorantStarted?.Invoke();
        }
        if (!running && _wasRunning) { _statsCts?.Cancel(); _state = null; }
        if (!running && _wasRunning && Api.Connected)
        {
            // Valorant vient de se fermer : le client Riot répond encore en général,
            // on récupère la dernière partie et le RR avant de faire le récap.
            Status?.Invoke("Valorant fermé, dernière mise à jour…");
            await SyncHistoryAsync(5);
            await SyncRrAsync();
            if (_sessionStartMs > 0) SessionEnded?.Invoke(_sessionStartMs);
            _sessionStartMs = 0;
        }
        _wasRunning = running;
        if (!running)
        {
            _recap = null;   // le récap de session prend le relais
            Api.Reset(); _state = null; _liveMatchId = null; _historySynced = _initialized = _pendingSync = false;
            IntervalMs = 15000;
            Status?.Invoke("En attente de Valorant… (aucune requête réseau)");
            if (Demo && !_demoDone) await RunDemoAsync();
            if (DateTime.UtcNow >= _nextOfflineShop && Store.Extras.Shop?.Stale(Me) != false)
                await ShopWithoutGameAsync();
            return;
        }
        IntervalMs = 5000;

        if (!Api.Connected)
        {
            Status?.Invoke("Connexion au client Riot local…");
            Api.FallbackRegion = Store.Config.Region;
            if (!await Api.ConnectAsync()) { Status?.Invoke("Client Riot pas encore prêt, nouvel essai bientôt."); return; }
        }
        if (!_initialized)
        {
            await Store.RefreshAssetsAsync(Api);
            if (Store.Config.MyPuuid != Api.Puuid) { Store.Config.MyPuuid = Api.Puuid; Store.SaveConfig(); MatchesChanged?.Invoke(); }
            if (Store.Config.Region != Api.Region) { Store.Config.Region = Api.Region; Store.SaveConfig(); }
            foreach (var kv in await Api.GetNamesAsync(new[] { Api.Puuid })) Store.RememberPlayer(kv.Key, kv.Value, null); // ton propre pseudo
            _actId = await Api.GetCurrentActIdAsync() ?? _actId;
            await RefreshMyRankAsync();
            _initialized = _passStale = true;
            _nextExtras = DateTime.MinValue;
            Status?.Invoke($"Connecté ({Api.Region.ToUpperInvariant()}).");
        }

        if (!_historySynced) { _historySynced = true; await SyncHistoryAsync(20); await SyncRrAsync(); QueueMissingDetails(); }
        if (Demo && !_demoDone) await RunDemoAsync();

        var state = await Api.GetLoopStateAsync();
        if (state == null)
        {
            // Présence illisible : on sonde directement les serveurs, mais seulement toutes les 20 s.
            if (DateTime.UtcNow.Second % 20 < 5)
            {
                if (await Api.GetCoreGameMatchIdAsync() != null) state = "INGAME";
                else if (await Api.GetPregameMatchIdAsync() != null) state = "PREGAME";
                else state = Api.LastStatus == 404 ? "MENUS" : _state;   // 404 = pas en partie ; autre chose = panne passagère
            }
            else state = _state;
        }

        if (state != _state)
        {
            var previous = _state;
            _state = state;
            _pregameLoaded = false;
            if (state is "PREGAME" or "INGAME") { _recap = null; GameStarting?.Invoke(); }
            if (state == "PREGAME") await LoadPregameAsync();
            else if (state == "INGAME") await LoadCoreGameAsync();
            else if (state == "MENUS")
            {
                if (previous == "INGAME") { _pendingSync = true; _syncAttempts = 0; _nextSync = DateTime.UtcNow.AddSeconds(15); }
                _liveMatchId = null;
                Status?.Invoke("Dans les menus.");
            }
        }
        else if (state == "INGAME" && _liveMatchId == null)
        {
            await LoadCoreGameAsync();
        }
        else if (state == "PREGAME" && !_pregameLoaded)
        {
            await LoadPregameAsync();
        }

        if (state == "MENUS" && !_pendingSync) await FillDetailsAsync();

        // Après une partie, l'historique Riot met parfois un moment à se mettre à jour.
        if (_pendingSync && DateTime.UtcNow >= _nextSync)
        {
            var added = await SyncHistoryAsync(5);
            _syncAttempts++;
            if (added > 0) { _passStale = true; _nextExtras = DateTime.MinValue; await RefreshMyRankAsync(); await SyncRrAsync(); }
            // fini quand la partie suivie est arrivée (ou qu'une autre a déjà commencé)
            bool arrived = _finishedMatchId == null || _finishedMatchId == _liveMatchId;
            if ((added > 0 && arrived) || _syncAttempts >= 14) _pendingSync = false;   // ~12 min de tentatives
            else _nextSync = DateTime.UtcNow.AddSeconds(_syncAttempts < 6 ? 30 : 60);
        }

        if (_recap != null && state == "MENUS" && DateTime.UtcNow >= _nextRecap) await AnnounceRecapAsync();
        else if (_recap == null && !_pendingSync && state == "MENUS" && DateTime.UtcNow >= _nextExtras) await RefreshExtrasAsync();
    }

    /// <summary>Mode test (--demo) : remplit "Partie en cours" avec les joueurs de ta dernière partie.</summary>
    public bool Demo;
    public int DemoIndex;
    bool _demoDone;

    async Task RunDemoAsync()
    {
        _demoDone = true;
        var last = Store.Matches.Values.Where(m => m.Find(Me) != null).OrderByDescending(m => m.StartMs).Skip(DemoIndex).FirstOrDefault();
        if (last == null) return;
        var players = last.Players.Select(p => new LivePlayer
        {
            Puuid = p.Puuid, TeamId = p.TeamId, AgentId = p.Agent, IsMe = p.Puuid == Me, Level = 0,
            RankNow = last.IsRanked ? p.Tier : -1, Incognito = p.Puuid != Me && Store.Players.TryGetValue(p.Puuid, out var k) && k.Incognito
        }).ToList();
        LiveMap = last.MapId;
        await FillLiveAsync(players);
        var title = $"Démo · {Store.Map(last.MapId)}";
        LiveChanged?.Invoke(players, title);
        StartLiveStats(players, title);
    }

    // ---------- Partie en cours ----------

    async Task LoadPregameAsync()
    {
        var id = await Api.GetPregameMatchIdAsync();
        if (id == null) return;
        var m = await Api.GetPregameMatchAsync(id);
        if (m == null) return;
        _pregameLoaded = true;
        _liveMatchId = null; // on rechargera la vraie partie au passage en INGAME
        var team = (string)m["AllyTeam"]?["TeamID"];
        var players = ParsePlayers(m["AllyTeam"]?["Players"], _ => team);
        LiveMap = (string)m["MapID"];
        await FillLiveAsync(players);
        var title = $"Sélection d'agent · {Store.Map((string)m["MapID"])}";
        LiveChanged?.Invoke(players, title);
        StartLiveStats(players, title);
        Status?.Invoke("Sélection d'agent.");
    }

    async Task LoadCoreGameAsync()
    {
        var id = await Api.GetCoreGameMatchIdAsync();
        if (id == null || id == _liveMatchId) return;
        var m = await Api.GetCoreGameMatchAsync(id);
        if (m == null) return;
        _liveMatchId = id;
        _finishedMatchId = id;
        var players = ParsePlayers(m["Players"], p => (string)p["TeamID"]);
        // combat à mort, escalade… : le meilleur agent sur la carte n'y veut rien dire
        var mode = (string)m["ModeID"];
        LiveMap = mode == null || mode.Contains("/Bomb/") || mode.Contains("Swiftplay") ? (string)m["MapID"] : null;
        await FillLiveAsync(players);
        var title = $"En partie · {Store.Map((string)m["MapID"])}";
        LiveChanged?.Invoke(players, title);
        if (Store.Config.ShowsColumn("skins")) await LoadSkinsAsync(id, players);
        LiveChanged?.Invoke(players, title);
        StartLiveStats(players, title);
        Status?.Invoke("Partie en cours.");
    }

    /// <summary>Skins équipés de chaque joueur : une seule requête par partie.</summary>
    async Task LoadSkinsAsync(string matchId, List<LivePlayer> players)
    {
        try
        {
            var cat = await Store.SkinsAsync();
            if (cat == null) return;
            var j = await Api.RemoteGetAsync($"{Api.Glz}/core-game/v1/matches/{matchId}/loadouts");
            if (j == null) return;
            using var doc = System.Text.Json.JsonDocument.Parse(j.ToJsonString());
            if (!doc.RootElement.TryGetProperty("Loadouts", out var arr)) return;
            for (int pass = 0; pass < 2; pass++)
            {
                cat.UnknownSeen = false;
                foreach (var l in arr.EnumerateArray())
                {
                    if (!l.TryGetProperty("Loadout", out var lo) || !lo.TryGetProperty("Items", out var items)) continue;
                    var subject = lo.TryGetProperty("Subject", out var s) ? s.GetString() : l.TryGetProperty("Subject", out var s2) ? s2.GetString() : null;
                    var p = players.FirstOrDefault(x => x.Puuid == subject);
                    if (p != null) p.Skins = cat.Read(items);
                }
                // Skin inconnu (nouveau bundle) : on recharge le catalogue tout de suite, une seule fois par partie.
                // (pas plus d'une fois toutes les 6 h, au cas où un identifiant ne serait jamais dans le catalogue)
                if (!cat.UnknownSeen || pass == 1 || (DateTime.UtcNow - cat.Updated).TotalHours < 6) break;
                cat = await Store.SkinsAsync(force: true);
                if (cat == null) break;
            }
        }
        catch (Exception ex) { Store.Log("skins : " + ex.Message); }
        finally { Theme.TrimMemory(); } // rend la mémoire du catalogue au système
    }

    List<LivePlayer> ParsePlayers(JsonNode list, Func<JsonNode, string> team) =>
        list is JsonArray arr
            ? arr.Where(p => (string)p?["Subject"] != null).Select(p => ParseLive(p, team(p))).ToList()
            : new List<LivePlayer>();

    LivePlayer ParseLive(JsonNode p, string team) => new()
    {
        Puuid = (string)p["Subject"],
        TeamId = team,
        AgentId = (string)p["CharacterID"],
        Level = (int?)p["PlayerIdentity"]?["AccountLevel"] ?? 0,
        Incognito = (bool?)p["PlayerIdentity"]?["Incognito"] ?? false,
        HideLevel = (bool?)p["PlayerIdentity"]?["HideAccountLevel"] ?? false,
        IsMe = (string)p["Subject"] == Api.Puuid
    };

    async Task FillLiveAsync(List<LivePlayer> players)
    {
        var names = await Api.GetNamesAsync(players.Select(p => p.Puuid));
        foreach (var p in players)
        {
            names.TryGetValue(p.Puuid, out var n);
            Store.RememberPlayer(p.Puuid, n, p.Incognito);
            p.Name = p.IsMe ? n : (p.Incognito ? "Joueur masqué" : n);
        }
        Store.SavePlayers();
        await ComputePartiesAsync(players);

        if (!Store.Config.ShowLiveRanks) return;
        foreach (var p in players)
        {
            if (_mmrCache.TryGetValue(p.Puuid, out var c) && (DateTime.UtcNow - c.at).TotalMinutes < 15)
            { p.RankNow = c.now; p.RankPeak = c.peak; p.Rr = c.rr; continue; }
            var mmr = await Api.GetMmrAsync(p.Puuid);
            if (mmr != null)
            {
                (p.RankNow, p.RankPeak, p.Rr) = ParseMmr(mmr);
                _mmrCache[p.Puuid] = (DateTime.UtcNow, p.RankNow, p.RankPeak, p.Rr);
            }
            await Task.Delay(250); // espacement pour rester poli avec les serveurs
        }
    }

    async Task RefreshMyRankAsync()
    {
        var mmr = await Api.GetMmrAsync(Api.Puuid);
        if (mmr == null) return;
        var (now, peak, rr) = ParseMmr(mmr);
        Store.Config.LastRank = new KnownRank { Puuid = Api.Puuid, Tier = now, Peak = peak, Rr = rr, AtUtc = DateTime.UtcNow };
        Store.SaveConfig();
        MatchesChanged?.Invoke();
    }

    /// <summary>
    /// Rang actuel = rang de l'acte en cours (Non classé s'il n'a pas joué en compétition cet acte).
    /// Pic = plus haut rang auquel il a gagné une partie, tous actes confondus.
    /// </summary>
    (int now, int peak, int rr) ParseMmr(JsonNode mmr)
    {
        int now, rr;
        var seasons = mmr["QueueSkills"]?["competitive"]?["SeasonalInfoBySeasonID"] as JsonObject;
        if (_actId != null)
        {
            var cur = seasons?[_actId];
            now = (int?)cur?["CompetitiveTier"] ?? 0;
            rr = (int?)cur?["RankedRating"] ?? -1;
        }
        else
        {
            now = (int?)mmr["LatestCompetitiveUpdate"]?["TierAfterUpdate"] ?? 0;
            rr = (int?)mmr["LatestCompetitiveUpdate"]?["RankedRatingAfterUpdate"] ?? -1;
        }
        int peak = now;
        if (seasons != null)
            foreach (var kv in seasons)
            {
                var t = (int?)kv.Value?["CompetitiveTier"] ?? 0;
                if (t > peak) peak = t;
                if (kv.Value?["WinsByTier"] is JsonObject wins)
                    foreach (var w in wins)
                        if (int.TryParse(w.Key, out var wt) && wt > peak) peak = wt;
            }
        return (now, peak, rr);
    }

    // ---------- Groupes (duo, trio…) ----------

    /// <summary>
    /// Regroupe les joueurs qui jouent ensemble :
    ///  1) d'après les présences du client Riot (groupe actuel, quand elles sont visibles) ;
    ///  2) sinon, s'ils étaient dans le même groupe lors d'une partie commune dans les 3 dernières heures.
    /// </summary>
    async Task ComputePartiesAsync(List<LivePlayer> players)
    {
        var parent = players.ToDictionary(p => p.Puuid, p => p.Puuid);
        string Find(string x) { while (parent[x] != x) x = parent[x] = parent[parent[x]]; return x; }
        void Union(string a, string b) { a = Find(a); b = Find(b); if (a != b) parent[a] = b; }

        var presence = await Api.GetPresencePartiesAsync();
        foreach (var g in players.Where(p => presence.ContainsKey(p.Puuid)).GroupBy(p => presence[p.Puuid]))
        {
            var first = g.First().Puuid;
            foreach (var p in g.Skip(1)) Union(first, p.Puuid);
        }

        var since = Demo ? 0 : DateTimeOffset.UtcNow.AddHours(-3).ToUnixTimeMilliseconds();
        lock (Store.GamesLock)
        {
            var recent = players.ToDictionary(p => p.Puuid, p =>
                Store.Games.TryGetValue(p.Puuid, out var pg)
                    ? pg.Games.Where(x => x.StartMs >= since && x.PartyId != null).ToDictionary(x => x.MatchId, x => x.PartyId)
                    : new Dictionary<string, string>());
            for (int i = 0; i < players.Count; i++)
                for (int j = i + 1; j < players.Count; j++)
                {
                    var a = players[i]; var b = players[j];
                    if (a.TeamId != b.TeamId) continue;
                    if (recent[a.Puuid].Any(kv => recent[b.Puuid].TryGetValue(kv.Key, out var pb) && pb == kv.Value))
                        Union(a.Puuid, b.Puuid);
                }
        }

        int n = 0;
        foreach (var grp in players.GroupBy(p => Find(p.Puuid)))
        {
            var list = grp.ToList();
            int id = list.Count >= 2 ? ++n : 0;
            foreach (var p in list) { p.PartyGroup = id; p.PartySize = list.Count >= 2 ? list.Count : 0; }
        }
    }

    // ---------- Win rate et meilleurs agents des joueurs en live ----------

    void StartLiveStats(List<LivePlayer> players, string title)
    {
        _statsCts?.Cancel();
        var cts = _statsCts = new CancellationTokenSource();
        var ui = SynchronizationContext.Current;
        var showOthers = Store.Config.ShowLiveRanks;
        // D'abord ce qu'on a déjà en cache (gratuit), puis on complète en arrière-plan.
        foreach (var p in players) ApplyGames(p);
        LiveChanged?.Invoke(players, title);
        _ = Task.Run(async () =>
        {
            try
            {
                foreach (var p in players)
                {
                    if (cts.IsCancellationRequested) return;
                    if (!p.IsMe && (p.Incognito || !showOthers)) continue;
                    if (await LoadRecentGamesAsync(p.Puuid, cts.Token)) ApplyGames(p);
                    if (p.Games < 0) p.Games = 0;   // rien trouvé : « – » plutôt que « chargement… » sans fin
                    ui?.Post(_ => { if (!cts.IsCancellationRequested) LiveChanged?.Invoke(players, title); }, null);
                }
                if (cts.IsCancellationRequested) return;
                await ComputePartiesAsync(players);
                ui?.Post(_ => { if (!cts.IsCancellationRequested) LiveChanged?.Invoke(players, title); }, null);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Store.Log("stats en partie : " + ex.Message); }
            finally
            {
                try { Store.SaveGames(); } catch (Exception ex) { Store.Log("games.json : " + ex.Message); }
            }
        });
    }

    void ApplyGames(LivePlayer p)
    {
        if (!p.IsMe && p.Incognito) { p.Games = 0; return; }
        var games = Store.RecentGames(p.Puuid, 20);
        if (games.Count == 0) return;
        var recent = games.Take(RecentGames).ToList();
        p.Games = recent.Count(g => !g.Draw);   // une égalité ne compte ni comme victoire ni comme défaite
        p.Wins = recent.Count(g => g.Won);
        p.TopAgents = games
            .GroupBy(g => g.Agent)
            .Select(g => (agent: g.Key, wins: g.Count(x => x.Won), games: g.Count()))
            .Where(x => x.wins > 0)
            .OrderByDescending(x => x.wins).ThenBy(x => x.games)
            .Take(3).ToList();

        var withStats = recent.Where(g => g.HasStats).ToList();
        if (withStats.Count > 0)
        {
            int k = withStats.Sum(g => g.K), d = withStats.Sum(g => g.D);
            p.Kd = d > 0 ? (double)k / d : k;
            p.Acs = (double)withStats.Sum(g => g.Score) / Math.Max(1, withStats.Sum(g => g.Rounds));
        }
        // Alerte smurf : compte de petit niveau qui écrase ses dernières parties.
        p.Smurf = !p.IsMe && !p.HideLevel && p.Level > 0 && p.Level <= SmurfMaxLevel && withStats.Count >= 3
                  && (p.Kd >= 1.5 || p.Acs >= 280);
    }

    const int SmurfMaxLevel = 50;

    /// <summary>
    /// Charge les dernières parties "classiques" d'un joueur (count au maximum).
    /// Une partie déjà téléchargée n'est jamais redemandée. Renvoie true si on a des données.
    /// </summary>
    public async Task<bool> LoadRecentGamesAsync(string puuid, CancellationToken ct, int count = RecentGames)
    {
        lock (Store.GamesLock)
            if (Store.Games.TryGetValue(puuid, out var pg) && pg.Depth >= count && (DateTime.UtcNow - pg.UpdatedUtc).TotalHours < 6)
                return pg.Games.Count > 0;
        if (!Api.Connected) return Store.RecentGames(puuid, 1).Count > 0;

        var h = await Api.GetHistoryAsync(puuid, 0, Math.Min(25, count + 10));
        if (h?["History"] is not JsonArray arr) return false;
        int fetched = 0;
        bool failed = false;
        foreach (var e in arr)
        {
            ct.ThrowIfCancellationRequested();
            if (fetched >= count) break;
            var id = (string)e?["MatchID"];
            if (id == null || !Store.StandardQueue((string)e["QueueID"])) continue;
            fetched++;
            bool known;
            lock (Store.GamesLock) known = _fetchedDetails.Contains(id);
            if (known || Store.HasGame(puuid, id)) continue;
            var d = await Api.GetMatchDetailsAsync(id);
            if (d == null && Api.LastStatus != 404) failed = true;   // raté (réseau, limite de requêtes) : on pourra redemander
            else lock (Store.GamesLock) _fetchedDetails.Add(id);
            var rec = d == null ? null : ParseMatch(d);
            if (rec != null) Store.AddGamesFrom(rec);
            await Task.Delay(300, ct);
        }
        lock (Store.GamesLock)
        {
            if (!Store.Games.TryGetValue(puuid, out var pg)) Store.Games[puuid] = pg = new PlayerGames();
            if (!failed)
            {
                pg.UpdatedUtc = DateTime.UtcNow;
                pg.Depth = Math.Max(pg.Depth, count);
            }
            return pg.Games.Count > 0;
        }
    }

    /// <summary>Rang actuel / pic d'un joueur (mis en cache 15 min).</summary>
    public async Task<(int now, int peak, int rr)?> GetRankAsync(string puuid)
    {
        if (_mmrCache.TryGetValue(puuid, out var c) && (DateTime.UtcNow - c.at).TotalMinutes < 15) return (c.now, c.peak, c.rr);
        if (!Api.Connected) return null;
        var mmr = await Api.GetMmrAsync(puuid);
        if (mmr == null) return null;
        var r = ParseMmr(mmr);
        _mmrCache[puuid] = (DateTime.UtcNow, r.now, r.peak, r.rr);
        return r;
    }

    // ---------- Historique ----------

    /// <summary>Récupère les dernières parties absentes du stockage local. Renvoie le nombre ajouté.</summary>
    public async Task<int> SyncHistoryAsync(int count)
    {
        if (!Api.Connected) return 0;
        Status?.Invoke("Mise à jour de l'historique…");
        var h = await Api.GetHistoryAsync(Api.Puuid, 0, count);
        if (h?["History"] is not JsonArray arr) { Status?.Invoke("Historique indisponible pour le moment."); return 0; }
        int added = 0;
        foreach (var e in arr)
        {
            var id = (string)e?["MatchID"];
            if (id == null || Store.Matches.ContainsKey(id)) continue;
            var d = await Api.GetMatchDetailsAsync(id);
            if (d == null) continue;
            var rec = ParseMatch(d, Me);
            if (rec == null) continue;
            foreach (var p in rec.Players) Store.RememberPlayer(p.Puuid, p.Name, null);
            Store.SaveMatch(rec);
            added++;
            await Task.Delay(400);
        }
        // L'historique Riot ne donne plus les pseudos : on les retrouve pour les membres de ton groupe
        // (les autres joueurs restent anonymes, sauf s'ils ont été vus en partie avec leur pseudo visible).
        var me = Me;
        var missing = Store.Matches.Values
            .SelectMany(m => { var mine = m.Find(me); return mine?.PartyId == null ? Enumerable.Empty<PlayerResult>() : m.Players.Where(p => p.PartyId == mine.PartyId); })
            .Select(p => p.Puuid).Distinct()
            .Where(id => !Store.Players.TryGetValue(id, out var k) || string.IsNullOrEmpty(k.Name))
            .Take(50).ToList();
        if (missing.Count > 0)
        {
            foreach (var kv in await Api.GetNamesAsync(missing)) Store.RememberPlayer(kv.Key, kv.Value, null);
        }
        if (added > 0 || missing.Count > 0) { Store.SavePlayers(); MatchesChanged?.Invoke(); }
        Status?.Invoke(added > 0 ? $"{added} nouvelle(s) partie(s) enregistrée(s)." : "Historique à jour.");
        CheckFinished();
        return added;
    }

    // ---------- Détail des rounds des parties déjà enregistrées ----------

    const int DetailsPerSession = 60;
    readonly Queue<string> _detailsToFill = new();

    /// <summary>Parties enregistrées par une ancienne version, sans le détail des rounds : les plus récentes d'abord.</summary>
    void QueueMissingDetails()
    {
        _detailsToFill.Clear();
        foreach (var m in Store.Matches.Values
                     .Where(m => (m.Sides == null || m.Log?.Puuid != Me || m.Mine?.Puuid != Me) && Store.StandardQueue(m.Queue) && m.Find(Me ?? "") != null)
                     .OrderByDescending(m => m.StartMs).Take(DetailsPerSession))
            _detailsToFill.Enqueue(m.MatchId);
    }

    /// <summary>Complète une seule partie par tour de boucle, dans les menus : aucune requête de plus pendant une partie.</summary>
    async Task FillDetailsAsync()
    {
        if (!_detailsToFill.TryDequeue(out var id) || !Store.Matches.TryGetValue(id, out var m)) return;
        var d = await Api.GetMatchDetailsAsync(id);
        if (d == null && Api.LastStatus != 404) { _detailsToFill.Clear(); return; }   // panne ou limite : on reprendra au prochain lancement
        var fresh = d == null ? null : ParseMatch(d, Me);
        m.Sides = fresh?.Sides ?? m.Sides ?? new();      // 404 : partie trop ancienne, on n'y revient plus
        m.Mine = fresh?.Mine ?? (m.Mine?.Puuid == Me ? m.Mine : new RoundDetails { Puuid = Me });
        m.Log = fresh?.Log ?? new RoundLog { Puuid = Me };
        Store.SaveMatch(m);
        if (_detailsToFill.Count % 10 == 0) MatchesChanged?.Invoke();
    }

    /// <param name="me">Joueur dont on garde le détail round par round (null = personne).</param>
    internal static MatchRecord ParseMatch(JsonNode d, string me = null)
    {
        var info = d["matchInfo"];
        if (info == null) return null;
        var rec = new MatchRecord
        {
            MatchId = (string)info["matchId"],
            StartMs = (long?)info["gameStartMillis"] ?? 0,
            LengthMs = (long?)info["gameLengthMillis"] ?? 0,
            MapId = (string)info["mapId"],
            Queue = (string)info["queueID"],
            IsRanked = (bool?)info["isRanked"] ?? false,
        };
        if (!Guid.TryParse(rec.MatchId, out _)) return null;   // sert de nom de fichier
        if (d["teams"] is JsonArray teams)
            foreach (var t in teams)
            {
                var tid = (string)t?["teamId"];
                if (tid == null) continue;
                rec.RoundsWon[tid] = (int?)t["roundsWon"] ?? 0;
                if ((bool?)t["won"] == true) rec.WinningTeam = tid;
            }

        var byId = new Dictionary<string, PlayerResult>();
        if (d["players"] is JsonArray players)
            foreach (var p in players)
            {
                if (p == null) continue;
                var s = p["stats"];
                var pr = new PlayerResult
                {
                    Puuid = (string)p["subject"],
                    Name = $"{p["gameName"]}#{p["tagLine"]}",
                    TeamId = (string)p["teamId"],
                    PartyId = (string)p["partyId"],
                    Agent = (string)p["characterId"],
                    Tier = (int?)p["competitiveTier"] ?? 0,
                    Kills = (int?)s?["kills"] ?? 0,
                    Deaths = (int?)s?["deaths"] ?? 0,
                    Assists = (int?)s?["assists"] ?? 0,
                    Score = (int?)s?["score"] ?? 0,
                    Rounds = (int?)s?["roundsPlayed"] ?? 0,
                };
                if (pr.Puuid == null || pr.TeamId == "Neutral") continue; // observateurs
                byId[pr.Puuid] = pr;
                rec.Players.Add(pr);
            }

        if (d["roundResults"] is JsonArray rounds)
            foreach (var r in rounds)
                if (r?["playerStats"] is JsonArray ps)
                    foreach (var st in ps)
                    {
                        if (!byId.TryGetValue((string)st?["subject"] ?? "", out var pr)) continue;
                        if (st["damage"] is JsonArray dmg)
                            foreach (var x in dmg)
                            {
                                pr.Damage += (int?)x["damage"] ?? 0;
                                pr.Head += (int?)x["headshots"] ?? 0;
                                pr.Body += (int?)x["bodyshots"] ?? 0;
                                pr.Leg += (int?)x["legshots"] ?? 0;
                            }
                    }
        rec.Sides = Sides.Compute(d["roundResults"] as JsonArray, rec.Queue, id => byId.TryGetValue(id, out var p) ? p.TeamId : null);
        if (me != null && Store.StandardQueue(rec.Queue))
        {
            var teamOf = rec.Players.ToDictionary(p => p.Puuid, p => p.TeamId ?? "");
            rec.Mine = RoundDetails.Compute(d["roundResults"] as JsonArray, me, teamOf, d["kills"] as JsonArray);
            rec.Log = RoundLog.Compute(d["roundResults"] as JsonArray, rec.Queue, me, teamOf, d["kills"] as JsonArray);
        }
        return rec;
    }

    // ---------- Statistiques ----------

    /// <summary>Résumé des parties passées avec/contre un joueur, pour l'afficher en partie.</summary>
    public string EncounterSummary(string puuid)
    {
        int with = 0, withWins = 0, vs = 0, vsWins = 0;
        foreach (var m in Store.Matches.Values)
        {
            var me = m.Find(Me ?? "");
            var o = m.Find(puuid);
            if (me == null || o == null || puuid == me.Puuid || m.WinningTeam == null) continue;
            bool won = me.TeamId == m.WinningTeam;
            if (o.TeamId == me.TeamId) { with++; if (won) withWins++; }
            else { vs++; if (won) vsWins++; }
        }
        if (with + vs == 0) return "";
        var parts = new List<string>();
        if (with > 0) parts.Add($"avec : {withWins}V-{with - withWins}D");
        if (vs > 0) parts.Add($"contre : {vsWins}V-{vs - vsWins}D");
        return string.Join(" · ", parts);
    }
}

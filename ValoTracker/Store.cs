using System.Text.Json;
using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>Stockage local en fichiers JSON dans %APPDATA%\Looker. Rien n'est envoyé ailleurs.</summary>
public sealed class Store
{
    static readonly string AppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    public static readonly string Dir = Path.Combine(AppData, "Looker");
    static readonly string GamesFile = Path.Combine(Dir, "games.json");

    /// <summary>Parties récentes des joueurs croisés en live (pour leur win rate et leurs meilleurs agents).</summary>
    public Dictionary<string, PlayerGames> Games { get; private set; } = new();
    public readonly object GamesLock = new();
    static readonly string MatchDir = Path.Combine(Dir, "matches");
    static readonly string PlayersFile = Path.Combine(Dir, "players.json");
    static readonly string AssetsFile = Path.Combine(Dir, "assets.json");
    static readonly string ConfigFile = Path.Combine(Dir, "config.json");

    static readonly JsonSerializerOptions Opt = new() { WriteIndented = false };

    public Dictionary<string, MatchRecord> Matches { get; } = new();
    public Dictionary<string, KnownPlayer> Players { get; private set; } = new();
    public Dictionary<string, string> AgentNames { get; private set; } = new();
    public Dictionary<string, string> MapNames { get; private set; } = new();
    /// <summary>Image en bandeau de chaque carte (mapUrl -> adresse).</summary>
    public Dictionary<string, string> MapImages { get; private set; } = new();
    public Dictionary<string, string> WeaponNames { get; private set; } = new();
    /// <summary>Plan de chaque carte (mapUrl -> plan).</summary>
    public Dictionary<string, MapLayout> MapLayouts { get; private set; } = new();
    public Extras Extras { get; private set; } = new();
    /// <summary>Actes, du plus ancien au plus récent (les prochains sont déjà annoncés).</summary>
    public List<Act> Acts { get; private set; } = new();
    public Config Config { get; private set; } = new();

    public void Load()
    {
        // Ancien nom de l'appli : on récupère les données déjà enregistrées.
        var old = Path.Combine(AppData, "ValoTracker");
        if (Directory.Exists(old) && !Directory.Exists(Dir))
            try { Directory.Move(old, Dir); } catch { }
        Directory.CreateDirectory(MatchDir);
        foreach (var f in Directory.EnumerateFiles(MatchDir, "*.json"))
        {
            try
            {
                var m = JsonSerializer.Deserialize<MatchRecord>(File.ReadAllText(f), Opt);
                if (m is { MatchId: not null, Players: not null, RoundsWon: not null }) Matches[m.MatchId] = m;
            }
            catch { /* fichier corrompu : ignoré */ }
        }
        Players = Read<Dictionary<string, KnownPlayer>>(PlayersFile) ?? new();
        var assets = Read<Assets>(AssetsFile);
        if (assets != null) { AgentNames = assets.Agents ?? new(); MapNames = assets.Maps ?? new(); MapImages = assets.MapImages ?? new(); WeaponNames = assets.Weapons ?? new(); Acts = assets.Acts ?? new(); MapLayouts = assets.MapLayouts ?? new(); }
        Extras = Read<Extras>(ExtrasFile) ?? new();
        Config = Read<Config>(ConfigFile) ?? new Config();

        Games = Read<Dictionary<string, PlayerGames>>(GamesFile) ?? new();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-60).ToUnixTimeMilliseconds();
        foreach (var k in Games.Where(kv => kv.Value?.Games == null || kv.Value.Games.All(g => g.StartMs < cutoff)).Select(kv => kv.Key).ToList())
            Games.Remove(k);
        foreach (var m in Matches.Values) AddGamesFrom(m);
        Rr = Read<List<RrPoint>>(RrFile) ?? new();
    }

    // ---------- Catalogue des skins ----------
    static readonly string SkinsFile = Path.Combine(Dir, "skins.json");
    SkinCatalog _skins;
    public async Task<SkinCatalog> SkinsAsync(bool force = false)
    {
        _skins ??= Read<SkinCatalog>(SkinsFile);
        if (force || _skins == null || _skins.Skins.Count == 0 || _skins.Weapons.Count == 0 || _skins.Format != SkinCatalog.CurrentFormat || (DateTime.UtcNow - _skins.Updated).TotalDays > 7)
        {
            try
            {
                var fresh = await SkinCatalog.DownloadAsync();
                if (fresh.Skins.Count > 0) { _skins = fresh; Write(SkinsFile, fresh); }
            }
            catch (Exception ex) { Log("catalogue skins : " + ex.Message); }
        }
        return _skins;
    }

    // ---------- Courbe de RR ----------
    static readonly string RrFile = Path.Combine(Dir, "rr.json");
    public List<RrPoint> Rr { get; private set; } = new();

    public bool MergeRr(IEnumerable<RrPoint> points)
    {
        bool changed = false;
        foreach (var p in points)
        {
            if (p.MatchId == null) continue;
            var known = Rr.Find(x => x.MatchId == p.MatchId);
            if (known == null) { Rr.Add(p); changed = true; }
            else if (known.Puuid == null && p.Puuid != null) { known.Puuid = p.Puuid; changed = true; }   // point d'une ancienne version
        }
        if (changed)
        {
            Rr = Rr.OrderBy(x => x.StartMs).TakeLast(500).ToList();
            Write(RrFile, Rr);
        }
        return changed;
    }

    /// <summary>Ajoute les parties de tous les joueurs d'un match enregistré.</summary>
    public void AddGamesFrom(MatchRecord m)
    {
        foreach (var p in m.Players)
        {
            m.RoundsWon.TryGetValue(p.TeamId ?? "", out var mine);
            var theirs = m.RoundsWon.Where(x => x.Key != p.TeamId).Select(x => x.Value).DefaultIfEmpty(0).Max();
            AddGame(p.Puuid, new AgentGame
            {
                MatchId = m.MatchId, StartMs = m.StartMs, Queue = m.Queue, Map = m.MapId, Agent = p.Agent,
                Won = m.WinningTeam != null && p.TeamId == m.WinningTeam, Draw = m.WinningTeam == null, PartyId = p.PartyId, K = p.Kills, D = p.Deaths, A = p.Assists,
                Score = p.Score, Rounds = p.Rounds, MyRounds = mine, TheirRounds = theirs
            });
        }
    }

    /// <summary>Queues prises en compte pour le win rate et les agents (pas de combat à mort, etc.).</summary>
    public static bool StandardQueue(string q) => q is "competitive" or "unrated" or "swiftplay" or "premier";

    /// <summary>Retient une partie (classique) d'un joueur ; complète une entrée existante sans statistiques.</summary>
    public void AddGame(string puuid, AgentGame g)
    {
        if (puuid == null || !StandardQueue(g.Queue)) return;
        lock (GamesLock)
        {
            if (!Games.TryGetValue(puuid, out var pg)) Games[puuid] = pg = new PlayerGames();
            var i = pg.Games.FindIndex(x => x.MatchId == g.MatchId);
            if (i >= 0) { if (!pg.Games[i].HasStats && g.HasStats) pg.Games[i] = g; return; }
            pg.Games.Add(g);
        }
    }

    public bool HasGame(string puuid, string matchId)
    {
        lock (GamesLock)
            return Games.TryGetValue(puuid, out var pg) && pg.Games.Any(g => g.MatchId == matchId && g.HasStats);
    }

    public List<AgentGame> RecentGames(string puuid, int count)
    {
        lock (GamesLock)
            return Games.TryGetValue(puuid, out var pg)
                ? pg.Games.OrderByDescending(g => g.StartMs).Take(count).ToList()
                : new List<AgentGame>();
    }

    public void SaveGames() { lock (GamesLock) Write(GamesFile, Games); }

    static T Read<T>(string path) where T : class
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), Opt) : null; }
        catch { return null; }
    }

    static void Write(string path, object o)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(o, Opt));
        File.Move(tmp, path, true);
    }

    public void SaveMatch(MatchRecord m)
    {
        Matches[m.MatchId] = m;
        AddGamesFrom(m);
        Write(Path.Combine(MatchDir, m.MatchId + ".json"), m);
    }

    static readonly object LogLock = new();

    /// <summary>Petit journal d'erreurs (log.txt), limité à ~200 Ko.</summary>
    public static void Log(string msg)
    {
        try
        {
            var f = Path.Combine(Dir, "log.txt");
            lock (LogLock)
            {
                if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
                File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }

    public void SavePlayers() => Write(PlayersFile, Players);
    static readonly string ExtrasFile = Path.Combine(Dir, "extras.json");
    public void SaveExtras() => Write(ExtrasFile, Extras);
    public void SaveConfig() => Write(ConfigFile, Config);

    /// <summary>Retient un pseudo. Une fois vu en incognito, le joueur reste masqué.</summary>
    public void RememberPlayer(string puuid, string name, bool? incognito)
    {
        if (!Players.TryGetValue(puuid, out var k)) Players[puuid] = k = new KnownPlayer();
        if (!string.IsNullOrEmpty(name) && name != "#") k.Name = name;
        if (incognito == true) k.Incognito = true;
    }

    /// <summary>Nom à afficher en respectant le mode "streamer"/incognito des autres joueurs.</summary>
    public string Display(string puuid, string fallbackName, string me, bool sameParty = false)
    {
        Players.TryGetValue(puuid, out var k);
        var name = k?.Name ?? fallbackName;
        bool blank = string.IsNullOrEmpty(name) || name == "#";
        if (puuid == me) return blank ? "Toi" : name;
        if (sameParty) return blank ? "Coéquipier de groupe" : name;
        if (k?.Incognito == true) return "Joueur masqué";
        // Riot anonymise tous les pseudos dans l'historique : on n'a le nom que si on l'a vu en partie (pseudo visible).
        return blank ? "Pseudo inconnu" : name;
    }

    public string Agent(string id) => id != null && AgentNames.TryGetValue(id.ToLowerInvariant(), out var n) ? n : "?";
    public string Map(string mapId) => mapId != null && MapNames.TryGetValue(mapId, out var n) ? n : mapId?.Split('/').LastOrDefault() ?? "?";

    public string MapImage(string mapId) => mapId != null && MapImages.TryGetValue(mapId, out var u) ? u : null;

    /// <summary>Noms des agents et cartes en français, gardés en cache et rafraîchis tous les 3 jours (nouvel agent, nouvelle carte).</summary>
    public async Task RefreshAssetsAsync(RiotApi api)
    {
        if (AgentNames.Count > 0 && MapNames.Count > 0 && MapImages.Count > 0 && MapLayouts.Count > 0 && WeaponNames.Count > 0 && Acts.Count > 0 && (DateTime.UtcNow - File.GetLastWriteTimeUtc(AssetsFile)).TotalDays < 3) return;
        var a = await api.PublicGetAsync("https://valorant-api.com/v1/agents?isPlayableCharacter=true&language=fr-FR");
        var m = await api.PublicGetAsync("https://valorant-api.com/v1/maps?language=fr-FR");
        if (a?["data"] is JsonArray aa)
            AgentNames = aa.Where(x => x != null).ToDictionary(x => ((string)x["uuid"]).ToLowerInvariant(), x => (string)x["displayName"]);
        if (m?["data"] is JsonArray ma)
        {
            var maps = ma.Where(x => x?["mapUrl"] != null).GroupBy(x => (string)x["mapUrl"]).ToList();
            MapNames = maps.ToDictionary(g => g.Key, g => (string)g.First()["displayName"]);
            MapLayouts = maps.Select(g => (g.Key, plan: MapLayout.Read(g.First()))).Where(x => x.plan != null).ToDictionary(x => x.Key, x => x.plan);
            MapImages = maps.Where(g => g.First()["listViewIcon"] != null).ToDictionary(g => g.Key, g => (string)g.First()["listViewIcon"]);
        }
        var s = await api.PublicGetAsync("https://valorant-api.com/v1/seasons?language=fr-FR");
        if (s?["data"] is JsonArray sa)
            Acts = sa.Where(x => (string)x?["type"] == "EAresSeasonType::Act" && x["startTime"] != null)
                     .Select(x => new Act { Name = ((string)x["title"] ?? (string)x["displayName"]).Replace(" // ", " · ").Replace("ACT ", "ACTE "), StartMs = DateTimeOffset.Parse((string)x["startTime"], System.Globalization.CultureInfo.InvariantCulture).ToUnixTimeMilliseconds() })
                     .OrderBy(x => x.StartMs).ToList();
        // Gros fichier : seulement au début, ou si une nouvelle arme est apparue dans tes parties
        if (WeaponNames.Count == 0 || Matches.Values.Any(x => x.Mine?.Weapons.Keys.Any(k => Guid.TryParse(k, out _) && !WeaponNames.ContainsKey(k)) == true))
        {
            var w = await api.PublicGetAsync("https://valorant-api.com/v1/weapons?language=fr-FR");
            if (w?["data"] is JsonArray wa)
                WeaponNames = wa.Where(x => x != null).ToDictionary(x => ((string)x["uuid"]).ToLowerInvariant(), x => (string)x["displayName"]);
        }
        if (a != null && m != null && AgentNames.Count > 0) Write(AssetsFile, new Assets { Agents = AgentNames, Maps = MapNames, MapImages = MapImages, MapLayouts = MapLayouts, Weapons = WeaponNames, Acts = Acts });
    }

    sealed class Assets
    {
        public Dictionary<string, string> Agents { get; set; }
        public Dictionary<string, string> Maps { get; set; }
        public Dictionary<string, string> MapImages { get; set; }
        public Dictionary<string, MapLayout> MapLayouts { get; set; }
        public Dictionary<string, string> Weapons { get; set; }
        public List<Act> Acts { get; set; }
    }
}

public sealed class Config
{
    /// <summary>Région utilisée si elle ne peut pas être lue dans les logs du jeu (eu, na, ap, kr, latam, br).</summary>
    public string Region { get; set; } = "eu";
    /// <summary>Ton identifiant de joueur (PUUID), retenu pour afficher tes stats quand Valorant est fermé.</summary>
    public string MyPuuid { get; set; }
    /// <summary>Afficher le rang des autres joueurs dans l'onglet "Partie en cours".</summary>
    public bool ShowLiveRanks { get; set; } = true;
    /// <summary>Réduire dans la zone de notification au lieu de fermer.</summary>
    public bool MinimizeToTray { get; set; } = true;
    /// <summary>Jouer l'animation d'ouverture.</summary>
    public bool ShowSplash { get; set; } = true;
    /// <summary>Afficher un récap quand Valorant se ferme.</summary>
    public bool SessionRecap { get; set; } = true;
    /// <summary>Afficher le bilan de chaque partie au retour dans les menus.</summary>
    public bool MatchRecap { get; set; } = true;
    /// <summary>Prévenir après deux défaites d'affilée.</summary>
    public bool PauseAlert { get; set; } = true;
    /// <summary>Prévenir quand un skin voulu est en vente.</summary>
    public bool ShopAlert { get; set; } = true;
    public List<WishedSkin> Wishlist { get; set; } = new();
    /// <summary>Objectifs de la semaine (voir PersonalGoals) : identifiant -> valeur visée.</summary>
    public Dictionary<string, double> WeekGoals { get; set; } = new();
    /// <summary>Dernière vérification de mise à jour sur GitHub.</summary>
    public DateTime LastUpdateCheck { get; set; }
    /// <summary>Vérifier chaque jour s'il existe une nouvelle version et la proposer.</summary>
    public bool DailyUpdateCheck { get; set; } = true;
    /// <summary>Looker démarre discrètement avec Windows et s'ouvre tout seul quand Valorant se lance.</summary>
    public bool OpenWithValorant { get; set; }
    /// <summary>Onglet montré à l'ouverture (0 = Partie en cours, voir MainForm.StartPages).</summary>
    public int StartPage { get; set; }
    /// <summary>Couleur de Looker (voir Theme.Accents).</summary>
    public int Accent { get; set; }
    /// <summary>Rang visé (voir Labels.Tier), 0 = pas d'objectif.</summary>
    public int GoalTier { get; set; }
    /// <summary>Départ de la barre de progression vers l'objectif (rang × 100).</summary>
    public int GoalFrom { get; set; }
    /// <summary>Colonnes cachées dans « Partie en cours » (voir LiveColumns).</summary>
    public List<string> HiddenLiveColumns { get; set; } = new();
    /// <summary>Rouvrir la fenêtre à la même place et à la même taille.</summary>
    public bool KeepWindow { get; set; } = true;
    public WindowPlace Window { get; set; }
    /// <summary>Dernier rang connu, montré quand Valorant est fermé.</summary>
    public KnownRank LastRank { get; set; }

    public bool ShowsColumn(string id) => HiddenLiveColumns?.Contains(id) != true;
}

public sealed class WindowPlace
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class KnownRank
{
    public string Puuid { get; set; }
    public int Tier { get; set; }
    public int Peak { get; set; } = -1;
    public int Rr { get; set; } = -1;
    public DateTime AtUtc { get; set; }
}

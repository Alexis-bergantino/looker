using System.Text.Json;
using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>Stockage local en fichiers JSON dans %APPDATA%\ValoTracker. Rien n'est envoyé ailleurs.</summary>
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
                if (m?.MatchId != null) Matches[m.MatchId] = m;
            }
            catch { /* fichier corrompu : ignoré */ }
        }
        Players = Read<Dictionary<string, KnownPlayer>>(PlayersFile) ?? new();
        var assets = Read<Assets>(AssetsFile);
        if (assets != null) { AgentNames = assets.Agents ?? new(); MapNames = assets.Maps ?? new(); }
        Config = Read<Config>(ConfigFile) ?? new Config();

        Games = Read<Dictionary<string, PlayerGames>>(GamesFile) ?? new();
        var cutoff = DateTimeOffset.UtcNow.AddDays(-60).ToUnixTimeMilliseconds();
        foreach (var k in Games.Where(kv => kv.Value.Games.All(g => g.StartMs < cutoff)).Select(kv => kv.Key).ToList())
            Games.Remove(k);
        foreach (var m in Matches.Values) AddGamesFrom(m.MatchId, m.StartMs, m.Queue,
            m.Players.Select(p => (p.Puuid, p.Agent, p.TeamId == m.WinningTeam, p.PartyId)));
    }

    /// <summary>Queues prises en compte pour le win rate et les agents (pas de combat à mort, etc.).</summary>
    public static bool StandardQueue(string q) => q is "competitive" or "unrated" or "swiftplay" or "premier";

    public void AddGamesFrom(string matchId, long startMs, string queue, IEnumerable<(string puuid, string agent, bool won, string partyId)> players)
    {
        if (!StandardQueue(queue)) return;
        lock (GamesLock)
            foreach (var (puuid, agent, won, partyId) in players)
            {
                if (puuid == null) continue;
                if (!Games.TryGetValue(puuid, out var pg)) Games[puuid] = pg = new PlayerGames();
                if (pg.Games.Any(g => g.MatchId == matchId)) continue;
                pg.Games.Add(new AgentGame { MatchId = matchId, Agent = agent, Won = won, StartMs = startMs, PartyId = partyId });
            }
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
        AddGamesFrom(m.MatchId, m.StartMs, m.Queue, m.Players.Select(p => (p.Puuid, p.Agent, p.TeamId == m.WinningTeam, p.PartyId)));
        Write(Path.Combine(MatchDir, m.MatchId + ".json"), m);
    }

    /// <summary>Petit journal d'erreurs (log.txt), limité à ~200 Ko.</summary>
    public static void Log(string msg)
    {
        try
        {
            var f = Path.Combine(Dir, "log.txt");
            if (File.Exists(f) && new FileInfo(f).Length > 200_000) File.Delete(f);
            File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}");
        }
        catch { }
    }

    public void SavePlayers() => Write(PlayersFile, Players);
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
        if (puuid == me || sameParty) return blank ? (sameParty ? "Coéquipier de groupe" : "?") : name;
        if (k?.Incognito == true) return "Joueur masqué";
        return string.IsNullOrEmpty(name) || name == "#" ? "Joueur masqué" : name;
    }

    public string Agent(string id) => id != null && AgentNames.TryGetValue(id.ToLowerInvariant(), out var n) ? n : "?";
    public string Map(string mapId) => mapId != null && MapNames.TryGetValue(mapId, out var n) ? n : mapId?.Split('/').LastOrDefault() ?? "?";

    /// <summary>Noms des agents et cartes en français, téléchargés une fois depuis valorant-api.com puis mis en cache.</summary>
    public async Task RefreshAssetsAsync(RiotApi api, bool force = false)
    {
        if (!force && AgentNames.Count > 0 && MapNames.Count > 0) return;
        var a = await api.PublicGetAsync("https://valorant-api.com/v1/agents?isPlayableCharacter=true&language=fr-FR");
        var m = await api.PublicGetAsync("https://valorant-api.com/v1/maps?language=fr-FR");
        if (a?["data"] is JsonArray aa)
            AgentNames = aa.Where(x => x != null).ToDictionary(x => ((string)x["uuid"]).ToLowerInvariant(), x => (string)x["displayName"]);
        if (m?["data"] is JsonArray ma)
            MapNames = ma.Where(x => x?["mapUrl"] != null)
                         .GroupBy(x => (string)x["mapUrl"])
                         .ToDictionary(g => g.Key, g => (string)g.First()["displayName"]);
        if (AgentNames.Count > 0) Write(AssetsFile, new Assets { Agents = AgentNames, Maps = MapNames });
    }

    sealed class Assets
    {
        public Dictionary<string, string> Agents { get; set; }
        public Dictionary<string, string> Maps { get; set; }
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
    /// <summary>Looker démarre discrètement avec Windows et s'ouvre tout seul quand Valorant se lance.</summary>
    public bool OpenWithValorant { get; set; }
}

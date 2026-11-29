using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ValoTracker;

/// <summary>
/// Accès aux données via le client Riot déjà connecté sur ce PC.
/// Aucun identifiant n'est demandé : les jetons sont fournis localement par le client Riot
/// (fichier "lockfile" + endpoint /entitlements/v1/token), comme le font les outils de la communauté.
/// On ne lit jamais la mémoire du jeu et on n'injecte rien.
/// </summary>
public sealed class RiotApi
{
    // En-tête plateforme attendu par les serveurs PD/GLZ (valeur standard "PC / Windows").
    const string ClientPlatform =
        "ew0KCSJwbGF0Zm9ybVR5cGUiOiAiUEMiLA0KCSJwbGF0Zm9ybU9TIjogIldpbmRvd3MiLA0KCSJwbGF0Zm9ybU9TVmVyc2lvbiI6ICIxMC4wLjE5MDQyLjEuMjU2LjY0Yml0IiwNCgkicGxhdGZvcm1DaGlwc2V0IjogIlVua25vd24iDQp9";

    static readonly string LockfilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Riot Games", "Riot Client", "Config", "lockfile");

    static readonly string ShooterLog = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "VALORANT", "Saved", "Logs", "ShooterGame.log");

    // Le client local utilise un certificat auto-signé : on ne l'accepte QUE pour 127.0.0.1.
    readonly HttpClient _local = new(new HttpClientHandler
    {
        ServerCertificateCustomValidationCallback = (req, _, _, _) => req.RequestUri?.Host == "127.0.0.1"
    }) { Timeout = TimeSpan.FromSeconds(5) };

    readonly HttpClient _remote = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All })
    { Timeout = TimeSpan.FromSeconds(15) };

    public int Port { get; private set; }
    string _password;
    string _access, _entitlement;
    DateTime _tokenTime;
    public string Puuid { get; private set; }
    public string Region { get; private set; }
    public string Shard { get; private set; }
    public string ClientVersion { get; private set; }
    bool RegionFromLog;

    /// <summary>Plan B : la région est aussi passée en argument au jeu par le client Riot (-ares-deployment=eu).</summary>
    async Task ReadRegionFromClientAsync()
    {
        var j = await LocalGetAsync("/product-session/v1/external-sessions");
        if (j is not JsonObject sessions) return;
        foreach (var kv in sessions)
            if (kv.Value?["launchConfiguration"]?["arguments"] is JsonArray args)
                foreach (var a in args)
                {
                    var s = (string)a;
                    if (s != null && s.StartsWith("-ares-deployment="))
                    {
                        Region = s["-ares-deployment=".Length..].Trim().ToLowerInvariant();
                        Shard = Region switch { "latam" or "br" => "na", _ => Region };
                        return;
                    }
                }
    }
    public bool Connected => _access != null;

    public string Pd => $"https://pd.{Shard}.a.pvp.net";
    public string Glz => $"https://glz-{Region}-1.{Shard}.a.pvp.net";

    public string FallbackRegion { get; set; } = "eu";

    public void Reset() { _access = null; Puuid = null; Port = 0; }

    // ---------- Connexion ----------

    public async Task<bool> ConnectAsync()
    {
        if (!ReadLockfile()) return false;
        if (!await RefreshTokensAsync()) return false;
        ReadRegionAndVersionFromLog();
        if (!RegionFromLog) await ReadRegionFromClientAsync();
        if (ClientVersion == null) ClientVersion = await FetchVersionOnlineAsync();
        return ClientVersion != null;
    }

    bool ReadLockfile()
    {
        try
        {
            if (!File.Exists(LockfilePath)) return false;
            // Le fichier est verrouillé par le client : ouverture en partage lecture/écriture.
            using var fs = new FileStream(LockfilePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            var parts = sr.ReadToEnd().Split(':'); // nom:pid:port:motdepasse:protocole
            if (parts.Length < 5) return false;
            Port = int.Parse(parts[2]);
            _password = parts[3];
            return true;
        }
        catch { return false; }
    }

    async Task<bool> RefreshTokensAsync()
    {
        var j = await LocalGetAsync("/entitlements/v1/token");
        if (j == null) { _access = null; return false; }
        _access = (string)j["accessToken"];
        _entitlement = (string)j["token"];
        Puuid = (string)j["subject"];
        _tokenTime = DateTime.UtcNow;
        return _access != null && Puuid != null;
    }

    void ReadRegionAndVersionFromLog()
    {
        string text = null;
        try
        {
            using var fs = new FileStream(ShooterLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            text = sr.ReadToEnd();
        }
        catch { /* jeu jamais lancé sur ce PC : on garde les valeurs par défaut */ }

        if (text != null)
        {
            var m = Regex.Match(text, @"https://glz-([a-z]+)-1\.([a-z]+)\.a\.pvp\.net");
            if (m.Success) { Region = m.Groups[1].Value; Shard = m.Groups[2].Value; RegionFromLog = true; }
            var v = Regex.Match(text, @"CI server version:\s*(\S+)");
            if (v.Success) ClientVersion = v.Groups[1].Value;
        }

        if (Region == null)
        {
            Region = FallbackRegion;
            Shard = FallbackRegion switch { "latam" or "br" => "na", _ => FallbackRegion };
        }
    }

    async Task<string> FetchVersionOnlineAsync()
    {
        var j = await PublicGetAsync("https://valorant-api.com/v1/version");
        return (string)j?["data"]?["riotClientVersion"];
    }

    // ---------- Requêtes ----------

    public async Task<JsonNode> LocalGetAsync(string path)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, $"https://127.0.0.1:{Port}{path}");
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.ASCII.GetBytes("riot:" + _password)));
            using var res = await _local.SendAsync(req);
            if (!res.IsSuccessStatusCode) return null;
            return JsonNode.Parse(await res.Content.ReadAsStringAsync());
        }
        catch { return null; }
    }

    public Task<JsonNode> RemoteGetAsync(string url) => RemoteAsync(HttpMethod.Get, url, null);
    public Task<JsonNode> RemotePutAsync(string url, string jsonBody) => RemoteAsync(HttpMethod.Put, url, jsonBody);

    public int LastStatus { get; private set; }

    async Task<JsonNode> RemoteAsync(HttpMethod method, string url, string body, bool retried = false)
    {
        if (_access == null) return null;
        // Les jetons expirent au bout d'environ 1 h : on les renouvelle localement à 45 min.
        if ((DateTime.UtcNow - _tokenTime).TotalMinutes > 45) await RefreshTokensAsync();
        try
        {
            using var req = new HttpRequestMessage(method, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
            req.Headers.Add("X-Riot-Entitlements-JWT", _entitlement);
            req.Headers.Add("X-Riot-ClientPlatform", ClientPlatform);
            req.Headers.Add("X-Riot-ClientVersion", ClientVersion ?? "");
            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var res = await _remote.SendAsync(req);
            LastStatus = (int)res.StatusCode;
            if ((res.StatusCode == HttpStatusCode.Unauthorized || res.StatusCode == HttpStatusCode.BadRequest) && !retried)
            {
                if (await RefreshTokensAsync()) return await RemoteAsync(method, url, body, true);
            }
            if (res.StatusCode == HttpStatusCode.TooManyRequests && !retried)
            {
                var wait = res.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(5);
                await Task.Delay(wait > TimeSpan.FromSeconds(30) ? TimeSpan.FromSeconds(30) : wait);
                return await RemoteAsync(method, url, body, true);
            }
            if (!res.IsSuccessStatusCode) return null;
            return JsonNode.Parse(await res.Content.ReadAsStringAsync());
        }
        catch { LastStatus = 0; return null; }
    }

    public async Task<JsonNode> PublicGetAsync(string url)
    {
        try { return JsonNode.Parse(await _remote.GetStringAsync(url)); }
        catch { return null; }
    }

    // ---------- Endpoints utiles ----------

    /// <summary>État de la session lu dans la présence locale (MENUS, PREGAME, INGAME), ou null si inconnu.</summary>
    public async Task<string> GetLoopStateAsync()
    {
        var j = await LocalGetAsync("/chat/v4/presences");
        if (j?["presences"] is not JsonArray arr) return null;
        foreach (var p in arr)
        {
            if ((string)p?["puuid"] != Puuid || (string)p?["product"] != "valorant") continue;
            var priv = (string)p["private"];
            if (string.IsNullOrEmpty(priv)) return null;
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(priv));
                var m = Regex.Match(json, "\"sessionLoopState\"\\s*:\\s*\"(\\w+)\"");
                return m.Success ? m.Groups[1].Value : null;
            }
            catch { return null; }
        }
        return null;
    }

    /// <summary>Groupe (partyId) de chaque joueur visible dans les présences du client.</summary>
    public async Task<Dictionary<string, string>> GetPresencePartiesAsync()
    {
        var d = new Dictionary<string, string>();
        var j = await LocalGetAsync("/chat/v4/presences");
        if (j?["presences"] is not JsonArray arr) return d;
        foreach (var p in arr)
        {
            if ((string)p?["product"] != "valorant") continue;
            var priv = (string)p["private"];
            if (string.IsNullOrEmpty(priv)) continue;
            try
            {
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(priv));
                var m = Regex.Match(json, "\"partyId\"\\s*:\\s*\"([0-9a-fA-F-]{36})\"");
                if (m.Success) d[(string)p["puuid"]] = m.Groups[1].Value;
            }
            catch { }
        }
        return d;
    }

    public async Task<string> GetPregameMatchIdAsync()
        => (string)(await RemoteGetAsync($"{Glz}/pregame/v1/players/{Puuid}"))?["MatchID"];

    public async Task<string> GetCoreGameMatchIdAsync()
        => (string)(await RemoteGetAsync($"{Glz}/core-game/v1/players/{Puuid}"))?["MatchID"];

    public Task<JsonNode> GetPregameMatchAsync(string id) => RemoteGetAsync($"{Glz}/pregame/v1/matches/{id}");
    public Task<JsonNode> GetCoreGameMatchAsync(string id) => RemoteGetAsync($"{Glz}/core-game/v1/matches/{id}");
    public Task<JsonNode> GetMmrAsync(string puuid) => RemoteGetAsync($"{Pd}/mmr/v1/players/{puuid}");
    public Task<JsonNode> GetMatchDetailsAsync(string id) => RemoteGetAsync($"{Pd}/match-details/v1/matches/{id}");
    public Task<JsonNode> GetHistoryAsync(string puuid, int start, int end)
        => RemoteGetAsync($"{Pd}/match-history/v1/history/{puuid}?startIndex={start}&endIndex={end}");

    /// <summary>ID de l'acte en cours (pour lire le rang de l'acte actuel et pas celui d'un ancien acte).</summary>
    public async Task<string> GetCurrentActIdAsync()
    {
        var j = await RemoteGetAsync($"https://shared.{Shard}.a.pvp.net/content-service/v3/content");
        if (j?["Seasons"] is not JsonArray arr) return null;
        foreach (var s in arr)
            if ((string)s?["Type"] == "act" && (bool?)s["IsActive"] == true) return (string)s["ID"];
        return null;
    }

    public async Task<Dictionary<string, string>> GetNamesAsync(IEnumerable<string> puuids)
    {
        var body = new JsonArray(puuids.Select(p => (JsonNode)p).ToArray()).ToJsonString();
        var j = await RemotePutAsync($"{Pd}/name-service/v2/players", body);
        var d = new Dictionary<string, string>();
        if (j is JsonArray arr)
            foreach (var n in arr)
                d[(string)n["Subject"]] = $"{n["GameName"]}#{n["TagLine"]}";
        return d;
    }
}

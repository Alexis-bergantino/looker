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

    // Pas de redirection automatique : les jetons Riot ne partent que vers le serveur demandé.
    readonly HttpClient _remote = new(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(15) };

    public int Port { get; private set; }
    string _password;
    string _access, _entitlement;
    DateTime _tokenTime;
    public string Puuid { get; private set; }
    public string Region { get; private set; }
    public string Shard { get; private set; }
    public string ClientVersion { get; private set; }
    bool _regionFromLog;

    /// <summary>La région sert à construire l'adresse des serveurs qui reçoivent les jetons : lettres uniquement.</summary>
    static bool ValidRegion(string r) => r != null && Regex.IsMatch(r, @"\A[a-z]{2,8}\z");
    static string ShardOf(string region) => region is "latam" or "br" ? "na" : region;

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
                        var r = s["-ares-deployment=".Length..].Trim().ToLowerInvariant();
                        if (ValidRegion(r)) { Region = r; Shard = ShardOf(r); }
                        return;
                    }
                }
    }
    public bool Connected => _access != null;

    public string Pd => $"https://pd.{Shard}.a.pvp.net";
    public string Glz => $"https://glz-{Region}-1.{Shard}.a.pvp.net";

    public string FallbackRegion { get; set; } = "eu";

    /// <summary>Oublie tout : au prochain lancement, la version du jeu, la région ou le compte ont pu changer.</summary>
    public void Reset()
    {
        _access = _entitlement = _password = null;
        Puuid = Region = Shard = ClientVersion = null;
        _regionFromLog = false;
        Port = 0;
    }

    // ---------- Connexion ----------

    public async Task<bool> ConnectAsync()
    {
        if (!ReadLockfile()) return false;
        if (!await RefreshTokensAsync()) return false;
        await ReadRegionAndVersionFromLogAsync();
        if (!_regionFromLog) await ReadRegionFromClientAsync();
        ClientVersion ??= await FetchVersionOnlineAsync();
        if (ClientVersion != null) return true;
        _access = null;   // connexion incomplète : on recommencera au prochain tour
        return false;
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

    async Task ReadRegionAndVersionFromLogAsync()
    {
        // Le journal du jeu peut peser des dizaines de Mo : lecture hors du thread de l'interface.
        var (region, shard, version) = await Task.Run(() => ReadLog(ShooterLog));
        if (region != null) { Region = region; Shard = shard; _regionFromLog = true; }
        if (version != null) ClientVersion = version;
        if (Region == null)
        {
            Region = ValidRegion(FallbackRegion) ? FallbackRegion : "eu";
            Shard = ShardOf(Region);
        }
    }

    /// <summary>Région et version du jeu, lues ligne par ligne ; s'arrête dès que les deux sont trouvées.</summary>
    internal static (string region, string shard, string version) ReadLog(string path)
    {
        string region = null, shard = null, version = null;
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sr = new StreamReader(fs);
            while ((region == null || version == null) && sr.ReadLine() is { } line)
            {
                if (region == null && line.Contains("https://glz-", StringComparison.Ordinal))
                {
                    var m = Regex.Match(line, @"https://glz-([a-z]+)-1\.([a-z]+)\.a\.pvp\.net");
                    if (m.Success) { region = m.Groups[1].Value; shard = m.Groups[2].Value; }
                }
                if (version == null && line.Contains("CI server version:", StringComparison.Ordinal))
                {
                    var v = Regex.Match(line, @"CI server version:\s*(\S+)");
                    if (v.Success) version = v.Groups[1].Value;
                }
            }
        }
        catch { /* jeu jamais lancé sur ce PC : on garde les valeurs par défaut */ }
        return (region, shard, version);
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
    public Task<JsonNode> RemotePostAsync(string url, string jsonBody) => RemoteAsync(HttpMethod.Post, url, jsonBody);
    public Task<JsonNode> RemotePutAsync(string url, string jsonBody) => RemoteAsync(HttpMethod.Put, url, jsonBody);

    /// <summary>Code HTTP de la dernière réponse Riot (0 = pas de réponse).</summary>
    public int LastStatus { get; private set; }

    async Task<JsonNode> RemoteAsync(HttpMethod method, string url, string body, bool retried = false)
    {
        if (_access == null) return null;
        // Les jetons expirent au bout d'environ 1 h : on les renouvelle localement à 45 min.
        if ((DateTime.UtcNow - _tokenTime).TotalMinutes > 45 && !await RefreshTokensAsync()) return null;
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
        try { return JsonNode.Parse(await Web.Http.GetStringAsync(url)); }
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

    public Task<JsonNode> GetContractsAsync() => RemoteGetAsync($"{Pd}/contracts/v1/contracts/{Puuid}");

    /// <summary>Boutique du compte (lecture seule).</summary>
    public async Task<JsonNode> GetShopAsync()
    {
        var j = await RemotePostAsync($"{Pd}/store/v3/storefront/{Puuid}", "{}");
        return j ?? (LastStatus is 404 or 405 ? await RemoteGetAsync($"{Pd}/store/v2/storefront/{Puuid}") : null);   // ancienne adresse
    }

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

using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>Un round de la partie, vu de ton équipe. Noms courts : il y en a une vingtaine par fichier de partie.</summary>
public sealed class RoundInfo
{
    public int N { get; set; }             // numéro, à partir de 0
    public bool Won { get; set; }
    public string How { get; set; }        // Elimination, Detonate, Defuse, Time
    public bool? Atk { get; set; }         // ton équipe attaque (null = inconnu)
    public string Site { get; set; }       // site où le spike a été posé
    public int K { get; set; }
    public bool Died { get; set; }
    public int Mine { get; set; }          // valeur de ton équipement
    public int Team { get; set; }          // moyenne de ton équipe, 0 = inconnue
    public int Foes { get; set; }          // moyenne des adversaires
}

/// <summary>Un de tes kills ou une de tes morts, avec l'endroit où tu étais.</summary>
public sealed class Fight
{
    public int R { get; set; }
    public bool Kill { get; set; }
    public string Who { get; set; }        // l'adversaire (null : spike, chute, coéquipier)
    public int? X { get; set; }
    public int? Y { get; set; }
}

/// <summary>Le déroulé d'une partie pour toi. Null dans MatchRecord = pas encore lu ; Rounds vide = pas disponible.</summary>
public sealed class RoundLog
{
    public string Puuid { get; set; }
    public List<RoundInfo> Rounds { get; set; } = new();
    public List<Fight> Fights { get; set; } = new();

    public static RoundLog Compute(JsonArray rounds, string queue, string me, IReadOnlyDictionary<string, string> teams, JsonArray allKills)
    {
        var log = new RoundLog { Puuid = me };
        if (rounds == null || me == null || !teams.TryGetValue(me, out var team)) return log;
        var byRound = allKills?.Where(k => k?["round"] != null).ToLookup(k => (int)k["round"]);
        var attackers = Sides.Attackers(rounds, queue, id => teams.GetValueOrDefault(id));
        int index = -1;
        foreach (var r in rounds)
        {
            index++;
            if (r?["playerStats"] is not JsonArray stats || (string)r["roundResult"] == "Surrendered") continue;
            int n = (int?)r["roundNum"] ?? index;
            var info = new RoundInfo
            {
                N = n, Won = (string)r["winningTeam"] == team,
                How = (string)r["roundResultCode"] switch { null or "" => "Time", var c => c },
                Atk = attackers.TryGetValue(n, out var a) ? a == team : null,
                Site = string.IsNullOrEmpty((string)r["plantSite"]) ? null : (string)r["plantSite"]
            };
            int mine = 0, minePlayers = 0, foes = 0, foePlayers = 0;
            foreach (var s in stats)
            {
                var id = (string)s?["subject"];
                if (id == null || !teams.TryGetValue(id, out var t)) continue;
                int value = (int?)s["economy"]?["loadoutValue"] ?? 0;
                if (id == me) info.Mine = value;
                if (t == team) { mine += value; minePlayers++; } else { foes += value; foePlayers++; }
            }
            info.Team = minePlayers > 0 ? mine / minePlayers : 0;
            info.Foes = foePlayers > 0 ? foes / foePlayers : 0;

            var kills = byRound?.Count > 0 ? byRound[n] : stats.SelectMany(s => s?["kills"] as JsonArray ?? new JsonArray());
            foreach (var k in kills.OrderBy(k => (long?)k?["roundTime"] ?? 0))
            {
                string killer = (string)k?["killer"], victim = (string)k?["victim"];
                bool Foe(string id) => !string.IsNullOrEmpty(id) && teams.TryGetValue(id, out var t) && t != team;
                if (victim == me)
                {
                    info.Died = true;
                    log.Fights.Add(At(new Fight { R = n, Who = Foe(killer) ? killer : null }, k["victimLocation"]));
                }
                else if (killer == me && Foe(victim))
                {
                    info.K++;
                    var here = (k["playerLocations"] as JsonArray)?.FirstOrDefault(p => (string)p?["subject"] == me)?["location"];
                    log.Fights.Add(At(new Fight { R = n, Kill = true, Who = victim }, here));
                }
            }
            log.Rounds.Add(info);
        }
        return log;
    }

    static Fight At(Fight f, JsonNode place)
    {
        if (place?["x"] != null && place["y"] != null) { f.X = (int)(double)place["x"]; f.Y = (int)(double)place["y"]; }
        return f;
    }

    /// <summary>Tes kills sur chaque adversaire et ses kills sur toi.</summary>
    public IEnumerable<(string foe, int kills, int deaths)> Duels() => Fights.Where(f => f.Who != null).GroupBy(f => f.Who)
        .Select(g => (g.Key, g.Count(f => f.Kill), g.Count(f => !f.Kill)));
}

/// <summary>Types d'achat d'une équipe, d'après la valeur moyenne de son équipement.</summary>
public static class Economy
{
    public static readonly string[] Names = { "Pistol", "Éco", "Achat partiel", "Full buy" };
    public static readonly string[] Hints = { "1er round de chaque mi-temps", "moins de 2 000 par joueur", "de 2 000 à 3 900 par joueur", "3 900 et plus par joueur" };

    /// <summary>La vélocité a ses propres crédits : elle n'est pas comparable.</summary>
    public static bool Tracked(string queue) => queue is "competitive" or "unrated" or "premier";

    /// <summary>Indice dans Names, -1 si la valeur est inconnue.</summary>
    public static int Kind(int round, int loadout) => round is 0 or 12 ? 0 : loadout <= 0 ? -1 : loadout < 2000 ? 1 : loadout < 3900 ? 2 : 3;

    public sealed class Tally { public int Rounds, Won, Kills, Deaths; }

    /// <summary>Bilan par type d'achat : le tien, puis celui des adversaires.</summary>
    public static (Tally[] mine, Tally[] foes, int matches) Compute(IEnumerable<MatchRecord> matches, string me)
    {
        Tally[] mine = Names.Select(_ => new Tally()).ToArray(), foes = Names.Select(_ => new Tally()).ToArray();
        int count = 0;
        foreach (var m in matches)
        {
            if (!Tracked(m.Queue) || m.Log is not { Rounds.Count: > 0 } log || log.Puuid != me) continue;
            count++;
            foreach (var r in log.Rounds)
            {
                Add(mine, Kind(r.N, r.Team), r);
                Add(foes, Kind(r.N, r.Foes), r);
            }
        }
        return (mine, foes, count);

        static void Add(Tally[] all, int kind, RoundInfo r)
        {
            if (kind < 0) return;
            var t = all[kind];
            t.Rounds++; t.Kills += r.K;
            if (r.Won) t.Won++;
            if (r.Died) t.Deaths++;
        }
    }
}

/// <summary>Plan d'une carte vu du dessus, et ses zones nommées.</summary>
public sealed class MapLayout
{
    public string Image { get; set; }
    public double Xm { get; set; }
    public double Ym { get; set; }
    public double Xa { get; set; }
    public double Ya { get; set; }
    public List<Callout> Callouts { get; set; } = new();

    public sealed class Callout { public string Name { get; set; } public int X { get; set; } public int Y { get; set; } }

    /// <summary>Position sur l'image, de 0 à 1. Les axes du jeu et de l'image sont inversés.</summary>
    public (float x, float y) Place(int x, int y) => ((float)(y * Xm + Xa), (float)(x * Ym + Ya));

    /// <summary>Zone dont le centre est le plus proche.</summary>
    public string Zone(int x, int y) => Callouts.MinBy(c => Math.Pow(c.X - x, 2) + Math.Pow(c.Y - y, 2))?.Name;

    public static MapLayout Read(JsonNode map)
    {
        if ((string)map["displayIcon"] is not { } image || (double?)map["xMultiplier"] is not { } xm || xm == 0) return null;
        return new MapLayout
        {
            Image = image, Xm = xm, Ym = (double?)map["yMultiplier"] ?? 0, Xa = (double?)map["xScalarToAdd"] ?? 0, Ya = (double?)map["yScalarToAdd"] ?? 0,
            Callouts = (map["callouts"] as JsonArray)?.Where(c => c?["location"] != null).Select(c => new Callout
            {
                Name = (string)c["superRegionName"] switch
                {
                    "AttackerSide" => "Départ attaque", "DefenderSide" => "Départ défense",
                    var area => $"{area} {(string)c["regionName"]}".Trim()
                },
                X = (int)((double?)c["location"]["x"] ?? 0), Y = (int)((double?)c["location"]["y"] ?? 0)
            }).ToList() ?? new()
        };
    }
}

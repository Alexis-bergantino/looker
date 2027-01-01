using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>Rounds joués et gagnés par une équipe de chaque côté.</summary>
public sealed class SideTally
{
    public int AtkWon { get; set; }
    public int AtkPlayed { get; set; }
    public int DefWon { get; set; }
    public int DefPlayed { get; set; }

    public void Add(SideTally o) { AtkWon += o.AtkWon; AtkPlayed += o.AtkPlayed; DefWon += o.DefWon; DefPlayed += o.DefPlayed; }
}

public static class Sides
{
    /// <summary>Rounds par mi-temps, 0 si le mode n'a pas de côtés suivis.</summary>
    static int HalfLength(string queue) => queue switch { "competitive" or "unrated" or "premier" => 12, "swiftplay" => 4, _ => 0 };

    /// <summary>
    /// Bilan attaque / défense de chaque équipe. Le côté d'un round vient, dans l'ordre : du rôle du gagnant s'il est fourni,
    /// de l'équipe qui a posé le spike, sinon des autres rounds de la partie (les côtés changent à la mi-temps,
    /// puis à chaque round en prolongation). Une prolongation sans aucun indice n'est pas comptée.
    /// </summary>
    public static Dictionary<string, SideTally> Compute(JsonArray rounds, string queue, Func<string, string> teamOf)
    {
        var result = new Dictionary<string, SideTally>();
        if (HalfLength(queue) == 0 || rounds == null) return result;
        result["Red"] = new(); result["Blue"] = new();
        var attackers = Attackers(rounds, queue, teamOf);
        int index = -1;
        foreach (var r in rounds)
        {
            index++;
            if (!attackers.TryGetValue((int?)r?["roundNum"] ?? index, out var attacker)) continue;
            var atk = result[attacker]; var def = result[attacker == "Red" ? "Blue" : "Red"];
            atk.AtkPlayed++; def.DefPlayed++;
            if ((string)r["winningTeam"] == attacker) atk.AtkWon++; else def.DefWon++;
        }
        return result;
    }

    /// <summary>Équipe qui attaque à chaque round dont le côté est connu.</summary>
    public static Dictionary<int, string> Attackers(JsonArray rounds, string queue, Func<string, string> teamOf)
    {
        var result = new Dictionary<int, string>();
        int half = HalfLength(queue);
        if (half == 0 || rounds == null) return result;

        const string Red = "Red", Blue = "Blue";
        static string Other(string t) => t == Red ? Blue : Red;
        bool Overtime(int n) => n >= half * 2;
        bool Swapped(int n) => Overtime(n) ? (n - half * 2) % 2 == 1 : n >= half;

        var played = new List<(int n, string attacker)>();
        int index = -1;
        foreach (var r in rounds)
        {
            index++;
            var winner = (string)r?["winningTeam"];
            if (winner is not (Red or Blue) || (string)r["roundResult"] == "Surrendered") continue;   // abandon : round pas joué
            string attacker = null;
            var role = (string)r["winningTeamRole"] ?? "";
            var planter = (string)r["bombPlanter"];
            if (role.StartsWith("Attack", StringComparison.OrdinalIgnoreCase)) attacker = winner;
            else if (role.StartsWith("Defen", StringComparison.OrdinalIgnoreCase)) attacker = Other(winner);
            else if (!string.IsNullOrEmpty(planter) && teamOf(planter) is Red or Blue) attacker = teamOf(planter);
            played.Add(((int?)r["roundNum"] ?? index, attacker));
        }

        // Équipe qui attaque en premier, d'après les rounds dont le côté est sûr
        string First(bool overtime)
        {
            int red = 0, blue = 0;
            foreach (var (n, attacker) in played)
                if (attacker != null && Overtime(n) == overtime)
                    if ((Swapped(n) ? Other(attacker) : attacker) == Red) red++; else blue++;
            if (red == blue) return overtime ? null : Red;   // temps réglementaire : Riot fait attaquer Red en premier
            return red > blue ? Red : Blue;
        }
        string first = First(false), firstOvertime = First(true);

        foreach (var (n, known) in played)
        {
            var start = Overtime(n) ? firstOvertime : first;
            var attacker = known ?? (start == null ? null : Swapped(n) ? Other(start) : start);
            if (attacker != null) result[n] = attacker;
        }
        return result;
    }
}

/// <summary>Kills avec une arme, et tirs reçus par les adversaires éliminés avec elle.</summary>
public sealed class WeaponTally
{
    public int Kills { get; set; }
    public int Head { get; set; }
    public int Hits { get; set; }
}

/// <summary>Ce que tu as fait round par round dans une partie : premiers kills, clutchs, multikills et armes.</summary>
public sealed class RoundDetails
{
    /// <summary>Compte concerné.</summary>
    public string Puuid { get; set; }
    /// <summary>Rounds lus, 0 = détail pas disponible.</summary>
    public int Rounds { get; set; }
    public int FirstKills { get; set; }
    public int FirstDeaths { get; set; }
    /// <summary>Situations seul contre 1, 2… 5 adversaires, et celles gagnées.</summary>
    public int[] ClutchTries { get; set; } = new int[5];
    public int[] ClutchWins { get; set; } = new int[5];
    /// <summary>Rounds à 3, 4 et 5 kills ou plus.</summary>
    public int[] Multi { get; set; } = new int[3];
    /// <summary>Par arme (uuid), ou Ability / Melee.</summary>
    public Dictionary<string, WeaponTally> Weapons { get; set; } = new();

    public const string Ability = "ability", Melee = "melee";

    /// <param name="teams">Équipe de chaque joueur de la partie.</param>
    /// <param name="allKills">Liste des kills de la partie, qui contient aussi les morts sans tueur (spike, chute). Absente : kills de chaque joueur.</param>
    public static RoundDetails Compute(JsonArray rounds, string me, IReadOnlyDictionary<string, string> teams, JsonArray allKills = null)
    {
        var byRound = allKills?.Where(k => k?["round"] != null).ToLookup(k => (int)k["round"]);
        var d = new RoundDetails { Puuid = me };
        if (rounds == null || me == null || !teams.TryGetValue(me, out var team)) return d;
        foreach (var r in rounds)
        {
            if (r?["playerStats"] is not JsonArray stats || (string)r["roundResult"] == "Surrendered") continue;
            d.Rounds++;
            var source = byRound?.Count > 0 ? byRound[(int?)r["roundNum"] ?? d.Rounds - 1] : stats.SelectMany(s => s?["kills"] as JsonArray ?? new JsonArray());
            var kills = source
                .Where(k => (string)k?["victim"] != null)
                .Select(k => (time: (long?)k["roundTime"] ?? (long?)k["gameTime"] ?? 0, killer: (string)k["killer"], victim: (string)k["victim"], how: k["finishingDamage"]))
                .OrderBy(k => k.time).ToList();
            bool Enemies(string a, string b) => a != null && teams.TryGetValue(a, out var ta) && teams.TryGetValue(b, out var tb) && ta != tb;

            var first = kills.FirstOrDefault(k => Enemies(k.killer, k.victim));
            if (first.killer == me) d.FirstKills++;
            if (first.victim == me) d.FirstDeaths++;

            // Clutch : le moment où tu te retrouves seul face à au moins un adversaire
            var alive = teams.Keys.ToHashSet();
            foreach (var k in kills)
            {
                alive.Remove(k.victim);
                if (!alive.Contains(me)) break;
                if (alive.Count(p => teams[p] == team) > 1) continue;
                int enemies = alive.Count(p => teams[p] != team);
                if (enemies == 0) break;
                int i = Math.Min(enemies, 5) - 1;
                d.ClutchTries[i]++;
                if ((string)r["winningTeam"] == team) d.ClutchWins[i]++;
                break;
            }

            var mine = kills.Where(k => k.killer == me && Enemies(me, k.victim)).ToList();
            if (mine.Count >= 3) d.Multi[Math.Min(mine.Count, 5) - 3]++;

            // Riot donne l'arme du kill mais pas celle de chaque tir : les tirs sont rattachés à l'arme qui a éliminé la cible
            var hits = stats.FirstOrDefault(s => (string)s?["subject"] == me)?["damage"] as JsonArray;
            foreach (var k in mine)
            {
                var weapon = (string)k.how?["damageType"] switch
                {
                    "Weapon" when !string.IsNullOrEmpty((string)k.how["damageItem"]) => ((string)k.how["damageItem"]).ToLowerInvariant(),
                    "Ability" => Ability, "Melee" => Melee, _ => null
                };
                if (weapon == null) continue;
                if (!d.Weapons.TryGetValue(weapon, out var w)) d.Weapons[weapon] = w = new();
                w.Kills++;
                foreach (var h in hits?.Where(h => (string)h?["receiver"] == k.victim) ?? Enumerable.Empty<JsonNode>())
                {
                    int head = (int?)h["headshots"] ?? 0;
                    w.Head += head;
                    w.Hits += head + ((int?)h["bodyshots"] ?? 0) + ((int?)h["legshots"] ?? 0);
                }
            }
        }
        return d;
    }

    /// <summary>Somme de plusieurs parties ; Matches = parties où le détail existe.</summary>
    public static (RoundDetails sum, int matches) Sum(IEnumerable<MatchRecord> matches, string me)
    {
        var t = new RoundDetails { Puuid = me };
        int n = 0;
        foreach (var d in matches.Select(m => m.Mine).Where(d => d is { Rounds: > 0 } && d.Puuid == me))
        {
            n++;
            t.Rounds += d.Rounds; t.FirstKills += d.FirstKills; t.FirstDeaths += d.FirstDeaths;
            for (int i = 0; i < 5; i++) { t.ClutchTries[i] += d.ClutchTries[i]; t.ClutchWins[i] += d.ClutchWins[i]; }
            for (int i = 0; i < 3; i++) t.Multi[i] += d.Multi[i];
            foreach (var (id, w) in d.Weapons)
            {
                if (!t.Weapons.TryGetValue(id, out var x)) t.Weapons[id] = x = new();
                x.Kills += w.Kills; x.Head += w.Head; x.Hits += w.Hits;
            }
        }
        return (t, n);
    }
}

/// <summary>Un acte de Valorant.</summary>
public sealed class Act
{
    public string Name { get; set; }
    public long StartMs { get; set; }
}

public static class Bests
{
    /// <summary>Plus longue série de victoires, et sa dernière partie.</summary>
    public static (int length, MatchRecord last) WinStreak(IEnumerable<MatchRecord> matches, string me)
    {
        int run = 0, best = 0;
        MatchRecord last = null;
        foreach (var m in matches.OrderBy(m => m.StartMs))
        {
            run = m.WinningTeam != null && m.Find(me)?.TeamId == m.WinningTeam ? run + 1 : 0;
            if (run > best) { best = run; last = m; }
        }
        return (best, last);
    }

    public const int MinMapGames = 3;

    /// <summary>Agent avec lequel tu gagnes le plus parmi ces parties, null s'il n'y en a pas assez avec un même agent.</summary>
    public static (string agent, Totals stats)? Agent(IEnumerable<MatchRecord> matches, string me) => matches
        .Where(m => m.Find(me)?.Agent != null).GroupBy(m => m.Find(me).Agent)
        .Select(g => (agent: g.Key, stats: new Totals(g, me)))
        .Where(x => x.stats.Decided >= MinMapGames)
        .OrderByDescending(x => x.stats.WinRate).ThenByDescending(x => x.stats.Decided)
        .Select(x => ((string, Totals)?)x).FirstOrDefault();
}

/// <summary>Cumul de tes stats sur un groupe de parties.</summary>
public sealed class Totals
{
    public int Games, Wins, Losses, Kills, Deaths, Score, Rounds, Damage, Head, Shots;

    public Totals(IEnumerable<MatchRecord> matches, string me)
    {
        foreach (var m in matches)
        {
            var p = m.Find(me);
            if (p == null) continue;
            Games++;
            if (m.WinningTeam != null) { if (p.TeamId == m.WinningTeam) Wins++; else Losses++; }
            Kills += p.Kills; Deaths += p.Deaths; Score += p.Score; Rounds += p.Rounds; Damage += p.Damage;
            Head += p.Head; Shots += p.Head + p.Body + p.Leg;
        }
    }

    public int Decided => Wins + Losses;   // une égalité ne compte pas dans le win rate
    public double Kd => Deaths > 0 ? (double)Kills / Deaths : Kills;
    public double HsPct => Shots > 0 ? 100.0 * Head / Shots : 0;
    public double WinRate => Decided > 0 ? 100.0 * Wins / Decided : 0;
    public double Acs => Rounds > 0 ? (double)Score / Rounds : 0;
    public double Adr => Rounds > 0 ? (double)Damage / Rounds : 0;
}

/// <summary>Ton win rate selon l'heure, le jour et ce qui vient de se passer.</summary>
public static class Moments
{
    /// <summary>En dessous, un win rate ne veut pas dire grand-chose.</summary>
    public const int MinGames = 5;

    /// <summary>Au-delà de cette pause, la partie suivante n'est plus « d'affilée ».</summary>
    const long BreakMs = 3 * 3_600_000L;

    static readonly (string name, string hours, int from, int to)[] Slots =
    {
        ("Matin", "6 h à 12 h", 6, 12), ("Après-midi", "12 h à 18 h", 12, 18), ("Soirée", "18 h à 21 h", 18, 21),
        ("Fin de soirée", "21 h à minuit", 21, 24), ("Nuit", "minuit à 6 h", 0, 6)
    };
    static readonly (string name, DayOfWeek day)[] Days =
    {
        ("Lundi", DayOfWeek.Monday), ("Mardi", DayOfWeek.Tuesday), ("Mercredi", DayOfWeek.Wednesday), ("Jeudi", DayOfWeek.Thursday),
        ("Vendredi", DayOfWeek.Friday), ("Samedi", DayOfWeek.Saturday), ("Dimanche", DayOfWeek.Sunday)
    };

    public static List<(string name, string sub, Totals stats)> ByHour(List<MatchRecord> games, string me) =>
        Slots.Select(s => (s.name, s.hours, new Totals(games.Where(m => m.Start.Hour >= s.from && m.Start.Hour < s.to), me))).ToList();

    public static List<(string name, string sub, Totals stats)> ByDay(List<MatchRecord> games, string me) =>
        Days.Select(d => (d.name, (string)null, new Totals(games.Where(m => m.Start.DayOfWeek == d.day), me))).ToList();

    /// <summary>Parties dans l'ordre, avec le nombre de défaites de suite juste avant et juste après chacune.</summary>
    static IEnumerable<(MatchRecord match, int before, int after)> LossRuns(IEnumerable<MatchRecord> games, string me)
    {
        int losses = 0;
        long lastEnd = 0;
        foreach (var m in games.OrderBy(m => m.StartMs))
        {
            if (m.StartMs - lastEnd > BreakMs) losses = 0;
            int before = losses;
            losses = m.WinningTeam != null && m.Find(me)?.TeamId != m.WinningTeam ? losses + 1 : 0;
            lastEnd = m.StartMs + m.LengthMs;
            yield return (m, before, losses);
        }
    }

    /// <summary>Parties lancées juste après deux défaites de suite (tous modes suivis confondus).</summary>
    public static HashSet<string> AfterTwoLosses(IEnumerable<MatchRecord> games, string me) =>
        LossRuns(games, me).Where(r => r.before >= 2).Select(r => r.match.MatchId).ToHashSet();

    /// <param name="Losses">Défaites de suite.</param>
    /// <param name="After">Tes parties lancées après deux défaites de suite.</param>
    /// <param name="Rest">Toutes les autres.</param>
    public sealed record Pause(int Losses, Totals After, Totals Rest)
    {
        bool Known => After.Decided >= MinGames && Rest.Decided >= MinGames;
        bool Worse => Math.Round(After.WinRate) < Math.Round(Rest.WinRate);

        public string Title => $"{Losses} défaites d'affilée" + (!Known || Worse ? " : une petite pause ?" : "");
        public string Advice => !Known
            ? $"Ton win rate dans ce cas s'affichera dès {MinGames} parties jouées juste après deux défaites ({After.Decided} pour l'instant)."
            : $"Dans ce cas, tu gagnes {After.WinRate:0} % de tes parties ({After.Decided} jouées), contre {Rest.WinRate:0} % le reste du temps."
              + (Worse ? "" : " Tu peux enchaîner.");
    }

    /// <summary>Alerte à montrer après cette partie, null si elle ne termine pas une série d'au moins deux défaites.</summary>
    public static Pause PauseAfter(IEnumerable<MatchRecord> games, string me, MatchRecord last)
    {
        var upTo = games.Where(m => m.StartMs <= last.StartMs).ToList();
        int losses = LossRuns(upTo, me).Where(r => r.match.MatchId == last.MatchId).Select(r => r.after).FirstOrDefault();
        if (losses < 2) return null;
        var after = AfterTwoLosses(upTo, me);
        return new(losses, new Totals(upTo.Where(m => after.Contains(m.MatchId)), me), new Totals(upTo.Where(m => !after.Contains(m.MatchId)), me));
    }
}

/// <summary>Estimation des victoires qui séparent d'un rang.</summary>
public static class RankGoal
{
    public const int FirstTier = 4;       // Fer 2
    public const int LastTier = 24;       // Immortel 1 : au-dessus, les paliers ne sont plus de 100 RR
    const int DefaultGain = 20;
    const int MinWins = 3;

    /// <param name="Missing">RR qui manquent.</param>
    /// <param name="Gain">RR moyen par victoire.</param>
    /// <param name="Measured">Faux si trop peu de victoires connues : Gain est alors une valeur courante.</param>
    /// <param name="Straight">Victoires sans aucune défaite.</param>
    /// <param name="Games">Parties au win rate actuel, null si le RR n'avance pas ou manque de données.</param>
    /// <param name="Wins">Victoires parmi ces parties.</param>
    public sealed record Estimate(int Missing, double Gain, bool Measured, int Straight, int? Games, int? Wins, bool Stuck);

    /// <param name="results">Parties classées récentes : résultat (null = égalité) et RR réellement gagné ou perdu.</param>
    public static Estimate Compute(int value, int goalTier, IReadOnlyCollection<(bool? won, int rr)> results)
    {
        int missing = Math.Max(0, goalTier * 100 - value);
        var wins = results.Where(r => r.won == true && r.rr > 0).ToList();
        bool measured = wins.Count >= MinWins;
        double gain = measured ? wins.Average(r => r.rr) : DefaultGain;
        int straight = (int)Math.Ceiling(missing / gain);

        if (results.Count < 10 || !measured) return new(missing, gain, measured, straight, null, null, false);
        double perGame = results.Average(r => r.rr);
        if (perGame < 0.5) return new(missing, gain, true, straight, null, null, true);
        int games = Math.Max(straight, (int)Math.Ceiling(missing / perGame));
        int won = Math.Max(straight, (int)Math.Round(games * (double)results.Count(r => r.won == true) / results.Count));
        return new(missing, gain, true, straight, games, won, false);
    }
}

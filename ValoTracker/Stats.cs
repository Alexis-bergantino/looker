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
        int half = HalfLength(queue);
        if (half == 0 || rounds == null) return result;

        const string Red = "Red", Blue = "Blue";
        static string Other(string t) => t == Red ? Blue : Red;
        bool Overtime(int n) => n >= half * 2;
        bool Swapped(int n) => Overtime(n) ? (n - half * 2) % 2 == 1 : n >= half;

        var played = new List<(int n, string winner, string attacker)>();
        foreach (var r in rounds)
        {
            var winner = (string)r?["winningTeam"];
            if (winner is not (Red or Blue) || (string)r["roundResult"] == "Surrendered") continue;   // abandon : round pas joué
            string attacker = null;
            var role = (string)r["winningTeamRole"] ?? "";
            var planter = (string)r["bombPlanter"];
            if (role.StartsWith("Attack", StringComparison.OrdinalIgnoreCase)) attacker = winner;
            else if (role.StartsWith("Defen", StringComparison.OrdinalIgnoreCase)) attacker = Other(winner);
            else if (!string.IsNullOrEmpty(planter) && teamOf(planter) is Red or Blue) attacker = teamOf(planter);
            played.Add(((int?)r["roundNum"] ?? played.Count, winner, attacker));
        }

        // Équipe qui attaque en premier, d'après les rounds dont le côté est sûr
        string First(bool overtime)
        {
            int red = 0, blue = 0;
            foreach (var (n, _, attacker) in played)
                if (attacker != null && Overtime(n) == overtime)
                    if ((Swapped(n) ? Other(attacker) : attacker) == Red) red++; else blue++;
            if (red == blue) return overtime ? null : Red;   // temps réglementaire : Riot fait attaquer Red en premier
            return red > blue ? Red : Blue;
        }
        string first = First(false), firstOvertime = First(true);

        result[Red] = new(); result[Blue] = new();
        foreach (var (n, winner, known) in played)
        {
            var start = Overtime(n) ? firstOvertime : first;
            var attacker = known ?? (start == null ? null : Swapped(n) ? Other(start) : start);
            if (attacker == null) continue;
            var atk = result[attacker]; var def = result[Other(attacker)];
            atk.AtkPlayed++; def.DefPlayed++;
            if (winner == attacker) atk.AtkWon++; else def.DefWon++;
        }
        return result;
    }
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

    /// <summary>Parties lancées juste après deux défaites de suite (tous modes suivis confondus).</summary>
    public static HashSet<string> AfterTwoLosses(IEnumerable<MatchRecord> games, string me)
    {
        var found = new HashSet<string>();
        int losses = 0;
        long lastEnd = 0;
        foreach (var m in games.OrderBy(m => m.StartMs))
        {
            if (m.StartMs - lastEnd > BreakMs) losses = 0;
            if (losses >= 2) found.Add(m.MatchId);
            losses = m.WinningTeam != null && m.Find(me)?.TeamId != m.WinningTeam ? losses + 1 : 0;
            lastEnd = m.StartMs + m.LengthMs;
        }
        return found;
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

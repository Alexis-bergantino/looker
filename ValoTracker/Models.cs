namespace ValoTracker;

/// <summary>Résultat d'un joueur dans une partie terminée (version compacte stockée sur disque).</summary>
public sealed class PlayerResult
{
    public string Puuid { get; set; }
    public string Name { get; set; }        // "Pseudo#TAG" tel que renvoyé par l'historique
    public string TeamId { get; set; }
    public string PartyId { get; set; }
    public string Agent { get; set; }       // uuid de l'agent
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }
    public int Score { get; set; }
    public int Rounds { get; set; }
    public int Head { get; set; }
    public int Body { get; set; }
    public int Leg { get; set; }
    public int Damage { get; set; }
    public int Tier { get; set; }

    public double Acs => Rounds > 0 ? (double)Score / Rounds : 0;
    public double Adr => Rounds > 0 ? (double)Damage / Rounds : 0;
    public double HsPct => (Head + Body + Leg) > 0 ? 100.0 * Head / (Head + Body + Leg) : 0;
}

public sealed class MatchRecord
{
    public string MatchId { get; set; }
    public long StartMs { get; set; }
    public long LengthMs { get; set; }
    public string MapId { get; set; }
    public string Queue { get; set; }
    public bool IsRanked { get; set; }
    public string WinningTeam { get; set; }
    public Dictionary<string, int> RoundsWon { get; set; } = new();
    public List<PlayerResult> Players { get; set; } = new();
    /// <summary>Rounds attaque / défense par équipe. Null = partie d'une ancienne version, vide = pas disponible.</summary>
    public Dictionary<string, SideTally> Sides { get; set; }
    /// <summary>Ton détail round par round. Null = pas encore lu.</summary>
    public RoundDetails Mine { get; set; }
    /// <summary>Rounds, duels et positions. Null = pas encore lu.</summary>
    public RoundLog Log { get; set; }

    public DateTime Start => DateTimeOffset.FromUnixTimeMilliseconds(StartMs).LocalDateTime;
    public PlayerResult Find(string puuid) => Players.FirstOrDefault(p => p.Puuid == puuid);
}

/// <summary>Ce qu'on sait du pseudo d'un joueur. Incognito = il a masqué son nom en partie.</summary>
public sealed class KnownPlayer
{
    public string Name { get; set; }
    public bool Incognito { get; set; }
}

/// <summary>Évolution du RR après une partie classée.</summary>
public sealed class RrPoint
{
    public string Puuid { get; set; }   // compte concerné (null = enregistré par une ancienne version)
    public string MatchId { get; set; }
    public long StartMs { get; set; }
    public string Map { get; set; }
    public int Tier { get; set; }
    public int Rr { get; set; }
    public int Earned { get; set; }
    public bool Shield { get; set; }    // défaite (en partie) absorbée par le bouclier de rang
    [System.Text.Json.Serialization.JsonIgnore] public int? RealDelta;   // RR réellement gagné/perdu
    public int Value => Tier * 100 + Rr;   // valeur continue pour la courbe
}

/// <summary>Un joueur affiché dans l'onglet "Partie en cours".</summary>
public sealed class LivePlayer
{
    public string Puuid;
    public string TeamId;
    public string AgentId;
    public string Name;
    public bool Incognito;
    public int Level;
    public bool HideLevel;
    public int RankNow = -1;
    public int RankPeak = -1;
    public int Rr = -1;
    public bool IsMe;
    // Rempli en arrière-plan à partir de l'historique récent du joueur
    public List<(string agent, int wins, int games)> TopAgents = new();
    public int Games = -1;      // -1 = pas encore chargé
    public int Wins;
    public int PartyGroup;      // 0 = seul, sinon numéro du groupe (duo, trio…)
    public int PartySize;
    public double Kd = -1;      // K/D récent (-1 = inconnu)
    public double Acs = -1;
    public bool Smurf;          // petit niveau de compte + très grosses stats récentes
    public List<SkinInfo> Skins;  // skins équipés (null = pas encore connus)
}

/// <summary>Une partie d'un joueur quelconque, réduite à ce qu'il faut pour son win rate et ses agents.</summary>
public sealed class AgentGame
{
    public string MatchId { get; set; }
    public string Agent { get; set; }
    public bool Won { get; set; }
    public bool Draw { get; set; }
    public string PartyId { get; set; }
    public long StartMs { get; set; }
    public string Queue { get; set; }
    public string Map { get; set; }
    public int K { get; set; }
    public int D { get; set; }
    public int A { get; set; }
    public int Score { get; set; }
    public int Rounds { get; set; }
    public int MyRounds { get; set; }    // rounds gagnés par son équipe
    public int TheirRounds { get; set; }
    public bool HasStats => Rounds > 0;
}

public sealed class PlayerGames
{
    public DateTime UpdatedUtc { get; set; }
    public int Depth { get; set; }        // nombre de parties récentes déjà examinées
    public List<AgentGame> Games { get; set; } = new();
}

public static class Labels
{
    static readonly string[] Tiers =
    {
        "Non classé", "", "", "Fer 1", "Fer 2", "Fer 3", "Bronze 1", "Bronze 2", "Bronze 3",
        "Argent 1", "Argent 2", "Argent 3", "Or 1", "Or 2", "Or 3", "Platine 1", "Platine 2", "Platine 3",
        "Diamant 1", "Diamant 2", "Diamant 3", "Ascendant 1", "Ascendant 2", "Ascendant 3",
        "Immortel 1", "Immortel 2", "Immortel 3", "Radiant"
    };

    public static string Tier(int t) => t < 0 ? "?" : t < Tiers.Length ? (Tiers[t] == "" ? "Non classé" : Tiers[t]) : "T" + t;

    /// <summary>« 45 RR · pic Diamant 1 · au 21 déc. »</summary>
    public static string RankDetail(KnownRank r, bool withDate)
    {
        var parts = new List<string>();
        if (r.Rr >= 0 && r.Tier > 2) parts.Add($"{r.Rr} RR");
        if (r.Peak > 2) parts.Add("pic " + Tier(r.Peak));
        if (withDate) parts.Add("au " + r.AtUtc.ToLocalTime().ToString("d MMM", System.Globalization.CultureInfo.GetCultureInfo("fr-FR")));
        return string.Join("  ·  ", parts);
    }

    public static string Queue(string q) => q switch
    {
        "competitive" => "Compétition",
        "unrated" => "Non classé",
        "swiftplay" => "Vélocité",
        "spikerush" => "Spike Rush",
        "deathmatch" => "Combat à mort",
        "hurm" => "Combat à mort par équipe",
        "ggteam" => "Escalade",
        "premier" => "Premier",
        "newmap" => "Nouvelle carte",
        "onefa" => "Réplication",
        "snowball" => "Bataille de boules de neige",
        null or "" => "Personnalisée",
        _ => q
    };
}

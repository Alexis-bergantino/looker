using System.Text.Json.Nodes;

namespace ValoTracker;

/// <summary>Boutique et battle pass du compte, gardés sur disque pour être lisibles quand Valorant est fermé.</summary>
public sealed class Extras
{
    public Shop Shop { get; set; }
    public BattlePass Pass { get; set; }
}

public sealed class ShopOffer
{
    public string Skin { get; set; }       // uuid du skin
    public string Name { get; set; }
    public string Icon { get; set; }
    public string Tier { get; set; }       // édition
    public string Color { get; set; }      // couleur de l'édition (RRGGBBAA)
    public int Price { get; set; }         // VP
    public int Full { get; set; }          // prix avant remise, 0 = pas de remise
}

public sealed class Shop
{
    public string Puuid { get; set; }
    public DateTime EndsUtc { get; set; }
    public List<ShopOffer> Offers { get; set; } = new();
    public DateTime NightEndsUtc { get; set; }
    public List<ShopOffer> Night { get; set; } = new();
    public int Format { get; set; }        // version du catalogue qui a donné les noms et les images
    public bool Alerted { get; set; }      // alerte déjà donnée pour ces offres

    const string Vp = "85ad13f7-3d1b-5128-9eb2-7cd8ee0b5741";

    /// <summary>À relire : autre compte, offres terminées, ou lues par une version précédente de Looker.</summary>
    public bool Stale(string me) => Puuid != me || EndsUtc <= DateTime.UtcNow || Format != SkinCatalog.CurrentFormat;

    /// <param name="describe">Skin correspondant à l'identifiant vendu, null s'il est inconnu.</param>
    public static Shop Parse(JsonNode j, string puuid, DateTime now, Func<string, ShopOffer> describe)
    {
        if (j?["SkinsPanelLayout"]?["SingleItemStoreOffers"] is not JsonArray daily) return null;
        ShopOffer Read(JsonNode offer, JsonNode discounted)
        {
            var id = (string)(offer?["Rewards"] as JsonArray)?.FirstOrDefault()?["ItemID"] ?? (string)offer?["OfferID"];
            if (id == null) return null;
            var o = describe(id) ?? new ShopOffer { Skin = id, Name = "Skin inconnu" };
            int full = (int?)offer["Cost"]?[Vp] ?? 0;
            o.Price = (int?)discounted?[Vp] ?? full;
            o.Full = o.Price < full ? full : 0;
            return o;
        }
        var shop = new Shop
        {
            Puuid = puuid, Format = SkinCatalog.CurrentFormat,
            EndsUtc = now.AddSeconds((double?)j["SkinsPanelLayout"]["SingleItemOffersRemainingDurationInSeconds"] ?? 3600),
            Offers = daily.Select(o => Read(o, null)).Where(o => o != null).ToList()
        };
        if (j["BonusStore"]?["BonusStoreOffers"] is JsonArray night)
        {
            shop.NightEndsUtc = now.AddSeconds((double?)j["BonusStore"]["BonusStoreRemainingDurationInSeconds"] ?? 0);
            shop.Night = night.Select(o => Read(o?["Offer"], o?["DiscountCosts"])).Where(o => o != null).ToList();
        }
        return shop.Offers.Count > 0 ? shop : null;
    }
}

public sealed class BattlePass
{
    public string Puuid { get; set; }
    public string ActId { get; set; }
    public string ContractId { get; set; }
    public string Name { get; set; }
    public List<int> Xp { get; set; } = new();   // XP demandée par chaque niveau, hors épilogue
    public int Level { get; set; }
    public int Toward { get; set; }              // XP déjà gagnée vers le niveau suivant
    public long StartMs { get; set; }
    public long EndMs { get; set; }              // 0 = date de fin inconnue
    public DateTime AtUtc { get; set; }

    public int Levels => Xp.Count;
    public int Total => Xp.Sum();
    public int Left => Level >= Levels ? 0 : Math.Max(0, Xp.Skip(Level).Sum() - Toward);
    public double DaysLeft(DateTime now) => EndMs == 0 ? 0 : Math.Max(0, (DateTimeOffset.FromUnixTimeMilliseconds(EndMs).UtcDateTime - now).TotalDays);

    /// <summary>Niveau atteint à la fin de l'acte en gardant ton rythme depuis le début, null s'il est trop tôt pour le dire.</summary>
    public int? Projected(DateTime now)
    {
        double days = (AtUtc - DateTimeOffset.FromUnixTimeMilliseconds(StartMs).UtcDateTime).TotalDays;
        if (EndMs == 0 || StartMs == 0 || days < 3) return null;
        double xp = Total - Left, more = xp / days * DaysLeft(now);
        double reach = xp + more;
        int level = 0;
        foreach (var need in Xp) { if (reach < need) break; reach -= need; level++; }
        return level;
    }

    /// <summary>Battle pass de l'acte dans le catalogue public : identifiant et XP de chaque niveau.</summary>
    public static BattlePass FromCatalog(JsonNode contracts, string actId)
    {
        var c = (contracts?["data"] as JsonArray)?.FirstOrDefault(x =>
            (string)x?["content"]?["relationType"] == "Season" && string.Equals((string)x["content"]["relationUuid"], actId, StringComparison.OrdinalIgnoreCase));
        if (c?["content"]["chapters"] is not JsonArray chapters) return null;
        var xp = chapters.Where(h => (bool?)h?["isEpilogue"] != true).SelectMany(h => h["levels"] as JsonArray ?? new JsonArray()).Select(l => (int?)l?["xp"] ?? 0).ToList();
        return xp.Count == 0 ? null : new BattlePass { ActId = actId, ContractId = (string)c["uuid"], Name = (string)c["displayName"], Xp = xp };
    }

    /// <summary>Lit ton avancée. False si ce battle pass n'est pas dans la réponse.</summary>
    public bool Update(JsonNode contracts, string puuid, DateTime now)
    {
        var mine = (contracts?["Contracts"] as JsonArray)?.FirstOrDefault(c => string.Equals((string)c?["ContractDefinitionID"], ContractId, StringComparison.OrdinalIgnoreCase));
        if (mine == null) return false;
        Puuid = puuid; AtUtc = now;
        Level = (int?)mine["ProgressionLevelReached"] ?? 0;
        Toward = (int?)mine["ProgressionTowardsNextLevel"] ?? 0;
        return true;
    }
}

/// <summary>Skin que tu veux voir arriver dans ta boutique.</summary>
public sealed class WishedSkin
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Icon { get; set; }
}

/// <summary>Semaines du lundi au dimanche, à l'heure du PC.</summary>
public static class Weeks
{
    public static DateTime StartOf(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <param name="ago">0 = cette semaine, 1 = la précédente…</param>
    public static List<MatchRecord> Matches(IEnumerable<MatchRecord> games, DateTime now, int ago)
    {
        var from = StartOf(now).AddDays(-7 * ago);
        return games.Where(m => m.Start >= from && m.Start < from.AddDays(7)).ToList();
    }
}

/// <summary>Objectifs de la semaine que tu te fixes.</summary>
public static class PersonalGoals
{
    /// <param name="Average">Vrai pour une moyenne (K/D…), faux pour un total (victoires…).</param>
    public sealed record Kind(string Id, string Name, string Format, string Unit, double Step, double Min, double Max, bool Average, Func<Totals, double> Value);

    public static readonly Kind[] All =
    {
        new("hs", "Headshots", "0", " %", 1, 5, 80, true, t => t.HsPct),
        new("kd", "K/D", "0.00", "", 0.05, 0.3, 4, true, t => t.Kd),
        new("acs", "ACS", "0", "", 10, 50, 500, true, t => t.Acs),
        new("wins", "Victoires", "0", "", 1, 1, 100, false, t => t.Wins),
        new("games", "Parties jouées", "0", "", 1, 1, 200, false, t => t.Games)
    };

    /// <summary>Premier objectif proposé : un peu mieux que ton niveau récent.</summary>
    public static double Suggest(Kind k, Totals recent)
    {
        double start = !k.Average ? k.Id == "wins" ? 5 : 10 : recent.Games > 0 ? k.Value(recent) * 1.05 : k.Id switch { "hs" => 25, "kd" => 1, _ => 200 };
        return Math.Clamp(Math.Ceiling(Math.Round(start / k.Step, 6)) * k.Step, k.Min, k.Max);
    }
}

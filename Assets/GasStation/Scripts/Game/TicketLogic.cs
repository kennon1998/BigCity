using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

/// <summary>The four scratch tickets, driven by Resources/Tickets/ticket-catalog.json. The payout is chosen from the published
/// weights at purchase, then a layout is built that evaluates to exactly that payout. Scratching never changes the result.</summary>
[Serializable] public class TicketOutcome { public string payout_cents; public int weight; }

[Serializable]
public class TicketDef
{
    public string id, name, price_cents, max_base_payout_cents, mechanic, rule;
    public int slot, unlock_rep;
    public string[] field_ids;
    public TicketOutcome[] outcomes;
    public long Price => long.Parse(price_cents, CultureInfo.InvariantCulture);
    public long MaxPayout => long.Parse(max_base_payout_cents, CultureInfo.InvariantCulture);
}

[Serializable] public class TicketPurchaseRules { public string starter_cash_cents; public int inventory_capacity; }
[Serializable] public class TicketJobRules { public string payout_cents; public int rep, target_seconds; }
[Serializable] public class TicketClubRules { public int unlock_rep, regular_rebate_basis_points; public string price_cents; }
[Serializable] public class TicketCollectionRules { public int settlements_per_family_stamp; }
[Serializable] public class TicketProgressionRules
{
    public int rep_per_settled_ticket, perk_unlock_rep, regular_rebate_basis_points, collector_rep_per_settled_ticket;
    public TicketJobRules recovery_job;
    public TicketClubRules counter_club;
    public TicketCollectionRules collection;
}

[Serializable]
public class TicketCatalog
{
    public string balance_version;
    public int outcome_weight_total;
    public TicketPurchaseRules purchase;
    public TicketProgressionRules progression;
    public TicketDef[] tickets;
    static TicketCatalog loaded;

    public static TicketCatalog Load()
    {
        if (loaded == null)
        {
            var asset = Resources.Load<TextAsset>("Tickets/ticket-catalog");
            if (asset == null) throw new InvalidOperationException("The scratch-ticket catalog is missing.");
            var catalog = JsonUtility.FromJson<TicketCatalog>(asset.text);
            catalog.Validate();
            loaded = catalog;
        }
        return loaded;
    }

    public TicketDef Get(string id) => tickets.First(t => t.id == id);

    public void Validate()
    {
        if (tickets == null || tickets.Length != 4 || outcome_weight_total <= 0 || purchase == null || progression == null)
            throw new InvalidOperationException("Incomplete ticket catalog.");
        if (tickets.Select(t => t.id).Distinct().Count() != tickets.Length || purchase.inventory_capacity != 5)
            throw new InvalidOperationException("Invalid ticket identities or pocket capacity.");
        foreach (var def in tickets)
        {
            if (def.Price <= 0 || def.outcomes == null || def.outcomes.Any(o => o.weight <= 0 || long.Parse(o.payout_cents, CultureInfo.InvariantCulture) < 0)
                || def.outcomes.Sum(o => o.weight) != outcome_weight_total)
                throw new InvalidOperationException("Invalid payout table: " + def.id);
            foreach (var outcome in def.outcomes)
            {
                long payout = long.Parse(outcome.payout_cents, CultureInfo.InvariantCulture);
                var ticket = TicketGenerator.Build(def, payout, new System.Random(17));
                if (payout > def.MaxPayout || ticket.fields.Length != def.field_ids.Length || TicketGenerator.Evaluate(ticket) != payout)
                    throw new InvalidOperationException("Unreachable payout: " + def.id);
            }
        }
    }
}

/// <summary>One bought ticket. Fields lists what each foil region hides, in region order, plus the committed payout.</summary>
[Serializable] public class Ticket
{
    [NonSerialized] public TicketDef def;
    public string id, definitionId, purchaseRequestId, rulesVersion, perkSnapshot;
    public long price, payout, rebate;
    public int repAward;
    public bool settled;
    public string[] fields;
    public bool[] highlight;
    public string summary;
    public bool[] revealed;
    [NonSerialized] public byte[] scratchMask; // Fine strokes survive pocketing; durable region flags survive reload.
    public bool Ready => revealed != null && revealed.Length == fields.Length && Array.TrueForAll(revealed, v => v);
    public long Total => payout + rebate;
}

public static class TicketGenerator
{
    static readonly string[] Symbols = { "COIN", "BOLT", "STAR", "BELL" };
    static readonly long[] OopsPrizes = { 100, 200, 300, 500, 1000, 2000 };
    static readonly long[] TeethTable = { 0, 0, 0, 200, 400, 800, 2000, 5000, 10000 };
    static readonly long[] MaybePrizes = { 500, 1000, 2500, 10000, 25000 };

    // Four cash leaves and one multiplier for each published Luck-ish total, in dollars
    static readonly Dictionary<long, (int[] leaves, int mult)[]> LuckTemplates = new Dictionary<long, (int[], int)[]>
    {
        { 0, new[] { (new[] { 0, 0, 0, 0 }, 1), (new[] { 0, 0, 0, 0 }, 2), (new[] { 0, 0, 0, 0 }, 5) } },
        { 1000, new[] { (new[] { 10, 0, 0, 0 }, 1), (new[] { 5, 5, 0, 0 }, 1), (new[] { 5, 0, 0, 0 }, 2), (new[] { 1, 1, 0, 0 }, 5), (new[] { 2, 0, 0, 0 }, 5) } },
        { 2000, new[] { (new[] { 20, 0, 0, 0 }, 1), (new[] { 10, 10, 0, 0 }, 1), (new[] { 10, 0, 0, 0 }, 2), (new[] { 5, 5, 0, 0 }, 2), (new[] { 2, 2, 0, 0 }, 5) } },
        { 5000, new[] { (new[] { 50, 0, 0, 0 }, 1), (new[] { 25, 25, 0, 0 }, 1), (new[] { 25, 0, 0, 0 }, 2), (new[] { 10, 0, 0, 0 }, 5), (new[] { 5, 0, 5, 0 }, 5) } },
        { 10000, new[] { (new[] { 100, 0, 0, 0 }, 1), (new[] { 50, 50, 0, 0 }, 1), (new[] { 50, 0, 0, 0 }, 2), (new[] { 20, 0, 0, 0 }, 5), (new[] { 10, 10, 0, 0 }, 5) } },
        { 25000, new[] { (new[] { 250, 0, 0, 0 }, 1), (new[] { 100, 25, 0, 0 }, 2), (new[] { 50, 0, 0, 0 }, 5), (new[] { 25, 25, 0, 0 }, 5) } },
        { 100000, new[] { (new[] { 200, 0, 0, 0 }, 5), (new[] { 100, 100, 0, 0 }, 5), (new[] { 250, 250, 0, 0 }, 2) } },
    };

    public static string Money(long cents) => "$" + (cents / 100m).ToString(cents % 100 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);

    // Ticket fields always use the same dollar notation, regardless of the player's locale.
    public static long ParseMoney(string text)
    {
        decimal dollars = decimal.Parse(text.TrimStart('$'), NumberStyles.Number, CultureInfo.InvariantCulture);
        return (long)(dollars * 100);
    }

    public static Ticket Create(TicketDef def, System.Random rng)
    {
        int roll = rng.Next(TicketCatalog.Load().outcome_weight_total), acc = 0;
        long payout = 0;
        foreach (var o in def.outcomes)
        {
            acc += o.weight;
            if (roll < acc) { payout = long.Parse(o.payout_cents); break; }
        }
        return Build(def, payout, rng);
    }

    public static Ticket Build(TicketDef def, long payout, System.Random rng)
    {
        var t = new Ticket { id = Guid.NewGuid().ToString("N"), definitionId = def.id, def = def, price = def.Price, payout = payout };
        switch (def.mechanic)
        {
            case "two_matching_pairs": DoubleOops(t, rng); break;
            case "count_gold_teeth": GoldTeeth(t, rng); break;
            case "match_target_number": BigMaybe(t, rng); break;
            case "sum_times_multiplier": LuckIsh(t, rng); break;
            default: throw new InvalidOperationException("Unknown ticket mechanic: " + def.mechanic);
        }
        t.revealed = new bool[t.fields.Length];
        return t;
    }

    static void Shuffle<T>(IList<T> a, System.Random rng)
    {
        for (int i = a.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (a[i], a[j]) = (a[j], a[i]);
        }
    }

    static void DoubleOops(Ticket t, System.Random rng)
    {
        var splits = new Dictionary<long, long[][]>
        {
            { 0, new[] { new long[0] } },
            { 100, new[] { new long[] { 100 } } },
            { 200, new[] { new long[] { 200 }, new long[] { 100, 100 } } },
            { 500, new[] { new long[] { 500 }, new long[] { 200, 300 } } },
            { 2000, new[] { new long[] { 2000 }, new long[] { 1000, 1000 } } },
        };
        var choice = splits[t.payout][rng.Next(splits[t.payout].Length)];
        var wins = new List<long>(choice);
        while (wins.Count < 2) wins.Add(0);
        Shuffle(wins, rng);
        t.fields = new string[6];
        t.highlight = new bool[6];
        for (int row = 0; row < 2; row++)
        {
            int a = rng.Next(4), b = a;
            if (wins[row] == 0) { while (b == a) b = rng.Next(4); }
            long shown = wins[row] > 0 ? wins[row] : OopsPrizes[rng.Next(OopsPrizes.Length)];
            t.fields[row * 3] = Symbols[a];
            t.fields[row * 3 + 1] = Symbols[b];
            t.fields[row * 3 + 2] = Money(shown);
            if (wins[row] > 0) t.highlight[row * 3] = t.highlight[row * 3 + 1] = t.highlight[row * 3 + 2] = true;
        }
        int winning = wins.Count(w => w > 0);
        t.summary = winning == 0 ? "No matching row." : winning == 1 ? "One matching row." : "Both rows match.";
    }

    static void GoldTeeth(Ticket t, System.Random rng)
    {
        int gold = t.payout == 0 ? rng.Next(3) : Array.IndexOf(TeethTable, t.payout);
        var teeth = new List<bool>();
        for (int i = 0; i < 8; i++) teeth.Add(i < gold);
        Shuffle(teeth, rng);
        t.fields = teeth.Select(g => g ? "GOLD" : "GAP").ToArray();
        t.highlight = teeth.ToArray();
        t.summary = $"{gold} of 8 gold teeth.";
    }

    static void BigMaybe(Ticket t, System.Random rng)
    {
        int target = rng.Next(1, 31);
        var pool = Enumerable.Range(1, 30).Where(n => n != target).ToList();
        Shuffle(pool, rng);
        var numbers = pool.Take(6).ToArray();
        var prizes = new long[6];
        for (int i = 0; i < 6; i++) prizes[i] = MaybePrizes[rng.Next(MaybePrizes.Length)];
        int hit = -1;
        if (t.payout > 0)
        {
            hit = rng.Next(6);
            numbers[hit] = target;
            prizes[hit] = t.payout;
        }
        t.fields = new string[7];
        t.highlight = new bool[7];
        t.fields[0] = target.ToString("00");
        t.highlight[0] = hit >= 0;
        for (int i = 0; i < 6; i++)
        {
            t.fields[i + 1] = numbers[i].ToString("00") + "\n" + Money(prizes[i]);
            t.highlight[i + 1] = i == hit;
        }
        t.summary = hit >= 0 ? $"{target:00} matched." : $"No {target:00} in your numbers.";
    }

    static void LuckIsh(Ticket t, System.Random rng)
    {
        var options = LuckTemplates[t.payout];
        var (leaves, mult) = options[rng.Next(options.Length)];
        var shuffled = new List<int>(leaves);
        Shuffle(shuffled, rng);
        t.fields = new string[5];
        t.highlight = new bool[5];
        for (int i = 0; i < 4; i++)
        {
            t.fields[i] = "$" + shuffled[i];
            t.highlight[i] = t.payout > 0 && shuffled[i] > 0;
        }
        t.fields[4] = "x" + mult;
        t.highlight[4] = t.payout > 0;
        t.summary = $"${shuffled.Sum()} x {mult}.";
    }

    /// <summary>Reads a layout the way a player would. Used by the checks to prove every layout pays what was committed.</summary>
    public static long Evaluate(Ticket t)
    {
        switch (t.def.mechanic)
        {
            case "two_matching_pairs":
                long sum = 0;
                for (int row = 0; row < 2; row++)
                {
                    int firstSymbol = row * 3;
                    if (t.fields[firstSymbol] == t.fields[firstSymbol + 1])
                        sum += ParseMoney(t.fields[firstSymbol + 2]);
                }
                return sum;
            case "count_gold_teeth":
                return TeethTable[t.fields.Count(f => f == "GOLD")];
            case "match_target_number":
                for (int i = 1; i < 7; i++)
                {
                    var numberAndPrize = t.fields[i].Split('\n');
                    if (numberAndPrize[0] == t.fields[0]) return ParseMoney(numberAndPrize[1]);
                }
                return 0;
            case "sum_times_multiplier":
                return t.fields.Take(4).Sum(ParseMoney) * int.Parse(t.fields[4].Substring(1));
            default: throw new InvalidOperationException("Unknown ticket mechanic: " + t.def.mechanic);
        }
    }

    /// <summary>Generates many tickets of each type. Returns the average payout and any layout that failed to pay its committed value.</summary>
    public static string Verify(int perType)
    {
        var rng = new System.Random(12345);
        var report = new List<string>();
        foreach (var def in TicketCatalog.Load().tickets)
        {
            long total = 0;
            int bad = 0;
            for (int i = 0; i < perType; i++)
            {
                var t = Create(def, rng);
                total += t.payout;
                if (Evaluate(t) != t.payout) bad++;
            }
            double expected = def.outcomes.Sum(o => double.Parse(o.payout_cents) * o.weight) / TicketCatalog.Load().outcome_weight_total / 100.0;
            report.Add($"{def.name}: avg ${total / 100.0 / perType:F3}, expected ${expected:F3}, wrong layouts {bad}");
        }
        return string.Join("\n", report);
    }
}

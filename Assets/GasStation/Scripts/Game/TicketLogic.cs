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
    public int slot;
    public bool beta;
    public int shop_page;
    public string[] field_ids;
    public TicketOutcome[] outcomes;
    public long Price => long.Parse(price_cents, CultureInfo.InvariantCulture);
    public long MaxPayout => long.Parse(max_base_payout_cents, CultureInfo.InvariantCulture);
}

[Serializable] public class TicketPurchaseRules { public string starter_cash_cents; public int inventory_capacity; }
[Serializable] public class TicketJobRules { public string payout_cents; public int target_seconds; }
[Serializable] public class TicketCollectionRules { public int settlements_per_family_stamp; }
[Serializable] public class TicketProgressionRules
{
    public TicketJobRules recovery_job;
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
        if (tickets == null || tickets.Count(t => !t.beta) != 4 || outcome_weight_total <= 0 || purchase == null || progression == null)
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
    public string id, definitionId, purchaseRequestId, rulesVersion;
    public long price, payout;
    public long rebate;      // Only tickets bought before perks were removed have one.
    public bool settled;
    public string[] fields;
    public string[] printed;   // Uncovered text unique to this ticket, such as Word Problem's six words.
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
            case "wheel_bets": SpinTheBlock(t, rng); break;
            case "stash_and_numbers": StashHouse(t, rng); break;
            case "crossword": CrossTown(t, rng); break;
            case "spins_and_nitro": RedlineSevens(t, rng); break;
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

    // ---- Spin the Block: where the wheel landed, then six bets that either fit it or don't.
    static readonly int[] RedNumbers = { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };
    static readonly Dictionary<long, int[][]> WheelWinners = new Dictionary<long, int[][]>
    {
        { 0, new[] { new int[0] } }, { 500, new[] { new[] { 5 } } }, { 1000, new[] { new[] { 10 }, new[] { 5, 5 } } },
        { 2500, new[] { new[] { 25 }, new[] { 10, 10, 5 } } }, { 5000, new[] { new[] { 50 }, new[] { 25, 25 } } },
        { 10000, new[] { new[] { 100 }, new[] { 50, 25, 25 } } }, { 50000, new[] { new[] { 500 } } },
    };
    static readonly int[] WheelDecoys = { 5, 10, 25, 50, 100 };

    static bool BetFits(string bet, int number)
    {
        bool red = Array.IndexOf(RedNumbers, number) >= 0;
        switch (bet)
        {
            case "RED": return red;
            case "BLACK": return !red;
            case "ODD": return number % 2 == 1;
            case "EVEN": return number % 2 == 0;
            case "LOW": return number <= 18;
            case "HIGH": return number > 18;
            default: return int.Parse(bet) == number;
        }
    }

    static void SpinTheBlock(Ticket t, System.Random rng)
    {
        var options = WheelWinners[t.payout];
        var winners = options[rng.Next(options.Length)];
        int number = rng.Next(1, 37);
        var named = new[] { "RED", "BLACK", "ODD", "EVEN", "LOW", "HIGH" };
        var fits = new List<string> { number.ToString() };
        fits.AddRange(named.Where(b => BetFits(b, number)));
        var misses = named.Where(b => !BetFits(b, number)).ToList();
        var order = new List<int> { 1, 2, 3, 4, 5, 6 };
        Shuffle(order, rng);
        t.fields = new string[7];
        t.highlight = new bool[7];
        t.fields[0] = number + "\n" + (Array.IndexOf(RedNumbers, number) >= 0 ? "RED" : "BLACK");
        for (int i = 0; i < 6; i++)
        {
            bool wins = i < winners.Length;
            string bet;
            if (wins) bet = fits[rng.Next(fits.Count)];
            else if (rng.Next(3) == 0)
            {
                int other;
                do { other = rng.Next(1, 37); } while (other == number);
                bet = other.ToString();
            }
            else bet = misses[rng.Next(misses.Count)];
            t.fields[order[i]] = bet + "\n$" + (wins ? winners[i] : WheelDecoys[rng.Next(WheelDecoys.Length)]);
            t.highlight[order[i]] = wins;
        }
        t.highlight[0] = winners.Length > 0;
        t.summary = winners.Length == 0 ? "No bet fit the wheel." : winners.Length == 1 ? "One bet fit the wheel." : $"{winners.Length} bets fit the wheel.";
    }

    // ---- Stash House: cash boxes, winning numbers, and KEY and ALL instant wins.
    static readonly Dictionary<long, (int[] match, int[] keys, bool all, int stash)[]> StashTemplates = new Dictionary<long, (int[], int[], bool, int)[]>
    {
        { 0, new[] { (new int[0], new int[0], false, 0) } },
        { 1000, new[] { (new[] { 10 }, new int[0], false, 0), (new int[0], new[] { 10 }, false, 0) } },
        { 2000, new[] { (new[] { 10, 10 }, new int[0], false, 0), (new int[0], new[] { 20 }, false, 0) } },
        { 5000, new[] { (new int[0], new int[0], false, 2), (new[] { 50 }, new int[0], false, 0), (new[] { 25 }, new int[0], false, 1) } },
        { 10000, new[] { (new[] { 50, 50 }, new int[0], false, 0), (new int[0], new[] { 100 }, false, 0), (new[] { 50 }, new int[0], false, 2) } },
        { 50000, new[] { (new int[0], new int[0], true, 0), (new int[0], new[] { 500 }, false, 0) } },
        { 250000, new[] { (new int[0], new[] { 2500 }, false, 0) } },
    };
    static readonly int[] AllPrizes = { 100, 100, 50, 50, 50, 50, 25, 25, 20, 10, 10, 10 };    // adds up to $500
    static readonly int[] StashDecoys = { 5, 10, 20, 50, 100 };
    const int StashBoxes = 3, StashWinning = 5, StashCells = 12;
    const string StashCash = "$25", StashEmpty = "EMPTY";

    static void StashHouse(Ticket t, System.Random rng)
    {
        var options = StashTemplates[t.payout];
        var (match, keys, all, stash) = options[rng.Next(options.Length)];
        var pool = Enumerable.Range(1, 40).ToList();
        Shuffle(pool, rng);
        var winning = pool.Take(StashWinning).ToArray();
        var others = pool.Skip(StashWinning).ToArray();
        t.fields = new string[StashBoxes + StashWinning + StashCells];
        t.highlight = new bool[t.fields.Length];
        var boxes = new List<int> { 0, 1, 2 };
        Shuffle(boxes, rng);
        for (int i = 0; i < StashBoxes; i++) { t.fields[boxes[i]] = i < stash ? StashCash : StashEmpty; t.highlight[boxes[i]] = i < stash; }
        for (int i = 0; i < StashWinning; i++) t.fields[StashBoxes + i] = winning[i].ToString("00");
        var order = new List<int>(Enumerable.Range(0, StashCells));
        Shuffle(order, rng);
        var allPrizes = new List<int>(AllPrizes);
        Shuffle(allPrizes, rng);
        for (int i = 0; i < StashCells; i++)
        {
            int cell = StashBoxes + StashWinning + order[i];
            string number = others[rng.Next(others.Length)].ToString("00");
            int prize = all ? allPrizes[i] : StashDecoys[rng.Next(StashDecoys.Length)];
            bool wins = all;
            if (all && i == 0) number = "ALL";
            else if (i < match.Length) { number = winning[rng.Next(StashWinning)].ToString("00"); prize = match[i]; wins = true; }
            else if (i < match.Length + keys.Length) { number = "KEY"; prize = keys[i - match.Length]; wins = true; }
            t.fields[cell] = number + "\n" + Money(prize * 100L);
            t.highlight[cell] = wins;
        }
        t.summary = all ? "ALL: every prize on the ticket." : t.payout == 0 ? "Nothing in the stash." : $"Won {Money(t.payout)}.";
    }

    // ---- Cross Town: six crossing words printed on the card, filled by sixteen hidden letters.
    static readonly string[] CrossWords = { "CASH", "BANK", "RENT", "LOAN", "CARD", "BILL", "GOLD", "COIN", "DEAL", "SAFE", "WAGE", "TIPS", "BOSS", "WORK", "SHOP", "CARS", "ROCK", "MARS", "LUCK", "BETS", "RICH", "SELL", "SAVE", "DEBT", "FUEL", "TANK", "PUMP", "SODA" };
    static readonly long[] CrossTiers = { 0, 0, 300, 500, 1500, 10000, 100000 };
    public const int CrossRows = 9, CrossColumns = 11, CrossWordCount = 6, CrossLetters = 16;

    static char[,] PlaceCrossWords(string[] words, System.Random rng)
    {
        var grid = new char[CrossRows, CrossColumns];
        var first = words[0];
        int startRow = CrossRows / 2, startColumn = rng.Next(CrossColumns - first.Length + 1);
        for (int i = 0; i < first.Length; i++) grid[startRow, startColumn + i] = first[i];
        for (int w = 1; w < words.Length; w++)
        {
            var word = words[w];
            var spots = new List<(int row, int column, bool across)>();
            for (int r = 0; r < CrossRows; r++)
                for (int c = 0; c < CrossColumns; c++)
                    for (int at = 0; at < word.Length; at++)
                    {
                        if (grid[r, c] != word[at]) continue;
                        if (FitsAt(grid, word, r - at, c, false)) spots.Add((r - at, c, false));
                        if (FitsAt(grid, word, r, c - at, true)) spots.Add((r, c - at, true));
                    }
            if (spots.Count == 0) return null;
            var (row, column, across) = spots[rng.Next(spots.Count)];
            for (int i = 0; i < word.Length; i++) grid[row + (across ? 0 : i), column + (across ? i : 0)] = word[i];
        }
        return grid;
    }

    // A word must cross at a matching letter, and may not sit against another word along its length or at its ends.
    static bool FitsAt(char[,] grid, string word, int row, int column, bool across)
    {
        int dr = across ? 0 : 1, dc = across ? 1 : 0;
        int endRow = row + dr * (word.Length - 1), endColumn = column + dc * (word.Length - 1);
        if (row < 0 || column < 0 || endRow >= CrossRows || endColumn >= CrossColumns) return false;
        char Cell(int r, int c) => r < 0 || c < 0 || r >= CrossRows || c >= CrossColumns ? '\0' : grid[r, c];
        if (Cell(row - dr, column - dc) != '\0' || Cell(endRow + dr, endColumn + dc) != '\0') return false;
        for (int i = 0; i < word.Length; i++)
        {
            int r = row + dr * i, c = column + dc * i;
            char here = Cell(r, c);
            if (here == word[i]) continue;
            if (here != '\0') return false;
            if (Cell(r + dc, c + dr) != '\0' || Cell(r - dc, c - dr) != '\0') return false;
        }
        return true;
    }

    static bool WordDone(string word, string[] letters) => word.All(c => Array.IndexOf(letters, c.ToString()) >= 0);

    static void CrossTown(Ticket t, System.Random rng)
    {
        int goal = t.payout == 0 ? rng.Next(2) : Array.IndexOf(CrossTiers, t.payout);
        for (int attempt = 0; attempt < 40000; attempt++)
        {
            var bank = new List<string>(CrossWords);
            Shuffle(bank, rng);
            var words = bank.Take(CrossWordCount).ToArray();
            var grid = PlaceCrossWords(words, rng);
            if (grid == null) continue;
            var letters = new HashSet<string>(words.Take(goal).SelectMany(w => w.Select(c => c.ToString())));
            if (letters.Count > CrossLetters) continue;
            while (letters.Count < CrossLetters) letters.Add(((char)('A' + rng.Next(26))).ToString());
            var fields = new List<string>(letters);
            Shuffle(fields, rng);
            t.fields = fields.ToArray();
            if (words.Count(w => WordDone(w, t.fields)) != goal) continue;
            var printed = new List<string>(words);
            for (int r = 0; r < CrossRows; r++)
            {
                var row = new char[CrossColumns];
                for (int c = 0; c < CrossColumns; c++) row[c] = grid[r, c] == '\0' ? '.' : grid[r, c];
                printed.Add(new string(row));
            }
            t.printed = printed.ToArray();
            var finished = words.Where(w => WordDone(w, t.fields)).ToArray();
            t.highlight = t.fields.Select(f => finished.Any(w => w.Contains(f))).ToArray();
            t.summary = goal == 1 ? "1 word finished." : $"{goal} words finished.";
            return;
        }
        throw new InvalidOperationException("No Cross Town layout for " + t.payout);
    }

    // ---- Redline 7s: rows of spins and a Nitro game that doubles the whole ticket.
    // Row prizes in dollars; a negative prize is a row of 7s, which pays double. Then whether Nitro hits.
    static readonly Dictionary<long, (int[] rows, bool nitro)[]> RedlineTemplates = new Dictionary<long, (int[], bool)[]>
    {
        { 0, new[] { (new int[0], false), (new int[0], true) } },
        { 2000, new[] { (new[] { 20 }, false), (new[] { 10, 10 }, false), (new[] { 10 }, true), (new[] { 5, 5 }, true) } },
        { 4000, new[] { (new[] { 20, 20 }, false), (new[] { -20 }, false), (new[] { 20 }, true), (new[] { 10, 10 }, true) } },
        { 10000, new[] { (new[] { 100 }, false), (new[] { 50 }, true), (new[] { -50 }, false) } },
        { 20000, new[] { (new[] { 100 }, true), (new[] { 100, 100 }, false), (new[] { -100 }, false) } },
        { 50000, new[] { (new[] { 500 }, false), (new[] { -250 }, false), (new[] { 250 }, true) } },
        { 400000, new[] { (new[] { -500, -500 }, true) } },
    };
    static readonly int[] RedlineDecoys = { 5, 10, 20, 50, 100, 250, 500 };
    const string Seven = "7", Nitro = "BOLT";
    const int RedlineRows = 5, RedlineNitro = 20;

    static void RedlineSevens(Ticket t, System.Random rng)
    {
        var options = RedlineTemplates[t.payout];
        var (rows, nitro) = options[rng.Next(options.Length)];
        var order = new List<int>(Enumerable.Range(0, RedlineRows));
        Shuffle(order, rng);
        var faces = new[] { "COIN", "BELL", "STAR", "BOLT", Seven };
        t.fields = new string[RedlineNitro + 3];
        t.highlight = new bool[t.fields.Length];
        for (int i = 0; i < RedlineRows; i++)
        {
            int row = order[i] * 4;
            if (i < rows.Length)
            {
                string symbol = rows[i] < 0 ? Seven : Symbols[rng.Next(Symbols.Length)];
                t.fields[row] = t.fields[row + 1] = t.fields[row + 2] = symbol;
                t.fields[row + 3] = "$" + Math.Abs(rows[i]);
                t.highlight[row] = t.highlight[row + 1] = t.highlight[row + 2] = t.highlight[row + 3] = true;
                continue;
            }
            do { for (int r = 0; r < 3; r++) t.fields[row + r] = faces[rng.Next(faces.Length)]; }
            while (t.fields[row] == t.fields[row + 1] && t.fields[row + 1] == t.fields[row + 2]);
            t.fields[row + 3] = "$" + RedlineDecoys[rng.Next(RedlineDecoys.Length)];
        }
        string[] trio;
        if (nitro) trio = new[] { Nitro, Nitro, Nitro };
        else
        {
            do { trio = new[] { faces[rng.Next(4)], faces[rng.Next(4)], faces[rng.Next(4)] }; }
            while (trio.All(s => s == Nitro));
        }
        for (int i = 0; i < 3; i++) { t.fields[RedlineNitro + i] = trio[i]; t.highlight[RedlineNitro + i] = nitro; }
        t.summary = (rows.Length == 0 ? "No winning spin." : rows.Length == 1 ? "1 winning spin." : $"{rows.Length} winning spins.") + (nitro ? " Nitro!" : "");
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
            case "wheel_bets":
                int landed = int.Parse(t.fields[0].Split('\n')[0]);
                return t.fields.Skip(1).Select(f => f.Split('\n')).Where(b => BetFits(b[0], landed)).Sum(b => ParseMoney(b[1]));
            case "stash_and_numbers":
                long stash = t.fields.Take(StashBoxes).Count(f => f == StashCash) * ParseMoney(StashCash);
                var targets = t.fields.Skip(StashBoxes).Take(StashWinning).ToArray();
                var cells = t.fields.Skip(StashBoxes + StashWinning).Select(f => f.Split('\n')).ToArray();
                return stash + (cells.Any(c => c[0] == "ALL") ? cells.Sum(c => ParseMoney(c[1]))
                    : cells.Where(c => c[0] == "KEY" || Array.IndexOf(targets, c[0]) >= 0).Sum(c => ParseMoney(c[1])));
            case "crossword":
                return CrossTiers[t.printed.Take(CrossWordCount).Count(w => WordDone(w, t.fields))];
            case "spins_and_nitro":
                long spun = 0;
                for (int row = 0; row < RedlineNitro; row += 4)
                    if (t.fields[row] == t.fields[row + 1] && t.fields[row + 1] == t.fields[row + 2])
                        spun += ParseMoney(t.fields[row + 3]) * (t.fields[row] == Seven ? 2 : 1);
                return spun * (t.fields.Skip(RedlineNitro).All(f => f == Nitro) ? 2 : 1);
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

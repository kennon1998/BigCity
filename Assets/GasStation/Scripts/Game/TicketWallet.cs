using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

[Serializable] public class TicketSave
{
    public int version = 1;
    public long money, savings;
    public int jobTripsLeft;
    public bool jobCarrying;
    public string jobBoxId, jobProduct;
    public int jobUnits;
    public List<StockedSection> stockedSections = new List<StockedSection>();
    public int jobWageVersion, jobBoxesStocked;
    public long jobShiftEarnings;
    public int paperRoutes;
    public FibSave fib = new FibSave();
    public List<Ticket> tickets = new List<Ticket>();
}

public interface ITicketStore
{
    string Read();
    void Write(string json);
}

/// <summary>Write the complete wallet and ticket ledger together, then atomically replace the last save.</summary>
public sealed class TicketFileStore : ITicketStore
{
    readonly string path;
    public TicketFileStore(string path) { this.path = path; }
    public string Read() => File.Exists(path) ? File.ReadAllText(path) : null;
    public void Write(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string pending = path + ".tmp";
        using (var stream = new FileStream(pending, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(json);
            stream.Write(bytes, 0, bytes.Length);
            stream.Flush(true);
        }
        if (File.Exists(path)) File.Replace(pending, path, path + ".bak");
        else File.Move(pending, path);
    }
}

/// <summary>Local game authority. Every successful action saves before returning; failed writes roll back.
/// Records retain their committed layouts and settlement flags. No multiplayer transport is assumed.</summary>
public sealed class TicketWallet
{
    public const int JobTrips = 2, BoxUnits = 6;
    public TicketSave State { get; private set; }
    public readonly TicketCatalog Catalog;
    readonly ITicketStore store;
    readonly System.Random random;

    public TicketWallet(TicketCatalog catalog, ITicketStore store, System.Random random = null)
    {
        Catalog = catalog;
        this.store = store;
        this.random = random ?? new TicketRandom();
        string saved = store.Read();
        if (saved == null)
        {
            State = new TicketSave { money = long.Parse(catalog.purchase.starter_cash_cents, CultureInfo.InvariantCulture) };
            store.Write(JsonUtility.ToJson(State));
        }
        else
        {
            State = JsonUtility.FromJson<TicketSave>(saved);
            BindAndValidate();
        }
    }

    public Ticket[] Pocket => State.tickets.Where(t => !t.settled).ToArray();
    public int Settlements(string id) => State.tickets.Count(t => t.settled && t.definitionId == id);
    public bool HasPlaque => Catalog.tickets.Where(t => !t.beta).All(t => Settlements(t.id) >= Catalog.progression.collection.settlements_per_family_stamp);
    public Ticket Find(string id) => State.tickets.Find(t => t.id == id);
    public bool ClockedIn => State.jobTripsLeft > 0;
    public long JobBoxPay => 100; // Every completed box pays exactly $1.

    void BindAndValidate()
    {
        if (State == null || State.version != 1 || State.money < 0 || State.savings < 0 || State.tickets == null)
            throw new InvalidDataException("The ticket save could not be read. The existing save has been preserved.");
        if (State.tickets.Select(t => t.id).Distinct().Count() != State.tickets.Count || State.jobTripsLeft < 0 || State.jobTripsLeft > JobTrips
            || State.jobWageVersion < 0 || State.jobWageVersion > 1 || State.jobBoxesStocked < 0 || State.jobShiftEarnings < 0
            || (State.jobCarrying && !ClockedIn))
            throw new InvalidDataException("The ticket ledger is invalid.");
        // Saves from before the store planogram name shelf spots that no longer exist. Those shelves restart at their normal stock.
        if (State.stockedSections == null) State.stockedSections = new List<StockedSection>();
        State.stockedSections.RemoveAll(s => s == null || StockingLayout.ProductFor(s.id) == null);
        if (State.stockedSections.Select(s => s.id).Distinct().Count() != State.stockedSections.Count)
            throw new InvalidDataException("Invalid stocked sections.");
        foreach (var s in State.stockedSections) s.units = Mathf.Clamp(s.units, 0, StockingLayout.Capacity(s.id));
        // An older carried box counts as one item: it still pays once it's placed.
        if (State.jobCarrying && (string.IsNullOrEmpty(State.jobBoxId) || !StockingLayout.Products.Contains(State.jobProduct) || State.jobUnits <= 0))
        { State.jobBoxId = Guid.NewGuid().ToString("N"); State.jobProduct = NextProduct; State.jobUnits = 1; }
        // Retired ticket types can't be played any more: refund the ones not yet finished.
        foreach (var gone in State.tickets.Where(t => !Catalog.tickets.Any(d => d.id == t.definitionId)).ToArray())
        {
            if (!gone.settled) State.money = checked(State.money + gone.price);
            State.tickets.Remove(gone);
        }
        foreach (var t in State.tickets)
        {
            t.def = Catalog.Get(t.definitionId);
            if (t.rulesVersion != Catalog.balance_version || t.fields == null || t.revealed == null || t.highlight == null
                || t.fields.Length != t.def.field_ids.Length || t.revealed.Length != t.fields.Length || t.highlight.Length != t.fields.Length
                || t.price < 0 || t.rebate < 0 || TicketGenerator.Evaluate(t) != t.payout || (t.settled && !t.Ready))
                throw new InvalidDataException("The saved ticket is incompatible or damaged: " + t.id);
        }
        if (Pocket.Length > Catalog.purchase.inventory_capacity) throw new InvalidDataException("The saved pockets are invalid.");
    }

    bool Commit(Action action, out string error)
    {
        string before = JsonUtility.ToJson(State);
        try
        {
            action();
            store.Write(JsonUtility.ToJson(State));
            error = null;
            return true;
        }
        catch (Exception ex)
        {
            State = JsonUtility.FromJson<TicketSave>(before);
            BindAndValidate();
            error = "Couldn't save progress. No transaction was applied. " + ex.Message;
            return false;
        }
    }

    public bool Purchase(string typeId, string requestId, bool atCounter, out Ticket ticket, out string error)
    {
        ticket = null;
        error = null;
        if (string.IsNullOrWhiteSpace(requestId)) { error = "Missing purchase reference."; return false; }
        var previous = State.tickets.Find(t => t.purchaseRequestId == requestId);
        if (previous != null)
        {
            if (previous.definitionId != typeId) { error = "Purchase reference belongs to a different ticket."; return false; }
            ticket = previous;
            return true;
        }
        var def = Catalog.tickets.FirstOrDefault(t => t.id == typeId);
        if (def == null) { error = "Unknown ticket."; return false; }
        if (!atCounter) { error = "Buy tickets at the counter."; return false; }
        if (Pocket.Length >= Catalog.purchase.inventory_capacity) { error = "Your pockets are full. Finish a ticket first."; return false; }
        if (State.money < def.Price) { error = "Not enough spending cash. The stocking job is always free."; return false; }

        var issued = TicketGenerator.Create(def, random);
        if (TicketGenerator.Evaluate(issued) != issued.payout) { error = "The ticket result failed validation."; return false; }
        issued.purchaseRequestId = requestId;
        issued.rulesVersion = Catalog.balance_version;
        if (!Commit(() =>
        {
            State.money -= issued.price;
            State.tickets.Add(issued);
        }, out error)) return false;
        ticket = issued;
        return true;
    }

    public bool Reveal(string ticketId, int region, out string error)
    {
        error = null;
        var t = Find(ticketId);
        if (t == null || t.settled || region < 0 || region >= t.revealed.Length) { error = "This ticket cannot be scratched."; return false; }
        if (t.revealed[region]) return true;
        return Commit(() => t.revealed[region] = true, out error);
    }

    public bool RevealAll(string ticketId, out string error)
    {
        error = null;
        var t = Find(ticketId);
        if (t == null || t.settled) { error = "This ticket cannot be scratched."; return false; }
        if (t.Ready) return true;
        return Commit(() => { for (int i = 0; i < t.revealed.Length; i++) t.revealed[i] = true; }, out error);
    }

    public bool Collect(string ticketId, out Ticket receipt, out string error)
    {
        receipt = Find(ticketId);
        error = null;
        if (receipt == null) { error = "This ticket is not in your ledger."; return false; }
        if (receipt.settled) return true;
        if (!receipt.Ready) { error = "Reveal every area before collecting."; return false; }
        var t = receipt;
        return Commit(() =>
        {
            State.money = checked(State.money + t.Total);
            t.settled = true;
            t.scratchMask = null;
        }, out error);
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    public bool AdminSetMoney(long cents, out string error) => Commit(() => State.money = cents, out error);

    public bool AdminClearPockets(out string error) => Commit(() => State.tickets.RemoveAll(t => !t.settled), out error);

    public bool AdminIssueTicket(TicketDef def, long payout, out Ticket ticket, out string error)
    {
        ticket = null;
        if (Pocket.Length >= Catalog.purchase.inventory_capacity) { error = "Your pockets are full."; return false; }
        var issued = TicketGenerator.Build(def, payout, random);
        issued.purchaseRequestId = Guid.NewGuid().ToString("N");
        issued.rulesVersion = Catalog.balance_version;
        if (!Commit(() => State.tickets.Add(issued), out error)) return false;
        ticket = issued;
        return true;
    }
#endif

    public bool MoveSavings(long amount, bool deposit, out string error)
    {
        error = null;
        if (amount <= 0 || (deposit ? State.money : State.savings) < amount) { error = "Not enough cash to move that amount."; return false; }
        return Commit(() =>
        {
            State.money = checked(State.money + (deposit ? -amount : amount));
            State.savings = checked(State.savings + (deposit ? amount : -amount));
        }, out error);
    }

    /// <summary>Restaurant takings and costs. A refund can never take the player below nothing.</summary>
    public bool FibCash(long cents, out string error)
    {
        return Commit(() =>
        {
            State.money = Math.Max(0, checked(State.money + cents));
            if (State.fib == null) State.fib = new FibSave();
            State.fib.earned = checked(State.fib.earned + cents);
        }, out error);
    }

    /// <summary>Saves a change to the restaurant's own records.</summary>
    public bool SaveFib(Action change, out string error)
    {
        return Commit(change, out error);
    }

    /// <summary>Paper round pay lands the moment a paper does. routeDone counts a completed route, which unlocks longer ones.</summary>
    public bool PayPaperRoute(long cents, bool routeDone, out string error)
    {
        return Commit(() =>
        {
            State.money = checked(State.money + cents);
            if (routeDone) State.paperRoutes++;
        }, out error);
    }

    public bool StartJob(out string error)
    {
        error = null;
        if (ClockedIn) return true;
        return Commit(() =>
        {
            State.jobTripsLeft = JobTrips;
            State.jobCarrying = false;
            State.jobBoxId = State.jobProduct = null;
            State.jobUnits = 0;
            State.jobWageVersion = 1;
            State.jobBoxesStocked = 0;
            State.jobShiftEarnings = 0;
        }, out error);
    }

    // A v1 save may have delivered a box under the old end-of-shift payment rules.
    // Settle that work with the next delivery or clock-out, exactly once.
    void PayLegacyWork()
    {
        if (State.jobWageVersion != 0) return;
        int boxes = ClockedIn ? JobTrips - State.jobTripsLeft : 0;
        PayBoxes(boxes);
        State.jobWageVersion = 1;
    }

    void PayBoxes(int boxes)
    {
        long pay = checked(JobBoxPay * boxes);
        State.money = checked(State.money + pay);
        State.jobShiftEarnings = checked(State.jobShiftEarnings + pay);
        State.jobBoxesStocked = checked(State.jobBoxesStocked + boxes);
    }

    public bool ClockOut(out string error)
    {
        error = null;
        if (!ClockedIn) return true;
        return Commit(() =>
        {
            PayLegacyWork();
            State.jobTripsLeft = 0;
            State.jobCarrying = false;
            State.jobBoxId = State.jobProduct = null;
            State.jobUnits = 0;
        }, out error);
    }

    public string NextProduct => StockingLayout.Products[State.jobBoxesStocked % StockingLayout.Products.Length];

    public int UnitsOn(string sectionId) => State.stockedSections.Find(s => s.id == sectionId)?.units ?? StockingLayout.StartingUnits(sectionId);
    public bool HasRoom(string sectionId) => UnitsOn(sectionId) < StockingLayout.Capacity(sectionId);

    void SetUnits(string sectionId, int units)
    {
        var section = State.stockedSections.Find(s => s.id == sectionId);
        if (section == null) { section = new StockedSection { id = sectionId }; State.stockedSections.Add(section); }
        section.units = units;
    }

    public bool PickUpBox(string product, bool atBox, out string error)
    {
        error = null;
        if (!atBox || !ClockedIn || State.jobCarrying || !StockingLayout.Products.Contains(product)) return false;
        return Commit(() =>
        {
            State.jobCarrying = true;
            State.jobBoxId = Guid.NewGuid().ToString("N");
            State.jobProduct = product;
            State.jobUnits = BoxUnits;
        }, out error);
    }

    public bool PutBackBox(bool atBoxes, out string error)
    {
        error = null;
        if (!atBoxes || !ClockedIn || !State.jobCarrying) return false;
        return Commit(() =>
        {
            State.jobCarrying = false;
            State.jobBoxId = State.jobProduct = null;
            State.jobUnits = 0;
        }, out error);
    }

    /// <summary>Puts one item in its spot on the shelf. Emptying the box earns its pay.</summary>
    public bool PlaceUnit(string sectionId, bool atTarget, out string error)
    {
        error = null;
        if (!atTarget || !ClockedIn || !State.jobCarrying || StockingLayout.ProductFor(sectionId) != State.jobProduct || !HasRoom(sectionId)) return false;
        return Commit(() =>
        {
            SetUnits(sectionId, UnitsOn(sectionId) + 1);
            if (--State.jobUnits > 0) return;
            PayLegacyWork();
            PayBoxes(1);
            State.jobCarrying = false;
            State.jobBoxId = State.jobProduct = null;
            if (--State.jobTripsLeft == 0) State.jobTripsLeft = JobTrips;
        }, out error);
    }

    /// <summary>A customer buys something, so shelves keep needing work.</summary>
    public bool SellUnit(out string error)
    {
        error = null;
        var stocked = StockingLayout.Data.sections.Where(s => UnitsOn(s.id) > 0).ToArray();
        if (stocked.Length == 0) return false;
        var sold = stocked[random.Next(stocked.Length)];
        return Commit(() => SetUnits(sold.id, UnitsOn(sold.id) - 1), out error);
    }
}

/// <summary>Unbiased independent draws for issued tickets; deterministic Random remains injectable for checks.</summary>
sealed class TicketRandom : System.Random
{
    static readonly RandomNumberGenerator Source = RandomNumberGenerator.Create();
    readonly byte[] bytes = new byte[4];
    public override int Next(int maxValue)
    {
        if (maxValue < 0) throw new ArgumentOutOfRangeException(nameof(maxValue));
        if (maxValue <= 1) return 0;
        ulong limit = (1UL << 32) / (uint)maxValue * (uint)maxValue;
        uint draw;
        do { Source.GetBytes(bytes); draw = BitConverter.ToUInt32(bytes, 0); } while (draw >= limit);
        return (int)(draw % maxValue);
    }
    public override int Next(int minValue, int maxValue) => minValue + Next(checked(maxValue - minValue));
}

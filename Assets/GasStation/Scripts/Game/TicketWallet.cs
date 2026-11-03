using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

public enum StationPerk { None, Regular, Collector }

[Serializable] public class TicketSave
{
    public int version = 1;
    public long money, savings;
    public int reputation;
    public StationPerk perk;
    public bool counterClub;
    public int jobTripsLeft;
    public bool jobCarrying;
    public int jobWageVersion, jobBoxesStocked;
    public long jobShiftEarnings;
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
/// Records retain their committed layouts, perk snapshots and settlement flags. No multiplayer transport is assumed.</summary>
public sealed class TicketWallet
{
    public const int JobTrips = 2;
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
    public bool HasPlaque => Catalog.tickets.All(t => Settlements(t.id) >= Catalog.progression.collection.settlements_per_family_stamp);
    public Ticket Find(string id) => State.tickets.Find(t => t.id == id);
    public bool ClockedIn => State.jobTripsLeft > 0;
    public long JobBoxPay => long.Parse(Catalog.progression.recovery_job.payout_cents, CultureInfo.InvariantCulture) / JobTrips;

    void BindAndValidate()
    {
        if (State == null || State.version != 1 || State.money < 0 || State.savings < 0 || State.reputation < 0 || State.tickets == null)
            throw new InvalidDataException("The ticket save could not be read. The existing save has been preserved.");
        if (State.tickets.Select(t => t.id).Distinct().Count() != State.tickets.Count || State.jobTripsLeft < 0 || State.jobTripsLeft > JobTrips
            || State.jobWageVersion < 0 || State.jobWageVersion > 1 || State.jobBoxesStocked < 0 || State.jobShiftEarnings < 0
            || (State.jobCarrying && !ClockedIn))
            throw new InvalidDataException("The ticket ledger is invalid.");
        foreach (var t in State.tickets)
        {
            t.def = Catalog.Get(t.definitionId);
            if (t.rulesVersion != Catalog.balance_version || t.fields == null || t.revealed == null || t.highlight == null
                || t.fields.Length != t.def.field_ids.Length || t.revealed.Length != t.fields.Length || t.highlight.Length != t.fields.Length
                || t.price < 0 || t.rebate < 0 || t.repAward < 0 || TicketGenerator.Evaluate(t) != t.payout || (t.settled && !t.Ready))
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
        if (State.reputation < def.unlock_rep) { error = $"{def.name} unlocks at {def.unlock_rep} station reputation."; return false; }
        if (Pocket.Length >= Catalog.purchase.inventory_capacity) { error = "Your pockets are full. Finish a ticket first."; return false; }
        if (State.money < def.Price) { error = "Not enough spending cash. The stocking job is always free."; return false; }

        var issued = TicketGenerator.Create(def, random);
        if (TicketGenerator.Evaluate(issued) != issued.payout) { error = "The ticket result failed validation."; return false; }
        issued.purchaseRequestId = requestId;
        issued.rulesVersion = Catalog.balance_version;
        issued.perkSnapshot = State.perk.ToString();
        int basisPoints = 0;
        if (State.perk == StationPerk.Regular)
        {
            basisPoints = State.counterClub
                ? Catalog.progression.counter_club.regular_rebate_basis_points
                : Catalog.progression.regular_rebate_basis_points;
        }
        issued.rebate = checked(issued.price * basisPoints / 10000);
        issued.repAward = State.perk == StationPerk.Collector ? Catalog.progression.collector_rep_per_settled_ticket : Catalog.progression.rep_per_settled_ticket;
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
            State.reputation = checked(State.reputation + t.repAward);
            t.settled = true;
            t.scratchMask = null;
        }, out error);
    }

    public bool ChoosePerk(StationPerk perk, out string error)
    {
        error = null;
        if (State.reputation < Catalog.progression.perk_unlock_rep) { error = $"Perks unlock at {Catalog.progression.perk_unlock_rep} reputation."; return false; }
        if (perk != StationPerk.Regular && perk != StationPerk.Collector) { error = "Choose Regular or Collector."; return false; }
        if (State.perk == perk) return true;
        return Commit(() => State.perk = perk, out error);
    }

    public bool BuyClub(out string error)
    {
        error = null;
        var club = Catalog.progression.counter_club;
        long cost = long.Parse(club.price_cents, CultureInfo.InvariantCulture);
        if (State.counterClub) return true;
        if (State.reputation < club.unlock_rep || State.money < cost) { error = $"Counter Club needs {club.unlock_rep} reputation and {TicketGenerator.Money(cost)} spending cash."; return false; }
        return Commit(() => { State.money -= cost; State.counterClub = true; }, out error);
    }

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

    public bool StartJob(out string error)
    {
        error = null;
        if (ClockedIn) return true;
        return Commit(() =>
        {
            State.jobTripsLeft = JobTrips;
            State.jobCarrying = false;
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
        }, out error);
    }

    public bool WorkStep(bool atTarget, out bool finished, out string error)
    {
        error = null;
        finished = false;
        if (!atTarget || !ClockedIn) return false;
        if (!State.jobCarrying)
            return Commit(() => State.jobCarrying = true, out error);

        bool completesRound = State.jobTripsLeft == 1;
        bool saved = Commit(() =>
        {
            PayLegacyWork();
            PayBoxes(1);
            State.jobCarrying = false;
            State.jobTripsLeft--;
            if (State.jobTripsLeft == 0)
            {
                State.reputation = checked(State.reputation + Catalog.progression.recovery_job.rep);
                State.jobTripsLeft = JobTrips;
            }
        }, out error);
        // Completing a round awards reputation but leaves the player clocked in.
        finished = saved && completesRound;
        return saved;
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

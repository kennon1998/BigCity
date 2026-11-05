using System;
using System.Collections.Generic;

public enum FibStock { Beef, Bun, Cheese, Lettuce, Tomato, Potato, Syrup }
public enum FibHand { None, RawPatty, CookedPatty, Cheese, Lettuce, Tomato, Potato, Tray }
public enum FibTopping { Patty, Cheese, Lettuce, Tomato }

/// <summary>What the restaurant keeps between shifts. Lives in the player's save.</summary>
[Serializable] public class FibSave
{
    public bool unlocked;
    public int[] stock = new int[0];
    public int cheese, lettuce, tomato, cutFries;       // prepped and ready on the rail
    public int served;
    public long earned;
}

/// <summary>One customer's order.</summary>
public sealed class FibOrder
{
    public int Number, Patties = 1, Drink = -1;
    public bool Cheese, Lettuce, Tomato, Fries, Paid;

    public long Price => FibRules.BurgerPrice + (Patties - 1) * FibRules.ExtraPatty + (Cheese ? FibRules.CheesePrice : 0)
        + (Fries ? FibRules.FriesPrice : 0) + (Drink >= 0 ? FibRules.DrinkPrice : 0);

    public string Burger => (Patties > 1 ? "Double burger" : "Burger") + (Cheese ? ", cheese" : "") + (Lettuce ? ", lettuce" : "") + (Tomato ? ", tomato" : "");
    public string Sides => (Fries ? "Fries" : "") + (Fries && Drink >= 0 ? " + " : "") + (Drink >= 0 ? FibRules.Flavors[Drink] : "");
}

/// <summary>A tray being made up. Toppings are counted, so an extra slice shows as a wrong order.</summary>
public sealed class FibTray
{
    public FibOrder Order;
    public int Patties, Cheese, Lettuce, Tomato, Drink = -1;
    public bool Fries;
    public readonly Stack<FibTopping> Added = new Stack<FibTopping>();

    public bool Matches
        => Patties == Order.Patties && Cheese == (Order.Cheese ? 1 : 0) && Lettuce == (Order.Lettuce ? 1 : 0) && Tomato == (Order.Tomato ? 1 : 0)
           && Fries == Order.Fries && Drink == Order.Drink;

    public bool Empty => Patties + Cheese + Lettuce + Tomato == 0 && !Fries && Drink < 0;
}

/// <summary>Prices, packs and timings in one place, so the restaurant can be balanced without touching the logic.</summary>
public static class FibRules
{
    public const long StartMoney = 100000;      // $1,000 in hand to get the job; it is not taken
    public const long BurgerPrice = 500, ExtraPatty = 150, CheesePrice = 50, FriesPrice = 250, DrinkPrice = 175;
    public const float GrillDone = 12f, GrillBurnt = 26f, FryDone = 9f, FryBurnt = 22f, ChopSeconds = 1.1f, PourSeconds = 2.2f, DeliverySeconds = 15f;
    public const int GrillSlots = 4, Baskets = 2, HandStack = 4, PassSlots = 4, FryBatch = 3;
    public const int CheeseYield = 6, LettuceYield = 6, TomatoYield = 5, PotatoYield = 3;
    public const float QueuePatience = 75f, FoodPatience = 120f;
    public static readonly string[] Flavors = { "Cola", "Orange", "Lemon" };
    public static readonly string[] StockNames = { "Ground beef", "Buns", "Cheese", "Lettuce", "Tomatoes", "Potatoes", "Soda syrup" };
    public static readonly int[] PackUnits = { 12, 12, 3, 3, 6, 10, 20 };
    public static readonly long[] PackCost = { 900, 400, 600, 400, 500, 600, 600 };

    /// <summary>An order. New restaurants get plain burgers; toppings and sides arrive as the player serves more people.</summary>
    public static FibOrder RandomOrder(Random random, int number, int served)
    {
        var order = new FibOrder { Number = number };
        double extra = Math.Min(.2 + served * .03, .8);
        order.Cheese = random.NextDouble() < .35 + extra * .5;
        order.Lettuce = random.NextDouble() < extra;
        order.Tomato = random.NextDouble() < extra * .85;
        order.Patties = random.NextDouble() < extra * .35 ? 2 : 1;
        order.Fries = random.NextDouble() < .35 + extra * .5;
        if (random.NextDouble() < .3 + extra * .5) order.Drink = random.Next(Flavors.Length);
        return order;
    }

    public static long Tip(FibOrder order, float patienceLeft)
        => patienceLeft >= .66f ? order.Price / 5 : patienceLeft >= .33f ? order.Price / 10 : 0;

    /// <summary>Seconds between customers. A new restaurant is quiet; a busy one keeps the player moving.</summary>
    public static float ArrivalGap(int served) => Math.Max(16f, 38f - served * .6f);
}

/// <summary>The kitchen's rules with no scene attached: stock, cooking, prep, trays, and the pass. FibJob drives it from the world, and the checks drive it directly.</summary>
public sealed class FibKitchen
{
    public sealed class Delivery { public FibStock Item; public int Units; public float Left; }

    readonly Func<FibSave> save;
    public FibSave Save
    {
        get
        {
            var s = save();
            if (s.stock == null || s.stock.Length != FibRules.StockNames.Length) Array.Resize(ref s.stock, FibRules.StockNames.Length);
            return s;
        }
    }

    public FibHand Hand { get; private set; }
    public int HandCount { get; private set; }
    public FibTray Tray { get; private set; }
    public int CookedRail { get; private set; }
    public int FriesReady { get; private set; }
    public float ChopProgress { get; private set; }
    public float PourProgress { get; private set; }
    public readonly float[] Grill = new float[FibRules.GrillSlots];
    public readonly float[] Fryer = new float[FibRules.Baskets];
    public readonly int[] FryerLoad = new int[FibRules.Baskets];
    public readonly List<FibTray> Pass = new List<FibTray>();
    public readonly List<FibOrder> Tickets = new List<FibOrder>();
    public readonly List<Delivery> Deliveries = new List<Delivery>();
    public int Burnt { get; private set; }
    int pouring = -1;

    public FibKitchen(Func<FibSave> save)
    {
        this.save = save;
        for (int i = 0; i < Grill.Length; i++) Grill[i] = -1;
        for (int i = 0; i < Fryer.Length; i++) Fryer[i] = -1;
    }

    public static FibHand HandFor(FibStock item)
    {
        switch (item)
        {
            case FibStock.Beef: return FibHand.RawPatty;
            case FibStock.Cheese: return FibHand.Cheese;
            case FibStock.Lettuce: return FibHand.Lettuce;
            case FibStock.Tomato: return FibHand.Tomato;
            case FibStock.Potato: return FibHand.Potato;
            default: return FibHand.None;
        }
    }

    public void Advance(float deltaTime)
    {
        for (int i = 0; i < Grill.Length; i++) if (Grill[i] >= 0) Grill[i] += deltaTime;
        for (int i = 0; i < Fryer.Length; i++) if (Fryer[i] >= 0) Fryer[i] += deltaTime;
        for (int i = Deliveries.Count - 1; i >= 0; i--)
        {
            Deliveries[i].Left -= deltaTime;
            if (Deliveries[i].Left > 0) continue;
            Save.stock[(int)Deliveries[i].Item] += Deliveries[i].Units;
            Deliveries.RemoveAt(i);
        }
    }

    public void AddDelivery(FibStock item)
    {
        Deliveries.Add(new Delivery { Item = item, Units = FibRules.PackUnits[(int)item], Left = FibRules.DeliverySeconds });
    }

    // ---------------- Hands ----------------

    /// <summary>Takes one from storage. Hands hold a single kind at a time, up to a small stack.</summary>
    public bool Take(FibStock item)
    {
        var kind = HandFor(item);
        if (kind == FibHand.None || Save.stock[(int)item] <= 0) return false;
        if (Hand != FibHand.None && (Hand != kind || HandCount >= FibRules.HandStack)) return false;
        Save.stock[(int)item]--;
        Hand = kind;
        HandCount++;
        return true;
    }

    /// <summary>Puts raw food back where it came from. Cooked patties and trays cannot go back.</summary>
    public bool PutBack()
    {
        if (Hand == FibHand.None || Hand == FibHand.CookedPatty || Hand == FibHand.Tray) return false;
        Save.stock[(int)StockFor(Hand)] += HandCount;
        Clear();
        return true;
    }

    static FibStock StockFor(FibHand hand)
    {
        switch (hand)
        {
            case FibHand.RawPatty: return FibStock.Beef;
            case FibHand.Cheese: return FibStock.Cheese;
            case FibHand.Lettuce: return FibStock.Lettuce;
            case FibHand.Tomato: return FibStock.Tomato;
            default: return FibStock.Potato;
        }
    }

    void Clear() { Hand = FibHand.None; HandCount = 0; Tray = null; }

    void UseOne() { if (--HandCount <= 0) Clear(); }

    // ---------------- Grill ----------------

    public bool GrillPlace()
    {
        if (Hand != FibHand.RawPatty) return false;
        int free = Array.IndexOf(Grill, -1f);
        if (free < 0) return false;
        Grill[free] = 0;
        UseOne();
        return true;
    }

    public bool GrillHasFinished()
    {
        foreach (var t in Grill) if (t >= FibRules.GrillDone) return true;
        return false;
    }

    /// <summary>Lifts everything finished. Burnt patties go in the bin; good ones come into the hands.</summary>
    public int GrillCollect()
    {
        int taken = 0;
        for (int i = 0; i < Grill.Length; i++)
        {
            if (Grill[i] < FibRules.GrillDone) continue;
            if (Grill[i] >= FibRules.GrillBurnt) { Grill[i] = -1; Burnt++; continue; }
            if (Hand != FibHand.None && (Hand != FibHand.CookedPatty || HandCount >= FibRules.HandStack)) continue;
            Grill[i] = -1;
            Hand = FibHand.CookedPatty;
            HandCount++;
            taken++;
        }
        return taken;
    }

    // ---------------- Prep ----------------

    public bool CanChop => Hand == FibHand.Cheese || Hand == FibHand.Lettuce || Hand == FibHand.Tomato || Hand == FibHand.Potato;

    /// <summary>Holding the key works through whatever is in the hands. Returns true each time one is finished.</summary>
    public bool Chop(float deltaTime)
    {
        if (!CanChop) { ChopProgress = 0; return false; }
        ChopProgress += deltaTime / FibRules.ChopSeconds;
        if (ChopProgress < 1) return false;
        ChopProgress = 0;
        var s = Save;
        switch (Hand)
        {
            case FibHand.Cheese: s.cheese += FibRules.CheeseYield; break;
            case FibHand.Lettuce: s.lettuce += FibRules.LettuceYield; break;
            case FibHand.Tomato: s.tomato += FibRules.TomatoYield; break;
            default: s.cutFries += FibRules.PotatoYield; break;
        }
        UseOne();
        return true;
    }

    public void StopChopping() => ChopProgress = 0;

    // ---------------- Fryer ----------------

    public bool FryerDrop()
    {
        int free = Array.IndexOf(Fryer, -1f);
        var s = Save;
        if (free < 0 || s.cutFries <= 0) return false;
        int load = Math.Min(FibRules.FryBatch, s.cutFries);
        s.cutFries -= load;
        FryerLoad[free] = load;
        Fryer[free] = 0;
        return true;
    }

    public bool FryerHasFinished()
    {
        foreach (var t in Fryer) if (t >= FibRules.FryDone) return true;
        return false;
    }

    public int FryerLift()
    {
        int lifted = 0;
        for (int i = 0; i < Fryer.Length; i++)
        {
            if (Fryer[i] < FibRules.FryDone) continue;
            if (Fryer[i] < FibRules.FryBurnt) { FriesReady += FryerLoad[i]; lifted += FryerLoad[i]; } else Burnt++;
            Fryer[i] = -1;
            FryerLoad[i] = 0;
        }
        return lifted;
    }

    // ---------------- Build ----------------

    public bool StockPatties()
    {
        if (Hand != FibHand.CookedPatty) return false;
        CookedRail += HandCount;
        Clear();
        return true;
    }

    /// <summary>The next ticket nobody has started a tray for yet.</summary>
    public FibOrder NextTicket()
    {
        foreach (var ticket in Tickets)
        {
            if (Tray != null && Tray.Order == ticket) continue;
            if (Pass.Exists(t => t.Order == ticket)) continue;
            return ticket;
        }
        return null;
    }

    public bool StartTray(FibOrder order)
    {
        if (Hand != FibHand.None || order == null || Save.stock[(int)FibStock.Bun] <= 0) return false;
        Save.stock[(int)FibStock.Bun]--;
        Tray = new FibTray { Order = order };
        Hand = FibHand.Tray;
        HandCount = 1;
        return true;
    }

    public bool Add(FibTopping topping)
    {
        if (Tray == null) return false;
        var s = Save;
        switch (topping)
        {
            case FibTopping.Patty: if (CookedRail <= 0) return false; CookedRail--; Tray.Patties++; break;
            case FibTopping.Cheese: if (s.cheese <= 0) return false; s.cheese--; Tray.Cheese++; break;
            case FibTopping.Lettuce: if (s.lettuce <= 0) return false; s.lettuce--; Tray.Lettuce++; break;
            default: if (s.tomato <= 0) return false; s.tomato--; Tray.Tomato++; break;
        }
        Tray.Added.Push(topping);
        return true;
    }

    /// <summary>Takes back the last topping, which returns to the rail.</summary>
    public bool Undo()
    {
        if (Tray == null || Tray.Added.Count == 0) return false;
        var s = Save;
        switch (Tray.Added.Pop())
        {
            case FibTopping.Patty: CookedRail++; Tray.Patties--; break;
            case FibTopping.Cheese: s.cheese++; Tray.Cheese--; break;
            case FibTopping.Lettuce: s.lettuce++; Tray.Lettuce--; break;
            default: s.tomato++; Tray.Tomato--; break;
        }
        return true;
    }

    public bool AddFries()
    {
        if (Tray == null || Tray.Fries || FriesReady <= 0) return false;
        FriesReady--;
        Tray.Fries = true;
        return true;
    }

    /// <summary>Pours while the key is held. The syrup is used when the cup is full.</summary>
    public bool Pour(int flavor, float deltaTime)
    {
        if (Tray == null || Tray.Drink >= 0 || Save.stock[(int)FibStock.Syrup] <= 0) { StopPouring(); return false; }
        if (pouring != flavor) PourProgress = 0;
        pouring = flavor;
        PourProgress += deltaTime / FibRules.PourSeconds;
        if (PourProgress < 1) return false;
        Save.stock[(int)FibStock.Syrup]--;
        Tray.Drink = flavor;
        StopPouring();
        return true;
    }

    public void StopPouring() { PourProgress = 0; pouring = -1; }

    public bool BinTray()
    {
        if (Tray == null) return false;
        Clear();
        return true;
    }

    // ---------------- Pass ----------------

    public bool PassPut()
    {
        if (Tray == null || Pass.Count >= FibRules.PassSlots) return false;
        Pass.Add(Tray);
        Clear();
        return true;
    }

    public bool PassTake()
    {
        if (Hand != FibHand.None || Pass.Count == 0) return false;
        Tray = Pass[0];
        Pass.RemoveAt(0);
        Hand = FibHand.Tray;
        HandCount = 1;
        return true;
    }

    // ---------------- Orders ----------------

    public void TakeTicket(FibOrder order) => Tickets.Add(order);

    /// <summary>Hands the tray over. Returns whether it was what they asked for.</summary>
    public bool Serve()
    {
        if (Tray == null) return false;
        bool right = Tray.Matches;
        Tickets.Remove(Tray.Order);
        Clear();
        return right;
    }

    /// <summary>A customer gave up. Their ticket and any tray for it stop mattering.</summary>
    public void Cancel(FibOrder order)
    {
        Tickets.Remove(order);
        Pass.RemoveAll(t => t.Order == order);
        if (Tray != null && Tray.Order == order) Clear();
    }

    /// <summary>End of shift: hot food is thrown away, raw food goes back, deliveries already paid for are put away.</summary>
    public void CloseUp()
    {
        PutBack();
        Clear();
        CookedRail = FriesReady = Burnt = 0;
        for (int i = 0; i < Grill.Length; i++) Grill[i] = -1;
        for (int i = 0; i < Fryer.Length; i++) { Fryer[i] = -1; FryerLoad[i] = 0; }
        Pass.Clear();
        Tickets.Clear();
        foreach (var d in Deliveries) Save.stock[(int)d.Item] += d.Units;
        Deliveries.Clear();
        StopChopping();
        StopPouring();
    }
}

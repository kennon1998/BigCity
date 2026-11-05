using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Exercises the restaurant: its kitchen rules anywhere, and the real stations, customers and pay in Play mode with a disposable wallet.</summary>
public static class FibChecks
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Fries in Bag check failed: " + message); }

    static FibKitchen Stocked()
    {
        var save = new FibSave { stock = new[] { 8, 8, 2, 2, 2, 4, 4 }, cheese = 2, lettuce = 2, tomato = 2 };
        return new FibKitchen(() => save);
    }

    [MenuItem("Little City/Work/Check Fries in Bag Rules")]
    public static void RunRulesMenu() => Debug.Log(RunRules());

    public static string RunRules()
    {
        // Grill: raw stays put, done lifts, burnt is binned and never reaches the hands.
        var k = Stocked();
        Check(k.Take(FibStock.Beef) && k.Hand == FibHand.RawPatty && k.Save.stock[0] == 7, "taking beef uses stock");
        Check(!k.Take(FibStock.Cheese), "hands hold one kind");
        Check(k.GrillPlace() && k.Hand == FibHand.None, "patty goes on the grill");
        k.Advance(FibRules.GrillDone - .1f);
        Check(!k.GrillHasFinished() && k.GrillCollect() == 0, "a raw patty cannot be lifted");
        k.Advance(.2f);
        Check(k.GrillCollect() == 1 && k.Hand == FibHand.CookedPatty, "a done patty lifts");
        Check(!k.PutBack(), "cooked food cannot go back in the cooler");
        Check(k.StockPatties() && k.CookedRail == 1, "patties go on the rail");
        k = Stocked();
        k.Take(FibStock.Beef); k.GrillPlace();
        k.Advance(FibRules.GrillBurnt + 1);
        Check(k.GrillCollect() == 0 && k.Burnt == 1 && k.Hand == FibHand.None && k.Grill[0] < 0, "a burnt patty is binned");

        // Prep: a whole item turns into its portions.
        k = Stocked();
        k.Take(FibStock.Tomato);
        int before = k.Save.tomato;
        Check(!k.Chop(FibRules.ChopSeconds * .5f) && k.Chop(FibRules.ChopSeconds * .6f), "chopping takes its time");
        Check(k.Save.tomato == before + FibRules.TomatoYield && k.Hand == FibHand.None, "a tomato makes slices");
        k.Take(FibStock.Potato);
        k.Chop(FibRules.ChopSeconds + .1f);
        Check(k.Save.cutFries == FibRules.PotatoYield, "a potato makes cut fries");

        // Fryer.
        Check(k.FryerDrop() && k.Save.cutFries == 0, "a basket takes the cut fries");
        k.Advance(FibRules.FryDone + .1f);
        Check(k.FryerLift() == FibRules.PotatoYield && k.FriesReady == FibRules.PotatoYield, "lifting makes fries ready");
        k.Save.cutFries = 3; k.FryerDrop(); k.Advance(FibRules.FryBurnt + 1);
        int ready = k.FriesReady;
        k.FryerLift();
        Check(k.FriesReady == ready && k.Burnt == 1, "burnt fries are lost");

        // Trays: exact orders match, wrong ones do not, and undo returns a topping.
        k = Stocked();
        var order = new FibOrder { Number = 1, Cheese = true, Fries = true, Drink = 2 };
        k.TakeTicket(order);
        k.Take(FibStock.Beef); k.GrillPlace(); k.Advance(FibRules.GrillDone + .1f); k.GrillCollect(); k.StockPatties();
        Check(k.NextTicket() == order && k.StartTray(order) && k.Save.stock[1] == 7, "a tray uses a bun");
        Check(k.NextTicket() == null, "a ticket with a tray is not offered twice");
        Check(k.Add(FibTopping.Patty) && k.Add(FibTopping.Cheese) && k.Add(FibTopping.Tomato), "toppings come off the rail");
        Check(!k.Add(FibTopping.Patty), "an empty rail gives nothing");
        Check(k.Undo() && k.Tray.Tomato == 0 && k.Save.tomato == 2, "undo returns the topping");
        Check(!k.Tray.Matches, "no fries and no drink yet");
        Check(!k.AddFries(), "no fries ready");
        k.Save.cutFries = 1; k.FryerDrop(); k.Advance(FibRules.FryDone + .1f); k.FryerLift();
        Check(k.AddFries() && !k.AddFries(), "one portion of fries per tray");
        int syrup = k.Save.stock[6];
        Check(!k.Pour(2, FibRules.PourSeconds * .5f) && k.Save.stock[6] == syrup, "syrup is used only when the cup fills");
        Check(k.Pour(2, FibRules.PourSeconds * .6f) && k.Tray.Drink == 2 && k.Save.stock[6] == syrup - 1, "a poured drink is on the tray");
        Check(k.Tray.Matches, "the tray now matches");
        Check(k.PassPut() && k.Hand == FibHand.None && k.PassTake() && k.Tray.Order == order, "trays cross the pass");
        Check(k.Serve() && k.Tickets.Count == 0, "the right tray is served");

        k = Stocked();
        var plain = new FibOrder { Number = 2 };
        k.TakeTicket(plain);
        k.StartTray(plain);
        k.Add(FibTopping.Cheese);
        Check(!k.Serve(), "a wrong tray is not a match");

        // Money and timing rules.
        Check(new FibOrder { Patties = 2, Cheese = true, Fries = true, Drink = 0 }.Price == 500 + 150 + 50 + 250 + 175, "the order price adds up");
        Check(FibRules.Tip(new FibOrder(), .9f) == 100 && FibRules.Tip(new FibOrder(), .5f) == 50 && FibRules.Tip(new FibOrder(), .1f) == 0, "tips reward speed");
        Check(FibRules.ArrivalGap(0) > FibRules.ArrivalGap(40) && FibRules.ArrivalGap(1000) >= 16, "customers come faster up to a limit");
        Check(FibRules.PackCost.Length == FibRules.StockNames.Length && FibRules.PackUnits.Length == FibRules.StockNames.Length, "every stock has a pack");

        // Deliveries wait, and close-up settles everything.
        k = Stocked();
        int beef = k.Save.stock[0];
        k.AddDelivery(FibStock.Beef);
        k.Advance(1);
        Check(k.Save.stock[0] == beef, "a delivery takes time");
        k.Advance(FibRules.DeliverySeconds);
        Check(k.Save.stock[0] == beef + FibRules.PackUnits[0], "a delivery arrives");
        k.AddDelivery(FibStock.Bun);
        k.Take(FibStock.Beef);
        int bun = k.Save.stock[1], beefNow = k.Save.stock[0];
        k.CloseUp();
        Check(k.Save.stock[1] == bun + FibRules.PackUnits[1] && k.Save.stock[0] == beefNow + 1 && k.Hand == FibHand.None, "closing puts everything away");

        // Orders generate sensibly for a long time.
        var random = new System.Random(4);
        for (int i = 0; i < 400; i++)
        {
            var o = FibRules.RandomOrder(random, i, i / 4);
            Check(o.Patties >= 1 && o.Patties <= 2 && o.Price >= FibRules.BurgerPrice && o.Drink < FibRules.Flavors.Length, "a generated order is valid");
        }
        return "PASS: Fries in Bag rules.";
    }

    [MenuItem("Little City/Work/Check Fries in Bag Play Loop")]
    public static void RunPlayMenu() => Debug.Log(RunPlay());

    public static string RunPlay()
    {
        Check(Application.isPlaying, "enter Play mode first");
        var hud = UnityEngine.Object.FindAnyObjectByType<GameHud>();
        Check(hud != null && hud.Fib != null && hud.Fib.Ready, "the restaurant job is built");
        var job = hud.Fib;
        Check(!job.Active, "clock out before running this check");
        var store = new TicketSystemChecks.MemoryStore { json = JsonUtility.ToJson(new TicketSave { money = 0 }) };
        var wallet = new TicketWallet(TicketCatalog.Load(), store);
        var previous = hud.UseWalletForChecks(wallet);
        var walker = hud.walker;
        var cc = walker.GetComponent<CharacterController>();
        var start = walker.transform.position;
        void At(Vector3 point) { cc.enabled = false; walker.transform.position = point + Vector3.up * .2f; cc.enabled = true; Physics.SyncTransforms(); }
        try
        {
            foreach (FibJob.Station station in Enum.GetValues(typeof(FibJob.Station)))
            {
                if (station == FibJob.Station.None) continue;
                var spot = FibJob.SpotOf(station);
                if (station == FibJob.Station.Pass) continue;      // reached from either side of its wall
                var blocked = Physics.OverlapCapsule(spot + Vector3.up * .5f, spot + Vector3.up * 1.5f, .28f, ~0, QueryTriggerInteraction.Ignore).Where(c => c != cc).ToArray();
                Check(blocked.Length == 0, $"{station} can be stood at, but {string.Join(",", blocked.Select(c => c.name))} is in the way");
            }
            At(FibJob.SpotOf(FibJob.Station.Clock));
            Check(!job.ClockIn() && !job.Active, "under $1,000 cannot clock in");
            wallet.AdminSetMoney(FibRules.StartMoney, out _);
            Check(job.ClockIn() && job.Active && wallet.State.fib.unlocked && wallet.State.money == FibRules.StartMoney, "$1,000 opens the job and is not taken");
            var shirt = walker.ActiveBody.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r => r.name.Contains("Shirt"));
            Check(shirt != null && shirt.sharedMaterial.GetTexture("_BaseMap").name.StartsWith("fib_"), "clocking in changes the uniform");

            Check(job.Buy(FibStock.Bun) && wallet.State.money == FibRules.StartMoney - FibRules.PackCost[1], "ordering stock costs money");
            job.Kitchen.Advance(FibRules.DeliverySeconds + 1);
            Check(job.Kitchen.Save.stock[1] == FibRules.PackUnits[1], "the delivery arrives");
            job.Kitchen.Save.stock[0] = 4;

            var customer = job.Customers.ArriveNext(0);
            Check(customer != null, "a customer can arrive");
            customer.Order.Cheese = customer.Order.Lettuce = customer.Order.Tomato = customer.Order.Fries = false;
            customer.Order.Drink = -1;
            customer.Order.Patties = 1;
            long cash = wallet.State.money;
            // Walk them to the register at full speed; their path is what is under test.
            for (int i = 0; i < 2000 && job.Customers.AtRegister == null; i++) job.Customers.Tick(.05f, walker.eye.position);
            Check(job.Customers.AtRegister == customer, "the customer reaches the register");
            Check(job.TakeOrder() && wallet.State.money == cash + customer.Order.Price, "the register charges the customer");
            for (int i = 0; i < 2000 && job.Customers.WaitingFor(customer.Order) == null; i++) job.Customers.Tick(.05f, walker.eye.position);
            Check(job.Customers.WaitingFor(customer.Order) != null, "the customer reaches pickup");

            var kitchen = job.Kitchen;
            kitchen.Take(FibStock.Beef); kitchen.GrillPlace(); kitchen.Advance(FibRules.GrillDone + .1f); kitchen.GrillCollect(); kitchen.StockPatties();
            Check(kitchen.StartTray(customer.Order) && kitchen.Add(FibTopping.Patty) && kitchen.Tray.Matches, "the tray is made");
            long paid = wallet.State.money;
            Check(job.ServeTray() && wallet.State.money > paid && wallet.State.fib.served == 1, "a fresh, right order earns a tip");
            for (int i = 0; i < 2000 && job.Customers.All.Contains(customer); i++) job.Customers.Tick(.05f, walker.eye.position);
            Check(!job.Customers.All.Contains(customer), "the customer walks out and is gone");

            var second = job.Customers.ArriveNext(0);
            for (int i = 0; i < 2000 && job.Customers.AtRegister == null; i++) job.Customers.Tick(.05f, walker.eye.position);
            job.TakeOrder();
            long beforeOut = wallet.State.money;
            job.ClockOut();
            Check(!job.Active && wallet.State.money == beforeOut - second.Order.Price, "closing refunds whoever was not fed");
            Check(!shirt.sharedMaterial.GetTexture("_BaseMap").name.StartsWith("fib_"), "clocking out returns the player's own clothes");
        }
        finally
        {
            if (job.Active) job.ClockOut();
            job.Customers.Clear();
            hud.UseWalletForChecks(previous);
            At(start);
        }
        return "PASS: Fries in Bag play loop.";
    }
}

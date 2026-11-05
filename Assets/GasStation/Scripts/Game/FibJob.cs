using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Fries in Bag's restaurant job: clock in with $1,000 to your name, order stock on the back computer, then cook, prep, build and serve real customers.
/// Everything is at this module's own stations; FibKitchen holds the rules and FibCustomers the people.</summary>
public class FibJob : MonoBehaviour
{
    public enum Station { None, Clock, Register, Pickup, Fountain, Pass, Cooler, DryRack, Prep, Grill, Fryer, FryBin, Build, Computer }

    const float Reach = 2.2f, FirstCustomerDelay = 6f;
    static readonly Vector3 Origin = new Vector3(-37f, 0, -62f);

    // Where the player stands at each station, local to the restaurant, checked clear against its colliders.
    static readonly (Station station, float x, float y)[] Spots =
    {
        (Station.Clock, 14.1f, -17.3f), (Station.Register, 6f, -17.2f), (Station.Pickup, -3.4f, -17.2f), (Station.Fountain, -6.4f, -17.7f),
        (Station.Pass, 6f, -19.2f), (Station.Cooler, -6.05f, -24.3f), (Station.DryRack, 15f, -29.9f), (Station.Prep, -3f, -27.6f),
        (Station.Grill, .5f, -29.8f), (Station.Fryer, 9f, -29.9f), (Station.FryBin, 15f, -26.3f), (Station.Build, 7.2f, -25.8f), (Station.Computer, -6.9f, -28.9f),
    };
    static readonly float[] GrillX = { -1.8f, -.4f, 1.2f, 2.6f };
    static readonly float[] BasketX = { 7f, 10f };

    public bool Active { get; private set; }
    public string Prompt { get; private set; }
    public FibKitchen Kitchen { get; private set; }
    public FibCustomers Customers { get; private set; }
    public bool Ready => area != null;
    public bool Unlocked => hud.Wallet != null && (hud.Wallet.State.fib.unlocked || hud.Money >= FibRules.StartMoney);
    public Station Nearest { get; private set; }
    public bool WantsNumbers => Active && (Nearest == Station.Cooler || Nearest == Station.Build || Nearest == Station.Fountain || Nearest == Station.Computer);
    public bool Carrying => Active && Kitchen.Hand == FibHand.Tray;
    public static bool CustomerAtDoor { get; private set; }

    GameHud hud;
    GameObject area, panel, world, ticketPanel, buyPanel, held, progressPanel;
    TextMeshProUGUI status, handsLine, railLine, ticketText, buyText;
    RectTransform fill;
    float floor = .06f, arrivalIn, sinceLastPour;
    int flavor;
    long shiftEarned;
    readonly List<Object> owned = new List<Object>();
    Material rawMaterial, doneMaterial, burntMaterial, friesMaterial, oilMaterial;
    readonly Renderer[] pattyProps = new Renderer[FibRules.GrillSlots];
    readonly Renderer[] basketProps = new Renderer[FibRules.Baskets];

    public static Vector3 World(float x, float y, float height = 0) => new Vector3(Origin.x + x, height, Origin.z + y);

    public static Vector3 SpotOf(Station station)
    {
        foreach (var spot in Spots) if (spot.station == station) return World(spot.x, spot.y);
        return Vector3.zero;
    }

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        area = GameObject.Find("Area_FriesInBag");
        if (area == null) return;
        if (Physics.Raycast(World(0, -10, 3), Vector3.down, out var ground, 6, ~0, QueryTriggerInteraction.Ignore)) floor = ground.point.y;
        Kitchen = new FibKitchen(() => hud.Wallet.State.fib);
        world = new GameObject("FibJobProps");
        world.transform.SetParent(transform, false);
        Customers = new FibCustomers(world.transform, Origin, floor, hud.walker.characters);
        BuildUi(parent);
        BuildProps();
        foreach (var character in hud.walker.characters)
        {
            var pose = character.GetComponent<HoldPose>();
            if (pose != null) pose.fib = this;
        }
    }

    // ---------------- Interface ----------------

    void BuildUi(Transform parent)
    {
        var ink = new Color(.03f, .05f, .06f, .93f);
        var orange = new Color(.98f, .62f, .2f);
        panel = GameHud.Panel("FibShift", parent, Vector2.up, Vector2.up, Vector2.up, new Vector2(28, -90), new Vector2(470, 186), ink).gameObject;
        GameHud.Panel("Accent", panel.transform, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0, 4), orange);
        status = GameHud.Label("Status", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(20, -14), new Vector2(430, 30), "", 24, orange, TextAlignmentOptions.Left);
        status.fontStyle = FontStyles.Bold;
        handsLine = GameHud.Label("Hands", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(20, -50), new Vector2(430, 62), "", 23, Color.white, TextAlignmentOptions.TopLeft);
        railLine = GameHud.Label("Rail", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(20, -114), new Vector2(430, 62), "", 20, new Color(.83f, .86f, .81f), TextAlignmentOptions.TopLeft);

        ticketPanel = GameHud.Panel("FibTickets", parent, Vector2.one, Vector2.one, Vector2.one, new Vector2(-28, -90), new Vector2(430, 340), ink).gameObject;
        GameHud.Panel("Accent", ticketPanel.transform, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0, 4), orange);
        ticketText = GameHud.Label("Tickets", ticketPanel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(18, -14), new Vector2(396, 316), "", 21, Color.white, TextAlignmentOptions.TopLeft);

        buyPanel = GameHud.Panel("FibOrdering", parent, Vector2.one * .5f, Vector2.one * .5f, Vector2.one * .5f, new Vector2(0, 40), new Vector2(620, 380), new Color(.03f, .05f, .06f, .96f)).gameObject;
        GameHud.Panel("Accent", buyPanel.transform, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0, 4), orange);
        buyText = GameHud.Label("Stock", buyPanel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(24, -18), new Vector2(572, 346), "", 24, Color.white, TextAlignmentOptions.TopLeft);

        progressPanel = GameHud.Panel("FibProgress", parent, new Vector2(.5f, 0), new Vector2(.5f, 0), Vector2.one * .5f, new Vector2(0, 258), new Vector2(400, 12), ink).gameObject;
        fill = GameHud.Panel("Fill", progressPanel.transform, Vector2.zero, Vector2.up, Vector2.zero, Vector2.zero, Vector2.zero, orange).rectTransform;
        panel.SetActive(false);
        ticketPanel.SetActive(false);
        buyPanel.SetActive(false);
        progressPanel.SetActive(false);
    }

    string HandName()
    {
        switch (Kitchen.Hand)
        {
            case FibHand.None: return "Hands empty";
            case FibHand.RawPatty: return $"Raw patties x{Kitchen.HandCount}";
            case FibHand.CookedPatty: return $"Cooked patties x{Kitchen.HandCount}";
            case FibHand.Cheese: return $"Cheese blocks x{Kitchen.HandCount}";
            case FibHand.Lettuce: return $"Lettuce x{Kitchen.HandCount}";
            case FibHand.Tomato: return $"Tomatoes x{Kitchen.HandCount}";
            case FibHand.Potato: return $"Potatoes x{Kitchen.HandCount}";
            default:
                var tray = Kitchen.Tray;
                return $"Tray #{tray.Order.Number}: {tray.Patties} patty, {tray.Cheese} cheese, {tray.Lettuce} lettuce, {tray.Tomato} tomato" +
                       (tray.Fries ? ", fries" : "") + (tray.Drink >= 0 ? ", " + FibRules.Flavors[tray.Drink] : "");
        }
    }

    void UpdateUi(bool blocked)
    {
        panel.SetActive(Active && !blocked);
        ticketPanel.SetActive(Active && !blocked);
        buyPanel.SetActive(Active && !blocked && Nearest == Station.Computer);
        progressPanel.SetActive(false);
        if (!Active) return;
        var s = Kitchen.Save;
        status.text = $"ON SHIFT / {TicketGenerator.Money(shiftEarned)} taken";
        handsLine.text = HandName();
        railLine.text = $"Rail: {Kitchen.CookedRail} patties, {s.cheese} cheese, {s.lettuce} lettuce, {s.tomato} tomato\n{s.cutFries} cut fries, {Kitchen.FriesReady} fries ready";
        var list = new StringBuilder();
        if (Kitchen.Tickets.Count == 0) list.Append(Customers.AtRegister != null ? "<b>A customer is waiting at the register.</b>" : "No orders yet.");
        foreach (var ticket in Kitchen.Tickets)
        {
            var owner = Customers.All.Find(c => c.Order == ticket);
            float share = owner != null ? Mathf.Clamp01(owner.Patience / owner.PatienceFull) : 0;
            string colour = share > .5f ? "#8CF0A0" : share > .25f ? "#F4D35E" : "#FF7B6B";
            list.Append($"<color={colour}><b>#{ticket.Number}</b></color>  {ticket.Burger}");
            if (ticket.Sides.Length > 0) list.Append($"\n    {ticket.Sides}");
            list.Append('\n');
        }
        ticketText.text = list.ToString();
        if (buyPanel.activeSelf) UpdateBuyPanel();
    }

    void UpdateBuyPanel()
    {
        var s = Kitchen.Save;
        var page = new StringBuilder();
        page.Append("<b>STOCK ORDERS</b>   Cash ").Append(TicketGenerator.Money(hud.Money)).Append("\n\n");
        for (int i = 0; i < FibRules.StockNames.Length; i++)
        {
            int coming = 0;
            foreach (var d in Kitchen.Deliveries) if ((int)d.Item == i) coming += d.Units;
            page.Append($"<b>{i + 1}</b>  {FibRules.StockNames[i],-12}  {FibRules.PackUnits[i]} for {TicketGenerator.Money(FibRules.PackCost[i])}   <color=#A9B4A6>have {s.stock[i]}");
            if (coming > 0) page.Append($", {coming} coming");
            page.Append("</color>\n");
        }
        buyText.text = page.ToString();
    }

    // ---------------- Props ----------------

    Material Lit(Color color, float smooth = .3f)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        material.SetFloat("_Smoothness", smooth);
        owned.Add(material);
        return material;
    }

    GameObject Part(string name, Transform parent, PrimitiveType shape, Vector3 position, Vector3 size, Material material)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        var solid = go.GetComponent<Collider>();
        solid.enabled = false;      // Destroy only takes effect at the end of the frame
        Destroy(solid);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    void BuildProps()
    {
        rawMaterial = Lit(new Color(.72f, .28f, .26f));
        doneMaterial = Lit(new Color(.28f, .15f, .08f));
        burntMaterial = Lit(new Color(.04f, .035f, .03f));
        friesMaterial = Lit(new Color(.95f, .72f, .2f));
        oilMaterial = Lit(new Color(.42f, .3f, .08f), .8f);
        for (int i = 0; i < pattyProps.Length; i++)
        {
            var patty = Part("GrillPatty", world.transform, PrimitiveType.Cylinder, World(GrillX[i], -31.1f, floor + .92f + .04f), new Vector3(.17f, .012f, .17f), rawMaterial);
            pattyProps[i] = patty.GetComponent<Renderer>();
            patty.SetActive(false);
        }
        for (int i = 0; i < basketProps.Length; i++)
        {
            var fries = Part("FryerLoad", world.transform, PrimitiveType.Cube, World(BasketX[i], -31.1f, floor + 1f), new Vector3(.3f, .08f, .34f), friesMaterial);
            basketProps[i] = fries.GetComponent<Renderer>();
            fries.SetActive(false);
        }
        BuildComputer();
        BuildClock();
        held = new GameObject("FibHeld");
        held.transform.SetParent(world.transform, false);
        held.SetActive(false);
    }

    void Label(Transform parent, string text, Vector3 position, Quaternion facing, Vector2 size, float fontMax, Color color)
    {
        var go = new GameObject("Label", typeof(TextMeshPro));
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = facing;
        var label = go.GetComponent<TextMeshPro>();
        label.rectTransform.sizeDelta = size;
        label.text = text;
        label.enableAutoSizing = true;
        label.fontSizeMin = .2f;
        label.fontSizeMax = fontMax;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = color;
    }

    // "A computer in the back": a wall shelf beside the inventory door, with its monitor to the kitchen.
    void BuildComputer()
    {
        var desk = new GameObject("Fib_Computer");
        desk.transform.SetParent(world.transform, false);
        desk.transform.position = World(-7.72f, -28.9f, floor);
        desk.transform.rotation = Quaternion.Euler(0, 90, 0);      // the screen looks east, into the kitchen
        var steel = Lit(new Color(.6f, .62f, .63f), .5f);
        var dark = Lit(new Color(.06f, .06f, .07f));
        var screen = Lit(new Color(.1f, .3f, .22f), .7f);
        screen.EnableKeyword("_EMISSION");
        screen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        screen.SetColor("_EmissionColor", new Color(.25f, .9f, .55f) * .9f);
        Part("Shelf", desk.transform, PrimitiveType.Cube, new Vector3(0, 1.02f, .1f), new Vector3(.8f, .04f, .42f), steel);
        Part("Bracket", desk.transform, PrimitiveType.Cube, new Vector3(0, .9f, -.08f), new Vector3(.6f, .22f, .03f), steel);
        Part("Stand", desk.transform, PrimitiveType.Cube, new Vector3(0, 1.12f, 0), new Vector3(.06f, .16f, .06f), dark);
        Part("Monitor", desk.transform, PrimitiveType.Cube, new Vector3(0, 1.36f, .01f), new Vector3(.56f, .36f, .05f), dark);
        Part("Screen", desk.transform, PrimitiveType.Cube, new Vector3(0, 1.36f, .037f), new Vector3(.5f, .3f, .006f), screen);
        Part("Keyboard", desk.transform, PrimitiveType.Cube, new Vector3(0, 1.055f, .2f), new Vector3(.42f, .02f, .14f), dark);
        Label(desk.transform, "STOCK ORDERS", new Vector3(0, 1.62f, .03f), Quaternion.Euler(0, 180, 0), new Vector2(.7f, .1f), .8f, new Color(.95f, .62f, .2f));
    }

    void BuildClock()
    {
        var clock = new GameObject("Fib_TimeClock");
        clock.transform.SetParent(world.transform, false);
        clock.transform.position = World(15.1f, -17.3f, floor);
        clock.transform.rotation = Quaternion.Euler(0, -90, 0);
        var plum = Lit(new Color(.33f, .1f, .2f));
        var dark = Lit(new Color(.06f, .06f, .07f));
        Part("Box", clock.transform, PrimitiveType.Cube, new Vector3(0, 1.4f, 0), new Vector3(.34f, .44f, .1f), plum);
        Part("Face", clock.transform, PrimitiveType.Cube, new Vector3(0, 1.46f, .052f), new Vector3(.24f, .18f, .006f), dark);
        Label(clock.transform, "TIME CLOCK", new Vector3(0, 1.72f, .05f), Quaternion.Euler(0, 180, 0), new Vector2(.6f, .1f), .7f, new Color(.95f, .62f, .2f));
    }

    void UpdateProps()
    {
        for (int i = 0; i < pattyProps.Length; i++)
        {
            float t = Kitchen.Grill[i];
            pattyProps[i].gameObject.SetActive(t >= 0);
            if (t >= 0) pattyProps[i].sharedMaterial = t >= FibRules.GrillBurnt ? burntMaterial : t >= FibRules.GrillDone ? doneMaterial : rawMaterial;
        }
        for (int i = 0; i < basketProps.Length; i++)
        {
            float t = Kitchen.Fryer[i];
            basketProps[i].gameObject.SetActive(t >= 0);
            if (t >= 0) basketProps[i].sharedMaterial = t >= FibRules.FryBurnt ? burntMaterial : t >= FibRules.FryDone ? friesMaterial : oilMaterial;
        }
    }

    void LateUpdate()
    {
        if (!Ready || !Active) { if (held != null && held.activeSelf) held.SetActive(false); return; }
        bool show = Kitchen.Hand != FibHand.None;
        if (held.activeSelf != show) held.SetActive(show);
        if (!show) return;
        RebuildHeld();
        var walker = hud.walker;
        var body = walker.ActiveBody;
        if (!walker.thirdPerson) held.transform.SetPositionAndRotation(walker.eye.TransformPoint(new Vector3(0, -.3f, .55f)), Quaternion.Euler(0, walker.eye.eulerAngles.y, 0));
        else if (body != null)
        {
            var chest = walker.ActiveAnimator != null ? walker.ActiveAnimator.GetBoneTransform(HumanBodyBones.Chest) : null;
            var at = (chest != null ? chest.position : walker.transform.position + Vector3.up * 1.2f) - Vector3.up * .22f;
            held.transform.SetPositionAndRotation(at + body.forward * .38f, body.rotation);
        }
    }

    FibHand heldKind = (FibHand)(-1);

    void RebuildHeld()
    {
        if (heldKind == Kitchen.Hand) return;
        heldKind = Kitchen.Hand;
        foreach (Transform child in held.transform) Destroy(child.gameObject);
        switch (heldKind)
        {
            case FibHand.Tray:
                Part("Tray", held.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(.42f, .02f, .3f), Lit(new Color(.33f, .1f, .2f)));
                Part("Wrap", held.transform, PrimitiveType.Cylinder, new Vector3(-.08f, .05f, 0), new Vector3(.14f, .035f, .14f), friesMaterial);
                break;
            case FibHand.RawPatty: Part("Patties", held.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.17f, .03f, .17f), rawMaterial); break;
            case FibHand.CookedPatty: Part("Patties", held.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.17f, .03f, .17f), doneMaterial); break;
            case FibHand.Cheese: Part("Block", held.transform, PrimitiveType.Cube, Vector3.zero, new Vector3(.2f, .1f, .14f), Lit(new Color(.96f, .7f, .17f))); break;
            case FibHand.Lettuce: Part("Head", held.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .2f, Lit(new Color(.42f, .65f, .18f))); break;
            case FibHand.Tomato: Part("Tomato", held.transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .12f, Lit(new Color(.77f, .18f, .11f), .55f)); break;
            case FibHand.Potato: Part("Potato", held.transform, PrimitiveType.Sphere, Vector3.zero, new Vector3(.14f, .09f, .1f), Lit(new Color(.78f, .6f, .34f))); break;
        }
    }

    // ---------------- Shift ----------------

    public bool ClockIn()
    {
        if (!Ready || Active || hud.Wallet == null) return false;
        if (hud.JobActive) { hud.Toast("Clock out of the gas station first."); return false; }
        if (hud.Paper != null && hud.Paper.Active) { hud.Toast("Finish your paper route first."); return false; }
        if (!Unlocked) { hud.Toast($"Fries in Bag wants {TicketGenerator.Money(FibRules.StartMoney)} to your name before you can start."); return false; }
        if (!hud.Wallet.State.fib.unlocked)
        {
            if (!hud.Wallet.SaveFib(() => hud.Wallet.State.fib.unlocked = true, out string error)) { hud.Toast(error); return false; }
        }
        Active = true;
        shiftEarned = 0;
        arrivalIn = FirstCustomerDelay;
        WorkAttire.Wear(hud.walker.characters, WorkAttire.FriesInBag);
        hud.OpenShop(false);
        hud.Toast("Clocked in. Order stock on the computer in the back, then get the grill going.");
        return true;
    }

    public void ClockOut()
    {
        if (!Active) return;
        // Whoever paid and has not been fed gets their money back.
        foreach (var customer in Customers.All)
            if (customer.Order.Paid) Cash(-customer.Order.Price);
        Customers.SendEveryoneHome();
        Kitchen.CloseUp();
        hud.Wallet.SaveFib(() => { }, out _);
        Active = false;
        WorkAttire.TakeOff(hud.walker.characters);
        hud.Toast($"Clocked out. {TicketGenerator.Money(shiftEarned)} taken this shift.");
        hud.RefreshAll();
    }

    void Cash(long cents)
    {
        if (!hud.Wallet.FibCash(cents, out string error)) { hud.Toast(error); return; }
        shiftEarned += cents;
        hud.RefreshAll();
    }

    public bool Buy(FibStock item)
    {
        long cost = FibRules.PackCost[(int)item];
        if (hud.Money < cost) { hud.Toast("Not enough cash for that."); return false; }
        if (!hud.Wallet.FibCash(-cost, out string error)) { hud.Toast(error); return false; }
        shiftEarned -= cost;
        Kitchen.AddDelivery(item);
        hud.RefreshAll();
        hud.Toast($"{FibRules.StockNames[(int)item]} ordered. It'll be here in {Mathf.RoundToInt(FibRules.DeliverySeconds)} seconds.");
        return true;
    }

    /// <summary>Takes the order at the register and charges for it.</summary>
    public bool TakeOrder()
    {
        var customer = Customers.AtRegister;
        if (customer == null) return false;
        customer.Order.Paid = true;
        Cash(customer.Order.Price);
        Kitchen.TakeTicket(customer.Order);
        Customers.TookOrder(customer);
        hud.Toast($"Order #{customer.Order.Number}: {customer.Order.Burger}{(customer.Order.Sides.Length > 0 ? " + " + customer.Order.Sides : "")}. Charged {TicketGenerator.Money(customer.Order.Price)}.");
        return true;
    }

    /// <summary>Hands the tray to whoever ordered it.</summary>
    public bool ServeTray()
    {
        var tray = Kitchen.Tray;
        if (tray == null) return false;
        var customer = Customers.WaitingFor(tray.Order);
        if (customer == null) { hud.Toast($"#{tray.Order.Number} isn't at pickup yet."); return false; }
        float patience = Mathf.Clamp01(customer.Patience / customer.PatienceFull);
        var order = tray.Order;
        bool right = Kitchen.Serve();
        if (right)
        {
            long tip = FibRules.Tip(order, patience);
            if (tip > 0) Cash(tip);
            hud.Toast(tip > 0 ? $"#{order.Number} served. Tip {TicketGenerator.Money(tip)}!" : $"#{order.Number} served. They waited a while.");
            hud.Wallet.SaveFib(() => hud.Wallet.State.fib.served++, out _);
        }
        else
        {
            long refund = order.Price / 2;
            Cash(-refund);
            hud.Toast($"That's not what #{order.Number} ordered. Refunded {TicketGenerator.Money(refund)}.");
        }
        Customers.SendHome(customer);
        return true;
    }

    // ---------------- Per frame, called by GameHud so world input keeps one owner ----------------

    public bool Tick(Keyboard keyboard, bool blocked)
    {
        Prompt = null;
        if (!Ready) return false;
        Nearest = NearestStation();
        CustomerAtDoor = Customers.AnyNearDoor(5f);
        float dt = Time.deltaTime;
        if (Active)
        {
            Kitchen.Advance(dt);
            arrivalIn -= dt;
            if (arrivalIn <= 0)
            {
                Customers.ArriveNext(Kitchen.Save.served);
                arrivalIn = FibRules.ArrivalGap(Kitchen.Save.served);
            }
            UpdateProps();
        }
        foreach (var customer in Customers.Tick(dt, hud.walker.eye.position))
        {
            if (customer.Order.Paid) { Cash(-customer.Order.Price); hud.Toast($"#{customer.Order.Number} gave up waiting. Refunded {TicketGenerator.Money(customer.Order.Price)}."); }
            else hud.Toast("A customer got tired of queueing and left.");
            Kitchen.Cancel(customer.Order);
            Customers.SendHome(customer);
        }
        UpdateUi(blocked);
        if (blocked) { Kitchen.StopChopping(); Kitchen.StopPouring(); return false; }

        bool press = keyboard != null && keyboard.eKey.wasPressedThisFrame;
        bool held_ = keyboard != null && keyboard.eKey.isPressed;
        if (!Active)
        {
            if (Nearest != Station.Clock) return false;
            Prompt = Unlocked ? "<b>E</b>  Clock in at Fries in Bag" : $"Fries in Bag: you need {TicketGenerator.Money(FibRules.StartMoney)} to start. You have {TicketGenerator.Money(hud.Money)}.";
            if (press) ClockIn();
            return true;
        }
        return Work(keyboard, press, held_, dt);
    }

    Station NearestStation()
    {
        if (hud.walker == null) return Station.None;
        var at = hud.walker.transform.position;
        Station best = Station.None;
        float closest = Reach;
        foreach (var spot in Spots)
        {
            float distance = PaperRules.Flat(at, World(spot.x, spot.y));
            if (distance < closest) { closest = distance; best = spot.station; }
        }
        return best;
    }

    static bool Pressed(Keyboard keyboard, int number) => keyboard != null && keyboard[Key.Digit1 + number].wasPressedThisFrame;

    void Progress(float share)
    {
        progressPanel.SetActive(true);
        fill.anchorMax = new Vector2(Mathf.Clamp01(share), 1);
    }

    bool Work(Keyboard keyboard, bool press, bool holding, float dt)
    {
        if (Nearest != Station.Prep) Kitchen.StopChopping();
        if (Nearest != Station.Fountain) Kitchen.StopPouring();
        switch (Nearest)
        {
            case Station.Clock:
                Prompt = "<b>E</b>  Clock out";
                if (press) ClockOut();
                return true;
            case Station.Computer:
                Prompt = "Press <b>1-7</b> to order a pack";
                for (int i = 0; i < FibRules.StockNames.Length; i++) if (Pressed(keyboard, i)) Buy((FibStock)i);
                return true;
            case Station.Cooler:
                Prompt = Kitchen.Hand == FibHand.None || Kitchen.Hand == FibHand.RawPatty || Kitchen.Hand == FibHand.Cheese || Kitchen.Hand == FibHand.Lettuce || Kitchen.Hand == FibHand.Tomato
                    ? "<b>1</b> Beef  <b>2</b> Cheese  <b>3</b> Lettuce  <b>4</b> Tomato   <b>E</b> Put back" : "Hands full";
                var s = Kitchen.Save;
                TakeWith(keyboard, 0, FibStock.Beef);
                TakeWith(keyboard, 1, FibStock.Cheese);
                TakeWith(keyboard, 2, FibStock.Lettuce);
                TakeWith(keyboard, 3, FibStock.Tomato);
                if (press) Kitchen.PutBack();
                return true;
            case Station.DryRack:
                Prompt = $"<b>E</b>  Take a potato ({Kitchen.Save.stock[(int)FibStock.Potato]} left)";
                if (press && !Kitchen.Take(FibStock.Potato)) hud.Toast(Kitchen.Save.stock[(int)FibStock.Potato] <= 0 ? "No potatoes. Order some on the computer." : "Your hands are full.");
                return true;
            case Station.Prep:
                if (Kitchen.CanChop)
                {
                    Prompt = $"Hold <b>E</b>  Cut up {HandName()}";
                    if (holding) { Kitchen.Chop(dt); Progress(Kitchen.ChopProgress); }
                    else Kitchen.StopChopping();
                }
                else Prompt = "Bring cheese, lettuce, tomatoes or potatoes to cut.";
                return true;
            case Station.Grill:
                if (Kitchen.Hand == FibHand.RawPatty) { Prompt = "<b>E</b>  Put a patty on the grill"; if (press && !Kitchen.GrillPlace()) hud.Toast("The grill is full."); }
                else if (Kitchen.GrillHasFinished()) { Prompt = "<b>E</b>  Lift the finished patties"; if (press) Kitchen.GrillCollect(); }
                else Prompt = Kitchen.Hand == FibHand.None ? "Bring raw patties from the cooler." : "Cooking...";
                return true;
            case Station.Fryer:
                if (Kitchen.FryerHasFinished()) { Prompt = "<b>E</b>  Lift the fries"; if (press) Kitchen.FryerLift(); }
                else { Prompt = $"<b>E</b>  Drop a basket ({Kitchen.Save.cutFries} cut)"; if (press && !Kitchen.FryerDrop()) hud.Toast(Kitchen.Save.cutFries <= 0 ? "Nothing cut yet. Cut potatoes at the prep tables." : "Both baskets are in."); }
                return true;
            case Station.FryBin:
                Prompt = Kitchen.Tray == null ? $"Fries ready: {Kitchen.FriesReady}. Bring a tray." : $"<b>E</b>  Add fries ({Kitchen.FriesReady} ready)";
                if (press && Kitchen.Tray != null && !Kitchen.AddFries()) hud.Toast(Kitchen.Tray.Fries ? "It already has fries." : "No fries ready.");
                return true;
            case Station.Build:
                return BuildStation(keyboard, press);
            case Station.Fountain:
                return Fountain(keyboard, holding, dt);
            case Station.Pass:
                if (Kitchen.Tray != null) { Prompt = "<b>E</b>  Set the tray on the pass"; if (press && !Kitchen.PassPut()) hud.Toast("The pass is full."); }
                else if (Kitchen.Pass.Count > 0) { Prompt = $"<b>E</b>  Take tray #{Kitchen.Pass[0].Order.Number}"; if (press) Kitchen.PassTake(); }
                else Prompt = "The pass is empty.";
                return true;
            case Station.Register:
                var waiting = Customers.AtRegister;
                if (waiting != null) { Prompt = $"<b>E</b>  Take the order and charge {TicketGenerator.Money(waiting.Order.Price)}"; if (press) TakeOrder(); }
                else Prompt = "Nobody at the register.";
                return true;
            case Station.Pickup:
                if (Kitchen.Tray != null) { Prompt = $"<b>E</b>  Hand over #{Kitchen.Tray.Order.Number}"; if (press) ServeTray(); }
                else Prompt = "Bring a finished tray here.";
                return true;
            default:
                return false;
        }
    }

    void TakeWith(Keyboard keyboard, int number, FibStock item)
    {
        if (!Pressed(keyboard, number) || Kitchen.Take(item)) return;
        hud.Toast(Kitchen.Save.stock[(int)item] <= 0 ? $"No {FibRules.StockNames[(int)item].ToLowerInvariant()}. Order some on the computer." : "Your hands are full.");
    }

    bool BuildStation(Keyboard keyboard, bool press)
    {
        if (Kitchen.Hand == FibHand.CookedPatty)
        {
            Prompt = "<b>E</b>  Put the patties on the rail";
            if (press) Kitchen.StockPatties();
            return true;
        }
        if (Kitchen.Tray == null)
        {
            var next = Kitchen.NextTicket();
            Prompt = next != null ? $"<b>E</b>  Start tray #{next.Number}: {next.Burger}" : "No tickets waiting. Take an order at the register.";
            if (press && next != null && !Kitchen.StartTray(next)) hud.Toast(Kitchen.Hand != FibHand.None ? "Your hands are full." : "No buns. Order some on the computer.");
            return true;
        }
        var order = Kitchen.Tray.Order;
        Prompt = $"#{order.Number} wants {order.Burger}.  <b>1</b> Patty  <b>2</b> Cheese  <b>3</b> Lettuce  <b>4</b> Tomato  <b>5</b> Undo  <b>6</b> Bin it";
        for (int i = 0; i < 4; i++)
            if (Pressed(keyboard, i) && !Kitchen.Add((FibTopping)i)) hud.Toast("None on the rail. Cook or cut some first.");
        if (Pressed(keyboard, 4)) Kitchen.Undo();
        if (Pressed(keyboard, 5)) { Kitchen.BinTray(); hud.Toast($"Binned tray #{order.Number}. Start it again."); }
        return true;
    }

    bool Fountain(Keyboard keyboard, bool holding, float dt)
    {
        if (Kitchen.Tray == null) { Prompt = "Bring a tray to pour a drink."; return true; }
        if (Kitchen.Tray.Drink >= 0) { Prompt = $"{FibRules.Flavors[Kitchen.Tray.Drink]} poured."; return true; }
        for (int i = 0; i < FibRules.Flavors.Length; i++) if (Pressed(keyboard, i)) flavor = i;
        Prompt = $"<b>1</b> Cola  <b>2</b> Orange  <b>3</b> Lemon   Hold <b>E</b>  Pour {FibRules.Flavors[flavor]}";
        if (holding)
        {
            if (Kitchen.Save.stock[(int)FibStock.Syrup] <= 0 && sinceLastPour <= 0) { hud.Toast("No syrup. Order some on the computer."); sinceLastPour = 2; }
            Kitchen.Pour(flavor, dt);
            Progress(Kitchen.PourProgress);
        }
        else Kitchen.StopPouring();
        sinceLastPour = Mathf.Max(0, sinceLastPour - dt);
        return true;
    }

    void OnDestroy()
    {
        Customers?.DestroyMaterials();
        if (world != null) Destroy(world);
        foreach (var item in owned) if (item != null) Destroy(item);
    }
}

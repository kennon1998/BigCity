using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>The station shop, personal wallet, five ticket pockets and scratch view.</summary>
public class GameHud : MonoBehaviour
{
    public const int Slots = 5;
    public FirstPersonWalker walker;
    public Transform rackPoint;
    public float rackRange = 2.8f;
    public HeldTicket held;
    public static readonly Vector3 BoxPoint = new Vector3(6.9f, .2f, 11.8f), ShelfPoint = new Vector3(4.6f, .2f, 2.4f);
    public TicketWallet Wallet { get; private set; }
    public long Money => Wallet?.State.money ?? 0;
    public bool JobActive => Wallet != null && Wallet.ClockedIn;
    public Vector3 JobTarget => Wallet != null && Wallet.State.jobCarrying ? ShelfPoint : BoxPoint;
    public Ticket HeldTicket => Wallet?.Pocket.ElementAtOrDefault(selected);
    public bool NearCounter => walker != null && rackPoint != null && Vector3.Distance(walker.transform.position, rackPoint.position) < rackRange;
    public bool ScratchOpen => scratch != null && scratch.IsOpen;
    bool ShopOpen => shopPanel != null && shopPanel.activeSelf;
    bool StationOpen => stationPanel != null && stationPanel.activeSelf;
    int selected;
    TicketCatalog catalog;
    Canvas canvas;
    GameObject shopPanel, stationPanel;
    TextMeshProUGUI moneyText, promptText, toastText, shopNote, stationNote;
    float toastUntil;
    string loadError;
    readonly UnityEngine.UI.Image[] slotFrames = new UnityEngine.UI.Image[Slots];
    readonly UnityEngine.UI.RawImage[] slotArt = new UnityEngine.UI.RawImage[Slots];
    readonly List<(UnityEngine.UI.Button button, TicketDef def)> buyButtons = new List<(UnityEngine.UI.Button, TicketDef)>();
    ScratchScreen scratch;
    public StationWork Work { get; private set; }
    UnityEngine.UI.Button regularButton, collectorButton, clubButton, depositButton, withdrawButton, jobButton;

    public Texture2D Art(string id) => TicketArt.Get(id).closed;
    void Start()
    {
        catalog = TicketCatalog.Load();
        try { Wallet = new TicketWallet(catalog, new TicketFileStore(Path.Combine(Application.persistentDataPath, "scratch-tickets-v1.json"))); }
        catch (Exception ex) { loadError = "Ticket progress could not be loaded. Your save has been kept. " + ex.Message; }
        BuildCanvas();
        Work = gameObject.AddComponent<StationWork>();
        Work.Build(this, canvas.transform);
        gameObject.AddComponent<TicketRackArt>().Apply();
        RefreshAll();
        if (loadError != null) { Toast(loadError); toastUntil = float.PositiveInfinity; }
    }
    public bool Buy(TicketDef def)
    {
        if (Wallet == null) { Toast(loadError); return false; }
        if (!Wallet.Purchase(def.id, Guid.NewGuid().ToString("N"), NearCounter, out var t, out string error)) { Toast(error); RefreshAll(); return false; }
        selected = Array.IndexOf(Wallet.Pocket, t);
        RefreshAll();
        Toast($"Bought {def.name}. Press F to scratch, or keep shopping.");
        return true;
    }
    public void StartJob()
    {
        if (Wallet == null || JobActive) return;
        if (!NearCounter && (Work == null || !Work.NearClock)) { Toast("Clock in at the station counter."); return; }
        if (!Wallet.StartJob(out string error)) { Toast(error); return; }
        OpenShop(false); OpenStation(false);
        Toast($"Clocked in. Stock boxes for {TicketGenerator.Money(Wallet.JobBoxPay)} each. Follow the marker to the stockroom.");
        RefreshAll();
    }
    public void ClockOut()
    {
        if (Wallet == null || !JobActive) return;
        if (!NearCounter && (Work == null || !Work.NearClock)) { Toast("Return to the time clock to clock out."); return; }
        if (!Wallet.ClockOut(out string error)) { Toast(error); return; }
        Toast($"Clocked out. {Wallet.State.jobBoxesStocked} boxes stocked / {TicketGenerator.Money(Wallet.State.jobShiftEarnings)} earned. Wages are in your wallet.");
        RefreshAll();
    }
    void ToggleJob() { if (JobActive) ClockOut(); else StartJob(); }
    public bool TryJobStep()
    {
        if (!JobActive || walker == null) return false;
        if (!Wallet.WorkStep(Work != null && Work.CanReachTarget, out bool finished, out string error))
        { if (error != null) Toast(error); return false; }
        Toast(Wallet.State.jobCarrying ? "Box picked up. Take it to the marked shelf."
            : $"Shelf stocked. +{TicketGenerator.Money(Wallet.JobBoxPay)}" + (finished ? $" / +{catalog.progression.recovery_job.rep} reputation." : ".") + " Pick up another box or clock out.");
        RefreshAll(); return true;
    }
    public void Select(int slot) { selected = Mathf.Clamp(slot, 0, Slots - 1); RefreshAll(); }
    void LockInput(bool locked) { if (walker != null) { walker.inputLocked = locked; walker.SetCursorFree(locked); } }
    public void OpenShop(bool open)
    {
        if (shopPanel == null) return;
        shopPanel.SetActive(open);
        if (open) stationPanel.SetActive(false);
        LockInput(open || StationOpen || ScratchOpen); RefreshAll();
    }
    void OpenStation(bool open)
    {
        stationPanel.SetActive(open);
        if (open) shopPanel.SetActive(false);
        LockInput(open || ShopOpen || ScratchOpen); RefreshAll();
    }
    public void StartScratching()
    {
        if (Wallet != null && Wallet.State.jobCarrying) { Toast("Stock the box or clock out before scratching a ticket."); return; }
        if (HeldTicket == null) { Toast("Pick a ticket from your pockets (1-5)."); return; }
        shopPanel.SetActive(false); stationPanel.SetActive(false); LockInput(true);
        scratch.Open(HeldTicket);
    }
    public void CloseScratch() { scratch.Close(); LockInput(false); RefreshAll(); }
    public bool RevealRegion(Ticket t, int index)
    {
        if (Wallet.Reveal(t.id, index, out string error)) return true;
        Toast(error); return false;
    }
    public bool RevealAll(Ticket t)
    {
        if (Wallet.RevealAll(t.id, out string error)) return true;
        Toast(error); return false;
    }
    public void Collect(Ticket t)
    {
        if (t == null || Wallet == null || Wallet.Find(t.id)?.settled == true) return;
        if (!Wallet.Collect(t.id, out var receipt, out string error)) { Toast(error); RefreshAll(); return; }
        long net = receipt.Total - receipt.price;
        selected = Mathf.Clamp(selected, 0, Mathf.Max(0, Wallet.Pocket.Length - 1));
        CloseScratch();
        Toast($"{receipt.def.name}: {TicketGenerator.Money(receipt.payout)} prize + {TicketGenerator.Money(receipt.rebate)} rebate. Net {(net < 0 ? "-" : "+")}{TicketGenerator.Money(Math.Abs(net))}. +{receipt.repAward} rep.");
    }
    void Update()
    {
        if (canvas == null) return;
        if (toastText.gameObject.activeSelf && Time.unscaledTime > toastUntil) toastText.gameObject.SetActive(false);
        var kb = Keyboard.current;
        bool workInput = Work != null && Work.Tick(kb, ShopOpen || StationOpen || ScratchOpen);
        if (kb == null || ScratchOpen) return;
        if (StationOpen) { if (kb.escapeKey.wasPressedThisFrame) { OpenStation(false); OpenShop(true); } return; }
        if (ShopOpen)
        {
            if (kb.escapeKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || !NearCounter) OpenShop(false);
            else if (kb.fKey.wasPressedThisFrame) StartScratching();
            else
            {
                for (int i = 0; i < catalog.tickets.Length; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) Buy(catalog.tickets[i]);
                if (kb.digit5Key.wasPressedThisFrame) ToggleJob();
            }
            return;
        }
        for (int i = 0; i < Slots; i++) if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(i);
        float wheel = Mouse.current?.scroll.ReadValue().y ?? 0;
        if (wheel != 0) Select((selected + (wheel < 0 ? 1 : Slots - 1)) % Slots);
        if (kb.fKey.wasPressedThisFrame) StartScratching();
        if (kb.eKey.wasPressedThisFrame && !workInput && NearCounter) OpenShop(true);
        promptText.text = Work?.Prompt ?? (NearCounter ? "<b>E</b>  Tickets / clock in for work" : HeldTicket != null ? "<b>F</b>  Scratch ticket" : "");
    }
    public void Toast(string text)
    {
        if (toastText == null || string.IsNullOrEmpty(text)) return;
        toastText.text = text; toastText.gameObject.SetActive(true); toastUntil = Time.unscaledTime + 5f;
    }
    void RefreshAll()
    {
        if (canvas == null) return;
        var state = Wallet?.State;
        var pocket = Wallet?.Pocket ?? Array.Empty<Ticket>();
        moneyText.text = TicketGenerator.Money(Money);
        jobButton.interactable = state != null;
        jobButton.GetComponentInChildren<TextMeshProUGUI>().text = JobActive ? "5. CLOCK OUT" : $"5. CLOCK IN / {TicketGenerator.Money(Wallet?.JobBoxPay ?? 100)} PER BOX";
        for (int i = 0; i < Slots; i++)
        {
            bool has = i < pocket.Length; slotArt[i].gameObject.SetActive(has);
            if (has) slotArt[i].texture = Art(pocket[i].definitionId);
            slotFrames[i].color = i == selected ? new Color(.96f, .75f, .2f) : new Color(.05f, .05f, .06f, .72f);
        }
        foreach (var (button, def) in buyButtons)
        {
            bool unlocked = state != null && state.reputation >= def.unlock_rep;
            button.interactable = unlocked && Money >= def.Price && pocket.Length < Slots;
            button.GetComponentInChildren<TextMeshProUGUI>().text = !unlocked ? $"UNLOCK AT {def.unlock_rep} REP" : pocket.Length == Slots ? "POCKETS FULL" : $"{def.slot}. BUY {TicketGenerator.Money(def.Price)}";
        }
        shopNote.text = $"Cash {TicketGenerator.Money(Money)}  |  Rep {state?.reputation ?? 0}  |  Saved {TicketGenerator.Money(state?.savings ?? 0)}  |  Pockets {pocket.Length}/{Slots}  |  <b>E / Esc</b> leave";
        if (state != null)
        {
            var p = catalog.progression;
            regularButton.interactable = collectorButton.interactable = state.reputation >= p.perk_unlock_rep;
            regularButton.GetComponentInChildren<TextMeshProUGUI>().text = state.perk == StationPerk.Regular ? "REGULAR SELECTED" : "REGULAR / CASH REBATE";
            collectorButton.GetComponentInChildren<TextMeshProUGUI>().text = state.perk == StationPerk.Collector ? "COLLECTOR SELECTED" : "COLLECTOR / DOUBLE REP";
            clubButton.interactable = !state.counterClub && state.reputation >= p.counter_club.unlock_rep && state.money >= long.Parse(p.counter_club.price_cents);
            clubButton.GetComponentInChildren<TextMeshProUGUI>().text = state.counterClub ? "COUNTER CLUB OWNED" : "COUNTER CLUB / $25";
            depositButton.interactable = state.money >= 500;
            withdrawButton.interactable = state.savings >= 500;
            string stamps = string.Join("\n", catalog.tickets.Select(d => $"{d.name}    {Mathf.Min(Wallet.Settlements(d.id), p.collection.settlements_per_family_stamp)}/{p.collection.settlements_per_family_stamp}"));
            stationNote.text = $"<b>{state.reputation} STATION REPUTATION</b>\nEvery settled ticket earns rep, including losses. Stocking pays {TicketGenerator.Money(Wallet.JobBoxPay)}/box and +{p.recovery_job.rep} rep every {TicketWallet.JobTrips} boxes.\n\n"
                + $"<b>PERK: {state.perk.ToString().ToUpperInvariant()}</b>\nChoose at {p.perk_unlock_rep} rep. Regular: {(state.counterClub ? 15 : 10)}% of the ticket price back. Collector: 2 rep per ticket. Changes affect future purchases.\n\n"
                + $"<b>COUNTER CLUB {(state.counterClub ? "OWNED" : "$25 / 24 REP")}</b>\nRaises Regular to 15%. Collector still earns rep only.\n\n"
                + $"<b>PROTECTED SAVINGS: {TicketGenerator.Money(state.savings)}</b>\nTickets only spend wallet cash. {(state.savings >= 5000 ? "First $50 saved! Ready for your next city venture." : "First milestone: $50 set aside.")}\n\n"
                + $"<b>TICKET ALBUM</b>\n{stamps}\n{(Wallet.HasPlaque ? "ALL FOUR STAMPS — COUNTER COLLECTOR PLAQUE EARNED" : "Settle 5 of each family to earn the cosmetic counter plaque.")}";
        }
        if (held != null) held.Show(state != null && state.jobCarrying ? null : HeldTicket, HeldTicket != null ? Art(HeldTicket.definitionId) : null);
    }
    void Choose(StationPerk p) { if (Wallet == null) return; if (!Wallet.ChoosePerk(p, out var error)) Toast(error); else Toast(p + " selected for your next purchases."); RefreshAll(); }
    void Club() { if (Wallet == null) return; if (!Wallet.BuyClub(out var error)) Toast(error); else Toast("Counter Club membership is active."); RefreshAll(); }
    void Savings(bool deposit) { if (Wallet == null) return; if (!Wallet.MoveSavings(500, deposit, out var error)) Toast(error); RefreshAll(); }

    public static RectTransform Rect(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = aMin; r.anchorMax = aMax; r.pivot = pivot; r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    public static UnityEngine.UI.Image Panel(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, Color c)
    {
        var im = Rect(name, parent, aMin, aMax, pivot, pos, size).gameObject.AddComponent<UnityEngine.UI.Image>();
        im.color = c;
        im.raycastTarget = false;
        return im;
    }

    public static TextMeshProUGUI Label(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size, string text, float fontSize, Color c, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        var t = Rect(name, parent, aMin, aMax, pivot, pos, size).gameObject.AddComponent<TextMeshProUGUI>();
        t.text = text; t.fontSize = fontSize; t.color = c; t.alignment = align; t.raycastTarget = false;
        return t;
    }

    public static UnityEngine.UI.Button Button(string name, Transform parent, Vector2 pos, Vector2 size, string text, Color c, UnityEngine.Events.UnityAction onClick, Vector2? anchor = null)
    {
        var a = anchor ?? new Vector2(.5f, .5f);
        var im = Panel(name, parent, a, a, new Vector2(.5f, .5f), pos, size, c);
        im.raycastTarget = true;
        var b = im.gameObject.AddComponent<UnityEngine.UI.Button>();
        b.targetGraphic = im;
        b.onClick.AddListener(onClick);
        var cols = b.colors; cols.disabledColor = new Color(.35f, .35f, .35f, .6f); b.colors = cols;
        Label("Text", im.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, text, 24f, Color.white).fontStyle = FontStyles.Bold;
        return b;
    }

    void BuildCanvas()
    {
        if (FindAnyObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.transform.SetParent(transform);
            es.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();   // a module added from code has no mouse actions until this runs
        }
        var go = new GameObject("GameCanvas", typeof(Canvas), typeof(UnityEngine.UI.CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
        go.transform.SetParent(transform);
        canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = go.GetComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = UnityEngine.UI.CanvasScaler.ScreenMatchMode.Expand;

        // Money, top right
        var m = Panel("Money", go.transform, Vector2.one, Vector2.one, Vector2.one, new Vector2(-28, -24), new Vector2(240, 76), new Color(.05f, .05f, .06f, .72f));
        moneyText = Label("Amount", m.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, "$5", 50f, new Color(.55f, .95f, .55f));
        moneyText.fontStyle = FontStyles.Bold;

        // Hotbar, bottom centre
        var bar = Rect("Hotbar", go.transform, new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(.5f, 0f), new Vector2(0, 24), new Vector2(Slots * 116, 148));
        for (int i = 0; i < Slots; i++)
        {
            float x = (i - (Slots - 1) / 2f) * 116f;
            var frame = Panel($"Slot{i + 1}", bar, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, 0), new Vector2(106, 148), new Color(.05f, .05f, .06f, .72f));
            slotFrames[i] = frame;
            Panel("Inner", frame.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, new Vector2(-10, -10), new Color(.1f, .1f, .12f, .9f));
            var ra = Rect("Art", frame.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, new Vector2(-14, -14)).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            ra.raycastTarget = false;
            slotArt[i] = ra;
            ra.gameObject.SetActive(false);
            var key = Panel("Key", frame.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(4, -4), new Vector2(28, 28), new Color(0, 0, 0, .75f));
            Label("Num", key.transform, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, (i + 1).ToString(), 20f, Color.white);
        }

        promptText = Label("Prompt", go.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 190), new Vector2(900, 50), "", 30f, Color.white);
        toastText = Label("Toast", go.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -5), new Vector2(1400, 60), "", 32f, new Color(1f, .93f, .7f));
        toastText.gameObject.SetActive(false);

        BuildShop(go.transform);
        BuildStation(go.transform);
        scratch = go.AddComponent<ScratchScreen>();
        scratch.Build(this, go.transform);
        toastText.transform.SetAsLastSibling();
    }

    void BuildShop(Transform parent)
    {
        shopPanel = Panel("Shop", parent, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(.025f, .035f, .045f, .98f)).gameObject;
        shopPanel.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        Label("Title", shopPanel.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -65), new Vector2(900, 70), "THE SCRATCH COUNTER", 48, Color.white).fontStyle = FontStyles.Bold;
        jobButton = Button("Job", shopPanel.transform, new Vector2(-690, -100), new Vector2(400, 64), "5. CLOCK IN / $1 PER BOX", new Color(.16f, .3f, .45f), ToggleJob, new Vector2(.5f, 1));
        Button("Station", shopPanel.transform, new Vector2(690, -100), new Vector2(400, 64), "PERKS / SAVINGS / ALBUM", new Color(.3f, .23f, .14f), () => OpenStation(true), new Vector2(.5f, 1));
        for (int i = 0; i < catalog.tickets.Length; i++)
        {
            var def = catalog.tickets[i];
            var col = Panel(def.id, shopPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2((i - 1.5f) * 444, -24), new Vector2(424, 780), new Color(.075f, .09f, .105f));
            var ra = Rect("Card", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -14), new Vector2(198, 297)).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            ra.texture = Art(def.id); ra.raycastTarget = false;
            Label("Rule", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -325), new Vector2(390, 110), ShortRule(def.id), 23, new Color(.9f, .9f, .85f));
            string odds = string.Join("\n", def.outcomes.Select(o => $"{TicketGenerator.Money(long.Parse(o.payout_cents))} — {(100m * o.weight / catalog.outcome_weight_total).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)}%"));
            Label("Odds", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -438), new Vector2(390, 245), "<b>BASE PRIZE / CHANCE</b>\n" + odds, 22, new Color(1, .87f, .55f));
            var b = Button("Buy", col.transform, new Vector2(0, 48), new Vector2(380, 66), "BUY", new Color(.13f, .46f, .29f), () => Buy(def), new Vector2(.5f, 0));
            buyButtons.Add((b, def));
        }
        Button("ScratchHeld", shopPanel.transform, new Vector2(0, 76), new Vector2(420, 58), "F. SCRATCH HELD TICKET", new Color(.2f, .34f, .45f), StartScratching, new Vector2(.5f, 0));
        shopNote = Label("Note", shopPanel.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(1800, 42), "", 24, Color.white);
        shopPanel.SetActive(false);
    }
    public static string ShortRule(string id)
    {
        switch (id)
        {
            case "double_oops": return "Match the two symbols in a row. Add both winning row prizes.";
            case "gold_teeth": return "Count filled gold teeth. Empty sockets don't count. Win one tier.";
            case "big_maybe": return "Match the big number. Win only the prize below that match.";
            default: return "Add the four cash leaves. Multiply that sum once by the center.";
        }
    }
    void BuildStation(Transform parent)
    {
        stationPanel = Panel("Station", parent, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(.025f, .035f, .045f, .99f)).gameObject;
        stationPanel.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        Label("Title", stationPanel.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -65), new Vector2(1000, 70), "STATION REGULARS", 48, Color.white);
        stationNote = Label("Details", stationPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(-260, -10), new Vector2(900, 820), "", 27, new Color(.95f, .91f, .8f), TextAlignmentOptions.TopLeft);
        var c = new Color(.16f, .37f, .35f);
        regularButton = Button("Regular", stationPanel.transform, new Vector2(530, 285), new Vector2(430, 74), "REGULAR / CASH REBATE", c, () => Choose(StationPerk.Regular));
        collectorButton = Button("Collector", stationPanel.transform, new Vector2(530, 185), new Vector2(430, 74), "COLLECTOR / DOUBLE REP", c, () => Choose(StationPerk.Collector));
        clubButton = Button("Club", stationPanel.transform, new Vector2(530, 50), new Vector2(430, 74), "COUNTER CLUB / $25", new Color(.38f, .28f, .13f), Club);
        depositButton = Button("Deposit", stationPanel.transform, new Vector2(530, -100), new Vector2(430, 74), "SET ASIDE $5", c, () => Savings(true));
        withdrawButton = Button("Withdraw", stationPanel.transform, new Vector2(530, -200), new Vector2(430, 74), "WITHDRAW $5", c, () => Savings(false));
        Button("Back", stationPanel.transform, new Vector2(530, -370), new Vector2(430, 74), "BACK TO TICKETS", new Color(.23f, .27f, .32f), () => { OpenStation(false); OpenShop(true); });
        stationPanel.SetActive(false);
    }
#if UNITY_EDITOR
    public TicketWallet UseWalletForChecks(TicketWallet replacement)
    {
        if (ScratchOpen) CloseScratch();
        var previous = Wallet; Wallet = replacement; selected = 0; Work?.ResetHold(); RefreshAll(); return previous;
    }
#endif
}

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

/// <summary>Money, the five-slot hotbar, the counter shop and the scratch screen. Built from code at startup.
/// Keys: E buy at the counter, 1-5 pick a slot, F scratch the held ticket, R reveal all.</summary>
public class GameHud : MonoBehaviour
{
    public const int Slots = 5;
    public FirstPersonWalker walker;
    public Transform rackPoint;
    public float rackRange = 2.8f;
    public HeldTicket held;

    long money = 500;   // starting cash: $5, held as integer cents
    readonly Ticket[] pocket = new Ticket[Slots];
    int selected;
    readonly System.Random rng = new System.Random();
    TicketCatalog catalog;
    readonly Dictionary<string, Texture2D> art = new Dictionary<string, Texture2D>();

    Canvas canvas;
    TextMeshProUGUI moneyText, promptText, toastText;
    float toastUntil;
    readonly UnityEngine.UI.Image[] slotFrames = new UnityEngine.UI.Image[Slots];
    readonly UnityEngine.UI.RawImage[] slotArt = new UnityEngine.UI.RawImage[Slots];
    GameObject shopPanel;
    readonly List<(UnityEngine.UI.Button button, TicketDef def)> buyButtons = new List<(UnityEngine.UI.Button, TicketDef)>();
    TextMeshProUGUI shopNote;
    ScratchScreen scratch;
    public const long JobPay = 200;
    const int JobTrips = 2;
    int jobTripsLeft;
    bool jobCarrying;
    public static readonly Vector3 BoxPoint = new Vector3(7.6f, .2f, 11.2f), ShelfPoint = new Vector3(4.6f, .2f, 2.4f);
    public bool JobActive => jobTripsLeft > 0;
    public Vector3 JobTarget => jobCarrying ? ShelfPoint : BoxPoint;

    public long Money => money;
    public Ticket HeldTicket => pocket[selected];
    bool ShopOpen => shopPanel != null && shopPanel.activeSelf;

    public Texture2D Art(string id)
    {
        if (!art.TryGetValue(id, out var t)) art[id] = t = Resources.Load<Texture2D>("Tickets/" + id);
        return t;
    }

    void Start()
    {
        catalog = TicketCatalog.Load();
        BuildCanvas();
        RefreshAll();
    }

    // ---------- Actions, also called by the automated checks ----------

    public bool Buy(TicketDef def)
    {
        if (money < def.Price) { Toast($"Not enough cash for {def.name}. Try the free job."); return false; }
        int free = System.Array.IndexOf(pocket, null);
        if (free < 0) { Toast("Your pockets are full. Scratch something first."); return false; }
        money -= def.Price;
        pocket[free] = TicketGenerator.Create(def, rng);
        selected = free;
        RefreshAll();
        Toast($"Bought {def.name} for {TicketGenerator.Money(def.Price)}. Press F to scratch.");
        return true;
    }

    /// <summary>The free recovery job: carry boxes from the stockroom to the shelves. No cost, repeatable, so being broke is never a dead end.</summary>
    public void StartJob()
    {
        if (JobActive) return;
        jobTripsLeft = JobTrips;
        jobCarrying = false;
        if (ShopOpen) OpenShop(false);
        Toast($"Shift started. Move {JobTrips} boxes from the stockroom to the shelves.");
    }

    public bool TryJobStep()
    {
        if (!JobActive || Vector3.Distance(walker.transform.position, JobTarget) > 2.2f) return false;
        if (!jobCarrying) { jobCarrying = true; Toast("Got a box. Take it to the shelves."); return true; }
        jobCarrying = false;
        jobTripsLeft--;
        if (jobTripsLeft == 0)
        {
            money += JobPay;
            RefreshAll();
            Toast($"Shift done. You earned {TicketGenerator.Money(JobPay)}.");
        }
        else Toast($"Shelf stocked. {jobTripsLeft} more.");
        return true;
    }

    public void Select(int slot)
    {
        selected = Mathf.Clamp(slot, 0, Slots - 1);
        RefreshAll();
    }

    public void OpenShop(bool open)
    {
        shopPanel.SetActive(open);
        walker.inputLocked = open;
        walker.SetCursorFree(open);
        RefreshAll();
    }

    public void StartScratching()
    {
        if (HeldTicket == null) { Toast("Hold a ticket first (1-5)."); return; }
        walker.inputLocked = true;
        walker.SetCursorFree(true);
        scratch.Open(HeldTicket, Art(HeldTicket.def.id));
    }

    public void CloseScratch()
    {
        scratch.Close();
        walker.inputLocked = false;
        walker.SetCursorFree(false);
        RefreshAll();
    }

    /// <summary>Pays the ticket's committed prize once and removes it from the hotbar.</summary>
    public void Collect(Ticket t)
    {
        int i = System.Array.IndexOf(pocket, t);
        if (i < 0) return;
        pocket[i] = null;
        money += t.payout;
        long net = t.payout - t.def.Price;
        Toast(t.payout > 0
            ? $"{t.def.name} paid {TicketGenerator.Money(t.payout)}. Net {(net >= 0 ? "+" : "-")}{TicketGenerator.Money(System.Math.Abs(net))}."
            : $"{t.def.name} paid nothing.");
        CloseScratch();
        if (money < 100 && System.Array.TrueForAll(pocket, p => p == null))
            Toast("You're broke. The counter has a free job that pays $2.");
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb == null || canvas == null) return;
        if (toastText.gameObject.activeSelf && Time.time > toastUntil) toastText.gameObject.SetActive(false);

        if (scratch.IsOpen)
        {
            if (kb.escapeKey.wasPressedThisFrame) CloseScratch();
            return;
        }
        bool near = rackPoint != null && Vector3.Distance(walker.transform.position, rackPoint.position) < rackRange;
        if (ShopOpen)
        {
            if (kb.escapeKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame || !near) OpenShop(false);
            else for (int i = 0; i < catalog.tickets.Length; i++)
                if (kb[Key.Digit1 + i].wasPressedThisFrame) Buy(catalog.tickets[i]);
            if (ShopOpen && kb[Key.Digit5].wasPressedThisFrame) StartJob();
            return;
        }
        for (int i = 0; i < Slots; i++)
            if (kb[Key.Digit1 + i].wasPressedThisFrame) Select(i);
        if (Mouse.current != null)
        {
            float wheel = Mouse.current.scroll.ReadValue().y;
            if (wheel != 0f) Select((selected + (wheel < 0f ? 1 : Slots - 1)) % Slots);
        }
        if (kb.fKey.wasPressedThisFrame) StartScratching();
        if (kb.eKey.wasPressedThisFrame && !TryJobStep() && near) OpenShop(true);
        if (JobActive)
            promptText.text = Vector3.Distance(walker.transform.position, JobTarget) <= 2.2f
                ? (jobCarrying ? "<b>E</b>  Stock the shelf" : "<b>E</b>  Pick up a box")
                : (jobCarrying ? "Job: take the box to the shelves" : "Job: get a box from the stockroom");
        else promptText.text = near ? "<b>E</b>  Buy scratch tickets" : HeldTicket != null ? "<b>F</b>  Scratch ticket" : "";
    }

    void Toast(string s)
    {
        toastText.text = s;
        toastText.gameObject.SetActive(true);
        toastUntil = Time.time + 3.5f;
    }

    void RefreshAll()
    {
        if (canvas == null) return;
        moneyText.text = TicketGenerator.Money(money);
        for (int i = 0; i < Slots; i++)
        {
            bool has = pocket[i] != null;
            slotArt[i].gameObject.SetActive(has);
            if (has) slotArt[i].texture = Art(pocket[i].def.id);
            slotFrames[i].color = i == selected ? new Color(.96f, .75f, .2f, 1f) : new Color(.05f, .05f, .06f, .72f);
        }
        foreach (var (button, def) in buyButtons) button.interactable = money >= def.Price;
        if (shopNote != null) shopNote.text = $"Cash {TicketGenerator.Money(money)}   |   Pockets {System.Array.FindAll(pocket, p => p != null).Length}/{Slots}   |   <b>1-4</b> buy   <b>5</b> job   <b>E</b> close";
        if (held != null) held.Show(HeldTicket, HeldTicket != null ? Art(HeldTicket.def.id) : null);
    }

    // ---------- UI construction ----------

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
        scaler.matchWidthOrHeight = .5f;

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
        toastText = Label("Toast", go.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -40), new Vector2(1200, 60), "", 32f, new Color(1f, .93f, .7f));
        toastText.gameObject.SetActive(false);

        BuildShop(go.transform);
        scratch = go.AddComponent<ScratchScreen>();
        scratch.Build(this, go.transform);
    }

    void BuildShop(Transform root)
    {
        shopPanel = Panel("Shop", root, Vector2.zero, Vector2.one, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(0, 0, 0, .78f)).gameObject;
        shopPanel.GetComponent<UnityEngine.UI.Image>().raycastTarget = true;
        Label("Title", shopPanel.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -24), new Vector2(1200, 70), "SCRATCH TICKETS", 54f, Color.white).fontStyle = FontStyles.Bold;
        var cat = TicketCatalog.Load();
        for (int i = 0; i < cat.tickets.Length; i++)
        {
            var def = cat.tickets[i];
            float x = (i - 1.5f) * 450f;
            var col = Panel(def.id, shopPanel.transform, new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(.5f, .5f), new Vector2(x, -30), new Vector2(430, 830), new Color(.09f, .09f, .1f, 1f));
            var ra = Rect("Card", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -12), new Vector2(214, 321)).gameObject.AddComponent<UnityEngine.UI.RawImage>();
            ra.texture = Art(def.id); ra.raycastTarget = false;
            var odds = new System.Text.StringBuilder();
            foreach (var o in def.outcomes)
                odds.AppendLine($"{TicketGenerator.Money(long.Parse(o.payout_cents))}:  {o.weight / 100f:0.##}%");
            Label("Rule", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -338), new Vector2(400, 130), def.rule, 19f, new Color(.9f, .9f, .85f));
            Label("Odds", col.transform, new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(.5f, 1), new Vector2(0, -470), new Vector2(400, 240), "<b>Chance of each prize</b>\n" + odds, 21f, new Color(1f, .9f, .6f));
            var d = def;
            var b = Button("Buy", col.transform, new Vector2(0, 54), new Vector2(370, 72), $"{i + 1}.  BUY  {TicketGenerator.Money(def.Price)}", new Color(.16f, .55f, .25f), () => Buy(d), new Vector2(.5f, 0f));
            buyButtons.Add((b, def));
        }
        Button("Job", shopPanel.transform, new Vector2(-720, -56), new Vector2(380, 64), "5.  FREE JOB: earn $2", new Color(.2f, .36f, .6f), StartJob, new Vector2(.5f, 1f));
        shopNote = Label("Note", shopPanel.transform, new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(.5f, 0), new Vector2(0, 8), new Vector2(1400, 44), "", 26f, Color.white);
        shopPanel.SetActive(false);
    }
}

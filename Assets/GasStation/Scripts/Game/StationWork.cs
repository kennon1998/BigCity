using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Clock-in point, stocking objectives, held box and deliberate hold-to-work input.</summary>
public class StationWork : MonoBehaviour
{
    public static readonly Vector3 ClockPoint = new Vector3(-5.9f, .2f, 6.2f);
    public const float WorkRange = 1.5f, HoldSeconds = 1.25f;
    public bool Carrying => hud != null && hud.JobActive && hud.Wallet.State.jobCarrying;
    public bool NearClock => CanReach(ClockPoint);
    public bool CanReachTarget => hud != null && hud.JobActive && CanReach(hud.JobTarget);
    public string Prompt { get; private set; }
    public float HoldProgress => Mathf.Clamp01(holdTime / HoldSeconds);

    GameHud hud;
    RectTransform canvasRect, marker, fill;
    GameObject shiftPanel, progressPanel, world, box, destination;
    TextMeshProUGUI status, objective, earnings, markerText;
    readonly List<Material> materials = new List<Material>();
    float holdTime;
    bool needsRelease;

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        canvasRect = (RectTransform)parent;
        var ink = new Color(.025f, .055f, .065f, .93f);
        var mint = new Color(.48f, .93f, .77f);
        shiftPanel = GameHud.Panel("Shift", parent, Vector2.up, Vector2.up, Vector2.up,
            new Vector2(28, -90), new Vector2(440, 190), ink).gameObject;
        GameHud.Panel("Accent", shiftPanel.transform, Vector2.up, Vector2.one, Vector2.up,
            Vector2.zero, new Vector2(0, 4), mint);
        status = GameHud.Label("Status", shiftPanel.transform, Vector2.up, Vector2.up, Vector2.up,
            new Vector2(22, -18), new Vector2(396, 32), "", 25, mint, TextAlignmentOptions.Left);
        status.fontStyle = FontStyles.Bold;
        objective = GameHud.Label("Objective", shiftPanel.transform, Vector2.up, Vector2.up, Vector2.up,
            new Vector2(22, -58), new Vector2(396, 64), "", 25, Color.white, TextAlignmentOptions.TopLeft);
        earnings = GameHud.Label("Earnings", shiftPanel.transform, Vector2.up, Vector2.up, Vector2.up,
            new Vector2(22, -133), new Vector2(396, 42), "", 21, new Color(.83f, .86f, .81f), TextAlignmentOptions.Left);

        marker = GameHud.Panel("WorkMarker", parent, Vector2.one * .5f, Vector2.one * .5f, Vector2.one * .5f,
            Vector2.zero, new Vector2(290, 66), ink).rectTransform;
        markerText = GameHud.Label("Target", marker, Vector2.zero, Vector2.one, Vector2.one * .5f,
            Vector2.zero, new Vector2(-16, -8), "", 23, mint);
        markerText.fontStyle = FontStyles.Bold;
        progressPanel = GameHud.Panel("WorkProgress", parent, new Vector2(.5f, 0), new Vector2(.5f, 0), Vector2.one * .5f,
            new Vector2(0, 258), new Vector2(400, 12), ink).gameObject;
        fill = GameHud.Panel("Fill", progressPanel.transform, Vector2.zero, Vector2.up, Vector2.zero,
            Vector2.zero, Vector2.zero, mint).rectTransform;
        progressPanel.SetActive(false);

        world = new GameObject("StationWorkProps");
        world.transform.SetParent(transform, false);
        var dark = Material(new Color(.07f, .15f, .17f));
        var green = Material(new Color(.25f, .77f, .59f));
        var cardboard = Material(new Color(.58f, .38f, .2f));
        var tape = Material(new Color(.85f, .73f, .48f));
        Prop("TimeClock", world.transform, new Vector3(-7.03f, 1.36f, 6.08f), new Vector3(.22f, .5f, .58f), dark);
        Prop("ClockScreen", world.transform, new Vector3(-6.91f, 1.4f, 6.08f), new Vector3(.015f, .3f, .48f), green);
        var clockCanvas = new GameObject("ClockSign", typeof(Canvas));
        clockCanvas.transform.SetParent(world.transform, false);
        clockCanvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        var clockRect = (RectTransform)clockCanvas.transform;
        clockRect.sizeDelta = new Vector2(240, 140);
        clockRect.SetPositionAndRotation(new Vector3(-6.895f, 1.4f, 6.08f), Quaternion.Euler(0, -90, 0));
        clockRect.localScale = Vector3.one * .002f;
        GameHud.Label("ClockLabel", clockRect, Vector2.zero, Vector2.one, Vector2.one * .5f,
            Vector2.zero, Vector2.zero, "STAFF\nTIME CLOCK", 34, new Color(.03f, .1f, .09f)).fontStyle = FontStyles.Bold;
        Prop("ClockFloorMarker", world.transform, ClockPoint - Vector3.up * .025f, new Vector3(1, .015f, 1), green, PrimitiveType.Cylinder);
        destination = Prop("StockingFloorMarker", world.transform, GameHud.BoxPoint, new Vector3(1.1f, .015f, 1.1f), green, PrimitiveType.Cylinder);

        box = new GameObject("CarriedStockBox");
        box.transform.SetParent(world.transform, false);
        Prop("Carton", box.transform, Vector3.zero, new Vector3(.46f, .34f, .34f), cardboard);
        Prop("Tape", box.transform, new Vector3(0, .172f, 0), new Vector3(.09f, .006f, .345f), tape);
        box.SetActive(false);
        foreach (var character in hud.walker.characters)
        {
            var pose = character.GetComponent<HoldPose>();
            if (pose != null) pose.work = this;
        }
    }

    Material Material(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        material.SetFloat("_Smoothness", .25f);
        materials.Add(material);
        return material;
    }

    static GameObject Prop(string name, Transform parent, Vector3 position, Vector3 size, Material material, PrimitiveType shape = PrimitiveType.Cube)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localScale = size;
        var collider = go.GetComponent<Collider>();
        collider.enabled = false;
        Destroy(collider);
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    bool CanReach(Vector3 point)
    {
        if (hud == null || hud.walker == null) return false;
        Vector3 player = hud.walker.transform.position;
        if (Vector3.Distance(player, point) > WorkRange) return false;
        // A nearby stockroom wall or shelf must not let the player work through it.
        return !Physics.Linecast(player + Vector3.up, point + Vector3.up, ~0, QueryTriggerInteraction.Ignore);
    }

    public void ResetHold() { holdTime = 0; needsRelease = false; }

    /// <summary>Released/cancelled holds never earn cash; a completed hold needs a new press.</summary>
    public bool HoldWork(bool pressed, float deltaTime)
    {
        if (!pressed) { ResetHold(); return false; }
        if (!CanReachTarget || hud.walker.inputLocked || hud.walker.Speed > .3f) { holdTime = 0; return false; }
        if (needsRelease) return false;
        holdTime += Mathf.Max(0, deltaTime);
        if (holdTime < HoldSeconds) return false;
        holdTime = 0;
        needsRelease = true;
        return hud.TryJobStep();
    }

    // Called by GameHud so world E input has one owner, including when a menu is open.
    public bool Tick(Keyboard keyboard, bool blocked)
    {
        Prompt = null;
        bool available = hud.Wallet != null;
        shiftPanel.SetActive(!blocked && available);
        marker.gameObject.SetActive(!blocked && available);
        progressPanel.SetActive(false);
        destination.SetActive(hud.JobActive);
        if (hud.JobActive) destination.transform.position = hud.JobTarget - Vector3.up * .025f;
        if (blocked || !available) { ResetHold(); return false; }

        bool atClock = NearClock;
        if (atClock)
        {
            ResetHold();
            Prompt = hud.JobActive ? "<b>E</b>  Clock out / keep your wages" : $"<b>E</b>  Clock in / {TicketGenerator.Money(hud.Wallet.JobBoxPay)} per box";
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            {
                if (hud.JobActive) hud.ClockOut(); else hud.StartJob();
            }
        }
        else
        {
            HoldWork(keyboard != null && keyboard.eKey.isPressed, Time.deltaTime);
            if (CanReachTarget) Prompt = Carrying ? "Hold <b>E</b>  Stock the shelf" : "Hold <b>E</b>  Pick up a stock box";
        }
        if (holdTime > 0)
        {
            progressPanel.SetActive(true);
            fill.anchorMax = new Vector2(HoldProgress, 1);
        }
        var state = hud.Wallet.State;
        status.text = hud.JobActive ? "ON SHIFT / STOCKING" : "STATION WORK / CLOCK IN";
        objective.text = hud.JobActive ? (Carrying ? "Carry the box to the marked shelf.\nHold E to stock it." : "Collect a box in the stockroom.\nHold E to pick it up.")
            : "Earn cash stocking the shelves.\nFind the time clock at the counter.";
        earnings.text = hud.JobActive ? $"{state.jobBoxesStocked} stocked / {TicketGenerator.Money(state.jobShiftEarnings)} earned\nClock out at the counter anytime."
            : $"{TicketGenerator.Money(hud.Wallet.JobBoxPay)} per box / +{hud.Wallet.Catalog.progression.recovery_job.rep} rep per {TicketWallet.JobTrips} boxes\nNo fee. Work as long as you like.";
        UpdateMarker(hud.JobActive ? hud.JobTarget : ClockPoint, hud.JobActive ? (Carrying ? "STOCK THE SHELF" : "STOCKROOM / PICK UP") : "STAFF TIME CLOCK");
        return atClock || CanReachTarget;
    }

    void UpdateMarker(Vector3 target, string title)
    {
        var camera = hud.walker.eye.GetComponent<Camera>();
        if (camera == null) return;
        Vector3 view = camera.WorldToViewportPoint(target + Vector3.up * 1.55f);
        bool behind = view.z <= 0;
        if (behind) { view.x = 1f - view.x; view.y = .3f; }
        view.x = Mathf.Clamp(view.x, .12f, .88f);
        view.y = Mathf.Clamp(view.y, .3f, .8f);
        var screen = camera.ViewportToScreenPoint(new Vector3(view.x, view.y, 1));
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screen, null, out var point);
        marker.anchoredPosition = point;
        int distance = Mathf.CeilToInt(Vector3.Distance(hud.walker.transform.position, target));
        markerText.text = $"{title}\n{(behind ? "TURN AROUND / " : "")}{distance} m";
    }

    void LateUpdate()
    {
        if (box == null) return;
        box.SetActive(Carrying);
        if (!Carrying) return;
        var walker = hud.walker;
        var body = walker.ActiveBody;
        if (!walker.thirdPerson)
        {
            box.transform.SetPositionAndRotation(walker.eye.TransformPoint(new Vector3(0, -.33f, .62f)), walker.eye.rotation);
        }
        else if (body != null)
        {
            var animator = walker.ActiveAnimator;
            var chest = animator != null ? animator.GetBoneTransform(HumanBodyBones.Chest) : null;
            var center = (chest != null ? chest.position : walker.transform.position + Vector3.up * 1.2f) - Vector3.up * .2f;
            box.transform.SetPositionAndRotation(center + body.forward * .4f, body.rotation);
        }
    }

    void OnDestroy()
    {
        if (world != null) Destroy(world);
        foreach (var material in materials) if (material != null) Destroy(material);
    }
}

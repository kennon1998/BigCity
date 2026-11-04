using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Clock-in point, stocking objectives, held box and deliberate hold-to-work input.</summary>
public class StationWork : MonoBehaviour
{
    public static readonly Vector3 ClockPoint = new Vector3(-6.2f, .2f, 5.7f);
    static readonly Vector3 ManagerPoint = new Vector3(-8.82f, .16f, 5.7f);
    public const float WorkRange = 1.5f, PlaceSeconds = .3f;
    const float BoxShelfY = 1.09f, BoxShelfZ = 13.42f, BoxPointZ = 12.65f, BoxHeight = .42f, BoxPitch = .625f, SellEvery = 11f;
    // The stockroom shelving's five units, nearest the door first, matching build_interior.py.
    static readonly float[] ShelfUnitsX = { 1.7f, -1.1f, -3.9f, -6.7f, -9.5f };
    const int BoxesPerUnit = 4;
    public bool Carrying => hud != null && hud.JobActive && hud.Wallet.State.jobCarrying;
    public bool NearClock => CanReach(ClockPoint);
    public bool CanReachTarget => hud != null && hud.JobActive && (Carrying
        ? Target != null && hud.Wallet.HasRoom(Target.Id) && Target.OnFace(hud.walker.transform.position) && CanReach(Target.ClosestPoint(hud.walker.transform.position))
        : NearBox != null);
    public IReadOnlyList<StockBox> Boxes => boxes;
    public StockBox NearBox => NearestBox();
    public IReadOnlyList<StockingLayout.Position> StockingPositions => stockingPositions;
    public StockingLayout.Position Target => NearestTarget();
    public Vector3 TargetPoint => Carrying ? (Target?.Point ?? BoxFor(hud.Wallet.State.jobProduct).Point) : WantedBox.Point;
    public string TargetSectionId => Target?.Id;
    readonly List<StockingLayout.Position> stockingPositions = new List<StockingLayout.Position>();
    string holdTarget;
    readonly List<StockBox> boxes = new List<StockBox>();
    StockedShelves shelves;
    GameObject shelfGlow;
    float sellTimer = SellEvery;

    public sealed class StockBox { public string Product; public Vector3 Point; }
    StockBox BoxFor(string product) => boxes.Find(b => b.Product == product) ?? boxes[0];

    // The product running lowest across its shelf spots is the one the marker asks for.
    StockBox WantedBox
    {
        get
        {
            StockBox wanted = boxes[0];
            float lowest = float.PositiveInfinity;
            foreach (var box in boxes)
            {
                int have = 0, room = 0;
                foreach (var section in StockingLayout.SectionsFor(box.Product)) { have += hud.Wallet.UnitsOn(section.id); room += StockingLayout.Capacity(section.id); }
                float fill = room == 0 ? 1 : (float)have / room;
                if (fill < lowest) { lowest = fill; wanted = box; }
            }
            return wanted;
        }
    }

    StockBox NearestBox()
    {
        if (hud == null || hud.walker == null || !hud.JobActive) return null;
        StockBox nearest = null;
        float best = float.PositiveInfinity;
        Vector3 player = hud.walker.transform.position;
        foreach (var box in boxes)
        {
            float distance = (player - box.Point).sqrMagnitude;
            if (distance < best && CanReach(box.Point)) { best = distance; nearest = box; }
        }
        return nearest;
    }

    StockingLayout.Position NearestTarget()
    {
        if (!Carrying || hud.walker == null) return null;
        StockingLayout.Position nearest = null, reachable = null;
        float best = float.PositiveInfinity, bestReachable = float.PositiveInfinity;
        Vector3 player = hud.walker.transform.position;
        int Stocked(StockingLayout.Position p) => hud.Wallet.UnitsOn(p.Id);
        // Rows of the same product can share a floor approach. Fill the less-stocked row on an exact tie.
        bool Better(float distance, float previous, StockingLayout.Position candidate, StockingLayout.Position current)
            => distance < previous || (distance == previous && current != null && Stocked(candidate) < Stocked(current));
        foreach (var position in stockingPositions)
        {
            if (position.Section.sku != hud.Wallet.State.jobProduct || !hud.Wallet.HasRoom(position.Id)) continue;
            var closest = position.ClosestPoint(player);
            float distance = (player - closest).sqrMagnitude;
            if (Better(distance, best, position, nearest)) { best = distance; nearest = position; }
            if (Better(distance, bestReachable, position, reachable) && position.OnFace(player) && CanReach(closest))
            { bestReachable = distance; reachable = position; }
        }
        return reachable ?? nearest;
    }
    public string Prompt { get; private set; }
    public float HoldProgress => Mathf.Clamp01(holdTime / PlaceSeconds);

    GameHud hud;
    RectTransform canvasRect, marker, fill;
    GameObject shiftPanel, progressPanel, world, box, destination, clockMarker;
    Texture2D ringTexture;
    TextMeshProUGUI status, objective, earnings, markerText;
    readonly List<Material> materials = new List<Material>();
    readonly List<Mesh> meshes = new List<Mesh>();
    float holdTime;
    bool needsRelease;

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        stockingPositions.AddRange(StockingLayout.FindPositions());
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
        var cardboard = Material(new Color(.58f, .38f, .2f));
        var tape = Material(new Color(.85f, .73f, .48f));
        StationManager.Spawn(hud.walker.characters[0], world.transform, ManagerPoint, ClockPoint, materials);
        ringTexture = RingTexture();
        var ring = new Material(Shader.Find("Sprites/Default")) { mainTexture = ringTexture, color = new Color(.62f, .95f, .82f, .5f) };
        materials.Add(ring);
        clockMarker = FloorRing("ClockFloorMarker", ClockPoint - Vector3.up * .025f, ring);
        destination = FloorRing("StockingFloorMarker", GameHud.BoxPoint, ring);
        var glow = new Material(Shader.Find("Sprites/Default")) { color = new Color(.5f, 1f, .75f, .22f) };
        materials.Add(glow);
        shelfGlow = Prop("ShelfSpotGlow", world.transform, Vector3.zero, Vector3.one, glow, PrimitiveType.Quad);
        shelfGlow.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        BuildStockWall(cardboard, tape);
        Material products = null;
        foreach (var renderer in FindObjectsByType<MeshRenderer>())
            if (renderer.name.StartsWith("Products_")) { products = renderer.sharedMaterial; break; }
        if (products != null)
        {
            shelves = gameObject.AddComponent<StockedShelves>();
            shelves.Build(products);
            LabelStockWall(products);
        }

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

    GameObject FloorRing(string name, Vector3 position, Material material)
    {
        var ring = Prop(name, world.transform, position, new Vector3(1.2f, 1.2f, 1), material, PrimitiveType.Quad);
        ring.transform.localRotation = Quaternion.Euler(90, 0, 0);
        ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ring;
    }

    // A thin soft ring around a barely-there fill, so the floor stays visible through it.
    static Texture2D RingTexture()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x - size / 2f + .5f, y - size / 2f + .5f).magnitude / (size / 2f);
                float ring = Mathf.Exp(-Mathf.Pow((d - .84f) / .07f, 2));
                float fill = d < .84f ? .16f : 0;
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(Mathf.Max(ring, fill))));
            }
        texture.Apply();
        return texture;
    }

    // One labeled carton per product, side by side on the stockroom shelving at waist height.
    void BuildStockWall(Material cardboard, Material tape)
    {
        var products = StockingLayout.Products;
        for (int i = 0; i < products.Length; i++)
        {
            int unit = i / BoxesPerUnit, spot = BoxesPerUnit - 1 - i % BoxesPerUnit;
            float x = ShelfUnitsX[unit] + .05f + (spot + .5f) * BoxPitch;
            var stack = new GameObject("StockStack_" + products[i]);
            stack.transform.SetParent(world.transform, false);
            stack.transform.localPosition = new Vector3(x, BoxShelfY, BoxShelfZ);
            stack.transform.localRotation = Quaternion.Euler(0, 180, 0);      // the label faces the aisle
            Prop("Carton", stack.transform, new Vector3(0, BoxHeight / 2, 0), new Vector3(.56f, BoxHeight - .01f, .5f), cardboard);
            Prop("Tape", stack.transform, new Vector3(0, BoxHeight - .004f, 0), new Vector3(.08f, .006f, .505f), tape);
            var label = new GameObject("Name", typeof(TextMeshPro));
            label.transform.SetParent(stack.transform, false);
            label.transform.localPosition = new Vector3(0, .33f, .256f);
            label.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var text = label.GetComponent<TextMeshPro>();
            text.rectTransform.sizeDelta = new Vector2(.54f, .12f);
            text.text = StockingLayout.Label(products[i]).ToUpperInvariant();
            text.fontSize = .9f;
            text.enableAutoSizing = true;
            text.fontSizeMin = .4f;
            text.fontSizeMax = .9f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(.1f, .06f, .03f);
            boxes.Add(new StockBox { Product = products[i], Point = new Vector3(x, StockingLayout.FloorPoint, BoxPointZ) });
        }
    }

    // A picture of the product on each stack, cut from the same label sheet the shelves use.
    void LabelStockWall(Material products)
    {
        var data = StockingLayout.Data;
        float cell = 1f / data.atlasCells;
        foreach (var label in data.labels)
        {
            var stack = world.transform.Find("StockStack_" + label.sku);
            if (stack == null) continue;
            float u = label.cellX * cell, v = label.cellY * cell;
            const float w = .1f, h = .11f;
            var mesh = new Mesh { name = "Box label" };
            mesh.vertices = new[] { new Vector3(w, -h, 0), new Vector3(w, h, 0), new Vector3(-w, h, 0), new Vector3(-w, -h, 0) };
            mesh.uv = new[] { new Vector2(u, v), new Vector2(u, v + cell), new Vector2(u + cell, v + cell), new Vector2(u + cell, v) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            meshes.Add(mesh);
            var picture = new GameObject("Picture", typeof(MeshFilter), typeof(MeshRenderer));
            picture.transform.SetParent(stack, false);
            picture.transform.localPosition = new Vector3(0, .15f, .256f);
            picture.GetComponent<MeshFilter>().sharedMesh = mesh;
            picture.GetComponent<MeshRenderer>().sharedMaterial = products;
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

    public void ResetHold() { holdTime = 0; needsRelease = false; holdTarget = null; }

    /// <summary>Released/cancelled holds never earn cash; a completed hold needs a new press.</summary>
    public bool HoldWork(bool pressed, float deltaTime)
    {
        if (!pressed) { ResetHold(); return false; }
        bool puttingBack = Carrying && !CanReachTarget && NearBox != null;
        if ((!CanReachTarget && !puttingBack) || hud.walker.inputLocked || hud.walker.Speed > .3f) { holdTime = 0; holdTarget = null; return false; }
        if (needsRelease) return false;
        string target = puttingBack ? "putback" : Carrying ? hud.Wallet.State.jobBoxId + "/" + TargetSectionId : "pickup/" + NearBox.Product;
        if (holdTarget != target) { holdTime = 0; holdTarget = target; }
        holdTime += Mathf.Max(0, deltaTime);
        // Holding E keeps placing items, one after another. Picking up and putting back are instant, and each needs a fresh press.
        bool placing = Carrying && !puttingBack;
        if (placing && holdTime < PlaceSeconds) return false;
        holdTime = 0;
        bool done = hud.TryJobStep();
        needsRelease = !placing || !Carrying;
        return done;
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
        clockMarker.SetActive(!hud.JobActive);
        if (hud.JobActive) destination.transform.position = hud.JobTarget - Vector3.up * .025f;
        if (blocked || !available) { ResetHold(); return false; }

        bool atClock = NearClock;
        if (atClock)
        {
            ResetHold();
            Prompt = hud.JobActive ? "<b>E</b>  Talk to the manager / clock out (an open box goes back)" : $"<b>E</b>  Talk to the manager / clock in, {TicketGenerator.Money(hud.Wallet.JobBoxPay)} per box";
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            {
                if (hud.JobActive) hud.ClockOut(); else hud.StartJob();
            }
        }
        else
        {
            HoldWork(keyboard != null && keyboard.eKey.isPressed, Time.deltaTime);
            if (CanReachTarget) Prompt = Carrying ? $"Hold <b>E</b>  Stock {StockingLayout.Label(hud.Wallet.State.jobProduct)} / {hud.Wallet.State.jobUnits} left in box"
                : $"<b>E</b>  Pick up {StockingLayout.Label(NearBox.Product)} box";
            else if (Carrying && NearBox != null) Prompt = "<b>E</b>  Put the box back";
        }
        if (holdTime > 0)
        {
            progressPanel.SetActive(true);
            fill.anchorMax = new Vector2(HoldProgress, 1);
        }
        var state = hud.Wallet.State;
        UpdateShelfGlow();
        if (hud.JobActive && (sellTimer -= Time.deltaTime) <= 0)
        {
            sellTimer = SellEvery;
            hud.Wallet.SellUnit(out _);
        }
        status.text = hud.JobActive ? "ON SHIFT / STOCKING" : "STATION WORK / CLOCK IN";
        objective.text = hud.JobActive ? (Carrying ? $"Shelve {StockingLayout.Label(state.jobProduct)} in its marked spot.\n{state.jobUnits} left. Hold E to keep placing." : $"Running low: {StockingLayout.Label(WantedBox.Product)}.\nGrab any box from the stockroom shelves.")
            : "Earn cash stocking the shelves.\nTalk to the manager behind the counter.";
        earnings.text = hud.JobActive ? $"{state.jobBoxesStocked} stocked / {TicketGenerator.Money(state.jobShiftEarnings)} earned\nClock out with the manager anytime."
            : $"{TicketGenerator.Money(hud.Wallet.JobBoxPay)} per box\nNo fee. Work as long as you like.";
        UpdateMarker(hud.JobActive ? hud.JobTarget : ClockPoint, hud.JobActive ? (Carrying ? (Target != null ? $"{StockingLayout.Label(state.jobProduct).ToUpperInvariant()} / SHELF {Target.Section.level + 1}" : "SHELF FULL / PUT IT BACK") : $"GET {StockingLayout.Label(WantedBox.Product).ToUpperInvariant()} BOX") : "MANAGER");
        return atClock || CanReachTarget || (Carrying && NearBox != null);
    }

    // Lights the exact stretch of shelf this box belongs on.
    void UpdateShelfGlow()
    {
        var spot = Target;
        shelfGlow.SetActive(spot != null);
        if (spot == null) return;
        var section = spot.Section;
        shelfGlow.transform.SetPositionAndRotation(new Vector3(section.surfaceX + section.normalX * .02f, section.shelfY + .17f, section.centerZ), Quaternion.LookRotation(-spot.Normal));
        shelfGlow.transform.localScale = new Vector3(section.halfWidth * 2, .34f, 1);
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

    void Update()
    {
        if (shelves != null && hud != null && hud.Wallet != null) shelves.Show(hud.Wallet);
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
        foreach (var mesh in meshes) if (mesh != null) Destroy(mesh);
        if (ringTexture != null) Destroy(ringTexture);
    }
}

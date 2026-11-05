using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Scoring and route rules for the paper round, with no scene dependency so the checks can run them directly.</summary>
public static class PaperRules
{
    public enum Grade { Perfect, Good, Yard, Miss }
    public readonly struct Door
    {
        public readonly Vector3 Point, Out;
        public Door(float x, float z, float outX, float outZ) { Point = new Vector3(x, 0, z); Out = new Vector3(outX, 0, outZ); }
    }

    // Front doors of Area 1's 28 houses, read from GasStation_Blockout.blend: x, z and the way each door faces.
    public static readonly Door[] Doors =
    {
        new Door(-70.55f, -21.86f, 0, -1), new Door(-66.34f, 4.25f, 1, 0), new Door(-66.84f, 26.8f, 1, 0), new Door(-67.14f, 54.95f, 1, 0),
        new Door(-66.34f, 79.75f, 1, 0), new Door(-66.84f, 105.2f, 1, 0), new Door(-67.14f, 125.05f, 1, 0), new Door(-42.66f, -18.75f, -1, 0),
        new Door(-42.16f, 11.2f, -1, 0), new Door(-41.86f, 31.05f, -1, 0), new Door(-9.75f, 41.66f, 0, 1), new Door(19.2f, 41.16f, 0, 1),
        new Door(-33.95f, 65.14f, 0, -1), new Door(-7.25f, 64.34f, 0, -1), new Door(11.8f, 64.84f, 0, -1), new Door(-33.95f, 98.36f, 0, 1),
        new Door(-7.25f, 99.16f, 0, 1), new Door(18.2f, 98.66f, 0, 1), new Door(-32.05f, 123.14f, 0, -1), new Door(-10.75f, 122.34f, 0, -1),
        new Door(11.8f, 122.84f, 0, -1), new Door(-102.75f, -21.86f, 0, -1), new Door(-108.46f, 4.25f, -1, 0), new Door(-107.96f, 33.2f, -1, 0),
        new Door(-107.66f, 53.05f, -1, 0), new Door(-108.46f, 76.25f, -1, 0), new Door(-107.96f, 98.8f, -1, 0), new Door(-107.66f, 125.05f, -1, 0),
    };

    public const float PerfectReach = 1.8f, GoodReach = 4f, YardReach = 8f, DoorstepOut = 3f;
    public const long PerfectPay = 100, GoodPay = 75, YardPay = 40, StreakStep = 25, OnTimeBonus = 150, NoWasteBonus = 50;
    public const int Spares = 2, FirstRoute = 6, BiggestRoute = 10, MaxStreakSteps = 3;
    const float RouteRunSpeed = 4.6f, SecondsPerPaper = 4f, TimerFloor = 45f;

    /// <summary>The spot a perfect paper lands on: the front path, clear of porch roofs. The height comes from the scene.</summary>
    public static Vector3 Doorstep(Door door) => door.Point + door.Out * DoorstepOut;

    public static Grade GradeFor(float distance)
        => distance <= PerfectReach ? Grade.Perfect : distance <= GoodReach ? Grade.Good : distance <= YardReach ? Grade.Yard : Grade.Miss;

    public static long Pay(Grade grade, int streak)
    {
        switch (grade)
        {
            case Grade.Perfect: return PerfectPay + StreakStep * Mathf.Clamp(streak - 1, 0, MaxStreakSteps);
            case Grade.Good: return GoodPay;
            case Grade.Yard: return YardPay;
            default: return 0;
        }
    }

    public static long FinishBonus(bool onTime, int delivered, int subscribers, int wasted)
        => delivered < subscribers ? 0 : (onTime ? OnTimeBonus : 0) + (wasted == 0 ? NoWasteBonus : 0);

    public static int RouteSize(int routesDone) => Mathf.Min(FirstRoute + routesDone, BiggestRoute);

    /// <summary>A walkable cluster of houses: one of the houses nearest the stand, then that house's closest neighbours.</summary>
    public static List<int> PickRoute(int routesDone, Vector3 stand, System.Random random)
    {
        int size = RouteSize(routesDone);
        var byStand = new List<int>();
        for (int i = 0; i < Doors.Length; i++) byStand.Add(i);
        byStand.Sort((a, b) => Flat(stand, Doors[a].Point).CompareTo(Flat(stand, Doors[b].Point)));
        // Early routes stay by the station; later ones may start further up the neighbourhood.
        int seed = byStand[random.Next(Mathf.Min(4 + routesDone * 3, Doors.Length))];
        var byHouse = new List<int>();
        for (int i = 0; i < Doors.Length; i++) byHouse.Add(i);
        byHouse.Sort((a, b) => Flat(Doors[seed].Point, Doors[a].Point).CompareTo(Flat(Doors[seed].Point, Doors[b].Point)));
        return byHouse.GetRange(0, size);
    }

    /// <summary>Seconds for the on-time bonus: a brisk walk along a nearest-house path, plus time to aim each throw.</summary>
    public static float TimeAllowed(IReadOnlyList<int> route, Vector3 stand)
    {
        var left = new List<int>(route);
        Vector3 at = stand;
        float length = 0;
        while (left.Count > 0)
        {
            int best = 0;
            for (int i = 1; i < left.Count; i++)
                if (Flat(at, Doors[left[i]].Point) < Flat(at, Doors[left[best]].Point)) best = i;
            length += Flat(at, Doors[left[best]].Point);
            at = Doors[left[best]].Point;
            left.RemoveAt(best);
        }
        return Mathf.Max(TimerFloor, length / RouteRunSpeed + route.Count * SecondsPerPaper);
    }

    public static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0; return Vector3.Distance(a, b); }
}

/// <summary>Area 1's paper round: take a bundle from the stand, then throw a paper onto every marked doorstep. Hold the left mouse button to wind up, release to throw.</summary>
public class PaperRoute : MonoBehaviour
{
    public static readonly Vector3 StandPoint = new Vector3(-5.4f, 0f, -.8f);     // against the store front, beside the window
    public const float StandReach = 2.2f;
    const float MinSpeed = 8f, MaxSpeed = 19f, WindUpSeconds = .9f, Gravity = 9.81f, MinLift = 12f, MaxLift = 52f, LiftFromCamera = 16f, RoofHeight = 2.5f, ThrowPose = .2f;
    const int ArcSteps = 90;
    const float ArcStep = .04f;

    public bool Active { get; private set; }
    public string Prompt { get; private set; }
    public int PapersLeft { get; private set; }
    public int Delivered { get; private set; }
    public int Wasted { get; private set; }
    public int Streak { get; private set; }
    public long RoutePay { get; private set; }
    public float TimeLeft { get; private set; }
    public IReadOnlyList<Stop> Stops => stops;
    public bool NearStand => hud != null && hud.walker != null && PaperRules.Flat(hud.walker.transform.position, standOnGround) <= StandReach;
    public bool WindingUp => charge >= 0;
    public int InFlight => flying.Count;

    public sealed class Stop { public int Door; public Vector3 Doorstep, Facing; public bool Done; public GameObject Ring, Beam; }
    sealed class Paper { public Transform Body; public Vector3 Velocity; public int Bounces; }

    GameHud hud;
    RectTransform canvasRect, marker;
    GameObject panel, world, handPaper;
    TextMeshProUGUI title, line, tally, markerText;
    LineRenderer arc;
    Transform landing;
    Material paperMaterial, bandMaterial, ringMaterial, beamMaterial, landingMaterial;
    Texture2D ringTexture, paperTexture;
    Mesh ringMesh;
    readonly List<Stop> stops = new List<Stop>();
    readonly List<Paper> flying = new List<Paper>();
    readonly List<GameObject> landed = new List<GameObject>();
    readonly List<Object> owned = new List<Object>();
    readonly RaycastHit[] hits = new RaycastHit[12];
    readonly Vector3[] arcPoints = new Vector3[ArcSteps];
    readonly System.Random random = new System.Random();
    Vector3 standOnGround;
    float charge = -1, throwPoseLeft;
    Collider playerCollider;

    public void Build(GameHud owner, Transform parent)
    {
        hud = owner;
        canvasRect = (RectTransform)parent;
        playerCollider = hud.walker.GetComponent<Collider>();
        var ink = new Color(.025f, .055f, .065f, .93f);
        var amber = new Color(.98f, .8f, .36f);
        panel = GameHud.Panel("PaperRoute", parent, Vector2.up, Vector2.up, Vector2.up, new Vector2(28, -90), new Vector2(440, 170), ink).gameObject;
        GameHud.Panel("Accent", panel.transform, Vector2.up, Vector2.one, Vector2.up, Vector2.zero, new Vector2(0, 4), amber);
        title = GameHud.Label("Title", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(22, -16), new Vector2(396, 32), "", 25, amber, TextAlignmentOptions.Left);
        title.fontStyle = FontStyles.Bold;
        line = GameHud.Label("Line", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(22, -54), new Vector2(396, 62), "", 24, Color.white, TextAlignmentOptions.TopLeft);
        tally = GameHud.Label("Tally", panel.transform, Vector2.up, Vector2.up, Vector2.up, new Vector2(22, -122), new Vector2(396, 36), "", 21, new Color(.83f, .86f, .81f), TextAlignmentOptions.Left);
        marker = GameHud.Panel("PaperMarker", parent, Vector2.one * .5f, Vector2.one * .5f, Vector2.one * .5f, Vector2.zero, new Vector2(250, 62), ink).rectTransform;
        markerText = GameHud.Label("Target", marker, Vector2.zero, Vector2.one, Vector2.one * .5f, Vector2.zero, new Vector2(-16, -8), "", 22, amber);
        markerText.fontStyle = FontStyles.Bold;
        panel.SetActive(false);
        marker.gameObject.SetActive(false);

        world = new GameObject("PaperRouteProps");
        world.transform.SetParent(transform, false);
        BuildMaterials();
        BuildStand();
        handPaper = MakePaper("PaperInHand");
        handPaper.SetActive(false);
        BuildAimAids();
        foreach (var character in hud.walker.characters)
        {
            var pose = character.GetComponent<HoldPose>();
            if (pose != null) pose.paper = this;
        }
    }

    // ---------------- Props, all owned here so the module can be removed without touching the scene file ----------------

    void BuildMaterials()
    {
        paperTexture = new Texture2D(64, 64, TextureFormat.RGBA32, true);
        var rng = new System.Random(7);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                bool headline = y > 52 && y < 60 && x % 22 < 19;
                bool column = y < 48 && x % 16 < 13 && y % 4 < 2 && rng.NextDouble() > .12;
                float v = headline ? .16f : column ? .45f : .86f;
                paperTexture.SetPixel(x, y, new Color(v, v * .98f, v * .9f));
            }
        paperTexture.Apply();
        owned.Add(paperTexture);
        paperMaterial = Lit(new Color(1, 1, 1));
        paperMaterial.SetTexture("_BaseMap", paperTexture);
        bandMaterial = Lit(new Color(.62f, .1f, .08f));
        ringTexture = RingTexture();
        owned.Add(ringTexture);
        ringMaterial = Glow(new Color(1f, .82f, .36f, .75f), ringTexture);
        landingMaterial = Glow(new Color(1f, 1f, 1f, .9f), ringTexture);
        beamMaterial = Glow(new Color(1f, .78f, .3f, .2f), null);
        ringMesh = FlatQuad();
        owned.Add(ringMesh);
    }

    Material Lit(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        material.SetFloat("_Smoothness", .2f);
        owned.Add(material);
        return material;
    }

    Material Glow(Color color, Texture texture)
    {
        var material = new Material(Shader.Find("Sprites/Default")) { color = color };
        if (texture != null) material.mainTexture = texture;
        owned.Add(material);
        return material;
    }

    static Mesh FlatQuad()
    {
        var mesh = new Mesh { name = "Paper ring" };
        mesh.vertices = new[] { new Vector3(-.5f, 0, -.5f), new Vector3(-.5f, 0, .5f), new Vector3(.5f, 0, .5f), new Vector3(.5f, 0, -.5f) };
        mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static Texture2D RingTexture()
    {
        const int size = 128;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = new Vector2(x - size / 2f + .5f, y - size / 2f + .5f).magnitude / (size / 2f);
                float ring = Mathf.Exp(-Mathf.Pow((d - .9f) / .05f, 2));
                texture.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(Mathf.Max(ring, d < .9f ? .12f : 0))));
            }
        texture.Apply();
        return texture;
    }

    GameObject Part(string name, Transform parent, PrimitiveType shape, Vector3 position, Vector3 size, Material material, Vector3 euler = default)
    {
        var go = GameObject.CreatePrimitive(shape);
        go.name = name;
        var solid = go.GetComponent<Collider>();
        solid.enabled = false;      // Destroy only takes effect at the end of the frame
        Destroy(solid);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = material;
        return go;
    }

    GameObject FlatGlow(string name, Material material)
    {
        var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(world.transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = ringMesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // A street-corner vending box with a bundle tied beside it.
    void BuildStand()
    {
        standOnGround = StandPoint;
        if (Physics.Raycast(StandPoint + Vector3.up * 4, Vector3.down, out var ground, 8, ~0, QueryTriggerInteraction.Ignore)) standOnGround = ground.point;
        var stand = new GameObject("Paper_Stand");
        stand.transform.SetParent(world.transform, false);
        stand.transform.position = standOnGround;
        stand.transform.rotation = Quaternion.Euler(0, 180, 0);    // the front faces the forecourt
        var body = Lit(new Color(.08f, .24f, .42f));
        var dark = Lit(new Color(.05f, .05f, .06f));
        var steel = Lit(new Color(.42f, .43f, .44f));
        foreach (var x in new[] { -.24f, .24f })
            foreach (var z in new[] { -.17f, .17f })
                Part("Leg", stand.transform, PrimitiveType.Cube, new Vector3(x, .14f, z), new Vector3(.05f, .28f, .05f), dark);
        Part("Body", stand.transform, PrimitiveType.Cube, new Vector3(0, .72f, 0), new Vector3(.58f, .9f, .42f), body);
        Part("Lid", stand.transform, PrimitiveType.Cube, new Vector3(0, 1.19f, 0), new Vector3(.62f, .05f, .46f), dark);
        Part("Door", stand.transform, PrimitiveType.Cube, new Vector3(0, .8f, .212f), new Vector3(.48f, .56f, .012f), dark);
        Part("ShownPaper", stand.transform, PrimitiveType.Cube, new Vector3(0, .84f, .222f), new Vector3(.38f, .44f, .004f), paperMaterial);
        Part("Handle", stand.transform, PrimitiveType.Cube, new Vector3(0, .55f, .225f), new Vector3(.2f, .025f, .02f), steel);
        Part("CoinBox", stand.transform, PrimitiveType.Cube, new Vector3(.2f, 1.11f, .17f), new Vector3(.12f, .1f, .12f), steel);
        var label = new GameObject("Masthead", typeof(TextMeshPro));
        label.transform.SetParent(stand.transform, false);
        label.transform.localPosition = new Vector3(0, .42f, .222f);
        label.transform.localRotation = Quaternion.Euler(0, 180, 0);
        var text = label.GetComponent<TextMeshPro>();
        text.rectTransform.sizeDelta = new Vector2(.54f, .14f);
        text.text = "THE DAILY";
        text.enableAutoSizing = true;
        text.fontSizeMin = .5f;
        text.fontSizeMax = 1.1f;
        text.fontStyle = FontStyles.Bold;
        text.alignment = TextAlignmentOptions.Center;
        text.color = new Color(.96f, .93f, .84f);
        for (int layer = 0; layer < 4; layer++)
            Part("BundleLayer", stand.transform, PrimitiveType.Cube, new Vector3(.62f, .035f + layer * .06f, .02f), new Vector3(.36f, .058f, .27f), paperMaterial, new Vector3(0, layer * 3f - 4f, 0));
        Part("BundleTwine", stand.transform, PrimitiveType.Cube, new Vector3(.62f, .125f, .02f), new Vector3(.03f, .25f, .28f), bandMaterial);
        var block = stand.AddComponent<BoxCollider>();
        block.center = new Vector3(.17f, .62f, 0);
        block.size = new Vector3(1.05f, 1.24f, .48f);
    }

    GameObject MakePaper(string name)
    {
        var paper = new GameObject(name);
        paper.transform.SetParent(world.transform, false);
        Part("Roll", paper.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.075f, .15f, .075f), paperMaterial);
        Part("Band", paper.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(.08f, .018f, .08f), bandMaterial);
        return paper;
    }

    void BuildAimAids()
    {
        var go = new GameObject("PaperArc");
        go.transform.SetParent(world.transform, false);
        arc = go.AddComponent<LineRenderer>();
        arc.sharedMaterial = landingMaterial;
        arc.useWorldSpace = true;
        arc.widthMultiplier = .03f;
        arc.numCapVertices = 2;
        arc.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        arc.startColor = new Color(1, 1, 1, .05f);
        arc.endColor = new Color(1, .95f, .75f, .85f);
        arc.enabled = false;
        landing = FlatGlow("PaperLanding", landingMaterial).transform;
        landing.localScale = new Vector3(1.1f, 1, 1.1f);
        landing.gameObject.SetActive(false);
    }

    // ---------------- Route ----------------

    public bool StartRoute()
    {
        if (Active || hud.Wallet == null) return false;
        if (!NearStand) { hud.Toast("Pick up the bundle at the newspaper stand."); return false; }
        if (hud.JobActive) { hud.Toast("Clock out of your station shift first."); return false; }
        ClearWorldPapers();
        var route = PaperRules.PickRoute(hud.Wallet.State.paperRoutes, standOnGround, random);
        foreach (int door in route) stops.Add(MakeStop(door));
        PapersLeft = route.Count + PaperRules.Spares;
        Delivered = Wasted = Streak = 0;
        RoutePay = 0;
        TimeLeft = PaperRules.TimeAllowed(route, standOnGround);
        Active = true;
        hud.OpenShop(false);
        hud.Toast($"{route.Count} subscribers, {PapersLeft} papers. Hold the left mouse button to aim, release to throw.");
        return true;
    }

    Stop MakeStop(int doorIndex)
    {
        var door = PaperRules.Doors[doorIndex];
        var spot = PaperRules.Doorstep(door);
        spot.y = GroundAt(spot);
        var stop = new Stop { Door = doorIndex, Doorstep = spot, Facing = door.Out };
        stop.Ring = FlatGlow("DoorstepRing", ringMaterial);
        stop.Ring.transform.position = spot + Vector3.up * .03f;
        stop.Ring.transform.localScale = new Vector3(PaperRules.PerfectReach * 2, 1, PaperRules.PerfectReach * 2);
        stop.Beam = Part("DoorstepBeam", world.transform, PrimitiveType.Cylinder, spot + Vector3.up * 5, new Vector3(.3f, 5, .3f), beamMaterial);
        stop.Beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return stop;
    }

    static float GroundAt(Vector3 point)
        => Physics.Raycast(new Vector3(point.x, 12, point.z), Vector3.down, out var hit, 24, ~0, QueryTriggerInteraction.Ignore) ? hit.point.y : 0;

    public void EndRoute()
    {
        if (!Active) return;
        int subscribers = stops.Count;
        long bonus = PaperRules.FinishBonus(TimeLeft > 0, Delivered, subscribers, Wasted);
        if (!hud.Wallet.PayPaperRoute(bonus, Delivered >= subscribers, out string error)) { hud.Toast(error); bonus = 0; }
        RoutePay += bonus;
        string finish = Delivered >= subscribers ? (bonus > 0 ? $" Bonus {TicketGenerator.Money(bonus)}." : " Finished late.") : $" {subscribers - Delivered} missed.";
        hud.Toast($"Route over: {Delivered}/{subscribers} delivered, {TicketGenerator.Money(RoutePay)} earned.{finish}");
        Active = false;
        charge = -1;
        foreach (var stop in stops) { Destroy(stop.Ring); Destroy(stop.Beam); }
        stops.Clear();
        hud.RefreshAll();
    }

    void ClearWorldPapers()
    {
        foreach (var paper in landed) if (paper != null) Destroy(paper);
        landed.Clear();
    }

    /// <summary>Settles where a paper came to rest. Public so the checks can score a landing without waiting for a throw.</summary>
    public PaperRules.Grade Score(Vector3 point, bool onRoof)
    {
        Stop nearest = null;
        float best = float.PositiveInfinity;
        foreach (var stop in stops)
        {
            float distance = PaperRules.Flat(point, stop.Doorstep);
            // Only the street side of the door counts: over the fence or behind the house is someone else's garden.
            bool streetSide = Vector3.Dot(point - PaperRules.Doors[stop.Door].Point, stop.Facing) > -.4f;
            if (!stop.Done && streetSide && distance < best) { best = distance; nearest = stop; }
        }
        var grade = onRoof || nearest == null ? PaperRules.Grade.Miss : PaperRules.GradeFor(best);
        if (grade == PaperRules.Grade.Miss)
        {
            Wasted++;
            Streak = 0;
            hud.Toast(onRoof ? "On the roof! That paper's gone." : NearNonSubscriber(point) ? "Wrong house. They didn't order one." : "Missed. That one's in the street.");
            return grade;
        }
        Streak = grade == PaperRules.Grade.Perfect ? Streak + 1 : 0;
        long pay = PaperRules.Pay(grade, Streak);
        if (!hud.Wallet.PayPaperRoute(pay, false, out string error)) { hud.Toast(error); return PaperRules.Grade.Miss; }
        nearest.Done = true;
        Destroy(nearest.Ring);
        Destroy(nearest.Beam);
        Delivered++;
        RoutePay += pay;
        string word = grade == PaperRules.Grade.Perfect ? (Streak > 1 ? $"PERFECT x{Streak}!" : "PERFECT!") : grade == PaperRules.Grade.Good ? "On the path." : "In the yard. They'll find it.";
        hud.Toast($"{word} +{TicketGenerator.Money(pay)}");
        hud.RefreshAll();
        return grade;
    }

    bool NearNonSubscriber(Vector3 point)
    {
        for (int i = 0; i < PaperRules.Doors.Length; i++)
        {
            if (stops.Exists(s => s.Door == i)) continue;
            if (PaperRules.Flat(point, PaperRules.Doorstep(PaperRules.Doors[i])) <= PaperRules.YardReach) return true;
        }
        return false;
    }

    // ---------------- Throwing ----------------

    Vector3 ThrowOrigin()
    {
        var player = hud.walker.transform;
        var eye = hud.walker.eye;
        var flat = eye.forward;
        flat.y = 0;
        return player.position + Vector3.up * 1.5f + flat.normalized * .45f;
    }

    Vector3 ThrowVelocity()
    {
        var eye = hud.walker.eye.forward;
        var flat = new Vector3(eye.x, 0, eye.z).normalized;
        float pitch = Mathf.Asin(Mathf.Clamp(eye.y, -1, 1)) * Mathf.Rad2Deg;
        float lift = Mathf.Clamp(pitch + LiftFromCamera, MinLift, MaxLift) * Mathf.Deg2Rad;
        float speed = Mathf.Lerp(MinSpeed, MaxSpeed, Mathf.SmoothStep(0, 1, charge));
        return (flat * Mathf.Cos(lift) + Vector3.up * Mathf.Sin(lift)) * speed;
    }

    // Everything solid except the thrower and triggers.
    bool Cast(Vector3 from, Vector3 to, out RaycastHit hit)
    {
        var path = to - from;
        int count = Physics.RaycastNonAlloc(from, path.normalized, hits, path.magnitude, ~0, QueryTriggerInteraction.Ignore);
        hit = default;
        float best = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
            if (hits[i].collider != playerCollider && hits[i].distance < best) { best = hits[i].distance; hit = hits[i]; }
        return best < float.PositiveInfinity;
    }

    void UpdateAim()
    {
        bool show = charge >= 0;
        arc.enabled = show;
        landing.gameObject.SetActive(show);
        if (!show) return;
        var position = ThrowOrigin();
        var velocity = ThrowVelocity();
        int used = 0;
        for (; used < ArcSteps; used++)
        {
            arcPoints[used] = position;
            var next = position + velocity * ArcStep;
            velocity += Vector3.down * Gravity * ArcStep;
            if (Cast(position, next, out var hit))
            {
                position = hit.point;
                landing.position = hit.point + hit.normal * .04f;
                landing.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
                used++;
                if (used < ArcSteps) { arcPoints[used] = hit.point; used++; }
                break;
            }
            position = next;
        }
        arc.positionCount = used;
        arc.SetPositions(arcPoints);
    }

    void Throw()
    {
        var body = MakePaper("ThrownPaper");
        body.transform.position = ThrowOrigin();
        flying.Add(new Paper { Body = body.transform, Velocity = ThrowVelocity() });
        PapersLeft--;
        throwPoseLeft = ThrowPose;
        charge = -1;
    }

    void FlyPapers(float deltaTime)
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var paper = flying[i];
            var from = paper.Body.position;
            var to = from + paper.Velocity * deltaTime;
            paper.Velocity += Vector3.down * Gravity * deltaTime;
            paper.Body.Rotate(Vector3.right, 720 * deltaTime, Space.Self);
            bool lost = to.y < -20;
            RaycastHit hit = default;
            bool struck = !lost && Cast(from, to, out hit);
            if (!lost && !struck) { paper.Body.position = to; continue; }
            if (struck && hit.normal.y < .5f && paper.Bounces < 3)
            {
                // Glances off a wall or door and drops, so a doorstep can be hit by bouncing off the door.
                paper.Bounces++;
                paper.Velocity = Vector3.Reflect(paper.Velocity, hit.normal) * .28f;
                paper.Body.position = hit.point + hit.normal * .06f;
                continue;
            }
            bool roof = struck && IsRoof(hit);
            if (struck)
            {
                paper.Body.position = hit.point + Vector3.up * .05f;
                paper.Body.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0, Random.Range(0, 360), 90);
            }
            flying.RemoveAt(i);
            landed.Add(paper.Body.gameObject);
            if (Active) Score(paper.Body.position, roof);
        }
    }
    // The neighbourhood's ground sits at height zero, and no doorstep stands this high.
    bool IsRoof(RaycastHit hit) => hit.collider.name.StartsWith("House_") && hit.point.y > RoofHeight;

    // ---------------- Per frame, called by GameHud so world input keeps one owner ----------------

    public bool Tick(Keyboard keyboard, Mouse mouse, bool blocked)
    {
        Prompt = null;
        FlyPapers(Time.deltaTime);
        if (Active)
        {
            TimeLeft -= Time.deltaTime;
            bool allIn = Delivered >= stops.Count;
            bool outOfPapers = PapersLeft == 0 && flying.Count == 0 && charge < 0;
            if (allIn || outOfPapers) EndRoute();
        }
        throwPoseLeft = Mathf.Max(0, throwPoseLeft - Time.deltaTime);
        panel.SetActive(Active && !blocked);
        marker.gameObject.SetActive(Active && !blocked);
        if (blocked) { charge = -1; UpdateAim(); return false; }

        bool handled = false;
        if (NearStand)
        {
            if (Active) Prompt = "<b>E</b>  Hand back the bundle and end the route";
            else if (hud.JobActive) Prompt = "Newspaper route: clock out of your shift first";
            else Prompt = $"<b>E</b>  Take a paper route, up to {TicketGenerator.Money(RouteTop())}";
            if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
            {
                if (Active) EndRoute(); else StartRoute();
                handled = true;
            }
        }
        if (Active)
        {
            bool captured = Cursor.lockState == CursorLockMode.Locked && !hud.walker.inputLocked;
            if (mouse != null && captured && PapersLeft > 0)
            {
                if (mouse.leftButton.wasPressedThisFrame) charge = 0;
                if (charge >= 0 && mouse.leftButton.isPressed) charge = Mathf.Min(1, charge + Time.deltaTime / WindUpSeconds);
                if (charge >= 0 && mouse.leftButton.wasReleasedThisFrame) Throw();
            }
            else charge = -1;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame) charge = -1;     // changed your mind
            if (Prompt == null && charge >= 0) Prompt = "Release to throw / right mouse button to cancel";
            UpdateHud();
        }
        UpdateAim();
        return handled || (NearStand && keyboard != null && keyboard.eKey.isPressed);
    }

    long RouteTop()
    {
        int size = PaperRules.RouteSize(hud.Wallet == null ? 0 : hud.Wallet.State.paperRoutes);
        long total = PaperRules.OnTimeBonus + PaperRules.NoWasteBonus;
        for (int streak = 1; streak <= size; streak++) total += PaperRules.Pay(PaperRules.Grade.Perfect, streak);
        return total;
    }

    void UpdateHud()
    {
        int remaining = stops.Count - Delivered;
        title.text = "PAPER ROUTE";
        int seconds = Mathf.CeilToInt(Mathf.Abs(TimeLeft));
        string clock = $"{seconds / 60}:{seconds % 60:00}";
        line.text = $"{remaining} doorstep{(remaining == 1 ? "" : "s")} left, {PapersLeft} paper{(PapersLeft == 1 ? "" : "s")} in the bag.\n" +
            (TimeLeft > 0 ? $"{clock} for the on-time bonus" : $"Late by {clock}. Still pays, no bonus.");
        tally.text = $"{TicketGenerator.Money(RoutePay)} earned" + (Streak > 1 ? $"   /   {Streak} perfect in a row" : "");
        Stop next = null;
        float best = float.PositiveInfinity;
        foreach (var stop in stops)
        {
            if (stop.Done) continue;
            float distance = PaperRules.Flat(hud.walker.transform.position, stop.Doorstep);
            if (distance < best) { best = distance; next = stop; }
        }
        if (next == null) { marker.gameObject.SetActive(false); return; }
        var camera = hud.walker.eye.GetComponent<Camera>();
        if (camera == null) return;
        Vector3 view = camera.WorldToViewportPoint(next.Doorstep + Vector3.up * 1.4f);
        bool behind = view.z <= 0;
        if (behind) { view.x = 1f - view.x; view.y = .3f; }
        view.x = Mathf.Clamp(view.x, .12f, .88f);
        view.y = Mathf.Clamp(view.y, .3f, .8f);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, camera.ViewportToScreenPoint(new Vector3(view.x, view.y, 1)), null, out var point);
        marker.anchoredPosition = point;
        markerText.text = $"NEXT DOORSTEP\n{(behind ? "TURN AROUND / " : "")}{Mathf.CeilToInt(best)} m";
    }

    /// <summary>Where the right hand should be during a throw, for HoldPose; false when the arm is free.</summary>
    public bool ArmTarget(Transform body, Transform neck, out Vector3 hand)
    {
        hand = default;
        if (charge >= 0)
        {
            hand = neck.position + body.up * .1f + body.right * .22f - body.forward * (.1f + .12f * charge);
            return true;
        }
        if (throwPoseLeft <= 0) return false;
        hand = neck.position + body.forward * .55f + body.right * .14f - body.up * .08f;
        return true;
    }

    void LateUpdate()
    {
        if (hud == null || handPaper == null) return;
        bool show = Active && PapersLeft > 0 && throwPoseLeft <= 0;
        handPaper.SetActive(show);
        if (!show) return;
        var walker = hud.walker;
        var animator = walker.ActiveAnimator;
        var hand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (!walker.thirdPerson)
            handPaper.transform.SetPositionAndRotation(walker.eye.TransformPoint(new Vector3(.24f, -.24f, .5f)), walker.eye.rotation * Quaternion.Euler(70, 0, 15));
        else if (hand != null)
            handPaper.transform.SetPositionAndRotation(hand.position + hand.up * .08f, hand.rotation);
    }

    void OnDestroy()
    {
        if (world != null) Destroy(world);
        foreach (var item in owned) if (item != null) Destroy(item);
    }
}

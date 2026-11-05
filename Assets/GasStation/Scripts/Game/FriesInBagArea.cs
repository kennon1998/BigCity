using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Loads the Fries in Bag area module beside the gas station scene. Everything it needs lives in Resources/Areas/FriesInBag,
/// built by blender/scripts/build_fries_in_bag.py, so the area can change without touching Area 1.</summary>
static class FriesInBagArea
{
    [Serializable] class Colour { public string name; public float r, g, b, smoothness, emission, alpha; }
    [Serializable] class Palette { public Colour[] colours; }
    [Serializable] class Solid { public float x, y, z, sx, sy, sz; }
    [Serializable] class Glow { public float x, y, z, r, g, b, reach, strength; }
    [Serializable] class Layout { public Solid[] boxes; public Glow[] lights; public float doorX, doorY, doorZ, slide, south; }

    // The model arrives turned 180 degrees, like the rest of the town.
    static readonly Quaternion Facing = Quaternion.Euler(0, 180, 0);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Load()
    {
        if (SceneManager.GetActiveScene().name != "GasStation_Walk") return;
        var model = Resources.Load<GameObject>("Areas/FriesInBag/FriesInBag");
        var colours = Resources.Load<TextAsset>("Areas/FriesInBag/palette");
        var placement = Resources.Load<TextAsset>("Areas/FriesInBag/layout");
        if (model == null || colours == null || placement == null) return;

        var area = UnityEngine.Object.Instantiate(model, Vector3.zero, Facing);
        area.name = "Area_FriesInBag";
        var made = new Dictionary<string, Material>();
        foreach (var colour in JsonUtility.FromJson<Palette>(colours.text).colours) made[colour.name] = Make(colour);
        foreach (var renderer in area.GetComponentsInChildren<MeshRenderer>())
        {
            var slots = renderer.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i] != null && made.TryGetValue(slots[i].name.Replace(" (Instance)", ""), out var material)) slots[i] = material;
            renderer.sharedMaterials = slots;
        }

        var layout = JsonUtility.FromJson<Layout>(placement.text);
        var solids = new GameObject("FriesInBag_Colliders");
        foreach (var s in layout.boxes)
        {
            var box = solids.AddComponent<BoxCollider>();
            box.center = new Vector3(s.x, s.y, s.z);
            box.size = new Vector3(s.sx, s.sy, s.sz);
        }
        foreach (var g in layout.lights)
        {
            var light = new GameObject("FriesInBag_Light").AddComponent<Light>();
            light.transform.SetParent(area.transform, true);
            light.transform.position = new Vector3(g.x, g.y, g.z);
            light.type = LightType.Point;
            light.color = new Color(g.r, g.g, g.b);
            light.range = g.reach;
            light.intensity = g.strength;
            light.shadows = LightShadows.None;
        }

        MoveWorldEdge(layout.south);

        var life = area.AddComponent<FriesInBagLife>();
        life.Setup(made, area.transform.Find("FIB_Door_L"), area.transform.Find("FIB_Door_R"), new Vector3(layout.doorX, layout.doorY + 1, layout.doorZ), layout.slide);
    }

    /// <summary>The scene's invisible walls stop where the town's terrain does, which is partway through this building. Pushes the south one out past this area's ground, and stretches the side ones to meet it.</summary>
    static void MoveWorldEdge(float south)
    {
        var edges = GameObject.Find("World_Edges");
        if (edges == null) return;
        float oldSouth = float.MaxValue;
        var walls = edges.GetComponentsInChildren<BoxCollider>();
        foreach (var wall in walls) oldSouth = Mathf.Min(oldSouth, wall.center.z - wall.size.z / 2);
        float added = oldSouth - south;
        if (added <= 0) return;
        foreach (var wall in walls)
        {
            bool runsEastWest = wall.size.x > wall.size.z;
            if (runsEastWest && wall.center.z < 0) wall.center += Vector3.back * added;
            else if (!runsEastWest)
            {
                wall.size += Vector3.forward * added;
                wall.center += Vector3.back * (added / 2);
            }
        }
    }

    static Material Make(Colour c)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = c.name };
        var tint = new Color(c.r, c.g, c.b, c.alpha);
        material.SetColor("_BaseColor", tint);
        material.SetFloat("_Smoothness", c.smoothness);
        if (c.emission > 0)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            material.SetColor("_EmissionColor", new Color(c.r, c.g, c.b) * c.emission);
        }
        if (c.alpha < 1)
        {
            material.SetFloat("_Surface", 1);
            material.SetFloat("_Blend", 0);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return material;
    }
}

/// <summary>What keeps the restaurant alive: the automatic doors, the marquee and arrow chase, and the OPEN sign's flicker.</summary>
class FriesInBagLife : MonoBehaviour
{
    const float OpenDistance = 6f, DoorSpeed = 5f, ChaseStep = .28f;

    Transform doorL, doorR;
    Vector3 startL, startR, doorCentre;
    float slide, opened;
    readonly List<(Material material, Color lit)> bulbA = new(), bulbB = new(), chase = new();
    (Material material, Color lit) open;

    public void Setup(Dictionary<string, Material> materials, Transform left, Transform right, Vector3 centre, float distance)
    {
        doorL = left;
        doorR = right;
        doorCentre = centre;
        slide = distance;
        if (doorL) startL = doorL.position;
        if (doorR) startR = doorR.position;
        Remember(materials, "fib_bulb_a", bulbA);
        Remember(materials, "fib_bulb_b", bulbB);
        foreach (var name in new[] { "fib_chase_a", "fib_chase_b", "fib_chase_c" }) Remember(materials, name, chase);
        if (materials.TryGetValue("fib_neon_open", out var m)) open = (m, m.GetColor("_EmissionColor"));
    }

    static void Remember(Dictionary<string, Material> materials, string name, List<(Material, Color)> into)
    {
        if (materials.TryGetValue(name, out var m)) into.Add((m, m.GetColor("_EmissionColor")));
    }

    void Update()
    {
        var viewer = Camera.main;
        bool near = FibJob.CustomerAtDoor || (viewer != null && Vector3.Distance(viewer.transform.position, doorCentre) < OpenDistance);
        opened = Mathf.MoveTowards(opened, near ? 1 : 0, Time.deltaTime * DoorSpeed / Mathf.Max(slide, .01f));
        float eased = Mathf.SmoothStep(0, 1, opened);
        if (doorL) doorL.position = startL + Vector3.left * (slide * eased);
        if (doorR) doorR.position = startR + Vector3.right * (slide * eased);

        int step = Mathf.FloorToInt(Time.time / ChaseStep);
        Set(bulbA, step % 2 == 0 ? 1 : .18f);
        Set(bulbB, step % 2 == 0 ? .18f : 1);
        for (int i = 0; i < chase.Count; i++) chase[i].material.SetColor("_EmissionColor", chase[i].lit * (step % chase.Count == i ? 1 : .12f));

        if (open.material != null)
        {
            // Steady, with a stutter every few seconds like tired glass.
            float t = Time.time % 7f;
            bool stutter = t < .32f && Mathf.FloorToInt(t * 25) % 2 == 0;
            open.material.SetColor("_EmissionColor", open.lit * (stutter ? .15f : 1));
        }
    }

    static void Set(List<(Material material, Color lit)> group, float amount)
    {
        foreach (var (material, lit) in group) material.SetColor("_EmissionColor", lit * amount);
    }
}

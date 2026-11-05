using UnityEngine;
using UnityEngine.SceneManagement;

// Blocks the visible Area1_Border fence, which runs along BORDER_PATH in blender/scripts/build_area1.py. It now takes in Fries in Bag, Area 1's last stop.
static class Area1Border
{
    public static readonly Vector2[] Path =
    {
        new Vector2(-124f, -46f), new Vector2(-67f, -46f), new Vector2(-67f, -112f), new Vector2(-4f, -112f), new Vector2(-4f, -46f),
        new Vector2(49f, -46f), new Vector2(49f, 147f), new Vector2(-124f, 147f),
    };
    const float Thickness = 1f, Height = 40f;
    static readonly Quaternion ModelFacing = Quaternion.Euler(0, 180, 0);     // like the rest of the town

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Build()
    {
        if (SceneManager.GetActiveScene().name != "GasStation_Walk") return;

        var root = new GameObject("Area1_Border_Colliders");
        for (int i = 0; i < Path.Length; i++) Wall(root, Path[i], Path[(i + 1) % Path.Length]);
        SwapFence();
    }

    static void Wall(GameObject root, Vector2 a, Vector2 b)
    {
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3((a.x + b.x) / 2, Height / 2, (a.y + b.y) / 2);
        box.size = new Vector3(Mathf.Abs(a.x - b.x) + Thickness, Height, Mathf.Abs(a.y - b.y) + Thickness);
    }

    // The fence in the town model still runs straight across the restaurant's front. The new one replaces it, using the town's own materials.
    static void SwapFence()
    {
        var model = Resources.Load<GameObject>("Areas/Area1Border/Area1_Border");
        if (model == null) return;
        foreach (var renderer in Object.FindObjectsByType<MeshRenderer>())
        {
            if (!renderer.name.StartsWith("Area1_Border")) continue;
            var fence = Object.Instantiate(model, Vector3.zero, ModelFacing);
            fence.name = "Area1_Border_New";
            foreach (var part in fence.GetComponentsInChildren<MeshRenderer>())
            {
                var slots = part.sharedMaterials;
                for (int i = 0; i < slots.Length; i++)
                    foreach (var town in renderer.sharedMaterials)
                        if (slots[i] != null && town != null && town.name == slots[i].name.Replace(" (Instance)", "")) slots[i] = town;
                part.sharedMaterials = slots;
            }
            renderer.enabled = false;
            return;
        }
    }
}

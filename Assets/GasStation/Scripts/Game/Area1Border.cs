using UnityEngine;
using UnityEngine.SceneManagement;

// Blocks the visible Area1_Border fence; the rectangle matches BORDER in blender/scripts/build_area1.py.
static class Area1Border
{
    const float MinX = -124f, MaxX = 49f, MinZ = -46f, MaxZ = 147f, Thickness = 1f, Height = 40f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Build()
    {
        if (SceneManager.GetActiveScene().name != "GasStation_Walk") return;

        var root = new GameObject("Area1_Border_Colliders");
        float cx = (MinX + MaxX) / 2f, cz = (MinZ + MaxZ) / 2f, sx = MaxX - MinX + Thickness * 2f, sz = MaxZ - MinZ + Thickness * 2f;
        Wall(root, new Vector3(cx, Height / 2f, MinZ - Thickness / 2f), new Vector3(sx, Height, Thickness));
        Wall(root, new Vector3(cx, Height / 2f, MaxZ + Thickness / 2f), new Vector3(sx, Height, Thickness));
        Wall(root, new Vector3(MinX - Thickness / 2f, Height / 2f, cz), new Vector3(Thickness, Height, sz));
        Wall(root, new Vector3(MaxX + Thickness / 2f, Height / 2f, cz), new Vector3(Thickness, Height, sz));
    }

    static void Wall(GameObject root, Vector3 centre, Vector3 size)
    {
        var box = root.AddComponent<BoxCollider>();
        box.center = centre;
        box.size = size;
    }
}

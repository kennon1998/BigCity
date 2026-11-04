using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Draws grass, weeds and trees with GPU instancing, in grid cells near the camera. No GameObject per plant.
/// Close to the player every plant uses its full mesh. Further away plants use a lighter mesh and thin out toward the draw distance.</summary>
public class FoliageInstancer : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public string name;
        public Mesh mesh;
        public Material[] materials;
        public Mesh farMesh;
        public Material[] farMaterials;
        public TextAsset placements;
        public float drawDistance = 75f;
        public bool castShadows;
    }

    public List<Entry> entries = new List<Entry>();
    public float cellSize = 18f;
    public float fullDetailDistance = 24f;
    public float farDensity = .22f;
    const int BatchSize = 500;

    class Cell { public Bounds bounds; public Matrix4x4[] items; }
    class Runtime { public Entry entry; public RenderParams[] rp, rpFar; public List<Cell> cells = new List<Cell>(); }

    readonly List<Runtime> runtimes = new List<Runtime>();
    readonly Plane[] planes = new Plane[6];

    RenderParams[] Params(Material[] mats, bool shadows)
    {
        var rp = new RenderParams[mats.Length];
        for (int i = 0; i < mats.Length; i++)
            rp[i] = new RenderParams(mats[i])
            {
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off,
                receiveShadows = true,
            };
        return rp;
    }

    void OnEnable()
    {
        runtimes.Clear();
        AlignTrunkColliders();
        foreach (var e in entries)
        {
            if (e.mesh == null || e.placements == null) continue;
            var rt = new Runtime { entry = e, rp = Params(e.materials, e.castShadows) };
            if (e.farMesh != null) rt.rpFar = Params(e.farMaterials, false);
            BuildCells(rt);
            runtimes.Add(rt);
        }
    }

    // The scene's trunk colliders were placed when it was generated, so they follow the placement files here if trees have moved.
    void AlignTrunkColliders()
    {
        var trunks = GameObject.Find("Tree_Trunks");
        if (trunks == null) return;
        int child = 0;
        var buffer = new float[3];
        foreach (var e in entries)
        {
            if (e.placements == null || !e.name.StartsWith("GameTree")) continue;
            var data = e.placements.bytes;
            for (int i = 0; i < data.Length / 20 && child < trunks.transform.childCount; i++, child++)
            {
                Buffer.BlockCopy(data, i * 20, buffer, 0, 12);
                trunks.transform.GetChild(child).position = new Vector3(buffer[0], buffer[1], buffer[2]);
            }
        }
    }

    void BuildCells(Runtime rt)
    {
        var data = rt.entry.placements.bytes;
        int count = data.Length / 20;
        var grid = new Dictionary<Vector2Int, List<Matrix4x4>>();
        var buffer = new float[5];
        float reach = rt.entry.mesh.bounds.extents.magnitude * 1.3f;
        var rng = new System.Random(rt.entry.name.GetHashCode());
        for (int i = 0; i < count; i++)
        {
            Buffer.BlockCopy(data, i * 20, buffer, 0, 20);
            var pos = new Vector3(buffer[0], buffer[1], buffer[2]);
            var m = Matrix4x4.TRS(pos, Quaternion.Euler(0f, buffer[3], 0f), Vector3.one * buffer[4]);
            var key = new Vector2Int(Mathf.FloorToInt(pos.x / cellSize), Mathf.FloorToInt(pos.z / cellSize));
            if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<Matrix4x4>();
            list.Add(m);
        }
        foreach (var kv in grid)
        {
            // Shuffled, so drawing only the first part of a cell thins it evenly instead of leaving a bare patch
            var items = kv.Value.ToArray();
            for (int i = items.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (items[i], items[j]) = (items[j], items[i]);
            }
            var center = new Vector3((kv.Key.x + .5f) * cellSize, 0f, (kv.Key.y + .5f) * cellSize);
            rt.cells.Add(new Cell { items = items, bounds = new Bounds(center, new Vector3(cellSize + reach * 2f, 4f + reach * 2f, cellSize + reach * 2f)) });
        }
    }

    void Update()
    {
        var cam = Camera.main;
        if (cam == null) return;
        GeometryUtility.CalculateFrustumPlanes(cam, planes);
        var eye = cam.transform.position;
        foreach (var rt in runtimes)
        {
            float max = rt.entry.drawDistance;
            bool hasFar = rt.rpFar != null;
            foreach (var cell in rt.cells)
            {
                float sq = cell.bounds.SqrDistance(eye);
                if (sq > max * max) continue;
                if (!GeometryUtility.TestPlanesAABB(planes, cell.bounds)) continue;
                bool far = hasFar && sq > fullDetailDistance * fullDetailDistance;
                var mesh = far ? rt.entry.farMesh : rt.entry.mesh;
                var rps = far ? rt.rpFar : rt.rp;
                int total = cell.items.Length;
                if (far)
                {
                    float t = Mathf.InverseLerp(fullDetailDistance, max, Mathf.Sqrt(sq));
                    total = Mathf.CeilToInt(total * Mathf.Lerp(1f, farDensity, t));
                }
                for (int start = 0; start < total; start += BatchSize)
                {
                    int n = Mathf.Min(BatchSize, total - start);
                    for (int sub = 0; sub < rps.Length && sub < mesh.subMeshCount; sub++)
                    {
                        var rp = rps[sub];
                        rp.worldBounds = cell.bounds;
                        Graphics.RenderMeshInstanced(rp, mesh, sub, cell.items, n, start);
                    }
                }
            }
        }
    }
}

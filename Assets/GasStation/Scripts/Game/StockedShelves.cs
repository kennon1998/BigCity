using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Draws what is actually on the shelves, item by item, from the wallet's stock counts.</summary>
public sealed class StockedShelves : MonoBehaviour
{
    readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
    readonly Dictionary<string, List<Matrix4x4>> items = new Dictionary<string, List<Matrix4x4>>();
    Material material;
    RenderParams render;
    int drawnSignature = int.MinValue;

    public void Build(Material products)
    {
        material = new Material(products) { enableInstancing = true };
        var source = Resources.Load<GameObject>("Stock/StockItems");
        foreach (var filter in source.GetComponentsInChildren<MeshFilter>())
            meshes[filter.name.Split('.')[0]] = filter.sharedMesh;
        render = new RenderParams(material)
        {
            layer = FirstPersonWalker.InteriorLayer,
            shadowCastingMode = ShadowCastingMode.Off,
            receiveShadows = true,
            worldBounds = new Bounds(new Vector3(0, 2, 7), new Vector3(22, 5, 16)),
        };
    }

    public void Show(TicketWallet wallet)
    {
        int signature = 17;
        var sections = StockingLayout.Data.sections;
        foreach (var section in sections) signature = signature * 31 + wallet.UnitsOn(section.id);
        if (signature != drawnSignature)
        {
            drawnSignature = signature;
            foreach (var list in items.Values) list.Clear();
            foreach (var section in sections)
            {
                if (!items.TryGetValue(section.sku, out var list)) items[section.sku] = list = new List<Matrix4x4>();
                int units = wallet.UnitsOn(section.id);
                for (int i = 0; i < units; i++)
                {
                    int at = i * 4;
                    // The model arrives turned 180 degrees, like the rest of the store, and Blender's yaw runs the opposite way round.
                    var turn = Quaternion.Euler(0, -section.slots[at + 3], 0) * Quaternion.Euler(0, 180, 0);
                    for (int row = 0; row < section.rows; row++)
                    {
                        float x = section.slots[at] - section.normalX * section.rowStep * row;
                        list.Add(Matrix4x4.TRS(new Vector3(x, section.slots[at + 1], section.slots[at + 2]), turn, Vector3.one));
                    }
                }
            }
        }
        foreach (var pair in items)
            if (pair.Value.Count > 0 && meshes.TryGetValue(pair.Key, out var mesh))
                Graphics.RenderMeshInstanced(render, mesh, 0, pair.Value);
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
    }
}

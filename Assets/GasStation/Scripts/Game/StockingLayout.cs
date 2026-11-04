using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>The store's planogram, exported by blender/scripts/build_area1.py: which product goes where, down to each item's spot.</summary>
[Serializable] public class PlanogramSection
{
    public string id, sku;
    public int level;
    public float pointX, pointZ, surfaceX, normalX, centerZ, halfWidth, shelfY;
    public float[] slots;      // x, y, z, yaw for each facing, in the order they get filled
    public int rows;           // copies drawn front to back for each facing, so a stocked shelf is full to the back
    public float rowStep;
}
[Serializable] public class PlanogramLabel { public string sku; public int cellX, cellY; }
[Serializable] public class Planogram { public PlanogramSection[] sections; public PlanogramLabel[] labels; public int atlasCells; }

public static class StockingLayout
{
    public sealed class Position
    {
        public PlanogramSection Section;
        public Vector3 Point, Surface, Normal;
        public float HalfWidth;
        public string Id => Section.id;
        // Long spots span several steps, so reach is measured to the closest point along the shelf.
        public Vector3 ClosestPoint(Vector3 player) => new Vector3(Point.x, Point.y, Mathf.Clamp(player.z, Point.z - HalfWidth, Point.z + HalfWidth));
        public bool OnFace(Vector3 player) => Vector3.Dot(player - Surface, Normal) > .1f
            && Mathf.Abs(player.z - Point.z) <= HalfWidth && Mathf.Abs(player.y - Point.y) < .6f;
    }

    public const float FloorPoint = .2f;
    static Planogram data;
    static Dictionary<string, PlanogramSection> byId;

    public static Planogram Data
    {
        get
        {
            if (data == null)
            {
                var asset = Resources.Load<TextAsset>("Stock/planogram");
                if (asset == null) throw new InvalidOperationException("The store planogram is missing.");
                data = JsonUtility.FromJson<Planogram>(asset.text);
                byId = data.sections.ToDictionary(s => s.id);
            }
            return data;
        }
    }

    public static string[] Products => Data.labels.Select(l => l.sku).ToArray();
    public static IEnumerable<PlanogramSection> SectionsFor(string sku) => Data.sections.Where(s => s.sku == sku);

    static PlanogramSection Section(string id)
    {
        var loaded = Data;
        return id != null && byId.TryGetValue(id, out var section) ? section : null;
    }

    public static string ProductFor(string sectionId) => Section(sectionId)?.sku;
    public static int Capacity(string sectionId) => (Section(sectionId)?.slots.Length ?? 0) / 4;
    public static int StartingUnits(string sectionId) => Capacity(sectionId) * 3 / 4;

    public static List<Position> FindPositions() => Data.sections.Select(s => new Position
    {
        Section = s,
        Point = new Vector3(s.pointX, FloorPoint, s.pointZ),
        Surface = new Vector3(s.surfaceX, FloorPoint, s.centerZ),
        Normal = Vector3.right * s.normalX,
        HalfWidth = s.halfWidth,
    }).ToList();

    public static string Label(string sku) => string.IsNullOrEmpty(sku) ? "stock" : char.ToUpperInvariant(sku[0]) + sku.Substring(1);
}

[Serializable] public class StockedSection
{
    public string id;
    public int units;
}

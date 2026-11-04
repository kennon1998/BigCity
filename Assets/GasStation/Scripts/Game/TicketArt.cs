using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Production layers over the latest design-chat artwork. The reference PNGs are kept intact;
/// every sample result is covered by paper, then generated values and silver foil are rendered separately.</summary>
public static class TicketArt
{
    public const int Width = 512, Height = 768;
    public sealed class Face
    {
        public Texture2D paper, closed;
        public byte[] regions;
        public int[] totals;
        public Vector2[] centers;
        public Vector2[] sizes;
    }
    sealed class Field
    {
        public Rect rect;
        public Vector2 center, size;
        public Vector2[] polygon;
        public bool circle;
        public Field(float x, float y, float w, float h) { rect = new Rect(x, y, w, h); center = rect.center; size = rect.size; }
        public bool Contains(Vector2 p)
        {
            if (!rect.Contains(p)) return false;
            if (circle) return ((p - rect.center) / (rect.width * .5f)).sqrMagnitude < 1;
            if (polygon == null) return true;
            bool inside = false;
            for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                if ((polygon[i].y > p.y) != (polygon[j].y > p.y) && p.x < (polygon[j].x - polygon[i].x) * (p.y - polygon[i].y) / (polygon[j].y - polygon[i].y) + polygon[i].x) inside = !inside;
            return inside;
        }
    }
    static readonly Dictionary<string, Face> Cache = new Dictionary<string, Face>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache() => Cache.Clear();

    public static Face Get(string id)
    {
        if (Cache.TryGetValue(id, out var face) && face.paper != null && face.closed != null) return face;
        var source = Resources.Load<Texture2D>("Tickets/" + id);
        if (source == null || source.width != 1024 || source.height != 1536) throw new InvalidOperationException("Missing 1024 x 1536 ticket art: " + id);
        var fields = Fields(id);
        face = new Face { regions = new byte[Width * Height], totals = new int[fields.Length], centers = new Vector2[fields.Length], sizes = new Vector2[fields.Length] };
        for (int i = 0; i < fields.Length; i++)
        {
            face.centers[i] = new Vector2(fields[i].center.x / 1024f, 1f - fields[i].center.y / 1536f);
            face.sizes[i] = new Vector2(fields[i].size.x / 1024f, fields[i].size.y / 1536f);
        }
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                var p = new Vector2(x * 2 + 1, 1536 - y * 2 - 1);
                for (int f = 0; f < fields.Length; f++)
                    if (fields[f].Contains(p)) { face.regions[y * Width + x] = (byte)(f + 1); face.totals[f]++; break; }
            }
        foreach (int total in face.totals) if (total == 0) throw new InvalidOperationException("Empty scratch field: " + id);
        var paper = source.GetPixels32();
        var closed = (Color32[])paper.Clone();
        for (int y = 0; y < source.height; y++)
            for (int x = 0; x < source.width; x++)
            {
                if (face.regions[(y / 2) * Width + x / 2] == 0) continue;
                int i = y * source.width + x;
                byte grain = (byte)((x * 13 + y * 7 + (x ^ y) * 3) % 9);
                paper[i] = new Color32((byte)(248 - grain), (byte)(234 - grain), (byte)(198 - grain), 255);
                closed[i] = Foil(x / 2, y / 2);
            }
        face.paper = Texture(id + " print", paper, 1024, 1536);
        face.closed = Texture(id + " intact", closed, 1024, 1536);
        Cache[id] = face;
        return face;
    }

    public static Texture2D Texture(string name, Color32[] pixels, int w, int h)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }
    public static Color32 Foil(int x, int y)
    {
        int noise = ((x * 29 + y * 53) ^ (x * y * 7)) & 15;
        int stripe = (x + y) % 24 < 2 ? -13 : 0;
        byte gray = (byte)Mathf.Clamp(184 + noise + stripe + 18 * Mathf.Sin(y * .035f), 0, 255);
        return new Color32(gray, (byte)Mathf.Min(255, gray + 5), (byte)Mathf.Min(255, gray + 12), 255);
    }

    /// <summary>Uncovered text boxes on the card, as x, y, width, height in art pixels.</summary>
    public static Rect[] PrintedSlots(string id)
    {
        if (id != "cross_town") return new Rect[0];
        var slots = new Rect[TicketGenerator.CrossRows];
        for (int i = 0; i < slots.Length; i++) slots[i] = new Rect(104, 408 + i * 62, 816, 60);
        return slots;
    }

    static Field[] Fields(string id)
    {
        switch (id)
        {
            case "double_oops":
                return new[] { new Field(168, 1018, 264, 132), new Field(457, 1018, 261, 132), new Field(746, 1018, 204, 132),
                    new Field(168, 1222, 264, 126), new Field(457, 1222, 261, 126), new Field(746, 1222, 204, 126) };
            case "gold_teeth":
                var teeth = new Field[8];
                for (int i = 0; i < 8; i++)
                {
                    float dx = (i % 4) * 228, dy = (i / 4) * 211;
                    var points = new[] { new Vector2(84, 708), new Vector2(96, 688), new Vector2(122, 677), new Vector2(148, 680), new Vector2(169, 690), new Vector2(195, 679), new Vector2(220, 677), new Vector2(242, 692), new Vector2(252, 716), new Vector2(248, 747), new Vector2(234, 778), new Vector2(226, 815), new Vector2(211, 840), new Vector2(195, 837), new Vector2(171, 794), new Vector2(148, 833), new Vector2(130, 840), new Vector2(111, 815), new Vector2(101, 779), new Vector2(88, 745) };
                    for (int j = 0; j < points.Length; j++) points[j] += new Vector2(dx, dy);
                    teeth[i] = new Field(83 + dx, 676 + dy, 171, 166) { polygon = points, center = new Vector2(169 + dx, 753 + dy), size = new Vector2(145, 140) };
                }
                return teeth;
            case "big_maybe":
                return new[] { new Field(399, 681, 230, 230) { circle = true }, new Field(86, 1072, 267, 122), new Field(383, 1072, 267, 122), new Field(677, 1072, 263, 122),
                    new Field(86, 1226, 267, 120), new Field(383, 1226, 267, 120), new Field(677, 1226, 263, 120) };
            case "luck_ish":
                var leaves = new Field[5];
                var leaf = new[] { new Vector2(474, 597), new Vector2(472, 543), new Vector2(458, 495), new Vector2(431, 457), new Vector2(399, 439), new Vector2(351, 438), new Vector2(314, 449), new Vector2(282, 475), new Vector2(267, 508), new Vector2(262, 537), new Vector2(212, 541), new Vector2(176, 551), new Vector2(147, 574), new Vector2(131, 605), new Vector2(131, 637), new Vector2(150, 672), new Vector2(180, 699), new Vector2(222, 717), new Vector2(270, 731), new Vector2(320, 740), new Vector2(371, 742), new Vector2(382, 709), new Vector2(400, 674), new Vector2(427, 644), new Vector2(452, 623) };
                for (int i = 0; i < 4; i++)
                {
                    var points = new Vector2[leaf.Length];
                    for (int j = 0; j < points.Length; j++) points[j] = new Vector2(i % 2 == 0 ? leaf[j].x : 1024 - leaf[j].x, i < 2 ? leaf[j].y : 1540 - leaf[j].y);
                    leaves[i] = new Field(i % 2 == 0 ? 125 : 545, i < 2 ? 432 : 790, 355, 320) { polygon = points,
                        center = new Vector2(i % 2 == 0 ? 303 : 721, i < 2 ? 596 : 948), size = new Vector2(225, 225) };
                }
                leaves[4] = new Field(405, 667, 216, 216) { circle = true };
                return leaves;
            case "spin_the_block":
                var bets = new Field[7];
                bets[0] = new Field(372, 370, 280, 280) { circle = true };
                for (int i = 0; i < 6; i++) bets[i + 1] = new Field(72 + (i % 3) * 300, 760 + (i / 3) * 200, 280, 170);
                return bets;
            case "stash_house":
                var stash = new Field[20];
                for (int i = 0; i < 3; i++) stash[i] = new Field(130 + i * 262, 330, 240, 150);
                for (int i = 0; i < 5; i++) stash[3 + i] = new Field(72 + i * 179, 560, 165, 96);
                for (int i = 0; i < 12; i++) stash[8 + i] = new Field(72 + (i % 4) * 224, 720 + (i / 4) * 150, 208, 134);
                return stash;
            case "cross_town":
                var letters = new Field[16];
                for (int i = 0; i < 16; i++) letters[i] = new Field(48 + (i % 8) * 116, 1040 + (i / 8) * 130, 108, 120);
                return letters;
            case "redline_sevens":
                var redline = new Field[23];
                for (int row = 0; row < 5; row++)
                {
                    float y = 400 + row * 128;
                    for (int r = 0; r < 3; r++) redline[row * 4 + r] = new Field(120 + r * 160, y, 148, 112);
                    redline[row * 4 + 3] = new Field(630, y, 300, 112);
                }
                for (int i = 0; i < 3; i++) redline[20 + i] = new Field(295 + i * 170, 1090, 160, 160) { circle = true };
                return redline;
            default: throw new InvalidOperationException("Unknown ticket art: " + id);
        }
    }
}

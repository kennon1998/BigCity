using System.Collections.Generic;
using UnityEngine;

/// <summary>The printed symbols under the foil, drawn from code: coin, bolt, star, bell, gold tooth and empty socket.</summary>
public static class TicketIcons
{
    const int S = 128;
    static readonly Dictionary<string, Texture2D> Cache = new Dictionary<string, Texture2D>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetCache() => Cache.Clear();
    static readonly Color Gold = new Color(.93f, .68f, .13f), Dark = new Color(.27f, .17f, .05f), Blue = new Color(.1f, .3f, .75f), Red = new Color(.78f, .16f, .12f);

    public static Texture2D For(string field)
    {
        if (field != "COIN" && field != "BOLT" && field != "STAR" && field != "BELL" && field != "GOLD" && field != "GAP" && field != "STACK" && field != "EMPTY") return null;
        if (Cache.TryGetValue(field, out var t) && t != null) return t;
        t = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                // Four samples per pixel for smooth edges
                Color sum = Color.clear;
                for (int k = 0; k < 4; k++)
                {
                    float u = (x + .25f + .5f * (k % 2)) / S * 2f - 1f, v = (y + .25f + .5f * (k / 2)) / S * 2f - 1f;
                    sum += Shade(field, u, v);
                }
                px[y * S + x] = sum * .25f;
            }
        t.SetPixels(px);
        t.Apply();
        Cache[field] = t;
        return t;
    }

    static Color Shade(string f, float u, float v)
    {
        float r = Mathf.Sqrt(u * u + v * v);
        switch (f)
        {
            case "COIN":
                if (r > .9f) return Color.clear;
                if (r > .8f || (r > .6f && r < .66f)) return Dark;
                return InPoly(u, v, Dollar) ? Dark : Gold;
            case "STAR":
                return Fill(InPoly(u, v, OuterStar), InPoly(u, v, InnerStar), Blue, Dark);
            case "BOLT":
                return Fill(InPoly(u, v, Bolt), InPoly(u * 1.18f, v * 1.12f, Bolt), new Color(.95f, .75f, .1f), Dark);
            case "BELL":
                bool bell = InPoly(u, v, BellShape) || new Vector2(u, v - .78f).magnitude < .13f || new Vector2(u, v + .75f).magnitude < .16f;
                bool inner = InPoly(u * 1.16f, (v - .03f) * 1.14f, BellShape);
                return Fill(bell, inner, Red, Dark);
            case "STACK":
                for (int i = 0; i < 3; i++)
                {
                    float cy = -.45f + i * .4f;
                    float ellipse = u * u / .64f + (v - cy) * (v - cy) / .07f;
                    if (ellipse < 1) return ellipse > .72f ? Dark : Gold;
                    if (Mathf.Abs(u) < .79f && v > cy - .24f && v < cy) return Mathf.Abs(u) > .68f || ((int)((u + 1) * 18) % 4 == 0) ? Dark : Gold;
                }
                return Color.clear;
            case "EMPTY":
                float ring = u * u / .75f + v * v / .3f;
                return ring < 1 && ring > .65f ? Dark : Color.clear;
            case "GAP":
                // An open socket, visibly different in silhouette from a filled tooth.
                bool sides = Mathf.Abs(u) > .47f && Mathf.Abs(u) < .66f && v > -.1f && v < .4f;
                float cup = Mathf.Sqrt(u * u + (v + .05f) * (v + .05f));
                bool curve = v < -.05f && cup > .47f && cup < .66f;
                bool dash = Mathf.Abs(u) < .2f && v > .12f && v < .25f;
                return sides || curve || dash ? Dark : Color.clear;
            default:
                bool tooth = InPoly(u, v, Tooth);
                bool innerT = InPoly(u * 1.17f, v * 1.15f, Tooth);
                return Fill(tooth, innerT, Gold, Dark);
        }
    }

    static Color Fill(bool outer, bool inner, Color body, Color line) => !outer ? Color.clear : inner ? body : line;

    static readonly Vector2[] Bolt = { new Vector2(.2f, .95f), new Vector2(-.55f, -.08f), new Vector2(-.08f, -.08f), new Vector2(-.28f, -.95f), new Vector2(.58f, .22f), new Vector2(.1f, .22f) };
    static readonly Vector2[] BellShape = { new Vector2(-.14f, .7f), new Vector2(.14f, .7f), new Vector2(.42f, .45f), new Vector2(.5f, -.1f), new Vector2(.82f, -.55f), new Vector2(-.82f, -.55f), new Vector2(-.5f, -.1f), new Vector2(-.42f, .45f) };
    static readonly Vector2[] Tooth = { new Vector2(-.42f, .9f), new Vector2(-.75f, .6f), new Vector2(-.72f, .05f), new Vector2(-.5f, -.85f), new Vector2(-.28f, -.85f), new Vector2(-.12f, -.25f), new Vector2(.12f, -.25f), new Vector2(.28f, -.85f), new Vector2(.5f, -.85f), new Vector2(.72f, .05f), new Vector2(.75f, .6f), new Vector2(.42f, .9f), new Vector2(0f, .72f) };
    static readonly Vector2[] Dollar = { new Vector2(-.3f, .42f), new Vector2(.3f, .42f), new Vector2(.3f, .26f), new Vector2(-.12f, .26f), new Vector2(-.12f, .08f), new Vector2(.3f, .08f), new Vector2(.3f, -.42f), new Vector2(-.3f, -.42f), new Vector2(-.3f, -.26f), new Vector2(.12f, -.26f), new Vector2(.12f, -.08f), new Vector2(-.3f, -.08f) };

    static Vector2[] Star(float R)
    {
        var p = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.PI / 2f + i * Mathf.PI / 5f, rad = i % 2 == 0 ? R : R * .42f;
            p[i] = new Vector2(Mathf.Cos(a) * rad, Mathf.Sin(a) * rad);
        }
        return p;
    }

    static readonly Vector2[] OuterStar = Star(.95f), InnerStar = Star(.72f);

    static bool InPoly(float x, float y, Vector2[] p)
    {
        bool c = false;
        for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
            if ((p[i].y > y) != (p[j].y > y) && x < (p[j].x - p[i].x) * (y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
        return c;
    }
}

using System.IO;
using UnityEngine;

/// <summary>Finds shimmering surfaces: renders each view twice with the camera moved a hair, and reports pixels that jump to or from near black.
/// Real geometry barely changes over such a small move, so a big jump means two surfaces are fighting. Call in Play mode.</summary>
public static class FlickerCheck
{
    static readonly (string name, Vector3 eye, Vector3 at)[] Views =
    {
        ("lot", new Vector3(13f, 1.7f, -26f), new Vector3(0f, 2f, 0f)),
        ("forecourt far", new Vector3(20f, 1.7f, -38f), new Vector3(0f, 1f, 5f)),
        ("store wall", new Vector3(14f, 1.7f, -4f), new Vector3(0f, 2.5f, 3f)),
        ("store inside", new Vector3(0f, 1.8f, 1.5f), new Vector3(1f, 1.2f, 9f)),
        ("aisle", new Vector3(-1.4f, 1.7f, 2.4f), new Vector3(-1.4f, 1f, 9f)),
        ("Elm St", new Vector3(-52f, 1.7f, -22f), new Vector3(-56f, 1.5f, 40f)),
        ("alley", new Vector3(-89.5f, 1.7f, -24f), new Vector3(-89.5f, 1.5f, 30f)),
        ("high", new Vector3(30f, 30f, -60f), new Vector3(-20f, 0f, 30f)),
    };

    public static string Run(string outDir)
    {
        var cam = Camera.main;
        const int w = 960, h = 540;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var a = new Texture2D(w, h, TextureFormat.RGB24, false);
        var b = new Texture2D(w, h, TextureFormat.RGB24, false);
        var prev = cam.targetTexture;
        cam.targetTexture = rt;
        string log = "";
        foreach (var v in Views)
        {
            Grab(cam, rt, a, v.eye, v.at);
            Grab(cam, rt, b, v.eye + new Vector3(.004f, .003f, .004f), v.at);
            var pa = a.GetPixels32(); var pb = b.GetPixels32();
            int bad = 0;
            var vis = new Color32[pa.Length];
            for (int i = 0; i < pa.Length; i++)
            {
                int la = (pa[i].r + pa[i].g + pa[i].b) / 3, lb = (pb[i].r + pb[i].g + pb[i].b) / 3;
                bool jump = (Mathf.Min(la, lb) < 40) && Mathf.Abs(la - lb) > 70;
                if (jump) { bad++; vis[i] = new Color32(255, 0, 255, 255); }
                else vis[i] = pa[i];
            }
            log += $"{v.name}: {bad} jumping pixels ({bad * 100f / pa.Length:F3}%)\n";
            var o = new Texture2D(w, h, TextureFormat.RGB24, false);
            o.SetPixels32(vis);
            o.Apply();
            File.WriteAllBytes(Path.Combine(outDir, "flick_" + v.name.Replace(" ", "_") + ".png"), o.EncodeToPNG());
            Object.Destroy(o);
        }
        cam.targetTexture = prev;
        RenderTexture.active = null;
        rt.Release();
        return log;
    }

    /// <summary>Turns and walks the camera in small steps and looks for what a person sees as flicker: the picture, or part of it, suddenly going dark for a step.</summary>
    public static string Sweep(string outDir)
    {
        var cam = Camera.main;
        const int w = 640, h = 360, gx = 32, gy = 18, steps = 48;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var t = new Texture2D(w, h, TextureFormat.RGB24, false);
        var prevT = cam.targetTexture;
        cam.targetTexture = rt;
        var paths = new (string, Vector3, float, Vector3)[]
        {
            ("inside turn", new Vector3(0f, 1.7f, 4f), 0f, new Vector3(0f, 0f, 0f)),
            ("aisle walk", new Vector3(-1.4f, 1.7f, 2f), 0f, new Vector3(0f, 0f, .1f)),
            ("into store", new Vector3(0f, 1.7f, -5f), 0f, new Vector3(0f, 0f, .2f)),
            ("lot turn", new Vector3(10f, 1.7f, -20f), -60f, new Vector3(0f, 0f, 0f)),
            ("under canopy", new Vector3(-10f, 1.7f, -10f), 90f, new Vector3(.4f, 0f, 0f)),
            ("Elm walk", new Vector3(-52f, 1.7f, -20f), 0f, new Vector3(0f, 0f, .5f)),
        };
        string log = "";
        foreach (var (name, eye, yaw0, drift) in paths)
        {
            float[] prev = null; float prevMean = 0f, worstMean = 0f, worstBlock = 0f; int worstAt = -1; byte[] worstPng = null, worstPrev = null, lastPng = null;
            for (int s = 0; s < steps; s++)
            {
                float yaw = yaw0 + (drift == Vector3.zero ? s * 7.5f : Mathf.Sin(s * .4f) * 3f);
                cam.transform.SetPositionAndRotation(eye + drift * s, Quaternion.Euler(4f, yaw, 0f));
                cam.Render();
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                t.Apply();
                var p = t.GetPixels32();
                var g = new float[gx * gy]; float mean = 0f;
                for (int i = 0; i < p.Length; i++)
                {
                    float l = (p[i].r + p[i].g + p[i].b) / 3f;
                    g[(i / w) * gy / h * gx + (i % w) * gx / w] += l;
                    mean += l;
                }
                mean /= p.Length;
                for (int i = 0; i < g.Length; i++) g[i] /= p.Length / (float)g.Length;
                var png = t.EncodeToPNG();
                if (prev != null)
                {
                    float block = 0f;
                    for (int i = 0; i < g.Length; i++) if (g[i] < 45f) block = Mathf.Max(block, prev[i] - g[i]);
                    worstMean = Mathf.Max(worstMean, Mathf.Abs(mean - prevMean));
                    if (block > worstBlock) { worstBlock = block; worstAt = s; worstPng = png; worstPrev = lastPng; }
                }
                prev = g; prevMean = mean; lastPng = png;
            }
            log += $"{name}: biggest whole-picture jump {worstMean:F1}/255, biggest patch going dark {worstBlock:F0}/255 at step {worstAt}\n";
            if (worstPng != null)
            {
                File.WriteAllBytes(Path.Combine(outDir, "sweep_" + name.Replace(" ", "_") + "_b.png"), worstPng);
                File.WriteAllBytes(Path.Combine(outDir, "sweep_" + name.Replace(" ", "_") + "_a.png"), worstPrev);
            }
        }
        cam.targetTexture = prevT;
        RenderTexture.active = null;
        rt.Release();
        return log;
    }

    static void Grab(Camera cam, RenderTexture rt, Texture2D t, Vector3 eye, Vector3 at)
    {
        cam.transform.position = eye;
        cam.transform.LookAt(at);
        cam.Render();
        RenderTexture.active = rt;
        t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        t.Apply();
    }
}

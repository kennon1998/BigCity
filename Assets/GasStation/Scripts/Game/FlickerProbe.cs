#if UNITY_EDITOR
using System.Collections;
using System.IO;
using UnityEngine;

/// <summary>Editor-only check. Watches the real Game view, frame by frame, while the camera moves slowly, and records dips:
/// a frame where the picture or a patch of it goes darker than both the frame before and the frame after. Normal motion can't do that.</summary>
public class FlickerProbe : MonoBehaviour
{
    public static string Result = "running";
    public string outDir;

    static readonly (string name, Vector3 eye, float yaw, Vector3 move, float turn)[] Paths =
    {
        ("standing inside", new Vector3(0f, 1.7f, 4f), 0f, Vector3.zero, 0f),
        ("turning inside", new Vector3(0f, 1.7f, 5f), 0f, Vector3.zero, .6f),
        ("walking into store", new Vector3(0f, 1.7f, -8f), 0f, new Vector3(0f, 0f, .03f), 0f),
        ("standing in lot", new Vector3(13f, 1.7f, -26f), -25f, Vector3.zero, 0f),
        ("turning in lot", new Vector3(13f, 1.7f, -26f), -60f, Vector3.zero, .6f),
        ("walking under canopy", new Vector3(-14f, 1.7f, -9f), 90f, new Vector3(.03f, 0f, 0f), 0f),
        ("walking Elm St", new Vector3(-52f, 1.7f, -20f), 0f, new Vector3(0f, 0f, .03f), 0f),
    };

    IEnumerator Start()
    {
        var cam = Camera.main.transform;
        const int gx = 24, gy = 14, frames = 150;
        var log = "";
        foreach (var (name, eye, yaw, move, turn) in Paths)
        {
            var g = new float[frames][];
            var mean = new float[frames];
            Texture2D worst = null;
            int worstF = -1, dips = 0, blockDips = 0;
            float worstDrop = 0f, minFrameFps = 9999f;
            Color32[][] keep = new Color32[3][];
            int w = 0, h = 0;
            for (int f = 0; f < frames; f++)
            {
                cam.SetPositionAndRotation(eye + move * f, Quaternion.Euler(4f, yaw + turn * f, 0f));
                yield return new WaitForEndOfFrame();
                minFrameFps = Mathf.Min(minFrameFps, 1f / Mathf.Max(Time.unscaledDeltaTime, 1e-4f));
                var t = ScreenCapture.CaptureScreenshotAsTexture();
                var p = t.GetPixels32();
                w = t.width; h = t.height;
                var cells = new float[gx * gy];
                float m = 0f;
                for (int i = 0; i < p.Length; i += 7)
                {
                    float l = (p[i].r + p[i].g + p[i].b) / 3f;
                    cells[(i / w) * gy / h * gx + (i % w) * gx / w] += l;
                    m += l;
                }
                float n = p.Length / 7f;
                g[f] = cells;
                mean[f] = m / n;
                for (int i = 0; i < cells.Length; i++) cells[i] /= n / cells.Length;
                keep[0] = keep[1]; keep[1] = keep[2]; keep[2] = p;
                Destroy(t);
                if (f >= 2)
                {
                    float dip = Mathf.Min(mean[f - 2], mean[f]) - mean[f - 1];
                    if (dip > 1.5f) dips++;
                    float drop = 0f;
                    for (int i = 0; i < cells.Length; i++)
                        drop = Mathf.Max(drop, Mathf.Min(g[f - 2][i], g[f][i]) - g[f - 1][i]);
                    if (drop > 12f) blockDips++;
                    if (drop > worstDrop && keep[1] != null)
                    {
                        worstDrop = drop; worstF = f - 1;
                        if (worst == null) worst = new Texture2D(w, h, TextureFormat.RGB24, false);
                        worst.SetPixels32(keep[1]);
                    }
                }
            }
            log += $"{name}: whole-picture dips {dips}, patch dips {blockDips}, worst patch dip {worstDrop:F0}/255 at frame {worstF}, slowest frame {minFrameFps:F0} fps\n";
            if (worst != null && worstDrop > 12f)
            {
                worst.Apply();
                File.WriteAllBytes(Path.Combine(outDir, "dip_" + name.Replace(" ", "_") + ".png"), worst.EncodeToPNG());
            }
            if (worst != null) Destroy(worst);
        }
        Result = log;
    }
}
#endif

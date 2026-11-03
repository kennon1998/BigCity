#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Editor-only check. Times real frames from fixed views, with each expensive system switched off in turn, to show what actually costs frame time.</summary>
public class PerfProbe : MonoBehaviour
{
    public static string Result = "running";
    public bool baselineOnly;

    static readonly (string name, Vector3 eye, float yaw)[] Views =
    {
        ("lot toward store", new Vector3(13f, 1.7f, -26f), -25f),
        ("lot toward houses", new Vector3(-14f, 1.7f, -20f), -30f),
        ("inside store", new Vector3(0f, 1.7f, 1.5f), 10f),
        ("Elm St", new Vector3(-52f, 1.7f, -22f), -5f),
        ("rough ground", new Vector3(-24f, 1.7f, -27f), 8f),
    };

    IEnumerator Start()
    {
        var cam = Camera.main;
        var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
        var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
        var shadow = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Shadow Casters Count");
        var main = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 15);
        var log = new List<string>();
        var foliage = FindAnyObjectByType<FoliageInstancer>();
        var sun = FindObjectsByType<Light>(FindObjectsSortMode.None).First(l => l.type == LightType.Directional);
        var asset = UniversalRenderPipeline.asset;
        var renderers = FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None);
        var rendererData = (ScriptableRendererData)typeof(UniversalRenderPipelineAsset).GetProperty("scriptableRendererData", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(asset);
        var ssao = rendererData.rendererFeatures.FirstOrDefault(f => f != null && f.GetType().Name.Contains("Ambient"));
        System.Action<bool> Named(params string[] prefixes)
        {
            var set = renderers.Where(r => prefixes.Any(p => r.name.StartsWith(p))).ToArray();
            return on => { foreach (var r in set) r.enabled = on; };
        }
        var tests = new List<(string, System.Action<bool>)> { ("everything on", _ => { }) };
        if (!baselineOnly)
        {
            tests.Add(("no grass or trees", on => foliage.enabled = on));
            tests.Add(("no sun shadows", on => sun.shadows = on ? LightShadows.Soft : LightShadows.None));
            tests.Add(("no anti-aliasing", on => asset.msaaSampleCount = on ? 4 : 1));
            if (ssao != null) tests.Add(("no ambient occlusion", on => ssao.SetActive(on)));
            tests.Add(("no shelf products", Named("Products_")));
            tests.Add(("no block walls", Named("Block_Walls")));
            tests.Add(("no terrain", Named("Terrain_")));
            tests.Add(("no houses", Named("House_")));
        }
        foreach (var (view, eye, yaw) in Views)
        {
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(4f, yaw, 0f));
            float baseMs = 0f;
            foreach (var (name, set) in tests)
            {
                set(false);
                for (int i = 0; i < 12; i++) yield return null;
                float sum = 0f, worst = 0f; const int n = 90;
                for (int i = 0; i < n; i++) { yield return null; sum += Time.unscaledDeltaTime; worst = Mathf.Max(worst, Time.unscaledDeltaTime); }
                float ms = sum / n * 1000f;
                if (name == "everything on")
                {
                    baseMs = ms;
                    log.Add($"\n{view}: {ms:F1} ms ({1000f / ms:F0} fps), {tris.LastValue / 1000000f:F2}M triangles, {batches.LastValue} batches, {setpass.LastValue} setpass, {shadow.LastValue} shadow casters, slowest frame {worst * 1000f:F1} ms");
                }
                else log.Add($"  {name}: saves {baseMs - ms:F1} ms, {tris.LastValue / 1000000f:F2}M tris, {batches.LastValue} batches");
                set(true);
            }
        }
        tris.Dispose(); batches.Dispose(); setpass.Dispose(); shadow.Dispose(); main.Dispose();
        Result = string.Join("\n", log);
    }
}
#endif

using System.Collections.Generic;
using UnityEngine;

/// <summary>Updates just the four ticket UV slots in the existing prop atlas at runtime.
/// The rack, counter and original material assets are preserved.</summary>
public sealed class TicketRackArt : MonoBehaviour
{
    readonly List<Renderer> changed = new List<Renderer>();
    Material original, replacement;
    RenderTexture atlas;

    public void Apply()
    {
        var renderers = FindObjectsByType<Renderer>();
        foreach (var renderer in renderers)
            foreach (var material in renderer.sharedMaterials)
                if (material != null && material.name == "GS_props" && material.mainTexture != null && material.mainTexture.name == "prop_atlas")
                { original = material; break; }
        if (original == null || original.mainTexture.width != 4096 || original.mainTexture.height != 4096) return;
        atlas = new RenderTexture(4096, 4096, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            { name = "Station props with new tickets", useMipMap = true, autoGenerateMips = false, filterMode = FilterMode.Trilinear, anisoLevel = 8 };
        atlas.Create();
        var previousTarget = RenderTexture.active;
        Graphics.Blit(original.mainTexture, atlas);
        // UV rectangles from blender/scripts/build_props.py's 4096px packing, including its 8px gutters.
        var ids = new[] { "double_oops", "gold_teeth", "big_maybe", "luck_ish" };
        var positions = new[] { new Vector2Int(3082, 8), new Vector2Int(3410, 8), new Vector2Int(3738, 8), new Vector2Int(8, 1082) };
        var patch = RenderTexture.GetTemporary(320, 480, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        try
        {
            for (int i = 0; i < ids.Length; i++)
            {
                Graphics.Blit(TicketArt.Get(ids[i]).closed, patch);
                int x = positions[i].x, y = positions[i].y;
                Graphics.CopyTexture(patch, 0, 0, 0, 0, 320, 480, atlas, 0, 0, x, y);
                for (int pad = 1; pad <= 4; pad++)
                {
                    Graphics.CopyTexture(patch, 0, 0, 0, 0, 320, 1, atlas, 0, 0, x, y - pad);
                    Graphics.CopyTexture(patch, 0, 0, 0, 479, 320, 1, atlas, 0, 0, x, y + 479 + pad);
                    Graphics.CopyTexture(patch, 0, 0, 0, 0, 1, 480, atlas, 0, 0, x - pad, y);
                    Graphics.CopyTexture(patch, 0, 0, 319, 0, 1, 480, atlas, 0, 0, x + 319 + pad, y);
                }
            }
        }
        finally { RenderTexture.active = previousTarget; RenderTexture.ReleaseTemporary(patch); }
        atlas.GenerateMips();
        replacement = new Material(original) { name = "GS_props (ticket update)" };
        replacement.mainTexture = atlas;
        foreach (var renderer in renderers)
        {
            var materials = renderer.sharedMaterials; bool used = false;
            for (int i = 0; i < materials.Length; i++) if (materials[i] == original) { materials[i] = replacement; used = true; }
            if (used) { renderer.sharedMaterials = materials; changed.Add(renderer); }
        }
    }
    void OnDestroy()
    {
        foreach (var renderer in changed)
        {
            if (renderer == null) continue;
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++) if (materials[i] == replacement) materials[i] = original;
            renderer.sharedMaterials = materials;
        }
        if (replacement != null) Destroy(replacement);
        if (atlas != null) { atlas.Release(); Destroy(atlas); }
    }
}

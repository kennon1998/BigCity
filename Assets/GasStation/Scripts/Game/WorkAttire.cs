using System.Collections.Generic;
using UnityEngine;

/// <summary>Puts the player in the uniform for their job while clocked in, and back in their own clothes afterwards.
/// Uniforms are textures on the same garment meshes, with the hood taken off. Each job's are in Resources/Uniforms.</summary>
public static class WorkAttire
{
    public const string Station = "station", FriesInBag = "fib";

    sealed class Worn { public readonly Dictionary<Renderer, Texture> Own = new Dictionary<Renderer, Texture>(); public GameObject Hat; }
    static readonly Dictionary<GameObject, Worn> wearing = new Dictionary<GameObject, Worn>();

    public static void Wear(IEnumerable<GameObject> characters, string job)
    {
        foreach (var character in characters) WearOn(character, job);
    }

    public static void TakeOff(IEnumerable<GameObject> characters)
    {
        foreach (var character in characters)
        {
            if (character == null || !wearing.TryGetValue(character, out var worn)) continue;
            foreach (var pair in worn.Own) if (pair.Key != null) SetMap(pair.Key, pair.Value);
            foreach (var part in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (part.name.Contains("Hood")) part.gameObject.SetActive(true);
            if (worn.Hat != null) Object.Destroy(worn.Hat);
            wearing.Remove(character);
        }
    }

    static void WearOn(GameObject character, string job)
    {
        if (character == null) return;
        if (!wearing.TryGetValue(character, out var worn)) wearing[character] = worn = new Worn();
        string tag = character.name.Contains("Female") ? "f" : "m";
        foreach (var part in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (part.name.Contains("Hood")) { part.gameObject.SetActive(false); continue; }
            string piece = part.name.Contains("Shirt") ? "shirt" : part.name.Contains("Pants") ? "pants" : null;
            if (piece == null) continue;
            var map = Resources.Load<Texture2D>($"Uniforms/{job}_{tag}_{piece}");
            if (map == null) continue;
            if (!worn.Own.ContainsKey(part)) worn.Own[part] = part.material.GetTexture("_BaseMap");
            SetMap(part, map);
        }
        if (worn.Hat != null) Object.Destroy(worn.Hat);
        if (job == FriesInBag) worn.Hat = Visor(character);
    }

    static void SetMap(Renderer part, Texture map)
    {
        foreach (var material in part.materials)
        {
            material.SetTexture("_BaseMap", map);
            material.SetTexture("_MainTex", map);
        }
    }

    // A paper-hat style visor in the restaurant's colours, on the head bone so it follows every animation.
    static GameObject Visor(GameObject character)
    {
        var animator = character.GetComponent<Animator>();
        var head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null) return null;
        var hat = new GameObject("Fib_Visor");
        hat.transform.SetParent(head, false);
        // Head bones in this rig point up their local y, with the face along local z.
        hat.transform.localPosition = new Vector3(0, .085f, .022f);
        hat.transform.localRotation = Quaternion.identity;
        var band = MakeMaterial(new Color(.33f, .1f, .2f));
        var brim = MakeMaterial(new Color(.93f, .55f, .17f));
        Ring(hat.transform, band, .086f, .106f, .05f);
        var peak = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Object.Destroy(peak.GetComponent<Collider>());
        peak.name = "Peak";
        peak.transform.SetParent(hat.transform, false);
        peak.transform.localPosition = new Vector3(0, .004f, .118f);
        peak.transform.localRotation = Quaternion.Euler(14, 0, 0);
        peak.transform.localScale = new Vector3(.17f, .004f, .11f);
        peak.GetComponent<Renderer>().sharedMaterial = brim;
        return hat;
    }

    static Material MakeMaterial(Color color)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = color };
        material.SetFloat("_Smoothness", .2f);
        return material;
    }

    static void Ring(Transform parent, Material material, float radiusX, float radiusZ, float height)
    {
        const int sides = 24;
        var verts = new Vector3[sides * 2];
        var tris = new int[sides * 6];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2 / sides;
            var at = new Vector3(Mathf.Sin(a) * radiusX, 0, Mathf.Cos(a) * radiusZ);
            verts[i * 2] = at;
            verts[i * 2 + 1] = at + Vector3.up * height;
            int j = (i + 1) % sides, t = i * 6;
            tris[t] = i * 2; tris[t + 1] = j * 2; tris[t + 2] = i * 2 + 1;
            tris[t + 3] = j * 2; tris[t + 4] = j * 2 + 1; tris[t + 5] = i * 2 + 1;
        }
        var mesh = new Mesh { name = "Visor band", vertices = verts, triangles = tris };
        mesh.RecalculateNormals();
        var go = new GameObject("Band", typeof(MeshFilter), typeof(MeshRenderer));
        go.transform.SetParent(parent, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
    }
}

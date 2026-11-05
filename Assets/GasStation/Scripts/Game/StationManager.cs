using System.Collections.Generic;
using UnityEngine;

/// <summary>The shift manager: a copy of the male player body in the station's work clothes, standing idle.</summary>
public static class StationManager
{
    const float Height = 1.78f, Radius = .3f;

    public static GameObject Spawn(GameObject body, Transform parent, Vector3 position, Vector3 facing, List<Material> materials)
    {
        foreach (var placeholder in Object.FindObjectsByType<MeshRenderer>())
            if (placeholder.name.StartsWith("PROPOSED_Clerk")) Object.Destroy(placeholder.gameObject);
        var look = facing - position;
        look.y = 0;
        var manager = Object.Instantiate(body, position, Quaternion.LookRotation(look), parent);
        manager.name = "Station_Manager";
        manager.SetActive(true);
        Object.Destroy(manager.GetComponent<HoldPose>());

        foreach (var part in manager.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;   // the player's body may be shadow-only in first person
            if (part.name.Contains("Hood")) { part.gameObject.SetActive(false); continue; }
            var material = new Material(part.sharedMaterial);
            materials.Add(material);
            part.sharedMaterial = material;
            if (part.name.Contains("Shirt")) Skin(material, "shirt");
            else if (part.name.Contains("Pants")) Skin(material, "pants");
            else if (part.name.Contains("Body")) material.SetColor("_BaseColor", new Color(.74f, .58f, .48f));
            else if (part.name.Contains("Shoes")) material.SetColor("_BaseColor", new Color(.3f, .28f, .27f));
        }

        var blocker = manager.AddComponent<CapsuleCollider>();
        blocker.height = Height;
        blocker.radius = Radius;
        blocker.center = new Vector3(0, Height / 2, 0);
        return manager;
    }

    static void Skin(Material material, string texture)
    {
        var map = Resources.Load<Texture2D>("Manager/" + texture);
        material.SetTexture("_BaseMap", map);
        material.SetTexture("_MainTex", map);
    }
}

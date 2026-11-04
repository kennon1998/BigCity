using System.Collections.Generic;
using UnityEngine;

/// <summary>Live ticket faces in the counter display's twelve pockets, so new tickets show without repainting the prop atlas.
/// The slope matches the Ticket_Display model built by blender/scripts/build_area1.py.</summary>
public sealed class TicketDisplayCards : MonoBehaviour
{
    const float CentreZ = 3.3f, ColumnGap = .19f, CardHeight = .145f, BehindGlass = .018f;
    static readonly Vector2 SlopeBottom = new Vector2(-7.33f, 1.11f), SlopeTop = new Vector2(-7.67f, 1.66f);   // x, height
    readonly List<Material> materials = new List<Material>();

    public void Build(TicketCatalog catalog)
    {
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var byTicket = new Dictionary<string, Material>();
        foreach (var def in catalog.tickets)
        {
            var material = new Material(lit);
            material.SetTexture("_BaseMap", TicketArt.Get(def.id).closed);
            material.SetFloat("_Smoothness", .25f);
            byTicket[def.id] = material;
            materials.Add(material);
        }
        Vector2 along = (SlopeTop - SlopeBottom).normalized;
        var up = new Vector3(along.x, along.y, 0);
        var outward = new Vector3(along.y, -along.x, 0);
        for (int row = 0; row < 4; row++)
            for (int column = 0; column < 3; column++)
            {
                var def = catalog.tickets[(row * 3 + column) % catalog.tickets.Length];
                Vector2 slope = Vector2.Lerp(SlopeBottom, SlopeTop, (row + .5f) / 4);
                var card = GameObject.CreatePrimitive(PrimitiveType.Quad);
                card.name = "DisplayCard_" + def.id;
                Destroy(card.GetComponent<Collider>());
                card.layer = FirstPersonWalker.InteriorLayer;
                card.transform.SetParent(transform, false);
                card.transform.SetPositionAndRotation(new Vector3(slope.x, slope.y, CentreZ + (column - 1) * ColumnGap) - outward * BehindGlass,
                    Quaternion.LookRotation(-outward, up));
                card.transform.localScale = new Vector3(CardHeight * 2 / 3, CardHeight, 1);
                var renderer = card.GetComponent<Renderer>();
                renderer.sharedMaterial = byTicket[def.id];
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
    }

    void OnDestroy()
    {
        foreach (var material in materials) if (material != null) Destroy(material);
    }
}

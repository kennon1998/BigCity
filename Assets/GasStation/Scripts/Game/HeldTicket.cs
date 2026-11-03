using UnityEngine;

/// <summary>The real 80 x 120 mm ticket the player carries. It sits in the right hand in third person and low in view in first person.</summary>
public class HeldTicket : MonoBehaviour
{
    public FirstPersonWalker walker;
    public Transform firstPersonAnchor;
    GameObject card;
    Material front;
    Ticket current;
    Transform hand;
    Animator animator;

    void Awake()
    {
        card = new GameObject("TicketInHand", typeof(MeshFilter), typeof(MeshRenderer));
        card.GetComponent<MeshFilter>().sharedMesh = BuildMesh();
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        front = new Material(lit);
        front.SetFloat("_Smoothness", .3f);
        var back = new Material(lit) { color = new Color(.93f, .88f, .76f) };
        card.GetComponent<MeshRenderer>().sharedMaterials = new[] { front, back };
        card.SetActive(false);
    }

    static Mesh BuildMesh()
    {
        const float w = .08f, h = .12f;
        var v = new[] { new Vector3(-w / 2, -h / 2, 0), new Vector3(w / 2, -h / 2, 0), new Vector3(w / 2, h / 2, 0), new Vector3(-w / 2, h / 2, 0),
                        new Vector3(w / 2, -h / 2, 0), new Vector3(-w / 2, -h / 2, 0), new Vector3(-w / 2, h / 2, 0), new Vector3(w / 2, h / 2, 0) };
        var uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up, Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        var m = new Mesh { name = "Ticket" };
        m.vertices = v;
        m.uv = uv;
        m.subMeshCount = 2;
        m.SetTriangles(new[] { 0, 2, 1, 0, 3, 2 }, 0);
        m.SetTriangles(new[] { 4, 6, 5, 4, 7, 6 }, 1);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    public void Show(Ticket t, Texture2D art)
    {
        current = t;
        card.SetActive(t != null);
        if (t != null) front.SetTexture("_BaseMap", art);
    }

    public bool Holding => current != null;

    void LateUpdate()
    {
        if (walker == null || current == null) return;
        if (!walker.thirdPerson && firstPersonAnchor != null)
        {
            card.transform.SetParent(firstPersonAnchor, false);
            card.transform.SetLocalPositionAndRotation(new Vector3(.17f, -.16f, .42f), Quaternion.Euler(12f, -8f, 3f));
            card.transform.localScale = Vector3.one * 1.2f;
            return;
        }
        animator = walker.ActiveAnimator;
        hand = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
        if (hand == null) return;
        card.transform.SetParent(hand, false);
        card.transform.localScale = Vector3.one;
        // Placed in the world relative to the wrist, facing the character, so it doesn't depend on the bone's axes
        var body = animator.transform;
        card.transform.SetPositionAndRotation(hand.position + body.forward * .085f + body.up * .045f + body.right * .012f,
            Quaternion.LookRotation(-(-body.forward * .85f + body.up * .5f).normalized, body.up));
    }
}

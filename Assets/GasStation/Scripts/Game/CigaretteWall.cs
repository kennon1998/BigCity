using UnityEngine;

/// <summary>The stocked rows of the cigarette wall behind the counter. Each row leans out slightly from the back of the case
/// built by blender/scripts/build_area1.py, so the printed shelves read as steps.</summary>
public sealed class CigaretteWall : MonoBehaviour
{
    const float ZMin = 2.05f, ZMax = 3.45f, HeightBottom = 1.24f, HeightTop = 2.28f, FrontX = -9.5f, BackX = -9.57f;
    // Top of each row in the picture, as a share of its height from the top edge.
    static readonly float[] RowEdges = { .0f, .185f, .345f, .5f, .66f, .82f, 1f };
    Material material;
    Mesh mesh;

    public void Build()
    {
        var picture = Resources.Load<Texture2D>("Interior/cigarette_wall");
        if (picture == null) return;
        int rows = RowEdges.Length - 1;
        var points = new Vector3[rows * 4];
        var uv = new Vector2[rows * 4];
        var triangles = new int[rows * 6];
        for (int row = 0; row < rows; row++)
        {
            float top = Mathf.Lerp(HeightTop, HeightBottom, RowEdges[row]), bottom = Mathf.Lerp(HeightTop, HeightBottom, RowEdges[row + 1]);
            int v = row * 4;
            points[v] = new Vector3(FrontX, bottom, ZMin);
            points[v + 1] = new Vector3(BackX, top, ZMin);
            points[v + 2] = new Vector3(BackX, top, ZMax);
            points[v + 3] = new Vector3(FrontX, bottom, ZMax);
            uv[v] = new Vector2(0, 1 - RowEdges[row + 1]);
            uv[v + 1] = new Vector2(0, 1 - RowEdges[row]);
            uv[v + 2] = new Vector2(1, 1 - RowEdges[row]);
            uv[v + 3] = new Vector2(1, 1 - RowEdges[row + 1]);
            int t = row * 6;
            triangles[t] = v; triangles[t + 1] = v + 1; triangles[t + 2] = v + 2;
            triangles[t + 3] = v; triangles[t + 4] = v + 2; triangles[t + 5] = v + 3;
        }
        mesh = new Mesh { name = "Cigarette rows", vertices = points, uv = uv, triangles = triangles };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetTexture("_BaseMap", picture);
        material.SetFloat("_Smoothness", .2f);

        var go = new GameObject("CigaretteRows", typeof(MeshFilter), typeof(MeshRenderer));
        go.layer = FirstPersonWalker.InteriorLayer;
        go.transform.SetParent(transform, false);
        go.GetComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    void OnDestroy()
    {
        if (material != null) Destroy(material);
        if (mesh != null) Destroy(mesh);
    }
}

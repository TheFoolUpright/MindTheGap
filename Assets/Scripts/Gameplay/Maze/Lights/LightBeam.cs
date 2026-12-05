using UnityEngine;

// Builds a soft see-through cone below a maze light, so it's obvious from down a
// corridor which light is on. The cone points down (-Y) from this object's origin.
// ExplorerLight shows or hides this object with the light's state.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class LightBeam : MonoBehaviour
{
    [Tooltip("Distance from the lamp to the floor, in metres.")]
    [SerializeField, Min(0.1f)] private float length = 2.5f;

    [Tooltip("Radius of the beam where it leaves the lamp.")]
    [SerializeField, Min(0f)] private float topRadius = 0.35f;

    [Tooltip("Radius of the beam where it reaches the floor.")]
    [SerializeField, Min(0f)] private float bottomRadius = 1.0f;

    [SerializeField, Range(6, 48)] private int segments = 24;

    private Mesh mesh;

    private void OnEnable() => Rebuild();

#if UNITY_EDITOR
    private void OnValidate()
    {
        // Rebuild after the inspector change has been applied.
        UnityEditor.EditorApplication.delayCall += () => { if (this != null) Rebuild(); };
    }
#endif

    private void OnDestroy()
    {
        if (mesh == null) return;
        if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh);
    }

    private void Rebuild()
    {
        if (mesh == null)
        {
            mesh = new Mesh { name = "LightBeam" };
            mesh.hideFlags = HideFlags.DontSave; // generated, never saved into the prefab
        }

        // Open-ended truncated cone. v = 1 at the lamp, 0 at the floor, so the
        // beam texture can fade it out towards the floor.
        int ring = segments + 1;
        var vertices = new Vector3[ring * 2];
        var normals = new Vector3[ring * 2];
        var uvs = new Vector2[ring * 2];
        var triangles = new int[segments * 6];
        float slope = (bottomRadius - topRadius) / length;

        for (int i = 0; i < ring; i++)
        {
            float t = (float)i / segments;
            float angle = t * Mathf.PI * 2f;
            var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            Vector3 normal = new Vector3(dir.x, slope, dir.z).normalized;

            vertices[i] = dir * topRadius;
            vertices[ring + i] = dir * bottomRadius + Vector3.down * length;
            normals[i] = normals[ring + i] = normal;
            uvs[i] = new Vector2(t, 0.98f);
            uvs[ring + i] = new Vector2(t, 0.02f);
        }

        for (int i = 0; i < segments; i++)
        {
            int k = i * 6;
            triangles[k] = i;
            triangles[k + 1] = i + 1;
            triangles[k + 2] = ring + i;
            triangles[k + 3] = i + 1;
            triangles[k + 4] = ring + i + 1;
            triangles[k + 5] = ring + i;
        }

        mesh.Clear();
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        GetComponent<MeshFilter>().sharedMesh = mesh;
    }
}

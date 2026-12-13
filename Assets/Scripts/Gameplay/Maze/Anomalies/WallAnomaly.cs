using UnityEngine;
using UnityEngine.Rendering;

public class WallAnomaly : MonoBehaviour
{
    public Shader shader;
    public bool isGlitch;
    [Min(0.1f)] public float duration = 6f;
    [Range(0, 1)] public float strength = 0.55f;
    [Range(0.2f, 3f)] public float speed = 1.15f;
    [Range(4, 24)] public int columns = 10;
    [Range(6, 40)] public int rows = 20;

    readonly System.Collections.Generic.List<GameObject> layers = new();
    Material overlay;
    float elapsed;

    void Awake()
    {
        Transform wall = transform.parent;
        if (wall == null || shader == null || !shader.isSupported) return;

        overlay = new Material(shader);
        overlay.SetMatrix("_WallSpace", wall.worldToLocalMatrix);
        overlay.SetVector("_Grid", new Vector4(columns, rows, Random.value * 10f, speed));
        if (isGlitch) overlay.SetFloat("_Strips", 1f);

        foreach (MeshFilter source in wall.GetComponentsInChildren<MeshFilter>())
        {
            if (source.transform.IsChildOf(transform) || source.sharedMesh == null) continue;
            MeshRenderer original = source.GetComponent<MeshRenderer>();
            if (original == null || !original.enabled) continue;
            GameObject layer = new GameObject("Wall colour");
            layer.layer = source.gameObject.layer;
            // Reproduce the exact mesh transform, including nested non-uniform scale.
            layer.transform.SetParent(source.transform, false);
            layer.AddComponent<MeshFilter>().sharedMesh = source.sharedMesh;
            var renderer = layer.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            var materials = new Material[source.sharedMesh.subMeshCount];
            for (int i = 0; i < materials.Length; i++) materials[i] = overlay;
            renderer.sharedMaterials = materials;
            layers.Add(layer);
        }
    }

    public bool Advance()
    {
        elapsed += Time.deltaTime;
        if (overlay == null || elapsed >= duration)
        {
            Destroy(gameObject);
            return true;
        }

        float fade = Mathf.Clamp01(Mathf.Min(elapsed, duration - elapsed) / 0.55f);
        overlay.SetFloat("_Elapsed", elapsed);
        overlay.SetFloat("_Strength", strength * fade);
        return false;
    }

    void OnDestroy()
    {
        foreach (var layer in layers)
            if (layer != null) Destroy(layer);
        if (overlay != null) Destroy(overlay);
    }
}

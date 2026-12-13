using UnityEngine;
using UnityEngine.Rendering;

public class WallAnomaly : MonoBehaviour
{
    // Keep the original prefab reference for duration and pattern selection.
    public AnimationClip clip;
    [Range(0, 1)] public float strength = 0.55f;
    [Range(0.2f, 3f)] public float speed = 1.15f;
    [Range(4, 24)] public int columns = 10;
    [Range(6, 40)] public int rows = 20;

    private bool preview;
    Material overlay;
    float elapsed;

    void Awake()
    {
        Animator animator = GetComponent<Animator>();
        if (animator != null) animator.enabled = false;
        foreach (Transform child in transform)
            child.gameObject.SetActive(false);

        Transform wall = transform.parent;
        if (wall == null || clip == null) return;
        Shader shader = Resources.Load<Shader>("MTGWallPulse");
        if (shader == null || !shader.isSupported)
        {
            Debug.LogError("Check Resources/MTGWallPulse.shader", this);
            return;
        }

        overlay = new Material(shader);
        overlay.SetMatrix("_WallSpace", wall.worldToLocalMatrix);
        overlay.SetVector("_Grid", new Vector4(columns, rows, Random.value * 10f, speed));
        if (clip.name.Contains("Glitch")) overlay.SetFloat("_Strips", 1f);

        // Only copy the original wall surfaces, never the old animation blocks.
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

    readonly System.Collections.Generic.List<GameObject> layers = new();

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Tools/Mind The Gap/Preview Mosaic on Selected Wall")]
    static void PreviewMosaic()
    {
        Transform wall = UnityEditor.Selection.activeTransform;
        if (!Application.isPlaying || wall == null || !wall.gameObject.scene.IsValid() ||
            !wall.name.StartsWith("Wall_") || wall.GetComponentInChildren<WallAnomaly>() != null)
        {
            Debug.LogWarning("In Play Mode select a free Wall_Vertical or Wall_Horizontal object.");
            return;
        }

        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MTGWallEffects/WallMosaic.prefab");
        if (prefab == null)
        {
            Debug.LogWarning("Expected Assets/MTGWallEffects/WallMosaic.prefab");
            return;
        }
        var effect = Instantiate(prefab, wall, false).GetComponent<WallAnomaly>();
        effect.preview = true;
    }

    void Update()
    {
        if (preview) Finished();
    }
#endif

    public bool Finished()
    {
        elapsed += Time.deltaTime;
        if (overlay == null || elapsed >= clip.length)
        {
            Destroy(gameObject);
            return true;
        }

        float fade = Mathf.Clamp01(Mathf.Min(elapsed, clip.length - elapsed) / 0.55f);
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

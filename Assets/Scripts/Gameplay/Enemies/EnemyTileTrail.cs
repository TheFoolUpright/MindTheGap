using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(EnemySpawn), typeof(MazeRefresh))]
public sealed class EnemyTileTrail : MonoBehaviour
{
    [SerializeField] Shader trailShader;
    [SerializeField, Min(0)] float fadeSeconds = 1.5f;
    [SerializeField, Range(0, 1)] float opacity = 0.62f;
    [SerializeField, Range(0, 3)] float speed = 0.65f;
    [SerializeField, Range(0.25f, 4)] float scale = 1;
    [SerializeField, Range(1, 4)] int iterations = 4;
    [SerializeField, Min(0.1f)] float wallHeight = 3;
    [Header("Play Mode")]
    [SerializeField] Transform previewTarget;

    readonly List<(int id, Transform root)> enemies = new();
    readonly Dictionary<Vector2Int, List<MeshFilter>> surfaces = new();
    readonly List<MeshFilter> slab = new();
    readonly Dictionary<Vector2Int, float> seen = new();
    readonly List<Vector2Int> active = new();
    MaterialPropertyBlock block;
    EnemySpawn spawn;
    MazeRefresh maze;
    Transform root;
    MazeLayoutData data;
    Material overlay;
    float size;
    float phase;

    void Awake()
    {
        block = new MaterialPropertyBlock();
        spawn = GetComponent<EnemySpawn>();
        maze = GetComponent<MazeRefresh>();
    }

    void OnEnable()
    {
        if (!trailShader || !trailShader.isSupported)
        {
            Debug.LogError("Assign the supported EnemyTileTrail shader.", this);
            enabled = false;
            return;
        }
        overlay = new Material(trailShader);
    }

    void OnDisable()
    {
        Clear();
        if (overlay) Destroy(overlay);
    }

    void Clear()
    {
        root = null;
        data = null;
        seen.Clear();
        active.Clear();
        surfaces.Clear();
        slab.Clear();
        enemies.Clear();
    }

    void Bind()
    {
        Clear();
        root = maze.CurrentRoot;
        data = maze.CurrentLayoutData;
        if (!root || !data) return;
        size = data.CellSize;
        var builder = root.GetComponent<ExplorerMazeBuilder>();
        if (builder && builder.BuiltCellSize > 0) size = builder.BuiltCellSize;
        Transform groups = root.Find("Generated Maze");
        if (!groups) groups = root;
        Index(groups.Find("Floors"), false);
        Index(groups.Find("Ceiling"), false);
        Index(groups.Find("Walls"), true);
        if (surfaces.Count == 0)
            Debug.LogWarning("No maze tile meshes found. Check Floors, Ceiling and Walls.", this);
    }

    void Index(Transform group, bool wall)
    {
        if (!group) return;
        var meshes = new List<MeshFilter>();
        foreach (Transform piece in group)
        {
            piece.GetComponentsInChildren<MeshFilter>(true, meshes);
            if (piece.name == "Floor")
            {
                slab.AddRange(meshes);
                continue;
            }

            Vector3 p = root.InverseTransformPoint(piece.position) / size;
            if (!wall)
            {
                Add(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z), meshes);
                continue;
            }

            // An edge belongs to both cells. The shader clips the opposite face.
            int x = Mathf.RoundToInt(p.x);
            int z = Mathf.RoundToInt(p.z);
            if (Mathf.Abs(p.x - x) < Mathf.Abs(p.z - z))
            {
                z = Mathf.FloorToInt(p.z);
                Add(x - 1, z, meshes);
                Add(x, z, meshes);
            }
            else
            {
                x = Mathf.FloorToInt(p.x);
                Add(x, z - 1, meshes);
                Add(x, z, meshes);
            }
        }
    }

    bool Inside(int x, int z)
    {
        return x >= 0 && z >= 0 && x < data.Width && z < data.Height;
    }

    void Add(int x, int z, List<MeshFilter> meshes)
    {
        if (!Inside(x, z)) return;
        var cell = new Vector2Int(x, z);
        if (!surfaces.TryGetValue(cell, out var list))
        {
            list = new List<MeshFilter>();
            surfaces.Add(cell, list);
        }
        foreach (var mesh in meshes)
            if (!mesh.GetComponentInParent<WallAnomaly>()) list.Add(mesh);
    }

    void Mark(Transform target)
    {
        if (!target) return;
        Vector3 p = root.InverseTransformPoint(target.position) / size;
        var cell = new Vector2Int(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z));
        if (!Inside(cell.x, cell.y)) return;
        if (!seen.ContainsKey(cell)) active.Add(cell);
        seen[cell] = Time.time;
    }

    void LateUpdate()
    {
        if (root != maze.CurrentRoot || data != maze.CurrentLayoutData) Bind();
        if (!root || !root.gameObject.activeInHierarchy || !data || size <= 0) return;
        phase += Time.deltaTime * speed;
        spawn.CollectActiveEnemies(enemies);
        foreach (var enemy in enemies) Mark(enemy.root);
        Mark(previewTarget);

        for (int i = active.Count - 1; i >= 0; i--)
        {
            var cell = active[i];
            float age = Time.time - seen[cell];
            if (age > 0 && age >= fadeSeconds)
            {
                active.RemoveAt(i);
                seen.Remove(cell);
                continue;
            }
            float alpha = opacity;
            if (fadeSeconds > 0) alpha *= 1 - Mathf.SmoothStep(0, 1, age / fadeSeconds);
            if (alpha <= 0) continue;
            Vector3 center = new Vector3((cell.x + .5f) * size, wallHeight * .5f,
                                         (cell.y + .5f) * size);
            block.SetMatrix("_ToCell", Matrix4x4.Translate(-center) * root.worldToLocalMatrix);
            block.SetVector("_Settings", new Vector4(size, scale, phase, alpha));
            block.SetFloat("_Iterations", iterations);
            Draw(slab);
            if (surfaces.TryGetValue(cell, out var list)) Draw(list);
        }
    }

    void Draw(List<MeshFilter> meshes)
    {
        foreach (var filter in meshes)
        {
            if (!filter || !filter.gameObject.activeInHierarchy) continue;
            if (!filter.TryGetComponent<MeshRenderer>(out var source) ||
                !source.enabled || source.forceRenderingOff) continue;
            Mesh mesh = filter.sharedMesh;
            if (!mesh) continue;
            var settings = new RenderParams(overlay)
            {
                layer = source.gameObject.layer,
                matProps = block,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                worldBounds = source.bounds
            };
            for (int s = 0; s < mesh.subMeshCount; s++)
                Graphics.RenderMesh(settings, mesh, s, filter.transform.localToWorldMatrix);
        }
    }
}

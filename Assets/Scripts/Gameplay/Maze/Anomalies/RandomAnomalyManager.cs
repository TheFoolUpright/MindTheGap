using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MazeRefresh), typeof(ExpeditionController), typeof(ExplorerCaptureTarget))]
public class RandomAnomalyManager : MonoBehaviour
{
    public WallAnomaly glitch;
    public WallAnomaly mosaic;
    [Min(1)] public int radius = 5;
    [Min(0.2f)] public float interval = 2f;
    [Range(0, 100)] public float startChance = 10;
    [Range(0, 100)] public float finalChance = 90;
    [Min(0)] public float finalSeconds = 8;
    [Min(1)] public int maxBatch = 10;
    public bool forceSuccess;
    [SerializeField] private float chancePercent;

    MazeRefresh maze;
    ExpeditionController expedition;
    ExplorerCaptureTarget player;
    float timer;
    readonly List<WallAnomaly> effects = new();
    readonly List<Transform> candidates = new();

    void Awake()
    {
        maze = GetComponent<MazeRefresh>();
        expedition = GetComponent<ExpeditionController>();
        player = GetComponent<ExplorerCaptureTarget>();
    }

    void OnEnable() => maze.LayoutWillRefresh += Clear;

    void OnDisable()
    {
        maze.LayoutWillRefresh -= Clear;
        Clear(null);
    }

    void Clear(Transform previous)
    {
        foreach (var effect in effects)
            if (effect != null) Destroy(effect.gameObject);
        effects.Clear();
        candidates.Clear();
        timer = 0;
    }

    void Update()
    {
        var root = maze.CurrentRoot;
        var layout = maze.CurrentLayoutData;
        if (!expedition.IsOnExpedition || player.IsCapturePending || maze.IsRefreshing ||
            root == null || layout == null || maze.SecondsRemaining <= 0)
        {
            if (effects.Count > 0 || timer > 0) Clear(null);
            return;
        }

        if (maze.TimerPaused || player.ViewCamera == null) return;
        for (int i = effects.Count - 1; i >= 0; i--)
            if (effects[i] == null || effects[i].Advance()) effects.RemoveAt(i);

        float duration = maze.RefreshInterval;
        float ramp = Mathf.Max(0.1f, duration - Mathf.Min(finalSeconds, duration * 0.9f));
        float progress = Mathf.Clamp01((duration - maze.SecondsRemaining) / ramp);
        chancePercent = Mathf.Lerp(startChance, finalChance, progress);
        timer -= Time.deltaTime;
        if (timer > 0) return;
        timer = interval;
        if (!forceSuccess && Random.value * 100 >= chancePercent) return;

        int count = Mathf.RoundToInt(Mathf.Lerp(1, maxBatch, progress * progress));
        SpawnNearby(root, layout, count);
    }

#if UNITY_EDITOR
    [UnityEditor.MenuItem("Tools/Mind The Gap/Preview Mosaic on Selected Wall")]
    static void PreviewMosaic()
    {
        Transform wall = UnityEditor.Selection.activeTransform;
        if (!Application.isPlaying || wall == null || !wall.name.StartsWith("Wall_")) return;
        var manager = FindFirstObjectByType<RandomAnomalyManager>();
        if (manager == null || manager.mosaic == null || manager.maze.CurrentRoot == null) return;
        if (!wall.IsChildOf(manager.maze.CurrentRoot) || wall.GetComponentInChildren<WallAnomaly>() != null) return;
        manager.effects.Add(Instantiate(manager.mosaic, wall, false));
    }
#endif

    void SpawnNearby(Transform root, MazeLayoutData layout, int count)
    {
        Vector3 position = root.InverseTransformPoint(player.ViewCamera.transform.position);
        int x = Mathf.FloorToInt(position.x / layout.CellSize);
        int y = Mathf.FloorToInt(position.z / layout.CellSize);
        if (x < 0 || y < 0 || x >= layout.Width || y >= layout.Height) return;
        Transform walls = root.Find("Walls");
        if (walls == null) return;

        candidates.Clear();
        foreach (Transform wall in walls)
        {
            if (!wall.name.StartsWith("Wall_") || !wall.gameObject.activeInHierarchy) continue;
            Vector3 offset = wall.localPosition / layout.CellSize - new Vector3(x + 0.5f, 0, y + 0.5f);
            offset.y = 0;
            // Skip all four edges of the player's cell.
            if (offset.magnitude < 0.75f || offset.magnitude > radius) continue;
            if (wall.GetComponentInChildren<WallAnomaly>() == null) candidates.Add(wall);
        }

        for (int i = 0; i < count && candidates.Count > 0; i++)
        {
            int index = Random.Range(0, candidates.Count);
            WallAnomaly prefab = glitch;
            if (glitch == null || (mosaic != null && Random.value < 0.5f)) prefab = mosaic;
            if (prefab != null) effects.Add(Instantiate(prefab, candidates[index], false));
            candidates.RemoveAt(index);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MazeRefresh), typeof(ExpeditionController), typeof(ExplorerCaptureTarget))]
public class RandomAnomalyManager : MonoBehaviour
{
    public WallAnomaly glitch;
    public WallAnomaly mosaic;
    [Min(1)] public int radius = 5;
    [Min(0.2f)] public float interval = 1f;

    [Header("Timing (elapsed maze seconds)")]
    [Min(0f)] public float quietUntil = 30f;
    [Min(0f)] public float commonAt = 100f;
    [Min(0f)] public float peakAt = 150f;

    [Header("Chance per check (%)")]
    [Range(0f, 100f)] public float startChancePercent = 3f;
    [Range(0f, 100f)] public float commonChancePercent = 60f;
    [Range(0f, 100f)] public float finalChancePercent = 100f;

    [Header("Walls per successful check")]
    [Min(1)] public int startBatch = 2;
    [Min(1)] public int commonBatch = 6;
    [Min(1)] public int finalBatch = 18;

    [Header("Testing")]
    public bool forceSuccess;

    [Header("Live values")]
    [SerializeField] private float elapsedSeconds;
    [SerializeField] private float chancePercent;
    [SerializeField] private int currentBatch;
    [SerializeField] private int activeAnomalies;

    MazeRefresh maze;
    ExpeditionController expedition;
    ExplorerCaptureTarget player;
    float nextCheckAt;
    readonly List<WallAnomaly> effects = new();
    readonly List<Transform> candidates = new();
    readonly List<int> closeIndices = new();

    void OnValidate()
    {
        commonAt = Mathf.Max(quietUntil + 0.1f, commonAt);
        peakAt = Mathf.Max(commonAt + 0.1f, peakAt);
    }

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
        closeIndices.Clear();
        nextCheckAt = 0f;
        elapsedSeconds = 0f;
        chancePercent = 0f;
        currentBatch = 0;
        activeAnomalies = 0;
    }

    void Update()
    {
        var root = maze.CurrentRoot;
        var layout = maze.CurrentLayoutData;
        if (!expedition.IsOnExpedition || player.IsCapturePending || maze.IsRefreshing ||
            root == null || layout == null || maze.SecondsRemaining <= 0)
        {
            if (effects.Count > 0 || nextCheckAt > 0f) Clear(null);
            return;
        }

        if (maze.TimerPaused || player.ViewCamera == null) return;

        float elapsed = Mathf.Max(0f, maze.RefreshInterval - maze.SecondsRemaining);
        if (elapsed < elapsedSeconds) Clear(null);
        elapsedSeconds = elapsed;
        UpdateIntensity(elapsed);

        for (int i = effects.Count - 1; i >= 0; i--)
            if (effects[i] == null || effects[i].Advance()) effects.RemoveAt(i);

        activeAnomalies = effects.Count;
        if (elapsed < nextCheckAt) return;

        // Anchor checks to the maze clock, even after a slow frame.
        float step = Mathf.Max(0.2f, interval);
        nextCheckAt = (Mathf.Floor(elapsed / step) + 1f) * step;
        if (!forceSuccess && chancePercent < 100f && Random.value * 100f >= chancePercent)
            return;

        SpawnNearby(root, layout, currentBatch);
        activeAnomalies = effects.Count;
    }

    void UpdateIntensity(float elapsed)
    {
        if (elapsed < commonAt)
        {
            // Keep the opening quiet, then ease into regular encounters.
            float t = Mathf.InverseLerp(quietUntil, commonAt, elapsed);
            float progress = t * t;
            chancePercent = Mathf.Lerp(startChancePercent, commonChancePercent, progress);
            currentBatch = Mathf.RoundToInt(Mathf.Lerp(startBatch, commonBatch, progress));
            return;
        }

        // Increase frequency first. Save the largest waves for the final stretch.
        float late = Mathf.InverseLerp(commonAt, peakAt, elapsed);
        chancePercent = Mathf.Lerp(commonChancePercent, finalChancePercent, late);
        currentBatch = Mathf.RoundToInt(Mathf.Lerp(commonBatch, finalBatch, late * late));
    }

    void SpawnNearby(Transform root, MazeLayoutData layout, int count)
    {
        Vector3 position = root.InverseTransformPoint(player.ViewCamera.transform.position);
        int x = Mathf.FloorToInt(position.x / layout.CellSize);
        int y = Mathf.FloorToInt(position.z / layout.CellSize);
        if (x < 0 || y < 0 || x >= layout.Width || y >= layout.Height) return;
        Transform walls = root.Find("Walls");
        if (walls == null) return;

        Vector3 center = new Vector3(x + 0.5f, 0f, y + 0.5f);
        candidates.Clear();
        closeIndices.Clear();
        foreach (Transform wall in walls)
        {
            if (!wall.name.StartsWith("Wall_") || !wall.gameObject.activeInHierarchy) continue;
            Vector3 offset = wall.localPosition / layout.CellSize - center;
            offset.y = 0;
            // Skip all four edges of the player's cell.
            float distance = offset.magnitude;
            if (distance < 0.75f || distance > radius) continue;
            if (wall.GetComponentInChildren<WallAnomaly>() != null) continue;

            if (distance <= 2f) closeIndices.Add(candidates.Count);
            candidates.Add(wall);
        }

        for (int i = 0; i < count && candidates.Count > 0; i++)
        {
            // Only the first pick uses these indices, before any removal.
            int index;
            if (i == 0 && closeIndices.Count > 0)
                index = closeIndices[Random.Range(0, closeIndices.Count)];
            else
                index = Random.Range(0, candidates.Count);

            WallAnomaly prefab = glitch;
            if (glitch == null || (mosaic != null && Random.value < 0.5f)) prefab = mosaic;
            if (prefab != null) effects.Add(Instantiate(prefab, candidates[index], false));
            candidates.RemoveAt(index);
        }
    }
}

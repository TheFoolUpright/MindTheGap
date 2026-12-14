using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public class EnemySpawn : MonoBehaviour
{
    private class SpawnPoint
    {
        public Transform marker;
        public GameObject enemy;
        public int enemyId;
    }

    [SerializeField] private MazeRefresh mazeRefresh;
    [SerializeField] private GameObject enemyPrefab;
    [SerializeField] private GameObject spawnPointPrefab;

    [SerializeField] private Transform player;
    [SerializeField, Min(0f)] private float minPlayerDistance = 4f;

    private const int EnemyLimit = 4;
    private const float FirstSpawnIntervalFraction = 1f / 3f;
    private const float SpawnDelayMultiplier = 0.9f;
    private const float NavMeshSearchRadius = 0.35f;

    private readonly List<SpawnPoint> points = new List<SpawnPoint>();
    private NavMeshAgent prefabAgent;
    private ExplorerCaptureTarget explorer;
    private ExpeditionController expedition;
    private float spawnDelay;
    private float nextSpawnTime;
    private float nextSpawnAttemptTime;
    private int expeditionStartGeneration;
    private int unlockedEnemyCount;
    private int lastEnemyId;

    public event System.Action EnemySpawned;

    private void Awake()
    {
        explorer = GetComponent<ExplorerCaptureTarget>();
        expedition = GetComponent<ExpeditionController>();

        if (enemyPrefab != null)
        {
            prefabAgent = enemyPrefab.GetComponent<NavMeshAgent>();
            if (!enemyPrefab.TryGetComponent<EnemyManager>(out _))
            {
                Debug.LogError("Enemy prefab needs an EnemyManager on its root.", this);
                prefabAgent = null;
            }
        }

        RestartSpawnTimer();
    }

    private void OnEnable()
    {
        if (mazeRefresh != null)
            mazeRefresh.LayoutChanged += SetLayout;

        if (expedition != null)
        {
            expedition.ExpeditionStarted += RestartSpawnTimer;
            expedition.ExpeditionEnded += ClearEnemies;
        }
    }

    private void OnDisable()
    {
        if (mazeRefresh != null)
            mazeRefresh.LayoutChanged -= SetLayout;

        if (expedition != null)
        {
            expedition.ExpeditionStarted -= RestartSpawnTimer;
            expedition.ExpeditionEnded -= ClearEnemies;
        }
    }

    private void RestartSpawnTimer()
    {
        if (mazeRefresh == null)
            return;

        // Generation 1 is the initial layout, even if it is still loading.
        expeditionStartGeneration = Mathf.Max(1, mazeRefresh.CurrentGeneration);
        unlockedEnemyCount = 0;
        spawnDelay = mazeRefresh.RefreshInterval * FirstSpawnIntervalFraction;
        nextSpawnTime = Time.time + spawnDelay;
        nextSpawnAttemptTime = Time.time;
    }

    private void ClearEnemies()
    {
        foreach (SpawnPoint point in points)
        {
            if (point.enemy == null)
                continue;

            point.enemy.SetActive(false);
            Destroy(point.enemy);
            point.enemy = null;
        }
    }

    private void Update()
    {
        if (expedition != null && !expedition.IsOnExpedition)
            return;

        if (points.Count == 0 || mazeRefresh.IsRefreshing || Time.time < nextSpawnAttemptTime)
            return;

        int enemyCount = CountEnemies();
        bool restoringEnemy = enemyCount < unlockedEnemyCount;
        int enemyLimit = mazeRefresh.CurrentGeneration > expeditionStartGeneration
            ? EnemyLimit
            : EnemyLimit - 1;

        if (!restoringEnemy && (enemyCount >= enemyLimit || Time.time < nextSpawnTime))
            return;

        if (!TrySpawnEnemy())
        {
            nextSpawnAttemptTime = Time.time + 1f;
            return;
        }

        // A spawn point blocked during the swap can be retried without advancing the schedule.
        if (restoringEnemy)
            return;

        unlockedEnemyCount++;
        spawnDelay *= SpawnDelayMultiplier;
        nextSpawnTime = Time.time + spawnDelay;
        EnemySpawned?.Invoke();
    }

    // SetLayout is called when the maze layout changes, and it updates the spawn points accordingly.
    // Also attempts to restore count of enemies that were present before the layout change.
    private void SetLayout(GameObject _, Transform layoutRoot)
    {
        int enemiesToRestore = CountEnemies();
        points.Clear();

        if (prefabAgent == null || spawnPointPrefab == null)
            return;

        MazeLayoutData data = mazeRefresh.CurrentLayoutData;

        if (data == null || !data.IsConfigured)
            return;

        var usedCells = new HashSet<Vector2Int>(); // Keep track of which cells have already been used to avoid duplicates

        foreach (Vector2Int cell in data.EnemySpawnCells)
        {
            if (cell.x < 0 || cell.x >= data.Width || cell.y < 0 || cell.y >= data.Height ||
                !usedCells.Add(cell))
                continue;

            Vector3 center = layoutRoot.TransformPoint(data.GetCellCenterLocal(cell.x, cell.y));
            GameObject marker = Instantiate(spawnPointPrefab, center, layoutRoot.rotation, layoutRoot);
            marker.name = $"EnemySpawnPoint ({cell.x}, {cell.y})";
            points.Add(new SpawnPoint { marker = marker.transform });
        }

        for (int i = 0; i < enemiesToRestore; i++)
        {
            if (!TrySpawnEnemy())
                break;
        }
    }

    public void CollectActiveEnemies(List<(int id, Transform root)> activeEnemies)
    {
        activeEnemies.Clear();
        if (!isActiveAndEnabled)
            return;

        foreach (SpawnPoint point in points)
        {
            if (point.enemy != null && point.enemy.activeInHierarchy)
                activeEnemies.Add((point.enemyId, point.enemy.transform));
        }
    }

    private int CountEnemies()
    {
        int count = 0;
        foreach (SpawnPoint point in points)
        {
            // The previous maze is already inactive when LayoutChanged is raised.
            if (point.enemy != null && point.enemy.activeSelf)
                count++;
        }

        return count;
    }

    private bool TrySpawnEnemy()
    {
        if (!TryGetPlayerPosition(out Vector3 playerPosition))
            return false;

        float minimumDistanceSquared = minPlayerDistance * minPlayerDistance;
        var filter = new NavMeshQueryFilter
        {
            agentTypeID = prefabAgent.agentTypeID,
            areaMask = prefabAgent.areaMask
        }; // Use the same agent type and area mask as the prefab to ensure valid spawn positions

        int firstIndex = Random.Range(0, points.Count);
        for (int offset = 0; offset < points.Count; offset++)
        {
            SpawnPoint point = points[(firstIndex + offset) % points.Count];
            if (point.enemy != null && point.enemy.activeSelf)
                continue;

            if (!NavMesh.SamplePosition(point.marker.position, out NavMeshHit hit,
                    NavMeshSearchRadius, filter))
                continue;

            // Test the actual spawn position on the maze floor, ignoring headset height.
            Vector3 offsetFromPlayer = hit.position - playerPosition;
            offsetFromPlayer.y = 0f;
            if (offsetFromPlayer.sqrMagnitude < minimumDistanceSquared)
                continue;

            GameObject enemy = Instantiate(enemyPrefab, hit.position, point.marker.rotation, point.marker);
            NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
            if (!agent.isOnNavMesh)
            {
                Destroy(enemy);
                continue;
            }

            enemy.GetComponent<EnemyManager>().Initialize(
                mazeRefresh.CurrentLayoutData, mazeRefresh.CurrentRoot, explorer);
            point.enemy = enemy;
            point.enemyId = ++lastEnemyId;

            Debug.Log($"Spawned {enemyPrefab.name} at {point.marker.name}.", this);
            return true;
        }

        return false;
    }

    private bool TryGetPlayerPosition(out Vector3 position)
    {
        if (explorer != null && explorer.TryGetTrackedHeadPosition(out position))
            return true;

        // Scenes without an XR rig can use the assigned player transform.
        if (player != null)
        {
            position = player.position;
            return true;
        }

        position = default;
        return false;
    }
}

using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;

#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

// Editor-only geometry authoring tool. It NEVER creates maze geometry in Play Mode.
// The generated root can be saved as a prefab with the existing custom Inspector.
public class ExplorerMazeBuilder : MonoBehaviour
{
    [Header("Imported Tiled layout")]
    [SerializeField] private MazeLayoutData layout;

    [Header("Reusable prefabs (unit-sized roots)")]
    [SerializeField] private GameObject floorPrefab;
    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private GameObject doorPrefab;
    [SerializeField] private GameObject lightPrefab;

    // Optional Blockbench models (Assets/Models/bbmodel/Maze). Leave empty to keep plain slabs and no ceiling.
    // The wall model lives inside WallPrefab itself (Tools > Mind the Gap > Set Up Maze Kit).
    // Floor tile: covers the floor slab cell by cell; the slab stays for collision.
    // Ceiling pieces: authored for 2 m cells and 3 m walls, origin at the cell centre on the floor,
    // open sides as named (North = +Z, East = +X in Unity).
    [Header("Tunnel models (optional)")]
    [SerializeField] private GameObject floorModel;        // 2 x 2 m tile, top at y = 0
    [SerializeField] private GameObject ceilingDeadEnd;    // open N
    [SerializeField] private GameObject ceilingStraight;   // open N, S
    [SerializeField] private GameObject ceilingCorner;     // open N, E
    [SerializeField] private GameObject ceilingTJunction;  // open N, E, S
    [SerializeField] private GameObject ceilingCross;      // open all

    private const float ModelCellSize = 2f;
    private const float ModelWallHeight = 3f;

    [Header("Geometry (1 Unity unit = 1 metre)")]
    [SerializeField, Min(0.1f)] private float wallHeight = 3f;
    [SerializeField, Min(0.01f)] private float wallThickness = 0.2f;
    [SerializeField, Min(0.01f)] private float floorThickness = 0.2f;
    [SerializeField, Min(0f)] private float lightOffsetFromCeiling = 0f; // 0 = light mount flush with the ceiling

    // Cell size (metres) the geometry under "Generated Maze" was actually built with.
    // Re-importing the Tiled layout can change layout.CellSize without regenerating
    // the geometry, so runtime code must use this value, not layout.CellSize.
    [SerializeField, HideInInspector] private float generatedCellSize;

    public MazeLayoutData Layout => layout;
    public Transform GeneratedRoot => transform.Find("Generated Maze");

    public float BuiltCellSize =>
        generatedCellSize > 0f
            ? generatedCellSize
            : (layout != null ? layout.CellSize : 0f);

    public bool BuiltCellSizeMatchesLayout =>
        layout == null || Mathf.Approximately(BuiltCellSize, layout.CellSize);

#if UNITY_EDITOR
    public void GenerateInEditor()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning("Generate the maze outside Play Mode.", this);
            return;
        }

        if (layout == null || !layout.IsConfigured)
        {
            Debug.LogError("Assign a valid imported MazeLayoutData asset.", this);
            return;
        }

        if (floorPrefab == null || wallPrefab == null || doorPrefab == null || lightPrefab == null)
        {
            Debug.LogError("Assign Floor, Wall, Door and Light prefabs before generating.", this);
            return; // Do not destroy previously generated maze when prefab assignments are incomplete.
        }

        if (transform.lossyScale != Vector3.one)
            Debug.LogWarning("Keep the ExplorerMaze parent at scale (1,1,1) for correct maze sizes.", this);

        ClearInEditor();

        var root = new GameObject("Generated Maze");
        Undo.RegisterCreatedObjectUndo(root, "Generate Explorer Maze");
        root.transform.SetParent(transform, false);

        Transform floors = CreateGroup("Floors", root.transform);
        Transform walls = CreateGroup("Walls", root.transform);
        Transform doors = CreateGroup("Doors", root.transform);
        Transform lights = CreateGroup("Lights", root.transform);

        CreateFloor(floors);

        int wallCount = 0;
        int doorCount = 0;
        float cell = layout.CellSize;
        float centerHeight = wallHeight * 0.5f;

        // Vertical edges: along world Z. Prefabs are authored lengthwise along local X.
        for (int y = 0; y < layout.Height; y++)
        {
            for (int x = 0; x <= layout.Width; x++)
            {
                MazeEdgeType edge = layout.GetVerticalEdge(x, y);
                if (edge == MazeEdgeType.Open) continue;

                Vector3 position = new Vector3(x * cell, centerHeight, (y + 0.5f) * cell);
                CreateEdge(edge,
                    edge == MazeEdgeType.Door
                        ? $"Door_V_{x}_{y}"
                        : $"Wall_Vertical_{x}_{y}",
                    position,
                    Quaternion.Euler(0f, 90f, 0f),
                    cell, walls, doors,
                    x, y, true);

                if (edge == MazeEdgeType.Wall) wallCount++; else doorCount++;
            }
        }

        // Horizontal edges: along world X.
        for (int y = 0; y <= layout.Height; y++)
        {
            for (int x = 0; x < layout.Width; x++)
            {
                MazeEdgeType edge = layout.GetHorizontalEdge(x, y);
                if (edge == MazeEdgeType.Open) continue;

                Vector3 position = new Vector3((x + 0.5f) * cell, centerHeight, y * cell);
                CreateEdge(edge,
                    edge == MazeEdgeType.Door
                        ? $"Door_H_{x}_{y}"
                        : $"Wall_Horizontal_{x}_{y}",
                    position,
                    Quaternion.identity,
                    cell, walls, doors,
                    x, y, false);

                if (edge == MazeEdgeType.Wall) wallCount++; else doorCount++;
            }
        }


        foreach (MazeLightData light in layout.Lights)
        {
            Vector3 position = layout.GetCellCenterLocal(
                light.cell.x,
                light.cell.y
            );

            position.y = wallHeight - lightOffsetFromCeiling;

            GameObject instance = SpawnPrefab(
                lightPrefab,
                lights,
                $"Light_{light.id}",
                position,
                Quaternion.identity,
                Vector3.one,
                false
            );

            ExplorerLight explorerLight =
                instance.GetComponent<ExplorerLight>();

            if (explorerLight == null)
            {
                Debug.LogError(
                    $"Light prefab is missing ExplorerLight: Light_{light.id}",
                    instance
                );
                continue;
            }

            Undo.RecordObject(
                explorerLight,
                "Configure Explorer Light Identity"
            );

            explorerLight.Configure(light.id);

            // Preserve the ID when saving the generated prefab.
            PrefabUtility.RecordPrefabInstancePropertyModifications(
                explorerLight
            );
        }


        int corridorWalls = CreateEntranceCorridor(root.transform);
        int ceilingCount = CreateCeilings(root.transform);

        // A single NavMeshSurface gathers the completed floor/wall geometry.
        // Do not bake here; use the NavMeshSurface Inspector after saving the maze.
        var surface = root.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.Children;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;

        Undo.RecordObject(this, "Record Built Cell Size");
        generatedCellSize = cell;
        PrefabUtility.RecordPrefabInstancePropertyModifications(this);

        EditorSceneManager.MarkSceneDirty(gameObject.scene);
        Debug.Log($"Editor maze generated:{wallCount} walls, {doorCount} doors, " +
                  $"{layout.Lights.Count} lights, {corridorWalls} entrance corridor walls, " +
                  $"{ceilingCount} ceiling pieces. " +
                  "Bake the NavMesh AFTER generation.", this);
    }

    public void ClearInEditor()
    {
        if (Application.isPlaying) return;
        Transform existing = GeneratedRoot;
        if (existing == null) return;
        Undo.DestroyObjectImmediate(existing.gameObject);
        EditorSceneManager.MarkSceneDirty(gameObject.scene);
    }

    private static Transform CreateGroup(string name, Transform parent)
    {
        var group = new GameObject(name);
        Undo.RegisterCreatedObjectUndo(group, $"Create {name} group");
        group.transform.SetParent(parent, false);
        return group.transform;
    }

    // Two side walls and a floor strip running outward from the entrance
    // opening, so the maze body sits away from the base tunnel. The corridor
    // mouth is the point MazeRefresh lines up with MazeExit.
    private int CreateEntranceCorridor(Transform root)
    {
        if (layout.EntranceCorridorCells <= 0 ||
            !layout.TryGetEntranceOpening(out Vector3 edge, out Vector3 inward))
            return 0;

        Transform group = CreateGroup("Entrance Corridor", root);

        float cell = layout.CellSize;
        float length = layout.EntranceCorridorLength;
        Vector3 outward = -inward;
        Vector3 side = new Vector3(outward.z, 0f, -outward.x); // perpendicular on the floor
        bool runsAlongZ = Mathf.Abs(outward.z) > 0.5f;

        // Prefabs are authored lengthwise along local X.
        Quaternion wallRotation = runsAlongZ ? Quaternion.Euler(0f, 90f, 0f) : Quaternion.identity;

        // Start half a wall-thickness inside the maze so the corridor walls
        // overlap the perimeter wall corners without a gap.
        float wallLength = length + wallThickness * 0.5f;
        Vector3 wallCenter = edge + outward * (length - wallThickness * 0.5f) * 0.5f;
        wallCenter.y = wallHeight * 0.5f;

        for (int s = -1; s <= 1; s += 2)
        {
            SpawnPrefab(wallPrefab, group, s < 0 ? "Corridor_Wall_A" : "Corridor_Wall_B",
                wallCenter + side * (s * cell * 0.5f), wallRotation,
                new Vector3(wallLength, wallHeight, wallThickness), true);
        }

        Vector3 floorCenter = edge + outward * (length * 0.5f);
        floorCenter.y = -floorThickness * 0.5f;
        float floorWidth = cell + wallThickness;
        Vector3 floorScale = runsAlongZ
            ? new Vector3(floorWidth, floorThickness, length)
            : new Vector3(length, floorThickness, floorWidth);

        GameObject corridorFloor = SpawnPrefab(floorPrefab, group, "Corridor_Floor", floorCenter,
            Quaternion.identity, floorScale, true);
        DressFloor(corridorFloor);

        return 2;
    }

    private void CreateFloor(Transform parent)
    {
        float width = layout.Width * layout.CellSize;
        float depth = layout.Height * layout.CellSize;
        Vector3 position = new Vector3(width / 2f, -floorThickness / 2f, depth / 2f);

        GameObject floor = SpawnPrefab(floorPrefab, parent, "Floor", position, Quaternion.identity,
            new Vector3(width, floorThickness, depth), true);
        DressFloor(floor);
    }

    // Covers the floor slab with one floor tile per cell and hides the slab's renderer.
    // The slab keeps its collider and stays the NavMesh source.
    private void DressFloor(GameObject slab)
    {
        if (floorModel == null)
            return;

        foreach (Renderer r in slab.GetComponentsInChildren<Renderer>())
        {
            Undo.RecordObject(r, "Hide floor slab");
            r.enabled = false;
        }

        float cell = layout.CellSize;
        Vector3 size = slab.transform.localScale;
        int countX = Mathf.Max(1, Mathf.RoundToInt(size.x / cell));
        int countZ = Mathf.Max(1, Mathf.RoundToInt(size.z / cell));
        Vector3 scale = new Vector3(cell / ModelCellSize, 1f, cell / ModelCellSize);
        Vector3 first = slab.transform.localPosition +
                        new Vector3(-(countX - 1) * 0.5f * cell, size.y * 0.5f, -(countZ - 1) * 0.5f * cell);

        for (int z = 0; z < countZ; z++)
            for (int x = 0; x < countX; x++)
                SpawnPrefab(floorModel, slab.transform.parent, $"{slab.name}_Tile_{x}_{z}",
                    first + new Vector3(x * cell, 0f, z * cell), Quaternion.identity, scale, true);
    }

    // One ceiling piece per cell, picked and turned to match which sides are open.
    // Walls and doors both count as closed, so the curved edge runs above doors too.
    private int CreateCeilings(Transform root)
    {
        if (ceilingDeadEnd == null || ceilingStraight == null || ceilingCorner == null ||
            ceilingTJunction == null || ceilingCross == null)
            return 0;

        Transform group = CreateGroup("Ceiling", root);
        float cell = layout.CellSize;
        Vector3 scale = new Vector3(cell / ModelCellSize, wallHeight / ModelWallHeight, cell / ModelCellSize);
        int count = 0;

        for (int y = 0; y < layout.Height; y++)
        {
            for (int x = 0; x < layout.Width; x++)
            {
                bool[] open = new bool[4];
                for (int d = 0; d < 4; d++)
                    open[d] = layout.GetEdge(x, y, (MazeDirection)d) == MazeEdgeType.Open;

                // A cell closed on all four sides can't be reached; it still gets a lid.
                if (!PickCeiling(open, out GameObject prefab, out int turns))
                    prefab = ceilingDeadEnd;

                SpawnPrefab(prefab, group, $"Ceiling_{x}_{y}", layout.GetCellCenterLocal(x, y),
                    Quaternion.Euler(0f, 90f * turns, 0f), scale, true);
                count++;
            }
        }

        // Straight pieces along the entrance corridor.
        if (layout.EntranceCorridorCells > 0 &&
            layout.TryGetEntranceOpening(out Vector3 edge, out Vector3 inward))
        {
            Quaternion along = Mathf.Abs(inward.z) > 0.5f ? Quaternion.identity : Quaternion.Euler(0f, 90f, 0f);
            for (int i = 0; i < layout.EntranceCorridorCells; i++)
            {
                SpawnPrefab(ceilingStraight, group, $"Ceiling_Corridor_{i}",
                    edge - inward * ((i + 0.5f) * cell), along, scale, true);
                count++;
            }
        }

        return count;
    }

    // Base pieces open towards: dead end N; straight N+S; corner N+E; T N+E+S; cross all.
    // Each quarter turn (+90 degrees about Y) moves an open side one step clockwise: N -> E -> S -> W.
    private bool PickCeiling(bool[] open, out GameObject prefab, out int turns)
    {
        (GameObject piece, bool[] sides)[] pieces =
        {
            (ceilingCross,     new[] { true,  true,  true,  true  }),
            (ceilingTJunction, new[] { true,  true,  true,  false }),
            (ceilingStraight,  new[] { true,  false, true,  false }),
            (ceilingCorner,    new[] { true,  true,  false, false }),
            (ceilingDeadEnd,   new[] { true,  false, false, false }),
        };

        foreach ((GameObject piece, bool[] sides) in pieces)
        {
            for (turns = 0; turns < 4; turns++)
            {
                bool match = true;
                for (int d = 0; d < 4 && match; d++)
                    match = sides[(d - turns + 4) % 4] == open[d];

                if (match)
                {
                    prefab = piece;
                    return true;
                }
            }
        }

        prefab = null;
        turns = 0;
        return false;
    }


    private void CreateEdge(
        MazeEdgeType edge,
        string name,
        Vector3 position,
        Quaternion rotation,
        float cellSize,
        Transform walls,
        Transform doors,
        int edgeX,
        int edgeY,
        bool isVertical)
    {
        bool door = edge == MazeEdgeType.Door;

        GameObject prefab = door ? doorPrefab : wallPrefab;
        Transform parent = door ? doors : walls;

        float length = door
            ? Mathf.Max(0.1f, cellSize - wallThickness)
            : cellSize + wallThickness;

        // Keep our existing geometry and scaling behavior.
        GameObject instance = SpawnPrefab(
            prefab,
            parent,
            name,
            position,
            rotation,
            new Vector3(length, wallHeight, wallThickness),
            !door
        );

        // Walls don't need door identities.
        if (!door)
            return;

        // Get the ExplorerDoor component from the new door.
        ExplorerDoor explorerDoor =
            instance.GetComponent<ExplorerDoor>();

        if (explorerDoor == null)
        {
            Debug.LogError(
                $"Door prefab is missing ExplorerDoor: {name}",
                instance
            );
            return;
        }

        // Record changes for Unity's Undo system.
        Undo.RecordObject(
            explorerDoor,
            "Configure Explorer Door Identity"
        );

        // Give the door its matching maze coordinates.
        explorerDoor.Configure(edgeX, edgeY, isVertical);

        // Preserve the configured ID when saving the prefab.
        PrefabUtility.RecordPrefabInstancePropertyModifications(
            explorerDoor
        );
    }


    private static GameObject SpawnPrefab(GameObject prefab, Transform parent,
                                         string name, Vector3 position,
                                         Quaternion rotation, Vector3 scale,
                                         bool isStatic)
    {
        GameObject instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
        if (instance == null)
            throw new System.InvalidOperationException($"Could not instantiate prefab: {prefab.name}");

        Undo.RegisterCreatedObjectUndo(instance, $"Create {name}");
        instance.name = name;
        instance.transform.localPosition = position;
        instance.transform.localRotation = rotation;
        instance.transform.localScale = scale;
        instance.isStatic = isStatic;
        return instance;
    }
#endif
}

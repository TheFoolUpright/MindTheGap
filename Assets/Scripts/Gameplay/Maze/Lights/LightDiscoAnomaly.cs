using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(ExplorerLight))]
public sealed class LightDiscoAnomaly : MonoBehaviour
{
    [Serializable]
    private struct Intensity
    {
        [Range(0f, 1f)] public float chance;
        [Min(0.5f)] public float duration;
        [Min(1f)] public float floorRadius;
        [Range(1, 48)] public int flecks;
        [Range(0f, 1f)] public float lampColor;

        public Intensity(float chance, float duration, float floorRadius, int flecks, float lampColor)
        {
            this.chance = chance;
            this.duration = duration;
            this.floorRadius = floorRadius;
            this.flecks = flecks;
            this.lampColor = lampColor;
        }
    }

    private const float TileLift = 0.006f;
    private const int TilesPerCell = 4;
    private const float FadeSeconds = 0.24f;
    private const float GoldenAngle = 2.39996323f;
    private static readonly System.Random Random = new();

    [SerializeField] private Shader surfaceShader;
    [SerializeField] private Color[] palette =
    {
        new Color32(252, 212, 89, 255), new Color32(157, 130, 247, 255),
        new Color32(3, 193, 254, 255), new Color32(245, 156, 22, 255),
        new Color32(243, 24, 126, 255)
    };

    [Header("Intensity")]
    [SerializeField] private Intensity low = new(0.18f, 3.2f, 1.45f, 10, 0f);
    [SerializeField] private Intensity medium = new(0.33f, 4.1f, 2.5f, 21, 0.48f);
    [SerializeField] private Intensity high = new(0.50f, 5.2f, 3.55f, 34, 0.85f);

    private readonly List<Vector3> tileCenters = new();
    private readonly List<Vector3> vertices = new();
    private readonly List<Vector3> coordinates = new();
    private readonly List<Color> colors = new();
    private readonly List<int> indices = new();
    private ExplorerLight fixture;
    private Light lamp;
    private ExplorerAnomalyDirector director;
    private GameObject projection;
    private Mesh mesh;
    private Material material;
    private Transform mazeRoot;
    private Intensity intensity;
    private Vector3 tileRight;
    private Vector3 tileForward;
    private Color originalLampColor;
    private float elapsed;
    private int generation;
    private bool running;

    internal bool IsPreviewing { get; private set; }

    private void Awake()
    {
        fixture = GetComponent<ExplorerLight>();
        lamp = fixture.LightSource;
    }

    internal void HandleLightStateChanged(MazeLightState state)
    {
        StopEffect();
        ExplorerAnomalyDirector activeDirector = ExplorerAnomalyDirector.Active;
        if (state != MazeLightState.On || activeDirector == null || !activeDirector.TryGetTier(out MazeAnomalyTier tier))
            return;

        Intensity settings = SettingsFor(tier);
        if (Random.NextDouble() < ExplorerAnomalyDirector.EffectiveChance(settings.chance))
            StartEffect(settings, activeDirector);
    }

    private Intensity SettingsFor(MazeAnomalyTier tier) => tier switch
    {
        MazeAnomalyTier.High => high,
        MazeAnomalyTier.Medium => medium,
        _ => low
    };

    private void StartEffect(Intensity settings, ExplorerAnomalyDirector source)
    {
        if (lamp == null || surfaceShader == null || !surfaceShader.isSupported)
            return;

        intensity = settings;
        director = source;
        IsPreviewing = source == null;
        generation = IsPreviewing ? -1 : source.MazeGeneration;
        originalLampColor = lamp.color;
        elapsed = 0f;
        running = true;
        if (IsPreviewing)
            fixture.RefreshVisuals();
    }

    private void LateUpdate()
    {
        if (!running)
            return;

        float weight = IsPreviewing ? 1f : director != null && generation == director.MazeGeneration
            ? director.EffectWeight : 0f;
        if (weight <= 0f || (!IsPreviewing && fixture.CurrentState != MazeLightState.On))
        {
            StopEffect();
            return;
        }

        if (fixture.IsStartingUp)
            return;

        float deltaTime = IsPreviewing ? Time.unscaledDeltaTime : Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        Vector3 origin = transform.position - transform.up * 0.23f;
        if (elapsed == 0f)
        {
            if (projection == null)
                CreateProjection();
            FindFloorTiles(origin);
        }

        elapsed += deltaTime;
        if (elapsed >= intensity.duration)
        {
            StopEffect();
            return;
        }

        float fade = Mathf.Clamp01(Mathf.Min(elapsed, intensity.duration - elapsed) / FadeSeconds) * weight;
        float gradient = elapsed * 1.15f;
        int colorIndex = Mathf.FloorToInt(gradient);
        Color lampTint = Color.Lerp(PaletteColor(colorIndex), PaletteColor(colorIndex + 1), gradient - colorIndex);
        lamp.color = Color.Lerp(originalLampColor, Color.Lerp(Color.white, lampTint, intensity.lampColor), fade);

        vertices.Clear();
        coordinates.Clear();
        colors.Clear();
        indices.Clear();
        DrawFloor(fade);
        DrawFlecks(origin, fade);
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, coordinates);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0);
        if (!projection.activeSelf)
            projection.SetActive(true);
    }

    private void CreateProjection()
    {
        projection = new GameObject("Disco Light Projection");
        projection.transform.SetParent(transform, false);
        projection.SetActive(false);
        mesh = new Mesh { name = "Disco Tiles and Flecks" };
        mesh.MarkDynamic();
        projection.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer renderer = projection.AddComponent<MeshRenderer>();
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        material = new Material(surfaceShader);
        renderer.sharedMaterial = material;
    }

    private void FindFloorTiles(Vector3 origin)
    {
        tileCenters.Clear();
        // Generated fixtures live under Lights, alongside the builder's Floors group.
        mazeRoot = transform.parent != null ? transform.parent.parent : null;
        Transform floors = mazeRoot != null ? mazeRoot.Find("Floors") : null;
        if (floors == null)
            return;

        float maxDistanceSquared = intensity.floorRadius * intensity.floorRadius;
        foreach (Transform cell in floors)
        {
            if (!cell.name.StartsWith("Floor_Tile_", StringComparison.Ordinal))
                continue;

            Vector3 fromLamp = cell.position - origin;
            fromLamp.y = 0f;
            if (fromLamp.sqrMagnitude > maxDistanceSquared)
                continue;

            // Each authored floor mesh contains a 4×4 pattern. Inset the projected quads to reveal the grout.
            const float tileSize = 2f / TilesPerCell;
            tileRight = transform.InverseTransformVector(cell.TransformVector(Vector3.right * (tileSize * 0.48f)));
            tileForward = transform.InverseTransformVector(cell.TransformVector(Vector3.forward * (tileSize * 0.48f)));
            for (int z = 0; z < TilesPerCell; z++)
            for (int x = 0; x < TilesPerCell; x++)
            {
                Vector3 center = cell.TransformPoint(new Vector3(-1f + (x + 0.5f) * tileSize, TileLift,
                    -1f + (z + 0.5f) * tileSize));
                if (!Physics.Linecast(origin, center, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                    tileCenters.Add(transform.InverseTransformPoint(center));
            }
        }
    }

    private void DrawFloor(float fade)
    {
        for (int i = 0; i < tileCenters.Count; i++)
        {
            Vector3 center = tileCenters[i];
            float phase = elapsed * 1.85f - new Vector2(center.x, center.z).magnitude * 0.47f + (i % 5) * 0.13f;
            int beat = Mathf.FloorToInt(phase);
            float pulse = Mathf.Sin((phase - beat) * Mathf.PI);
            Color color = PaletteColor(i * 3 + beat);
            color.a *= pulse * pulse * fade * 0.55f;
            AddQuad(center, tileRight, tileForward, color, false);
        }
    }

    private void DrawFlecks(Vector3 origin, float fade)
    {
        for (int i = 0; i < intensity.flecks; i++)
        {
            float azimuth = i * GoldenAngle + elapsed * Mathf.Lerp(0.85f, 1.5f, intensity.lampColor);
            float slope = Mathf.Lerp(0.15f, 2.1f, Mathf.Repeat(i * 0.618034f, 1f));
            Vector3 ray = transform.TransformDirection(new Vector3(Mathf.Cos(azimuth) * slope, -1f,
                Mathf.Sin(azimuth) * slope).normalized);
            if (!Physics.Raycast(origin, ray, out RaycastHit hit, 6f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || (mazeRoot != null && !hit.collider.transform.IsChildOf(mazeRoot)))
                continue;

            Vector3 tangent = Vector3.Cross(hit.normal, Mathf.Abs(hit.normal.y) > 0.8f ? Vector3.forward : Vector3.up).normalized;
            float size = 0.035f + (i % 4) * 0.012f;
            Vector3 side = transform.InverseTransformVector(tangent * size);
            Vector3 up = transform.InverseTransformVector(Vector3.Cross(hit.normal, tangent) * size);
            Color color = Color.Lerp(Color.white, PaletteColor(i), Mathf.Clamp01(intensity.lampColor * 1.8f));
            color.a *= fade * 0.85f;
            AddQuad(transform.InverseTransformPoint(hit.point + hit.normal * (TileLift * 2f)), side, up, color, true);
        }
    }

    private Color PaletteColor(int index)
    {
        if (palette == null || palette.Length == 0)
            return Color.white;

        return palette[(index % palette.Length + palette.Length) % palette.Length];
    }

    private void AddQuad(Vector3 center, Vector3 right, Vector3 up, Color color, bool round)
    {
        int start = vertices.Count;
        vertices.Add(center - right - up);
        vertices.Add(center + right - up);
        vertices.Add(center + right + up);
        vertices.Add(center - right + up);
        float shape = round ? 1f : 0f;
        coordinates.Add(new Vector3(-1f, -1f, shape));
        coordinates.Add(new Vector3(1f, -1f, shape));
        coordinates.Add(new Vector3(1f, 1f, shape));
        coordinates.Add(new Vector3(-1f, 1f, shape));
        for (int i = 0; i < 4; i++)
            colors.Add(color);
        indices.Add(start);
        indices.Add(start + 1);
        indices.Add(start + 2);
        indices.Add(start);
        indices.Add(start + 2);
        indices.Add(start + 3);
    }

    internal void StopEffect()
    {
        if (!running)
            return;

        running = false;
        director = null;
        if (lamp != null)
            lamp.color = originalLampColor;
        if (projection != null)
            projection.SetActive(false);

        bool wasPreviewing = IsPreviewing;
        IsPreviewing = false;
        if (wasPreviewing && fixture != null && fixture.isActiveAndEnabled)
            fixture.RefreshVisuals();
    }

    private void OnDisable() => StopEffect();

    private void OnDestroy()
    {
        if (projection != null)
            Destroy(projection);
        if (mesh != null)
            Destroy(mesh);
        if (material != null)
            Destroy(material);
    }

    #if UNITY_EDITOR
    [ContextMenu("Preview Disco Light/Low")]
    private void PreviewLow() => Preview(MazeAnomalyTier.Low);

    [ContextMenu("Preview Disco Light/Medium")]
    private void PreviewMedium() => Preview(MazeAnomalyTier.Medium);

    [ContextMenu("Preview Disco Light/High")]
    private void PreviewHigh() => Preview(MazeAnomalyTier.High);

    [ContextMenu("Preview Disco Light/Stop")]
    private void StopPreview()
    {
        if (IsPreviewing)
            StopEffect();
    }

    private void Preview(MazeAnomalyTier tier)
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;

        StopEffect();
        StartEffect(SettingsFor(tier), null);
    }
    #endif
}

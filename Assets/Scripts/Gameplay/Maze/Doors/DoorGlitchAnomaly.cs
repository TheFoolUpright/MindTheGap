using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(ExplorerDoor))]
public sealed class DoorGlitchAnomaly : MonoBehaviour
{
    [Serializable]
    private struct Intensity
    {
        [Range(0f, 1f)] public float chance;
        [Min(0.05f)] public float glitchIn;
        [Min(0f)] public float wallHold;
        [Min(0.05f)] public float glitchOut;
        [Min(2)] public int bands;
        [Range(0f, 1f)] public float distortion;

        public Intensity(float chance, float glitchIn, float wallHold, float glitchOut, int bands, float distortion)
        {
            this.chance = chance;
            this.glitchIn = glitchIn;
            this.wallHold = wallHold;
            this.glitchOut = glitchOut;
            this.bands = bands;
            this.distortion = distortion;
        }
    }

    private sealed class WallSurface
    {
        public MeshRenderer Renderer;
        public Material[] WallMaterials;
        public Material[] GlitchMaterials;
    }

    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private Shader glitchShader;
    [Tooltip("The wall illusion clears before the Explorer reaches the doorway. Measured horizontally in metres.")]
    [SerializeField, Min(0f)] private float clearDistance = 0.65f;
    [SerializeField] private Color goldFringe = new Color32(252, 212, 89, 255);
    [SerializeField] private Color purpleFringe = new Color32(157, 130, 247, 255);

    [Header("Intensity")]
    [SerializeField] private Intensity low = new(0.15f, 0.22f, 0.25f, 0.28f, 6, 0.35f);
    [SerializeField] private Intensity medium = new(0.30f, 0.28f, 0.58f, 0.35f, 10, 0.65f);
    [SerializeField] private Intensity high = new(0.50f, 0.35f, 1.05f, 0.48f, 15, 1f);

    private static readonly System.Random Random = new();
    private static readonly int BandId = Shader.PropertyToID("_GlitchBands");
    private static readonly int DoorSpaceId = Shader.PropertyToID("_DoorWorldToLocal");
    private static readonly int GoldId = Shader.PropertyToID("_GoldFringe");
    private static readonly int PurpleId = Shader.PropertyToID("_PurpleFringe");
    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private readonly List<WallSurface> surfaces = new();
    private ExplorerDoor door;
    private ExplorerAnomalyDirector director;
    private GameObject wall;
    private Intensity intensity;
    private float elapsed;
    private float seed;
    private int generation;
    private bool running;
    private bool usingGlitchMaterials;

    internal bool IsPreviewing { get; private set; }

    private void Awake() => door = GetComponent<ExplorerDoor>();

    internal void HandleDoorStateChanged(MazeDoorState state)
    {
        StopEffect();
        ExplorerAnomalyDirector activeDirector = ExplorerAnomalyDirector.Active;
        if (state != MazeDoorState.Open || activeDirector == null || !activeDirector.TryGetTier(out MazeAnomalyTier tier))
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
        if (wall == null && !BuildWall())
            return;

        intensity = settings;
        director = source;
        IsPreviewing = source == null;
        generation = IsPreviewing ? -1 : source.MazeGeneration;
        elapsed = 0f;
        seed = (float)Random.NextDouble() * 100f;
        running = true;
        if (IsPreviewing)
            door.RefreshVisuals();
    }

    private void LateUpdate()
    {
        if (!running)
            return;

        float weight = IsPreviewing ? 1f : GetGameplayWeight();
        if (weight <= 0f)
        {
            StopEffect();
            return;
        }

        // Let the door slide all the way open before the replacement wall appears.
        if (!door.IsVisuallyOpen)
            return;

        elapsed += IsPreviewing ? Time.unscaledDeltaTime : Time.deltaTime;
        float holdEnds = intensity.glitchIn + intensity.wallHold;
        float end = holdEnds + intensity.glitchOut;
        if (elapsed >= end)
        {
            StopEffect();
            return;
        }

        float fill = elapsed < intensity.glitchIn
            ? Mathf.Clamp01(elapsed / intensity.glitchIn)
            : Mathf.Clamp01((end - elapsed) / intensity.glitchOut);
        float coverage = fill * weight;
        bool glitching = coverage < 0.999f;
        if (usingGlitchMaterials != glitching)
        {
            foreach (WallSurface surface in surfaces)
                surface.Renderer.sharedMaterials = glitching ? surface.GlitchMaterials : surface.WallMaterials;
            usingGlitchMaterials = glitching;
        }

        if (glitching)
        {
            Vector4 bands = new(coverage, intensity.bands, intensity.distortion, seed + Mathf.Floor(elapsed * 16f));
            Matrix4x4 doorSpace = transform.worldToLocalMatrix;
            foreach (WallSurface surface in surfaces)
            {
                foreach (Material material in surface.GlitchMaterials)
                {
                    material.SetVector(BandId, bands);
                    material.SetMatrix(DoorSpaceId, doorSpace);
                }
            }
        }

        if (!wall.activeSelf)
            wall.SetActive(true);
    }

    private float GetGameplayWeight()
    {
        if (director == null || generation != director.MazeGeneration || director.ViewCamera == null)
            return 0f;

        Vector3 offset = director.ViewCamera.transform.position - transform.position;
        offset.y = 0f;
        float approach = Mathf.SmoothStep(0f, 1f, (offset.magnitude - clearDistance) / 0.4f);
        return director.EffectWeight * approach;
    }

    private bool BuildWall()
    {
        if (wallPrefab == null || glitchShader == null || !glitchShader.isSupported)
            return false;

        wall = new GameObject("Door Glitch Wall");
        wall.SetActive(false);
        wall.transform.SetParent(transform, false);
        CopyWallMeshes(wallPrefab.transform, wall.transform);
        if (surfaces.Count > 0)
            return true;

        Destroy(wall);
        wall = null;
        return false;
    }

    private void CopyWallMeshes(Transform source, Transform target)
    {
        // Copy the regular wall's renderers and meshes only. This phantom has no collision or NavMesh obstacle.
        if (source.TryGetComponent(out MeshFilter mesh) && mesh.sharedMesh != null &&
            source.TryGetComponent(out MeshRenderer original) && original.enabled)
        {
            target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh.sharedMesh;
            MeshRenderer renderer = target.gameObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.sharedMaterials = original.sharedMaterials;
            Material[] originalMaterials = renderer.sharedMaterials;
            Material[] glitchMaterials = new Material[originalMaterials.Length];
            for (int i = 0; i < originalMaterials.Length; i++)
            {
                Material originalMaterial = originalMaterials[i];
                Material glitchMaterial = new(glitchShader);
                if (originalMaterial != null && originalMaterial.HasProperty(BaseMapId))
                {
                    glitchMaterial.SetTexture(BaseMapId, originalMaterial.GetTexture(BaseMapId));
                    glitchMaterial.SetTextureOffset(BaseMapId, originalMaterial.GetTextureOffset(BaseMapId));
                    glitchMaterial.SetTextureScale(BaseMapId, originalMaterial.GetTextureScale(BaseMapId));
                }

                if (originalMaterial != null && originalMaterial.HasProperty(BaseColorId))
                    glitchMaterial.SetColor(BaseColorId, originalMaterial.GetColor(BaseColorId));

                glitchMaterial.SetColor(GoldId, goldFringe);
                glitchMaterial.SetColor(PurpleId, purpleFringe);
                glitchMaterials[i] = glitchMaterial;
            }

            surfaces.Add(new WallSurface { Renderer = renderer, WallMaterials = originalMaterials, GlitchMaterials = glitchMaterials });
        }

        foreach (Transform child in source)
        {
            if (!child.gameObject.activeSelf)
                continue;

            Transform copy = new GameObject(child.name).transform;
            copy.SetParent(target, false);
            copy.SetLocalPositionAndRotation(child.localPosition, child.localRotation);
            copy.localScale = child.localScale;
            CopyWallMeshes(child, copy);
        }
    }

    private void StopEffect()
    {
        running = false;
        director = null;
        if (wall != null)
            wall.SetActive(false);

        if (!IsPreviewing)
            return;

        IsPreviewing = false;
        if (door != null && door.isActiveAndEnabled)
            door.RefreshVisuals();
    }

    private void OnDisable() => StopEffect();

    private void OnDestroy()
    {
        foreach (WallSurface surface in surfaces)
        {
            foreach (Material material in surface.GlitchMaterials)
                Destroy(material);
        }

        if (wall != null)
            Destroy(wall);
    }

    #if UNITY_EDITOR
    [ContextMenu("Preview Door Glitch/Low")]
    private void PreviewLow() => Preview(MazeAnomalyTier.Low);

    [ContextMenu("Preview Door Glitch/Medium")]
    private void PreviewMedium() => Preview(MazeAnomalyTier.Medium);

    [ContextMenu("Preview Door Glitch/High")]
    private void PreviewHigh() => Preview(MazeAnomalyTier.High);

    [ContextMenu("Preview Door Glitch/Stop")]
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

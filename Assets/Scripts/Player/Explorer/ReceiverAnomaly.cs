using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[DisallowMultipleComponent]
[RequireComponent(typeof(XRGrabInteractable), typeof(ReceiverController))]
public sealed class ReceiverAnomaly : MonoBehaviour
{
    [Serializable]
    private struct Intensity
    {
        [Range(0f, 1f)] public float messageChance;
        public Vector2Int symbolCount;
        [Min(0.5f)] public float duration;
        [Min(0f)] public float orbitDegreesPerSecond;
        [Min(0f)] public float waveHeight;
        [Min(0f)] public float colorSeparation;

        public Intensity(float messageChance, int minSymbols, int maxSymbols, float duration,
            float orbitDegreesPerSecond, float waveHeight, float colorSeparation)
        {
            this.messageChance = messageChance;
            symbolCount = new Vector2Int(minSymbols, maxSymbols);
            this.duration = duration;
            this.orbitDegreesPerSecond = orbitDegreesPerSecond;
            this.waveHeight = waveHeight;
            this.colorSeparation = colorSeparation;
        }
    }

    [Serializable]
    private struct SymbolOutline
    {
        public Sprite screenSymbol;
        public Sprite outline;
    }

    private sealed class OrbitingSymbol
    {
        public Transform Root;
        public SpriteRenderer Outline;
        public SpriteRenderer LeftFringe;
        public SpriteRenderer RightFringe;
    }

    [Header("Reading the Receiver")]
    [SerializeField] private ReceiverDisplay display;
    [SerializeField] private SymbolOutline[] outlines = Array.Empty<SymbolOutline>();
    [SerializeField, Min(0.1f)] private float readingDistance = 0.9f;
    [SerializeField, Range(1f, 45f)] private float readingAngle = 20f;
    [SerializeField, Min(0f)] private float readingDwell = 0.2f;

    [Header("Intensity")]
    [SerializeField] private Intensity low = new(0.4f, 2, 3, 6f, 48f, 0.10f, 0.013f);
    [SerializeField] private Intensity medium = new(0.6f, 4, 6, 8f, 66f, 0.18f, 0.023f);
    [SerializeField] private Intensity high = new(0.9f, 7, 10, 10f, 84f, 0.27f, 0.034f);

    [Header("Orbit")]
    [SerializeField, Min(0.4f)] private float radius = 0.85f;
    [SerializeField, Min(0.05f)] private float symbolSize = 0.27f;
    [SerializeField, Min(0f)] private float waveCyclesPerSecond = 0.62f;
    [SerializeField] private Color outlineColor = new Color32(255, 243, 214, 255);
    [SerializeField] private Color[] fringePalette =
    {
        new Color32(252, 212, 89, 255), new Color32(245, 156, 22, 255),
        new Color32(239, 47, 6, 255), new Color32(157, 130, 247, 255),
        new Color32(3, 193, 254, 255)
    };

    #if UNITY_EDITOR
    [Header("Play Mode Preview")]
    [SerializeField] private MazeAnomalyTier previewTier = MazeAnomalyTier.High;
    #endif

    private const float FadeInSeconds = 0.3f;
    private const float FadeOutSeconds = 0.45f;
    private const float ReleaseFadeSeconds = 0.25f;
    private const float FullTurn = 2f * Mathf.PI;

    private readonly System.Random random = new();
    private readonly Dictionary<Sprite, Sprite> outlinesBySymbol = new();
    private readonly List<Sprite> selectedOutlines = new();
    private readonly List<OrbitingSymbol> orbitingSymbols = new();
    private ReceiverController receiver;
    private XRGrabInteractable grabInteractable;
    private RectTransform screen;
    private ExplorerAnomalyDirector director;
    private Camera viewCamera;
    private Transform effectRoot;
    private Quaternion orbitHeading;
    private Intensity intensity;
    private int generation = -1;
    private ulong lastViewedMessage;
    private float readingTime;
    private float orbitHeightOffset;
    private float startedAt;
    private float releasedAt = -1f;
    private bool isPreview;

    private void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
        receiver = GetComponent<ReceiverController>();
        screen = display != null ? display.transform as RectTransform : null;

        foreach (SymbolOutline entry in outlines)
        {
            if (entry.screenSymbol != null && entry.outline != null)
                outlinesBySymbol[entry.screenSymbol] = entry.outline;
        }
    }

    private void OnEnable() => grabInteractable.selectExited.AddListener(OnReleased);

    private void OnDisable()
    {
        grabInteractable.selectExited.RemoveListener(OnReleased);
        readingTime = 0f;
        StopEffect();
    }

    private void CheckForRead()
    {
        var history = receiver.History;
        ExplorerAnomalyDirector activeDirector = ExplorerAnomalyDirector.Active;
        Camera camera = activeDirector != null ? activeDirector.ViewCamera : null;
        if (history.Count == 0 || history[0].Sequence <= lastViewedMessage || !IsHeldByHand() ||
            !IsLookingAtScreen(camera))
        {
            readingTime = 0f;
            return;
        }

        readingTime += Time.unscaledDeltaTime;
        if (readingTime < readingDwell)
            return;

        bool canPlay = activeDirector.TryGetTier(out MazeAnomalyTier tier);
        Intensity settings = SettingsFor(tier);
        // A message is read after the look, including when its roll fails or the Explorer is at base.
        ulong previouslyViewed = lastViewedMessage;
        lastViewedMessage = history[0].Sequence;
        readingTime = 0f;
        if (!canPlay)
            return;

        CollectOutlines(history, previouslyViewed, ExplorerAnomalyDirector.EffectiveChance(settings.messageChance));
        if (selectedOutlines.Count > 0)
            StartEffect(camera, settings, activeDirector);
    }

    private void CollectOutlines(IReadOnlyList<ReceiverController.Message> history, ulong afterSequence, float chance)
    {
        selectedOutlines.Clear();
        if (display == null)
            return;

        int visibleCount = Mathf.Min(history.Count, display.VisibleMessageCount);
        for (int i = 0; i < visibleCount && history[i].Sequence > afterSequence; i++)
        {
            if (history[i].IsOutgoing)
                continue;

            Sprite displayedSymbol = display.GetDisplayedSymbol(i);
            if (displayedSymbol != null && outlinesBySymbol.TryGetValue(displayedSymbol, out Sprite outline) &&
                (chance >= 1f || random.NextDouble() < chance))
                selectedOutlines.Add(outline);
        }
    }

    private bool IsLookingAtScreen(Camera camera)
    {
        if (camera == null || !camera.isActiveAndEnabled || screen == null || !display.isActiveAndEnabled)
            return false;

        Vector3 toScreen = screen.TransformPoint(screen.rect.center) - camera.transform.position;
        float distance = toScreen.magnitude;
        if (distance < 0.001f || distance > readingDistance)
            return false;

        Vector3 direction = toScreen / distance;
        // The visible face of the receiver's world-space canvas points along local -Z.
        return Vector3.Dot(direction, screen.forward) >= 0.5f &&
            Vector3.Dot(camera.transform.forward, direction) >= Mathf.Cos(readingAngle * Mathf.Deg2Rad);
    }

    private void OnReleased(SelectExitEventArgs args)
    {
        if (args.interactorObject is XRSocketInteractor || IsHeldByHand(args.interactorObject))
            return;

        readingTime = 0f;
        if (effectRoot != null && !isPreview)
            releasedAt = Time.unscaledTime;
    }

    private bool IsHeldByHand(IXRSelectInteractor excludedInteractor = null)
    {
        foreach (IXRSelectInteractor interactor in grabInteractable.interactorsSelecting)
        {
            if (interactor != excludedInteractor && interactor is not XRSocketInteractor)
                return true;
        }

        return false;
    }

    private Intensity SettingsFor(MazeAnomalyTier tier) => tier switch
    {
        MazeAnomalyTier.High => high,
        MazeAnomalyTier.Medium => medium,
        _ => low
    };

    private void StartEffect(Camera camera, Intensity settings, ExplorerAnomalyDirector source)
    {
        StopEffect();
        if (camera == null || selectedOutlines.Count == 0)
            return;

        director = source;
        isPreview = source == null;
        generation = isPreview ? -1 : source.MazeGeneration;
        viewCamera = camera;
        intensity = settings;
        startedAt = Time.unscaledTime;
        effectRoot = new GameObject("Receiver Anomaly Symbols").transform;
        Vector3 flatForward = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up);
        orbitHeading = flatForward.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(flatForward, Vector3.up)
            : Quaternion.Euler(0f, camera.transform.eulerAngles.y, 0f);
        orbitHeightOffset = Mathf.Clamp(camera.transform.forward.y * radius, -0.45f, 0.15f);

        int max = Mathf.Max(settings.symbolCount.y, selectedOutlines.Count);
        int min = Mathf.Clamp(settings.symbolCount.x, 1, max);
        int count = Mathf.Max(selectedOutlines.Count, random.Next(min, max + 1));
        for (int i = 0; i < count; i++)
        {
            Sprite sprite = selectedOutlines[i % selectedOutlines.Count];
            Transform root = new GameObject(sprite.name).transform;
            root.SetParent(effectRoot, false);
            orbitingSymbols.Add(new OrbitingSymbol
            {
                Root = root,
                LeftFringe = CreateOutline(root, sprite, "Left Fringe", -1),
                RightFringe = CreateOutline(root, sprite, "Right Fringe", -1),
                Outline = CreateOutline(root, sprite, "Outline", 0)
            });
        }
    }

    private SpriteRenderer CreateOutline(Transform parent, Sprite sprite, string objectName, int order)
    {
        GameObject graphic = new(objectName);
        graphic.transform.SetParent(parent, false);
        float width = Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);
        graphic.transform.localScale = Vector3.one * (symbolSize / width);
        SpriteRenderer renderer = graphic.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.sortingOrder = order;
        renderer.color = Color.clear;
        return renderer;
    }

    private void LateUpdate()
    {
        if (effectRoot == null)
        {
            CheckForRead();
            return;
        }

        float weight = isPreview ? 1f : director != null && generation == director.MazeGeneration
            ? director.EffectWeight : 0f;
        float age = Time.unscaledTime - startedAt;
        float timeLeft = intensity.duration - age;
        if (viewCamera == null || !viewCamera.isActiveAndEnabled || weight <= 0f || timeLeft <= 0f ||
            (releasedAt >= 0f && Time.unscaledTime - releasedAt >= ReleaseFadeSeconds))
        {
            StopEffect();
            return;
        }

        float alpha = Mathf.SmoothStep(0f, 1f, age / FadeInSeconds) *
            Mathf.SmoothStep(0f, 1f, timeLeft / FadeOutSeconds) * weight;
        if (releasedAt >= 0f)
            alpha *= 1f - Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - releasedAt) / ReleaseFadeSeconds);

        Vector3 head = viewCamera.transform.position;
        float angularSpacing = Mathf.Min(70f, 360f / orbitingSymbols.Count);
        for (int i = 0; i < orbitingSymbols.Count; i++)
        {
            OrbitingSymbol symbol = orbitingSymbols[i];
            float startingAngle = (i % 2 == 0 ? -1f : 1f) * (i / 2 + 0.5f) * angularSpacing;
            float angle = (startingAngle + age * intensity.orbitDegreesPerSecond) * Mathf.Deg2Rad;
            float wave = Mathf.Sin(FullTurn * (age * waveCyclesPerSecond + i * 0.29f));
            float height = orbitHeightOffset + 0.06f + (wave + (i % 3 - 1) * 0.42f) * intensity.waveHeight;
            Vector3 offset = orbitHeading * new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
            symbol.Root.SetPositionAndRotation(head + offset, Quaternion.LookRotation(offset, Vector3.up));

            float separation = intensity.colorSeparation * (0.8f + 0.2f * wave);
            symbol.LeftFringe.transform.localPosition = new Vector3(-separation, separation * 0.4f, 0f);
            symbol.RightFringe.transform.localPosition = new Vector3(separation, -separation * 0.4f, 0f);
            float palettePhase = age * 0.7f + i * 1.4f;
            symbol.LeftFringe.color = WithOpacity(FringeColor(palettePhase), alpha * 0.82f);
            symbol.RightFringe.color = WithOpacity(FringeColor(palettePhase + 2.5f), alpha * 0.82f);
            symbol.Outline.color = WithOpacity(outlineColor, alpha);
        }
    }

    private Color FringeColor(float phase)
    {
        if (fringePalette == null || fringePalette.Length == 0)
            return outlineColor;

        float index = Mathf.Repeat(phase, fringePalette.Length);
        int from = Mathf.FloorToInt(index);
        return Color.Lerp(fringePalette[from], fringePalette[(from + 1) % fringePalette.Length], index - from);
    }

    private static Color WithOpacity(Color color, float opacity)
    {
        color.a *= opacity;
        return color;
    }

    private void StopEffect()
    {
        if (effectRoot != null)
        {
            effectRoot.gameObject.SetActive(false);
            Destroy(effectRoot.gameObject);
        }

        effectRoot = null;
        orbitingSymbols.Clear();
        viewCamera = null;
        director = null;
        releasedAt = -1f;
        isPreview = false;
    }

    #if UNITY_EDITOR
    [ContextMenu("Preview Selected Tier in Play Mode")]
    private void PreviewEffect()
    {
        if (!Application.isPlaying || !isActiveAndEnabled)
            return;

        Camera camera = ExplorerAnomalyDirector.Active?.ViewCamera;
        CollectOutlines(receiver.History, 0, 1f);
        if (selectedOutlines.Count == 0 && outlines.Length > 0 && outlines[0].outline != null)
            selectedOutlines.Add(outlines[0].outline);

        StartEffect(camera != null ? camera : Camera.main, SettingsFor(previewTier), null);
    }

    [ContextMenu("Stop Preview")]
    private void StopPreview()
    {
        if (isPreview)
            StopEffect();
    }
    #endif
}

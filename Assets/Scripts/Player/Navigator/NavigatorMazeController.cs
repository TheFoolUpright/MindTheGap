
using System;
using System.Collections;
using TMPro;
using UnityEngine;

// Navigator side of the maze refresh. Follows MazeRefreshNetworkState:
// Preparing -> show the "maze shifting" overlay.
// Ready     -> swap the map prefab under MapContent, rebind doors/lights,
//              regenerate codes, focus on the entrance, hide the overlay.
public class NavigatorMazeController : MonoBehaviour
{
    private const string MapInstanceName = "Generated Map";

    [Header("Layouts")]
    [SerializeField] private MazePrefabLibrary library;

    [Header("Map")]
    [SerializeField] private RectTransform mapContent;
    [SerializeField] private NavigatorMapBuilder mapBuilder;
    [SerializeField] private NavigatorMapCursorPan cursorPan;

    [Header("Map Focus")]
    [Tooltip("After each map swap, centre on the Explorer instead of the entrance. " +
             "Falls back to the entrance until the Explorer's position is known.")]
    [SerializeField] private bool focusOnExplorer = true;

    [Header("Map Systems")]
    [SerializeField] private NavigatorControlCodeManager codeManager;
    [SerializeField] private MazeDoorNetworkBinding doorBinding;
    [SerializeField] private MazeLightNetworkBinding lightBinding;

    [Header("Maze Shifting Overlay")]
    [Tooltip("Optional. If empty, an overlay is generated inside the map viewport.")]
    [SerializeField] private GameObject shiftingOverlay;
    [SerializeField] private bool showShiftingLabel = true;
    [SerializeField] private string overlayMessage = "MAZE SHIFTING...";
    [SerializeField] private TMP_FontAsset shiftingLabelFont;
    [SerializeField, Min(0f)] private float minimumOverlaySeconds = 1.2f;
    [SerializeField] private Shader shiftingGlitchShader;

    public MazeLayoutData CurrentLayout { get; private set; }
    public int AppliedGeneration { get; private set; }
    public bool IsRefreshing { get; private set; } = true;

    public event Action<MazeLayoutData> MapSwapped;

    private MazeRefreshNetworkState refreshState;
    private MazeNetworkState mazeState;
    private Coroutine connectRoutine;
    private Coroutine applyRoutine;
    private NavigatorMapGlitch glitch;
    private TextMeshProUGUI shiftingLabel;
    private int overlayGeneration;
    private float overlayShownAt;
    private bool explorerFocusPending;
    private bool subscribedToExplorer;
    #if UNITY_EDITOR
    private Coroutine previewRoutine;
    #endif

    private void OnEnable()
    {
        // Covers the placeholder map until the host's layout arrives.
        ShowOverlay();
        connectRoutine = StartCoroutine(ConnectWhenReady());
    }

    private void OnDisable()
    {
        #if UNITY_EDITOR
        CancelPreview();
        #endif
        HideOverlay();

        if (connectRoutine != null)
            StopCoroutine(connectRoutine);

        if (applyRoutine != null)
            StopCoroutine(applyRoutine);

        connectRoutine = null;
        applyRoutine = null;

        if (refreshState != null)
            refreshState.LayoutChanged -= OnSnapshotChanged;

        refreshState = null;
        overlayGeneration = 0;

        if (mazeState != null && subscribedToExplorer)
            mazeState.ExplorerPositionChanged -= OnExplorerPositionChanged;

        subscribedToExplorer = false;
    }

    private void LateUpdate() => glitch?.Draw();

    private void OnDestroy()
    {
        glitch?.Dispose();
        if (shiftingLabel != null && shiftingOverlay != null)
            Destroy(shiftingOverlay);
    }

    private IEnumerator ConnectWhenReady()
    {
        // GameSession and the role scenes load separately.
        while (MazeRefreshNetworkState.Instance == null ||
               !MazeRefreshNetworkState.Instance.IsSpawned)
        {
            yield return new WaitForSecondsRealtime(0.2f);
        }

        refreshState = MazeRefreshNetworkState.Instance;
        refreshState.LayoutChanged += OnSnapshotChanged;
        connectRoutine = null;

        // Late join: apply whatever the host has already published.
        OnSnapshotChanged(refreshState.Current.Value);
    }

    private void OnSnapshotChanged(MazeRefreshSnapshot snapshot)
    {
        if (snapshot.Generation <= 0)
            return;

        switch (snapshot.Phase)
        {
            case MazeRefreshPhase.Preparing:
                BeginShift(snapshot.Generation);
                break;

            case MazeRefreshPhase.Ready:
                if (snapshot.Generation == AppliedGeneration)
                {
                    if (applyRoutine == null)
                    {
                        HideOverlay();
                        IsRefreshing = false;
                    }
                    return;
                }

                if (applyRoutine != null)
                    StopCoroutine(applyRoutine);

                applyRoutine = StartCoroutine(ApplyWhenStateReady(snapshot));
                break;
        }
    }

    private IEnumerator ApplyWhenStateReady(MazeRefreshSnapshot snapshot)
    {
        BeginShift(snapshot.Generation);

        // Give other Navigator scripts one frame to run Start.
        yield return null;

        while (mazeState == null || !mazeState.IsSpawned)
        {
            mazeState = FindAnyObjectByType<MazeNetworkState>();

            if (mazeState != null && mazeState.IsSpawned)
                break;

            yield return new WaitForSecondsRealtime(0.2f);
        }

        if (!subscribedToExplorer)
        {
            mazeState.ExplorerPositionChanged += OnExplorerPositionChanged;
            subscribedToExplorer = true;
        }

        // Wait until the door/light lists for this generation have arrived.
        while (mazeState.StateGeneration < snapshot.Generation)
            yield return null;

        // A newer refresh started while we were waiting.
        if (refreshState == null ||
            refreshState.Current.Value.Generation != snapshot.Generation)
        {
            applyRoutine = null;
            yield break;
        }

        if (library == null ||
            !library.TryGetLayout(snapshot.LayoutId, out MazePrefabEntry entry) ||
            entry.navigatorPrefab == null)
        {
            Debug.LogError(
                $"No Navigator map for layout {snapshot.LayoutId} in the library.",
                this
            );
            applyRoutine = null;
            yield break;
        }

        SwapMap(entry);
        AppliedGeneration = snapshot.Generation;

        Debug.Log(
            $"[Navigator] Map swapped to '{entry.navigatorPrefab.name}' ({snapshot}).",
            this
        );

        // Keep the overlay readable, including the reveal when the new map is ready.
        float revealSeconds = glitch != null && glitch.IsRunning ? NavigatorMapGlitch.RevealSeconds : 0f;
        float remaining =
            minimumOverlaySeconds - (Time.unscaledTime - overlayShownAt) - revealSeconds;

        if (remaining > 0f)
            yield return new WaitForSecondsRealtime(remaining);

        if (IsReadyToReveal(snapshot.Generation) && revealSeconds > 0f)
        {
            glitch.Reveal();
            yield return new WaitForSecondsRealtime(revealSeconds);
        }

        if (IsReadyToReveal(snapshot.Generation))
        {
            HideOverlay();
            IsRefreshing = false;
        }

        applyRoutine = null;
    }

    private bool IsReadyToReveal(int generation) => refreshState != null &&
        refreshState.Current.Value.Generation == generation &&
        refreshState.Current.Value.Phase == MazeRefreshPhase.Ready;

    private void BeginShift(int generation)
    {
        IsRefreshing = true;
        ShowOverlay();
        if (overlayGeneration == generation)
            return;

        #if UNITY_EDITOR
        CancelPreview();
        #endif
        overlayGeneration = generation;
        overlayShownAt = Time.unscaledTime;
        if (AppliedGeneration > 0 && glitch != null)
            glitch.Begin(mapContent.Find(MapInstanceName) as RectTransform);
    }

    private void SwapMap(MazePrefabEntry entry)
    {
        MazeLayoutData layout = entry.layoutData;

        // Remove the previous map. Detach first so the bindings
        // can't find its doors and lights before Destroy runs.
        Transform previous = mapContent.Find(MapInstanceName);
        int siblingIndex = previous != null ? previous.GetSiblingIndex() : 0;

        if (previous != null)
        {
            glitch?.TrackMap(null);
            previous.gameObject.SetActive(false);
            previous.SetParent(null, false);
            Destroy(previous.gameObject);
        }

        GameObject map = Instantiate(entry.navigatorPrefab, mapContent, false);
        map.name = MapInstanceName;
        map.transform.SetSiblingIndex(siblingIndex);
        glitch?.TrackMap(map.transform as RectTransform);

        // Map size follows the layout, which also updates the pan limits.
        float units = mapBuilder != null ? mapBuilder.UnitsPerCell : 1f;

        mapContent.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Horizontal, layout.Width * units);
        mapContent.SetSizeWithCurrentAnchors(
            RectTransform.Axis.Vertical, layout.Height * units);

        // The marker, pan and hover read the layout through the builder.
        if (mapBuilder != null)
            mapBuilder.SetRuntimeLayout(layout);

        if (doorBinding != null)
            doorBinding.SetRoot(map.transform);

        if (lightBinding != null)
            lightBinding.SetRoot(map.transform);

        if (codeManager != null)
            codeManager.SetLayoutAndRegenerate(layout);

        Canvas.ForceUpdateCanvases();

        CurrentLayout = layout;
        FocusAfterSwap();
        MapSwapped?.Invoke(layout);
    }

    private void FocusAfterSwap()
    {
        if (cursorPan == null)
            return;

        explorerFocusPending = false;

        if (focusOnExplorer && TryGetExplorerPosition(out Vector2 position))
        {
            cursorPan.FocusOnMazePosition(position);
            return;
        }

        cursorPan.FocusOnEntrance();

        // The Explorer's position may not have arrived yet (start of game).
        // Jump to them the first time it does.
        explorerFocusPending = focusOnExplorer;
    }

    private void OnExplorerPositionChanged(Vector2 _)
    {
        if (!explorerFocusPending || cursorPan == null)
            return;

        if (TryGetExplorerPosition(out Vector2 position))
        {
            explorerFocusPending = false;
            cursorPan.FocusOnMazePosition(position);
        }
    }

    // The Explorer's networked position, if known and inside the current map.
    private bool TryGetExplorerPosition(out Vector2 position)
    {
        position = default;

        if (mazeState == null || !mazeState.IsSpawned ||
            !mazeState.HasExplorerPosition || CurrentLayout == null)
            return false;

        position = mazeState.ExplorerMazePosition;

        return position.x >= 0f && position.y >= 0f &&
               position.x < CurrentLayout.Width &&
               position.y < CurrentLayout.Height;
    }

    private void ShowOverlay()
    {
        if (shiftingOverlay == null)
            shiftingOverlay = CreateDefaultOverlay();

        if (shiftingOverlay == null)
            return;

        if (shiftingLabel != null)
            shiftingLabel.enabled = showShiftingLabel;

        if (!shiftingOverlay.activeSelf)
            overlayShownAt = Time.unscaledTime;

        shiftingOverlay.transform.SetAsLastSibling();
        shiftingOverlay.SetActive(true);
    }

    private void HideOverlay()
    {
        glitch?.Stop();
        if (shiftingOverlay != null)
            shiftingOverlay.SetActive(false);
    }

    private GameObject CreateDefaultOverlay()
    {
        RectTransform viewport = mapContent != null ? mapContent.parent as RectTransform : null;
        if (viewport == null)
            return null;

        GameObject overlay = new GameObject(
            "Maze Shifting Overlay",
            typeof(RectTransform)
        );

        RectTransform overlayRect = (RectTransform)overlay.transform;
        overlayRect.SetParent(viewport, false);
        Stretch(overlayRect);

        GameObject label = new GameObject(
            "Label",
            typeof(RectTransform),
            typeof(TextMeshProUGUI)
        );

        RectTransform labelRect = (RectTransform)label.transform;
        labelRect.SetParent(overlayRect, false);
        Stretch(labelRect);

        TextMeshProUGUI text = label.GetComponent<TextMeshProUGUI>();
        if (shiftingLabelFont != null)
            text.font = shiftingLabelFont;
        text.text = overlayMessage;
        text.alignment = TextAlignmentOptions.Center;
        text.fontSize = 48f;
        text.color = Color.white;
        text.raycastTarget = false;
        shiftingLabel = text;

        if (shiftingGlitchShader != null && shiftingGlitchShader.isSupported)
            glitch = new NavigatorMapGlitch(overlayRect, text, shiftingGlitchShader);

        return overlay;
    }

    #if UNITY_EDITOR
    [ContextMenu("Preview Maze Shift Glitch in Play Mode")]
    private void PreviewGlitch()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || applyRoutine != null ||
            (refreshState != null && refreshState.Current.Value.Phase == MazeRefreshPhase.Preparing))
            return;

        CancelPreview();
        previewRoutine = StartCoroutine(PlayGlitchPreview());
    }

    private IEnumerator PlayGlitchPreview()
    {
        bool wasVisible = shiftingOverlay != null && shiftingOverlay.activeSelf;
        ShowOverlay();
        glitch?.Begin(mapContent != null ? mapContent.Find(MapInstanceName) as RectTransform : null);
        yield return new WaitForSecondsRealtime(Mathf.Max(0.35f, minimumOverlaySeconds - NavigatorMapGlitch.RevealSeconds));
        glitch?.Reveal();
        yield return new WaitForSecondsRealtime(NavigatorMapGlitch.RevealSeconds);
        glitch?.Stop();
        if (!wasVisible)
            HideOverlay();
        previewRoutine = null;
    }

    private void CancelPreview()
    {
        if (previewRoutine == null)
            return;

        StopCoroutine(previewRoutine);
        previewRoutine = null;
        glitch?.Stop();
    }
    #endif

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.pivot = new Vector2(0.5f, 0.5f);
    }
}

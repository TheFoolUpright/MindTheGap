using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MazeRefresh), typeof(ExplorerCaptureTarget))]
public sealed class ExplorerTransitionPresentation : MonoBehaviour
{
    [SerializeField] private Shader transitionShader;

    [Header("Warning Tint")]
    [SerializeField] private Color[] warningTints =
    {
        new Color(1f, 0.53f, 0.26f),
        new Color(0.82f, 0.35f, 0.89f),
        new Color(0.33f, 0.66f, 1f)
    };

    [Tooltip("Maximum warning opacity at the edges. The selected tint's alpha also scales it.")]
    [SerializeField, Range(0f, 0.9f)] private float tintIntensity = 0.75f;
    [Tooltip("Radius where the tint starts getting stronger. 0 is the eye centre and 1 is the midpoint of a screen edge.")]
    [SerializeField, Range(0f, 1.4f)] private float tintInnerRadius = 0.2f;
    [Tooltip("Radius where the tint reaches full strength. Keep this above the inner radius.")]
    [SerializeField, Range(0.01f, 1.42f)] private float tintOuterRadius = 0.9f;

    [Header("Warning Wisps")]
    [SerializeField, Range(0f, 1f)] private float wispIntensity = 0.52f;
    [Tooltip("Wave speed in cycles per second at the start of the warning.")]
    [SerializeField, Min(0f)] private float wispStartSpeed = 0.2f;
    [Tooltip("Wave speed in cycles per second just before the refresh.")]
    [SerializeField, Min(0f)] private float wispEndSpeed = 1.15f;

    [Header("Transition Curl")]
    [Tooltip("Maximum local ripple displacement as a fraction of the view.")]
    [SerializeField, Range(0f, 0.12f)] private float curlStrength = 0.085f;

    [Header("Enemy Capture")]
    [SerializeField] private Color captureFadeColor = new Color32(157, 35, 64, 255);

    #if UNITY_EDITOR
    [Header("Play Mode Preview")]
    [Tooltip("Preview any point in the warning and transition on the Explorer camera.")]
    [SerializeField] private bool scrubPreview;
    [SerializeField, Range(0f, 1f)] private float previewProgress;
    #endif

    internal const float TransitionSeconds = 2f;
    private const float SnapshotHoldSeconds = 0.25f;
    private const float ColorFadeSeconds = 0.5f;
    internal const float WarningFraction = 0.15f;
    private const float RevealSeconds = 0.4f;
    private static readonly int AmountsId = Shader.PropertyToID("_Amounts");
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int TintShapeId = Shader.PropertyToID("_TintShape");
    private static readonly int WispsId = Shader.PropertyToID("_Wisps");
    private static readonly int CurlStrengthId = Shader.PropertyToID("_CurlStrength");
    private static readonly int FadeColorId = Shader.PropertyToID("_FadeColor");

    internal static ExplorerTransitionPresentation Active { get; private set; }
    internal bool IsAvailable => isActiveAndEnabled && material != null && target.ViewCamera != null;
    internal bool UsesSnapshot { get; private set; }
    internal int SnapshotVersion { get; private set; }

    private MazeRefresh maze;
    private ExpeditionController expedition;
    private ExplorerCaptureTarget target;
    private Material material;
    private Vector3 amounts;
    private Color fadeColor = Color.white;
    private float wispPhase;
    private bool tintSelected;
    private bool coveringMaze;
    private bool revealingCapture;
    private float revealStartedAt = -1f;
    #if UNITY_EDITOR
    private float previewStartedAt = -1f;
    private float previewDuration;
    private bool previewCapture;
    private bool wasPreviewing;
    #endif

    private void Awake()
    {
        maze = GetComponent<MazeRefresh>();
        expedition = GetComponent<ExpeditionController>();
        target = GetComponent<ExplorerCaptureTarget>();
        if (transitionShader != null && transitionShader.isSupported)
            material = new Material(transitionShader) { hideFlags = HideFlags.HideAndDontSave };
    }

    private void OnEnable() => Active = this;

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
        #if UNITY_EDITOR
        previewStartedAt = -1f;
        wasPreviewing = false;
        #endif
        Clear();
    }

    private void OnDestroy()
    {
        if (material != null)
            Destroy(material);
    }

    private void LateUpdate()
    {
        if (!IsAvailable)
            return;

        #if UNITY_EDITOR
        if (!target.IsCapturePending && !coveringMaze && revealStartedAt < 0f && UpdatePreview())
            return;
        #endif

        if (!expedition.IsOnExpedition && !revealingCapture)
        {
            Clear();
            return;
        }

        if (target.IsCapturePending)
            return;

        if (revealStartedAt >= 0f)
        {
            float t = Mathf.Clamp01((Time.unscaledTime - revealStartedAt) / RevealSeconds);
            amounts = new Vector3(0f, 0f, 1f - Mathf.SmoothStep(0f, 1f, t));
            if (t >= 1f)
            {
                revealStartedAt = -1f;
                revealingCapture = false;
            }
            return;
        }

        if (coveringMaze)
            return;

        float warningSeconds = maze.RefreshInterval * WarningFraction;
        float remaining = maze.SecondsRemaining;
        if (!maze.isActiveAndEnabled || maze.TimerPaused || maze.IsRefreshing ||
            maze.CurrentRoot == null || warningSeconds <= 0f || remaining >= warningSeconds)
        {
            Clear();
            return;
        }

        if (!tintSelected)
        {
            Color tint = warningTints != null && warningTints.Length > 0
                ? warningTints[Random.Range(0, warningTints.Length)]
                : Color.clear;
            material.SetColor(TintId, tint);
            tintSelected = true;
        }

        ShowWarning(remaining, warningSeconds);
    }

    #if UNITY_EDITOR
    [ContextMenu("Preview Final Transition in Play Mode")]
    private void PreviewFinalTransition() => StartPreview(fullWarning: false);

    [ContextMenu("Preview Full Warning in Play Mode")]
    private void PreviewFullWarning() => StartPreview(fullWarning: true);

    [ContextMenu("Preview Enemy Capture in Play Mode")]
    private void PreviewCapture() => StartPreview(fullWarning: false, capture: true);

    private float PreviewWarningSeconds => Mathf.Max(0.01f, maze.RefreshInterval * WarningFraction);

    private void StartPreview(bool fullWarning, bool capture = false)
    {
        if (!Application.isPlaying || !IsAvailable)
            return;

        scrubPreview = false;
        UsesSnapshot = false;
        previewCapture = capture;
        previewDuration = capture ? TransitionSeconds
            : fullWarning ? PreviewWarningSeconds : Mathf.Min(TransitionSeconds, PreviewWarningSeconds);
        previewStartedAt = Time.unscaledTime;
    }

    private bool UpdatePreview()
    {
        float warningSeconds = PreviewWarningSeconds;
        if (scrubPreview || previewStartedAt >= 0f)
        {
            if (!wasPreviewing)
            {
                UsesSnapshot = false;
                wasPreviewing = true;
            }

            material.SetColor(TintId, warningTints != null && warningTints.Length > 0
                ? warningTints[0]
                : Color.clear);
            float remaining = scrubPreview
                ? Mathf.Lerp(warningSeconds, -RevealSeconds, previewProgress)
                : previewDuration - (Time.unscaledTime - previewStartedAt);
            bool capture = previewCapture && !scrubPreview;
            fadeColor = capture ? captureFadeColor : Color.white;
            if (remaining >= 0f && capture)
                SetCaptureProgress(1f - remaining / TransitionSeconds);
            else if (remaining >= 0f)
                ShowWarning(remaining, warningSeconds);
            else if (remaining >= -RevealSeconds)
                SetFrame(0f, 0f, Mathf.SmoothStep(0f, 1f, 1f + remaining / RevealSeconds), false);
            else
                previewStartedAt = -1f;

            if (scrubPreview || previewStartedAt >= 0f)
                return true;
        }

        if (wasPreviewing)
        {
            wasPreviewing = false;
            Clear();
        }
        return false;
    }
    #endif

    private void ShowWarning(float remaining, float warningSeconds)
    {
        fadeColor = Color.white;
        float warningProgress = 1f - Mathf.Clamp01(remaining / warningSeconds);
        float warning = warningProgress * (2f - warningProgress);
        float elapsed = warningProgress * warningSeconds;
        // Integrate the speed ramp so the waves accelerate smoothly and can be scrubbed.
        float averageSpeed = Mathf.Lerp(wispStartSpeed, wispEndSpeed, warningProgress * 0.5f);
        wispPhase = (2f * Mathf.PI) * elapsed * averageSpeed;
        float transitionDuration = Mathf.Min(TransitionSeconds, warningSeconds);
        if (remaining > transitionDuration)
            SetFrame(warning, 0f, 0f, false);
        else
            SetTransition(warning, 1f - remaining / transitionDuration);
    }

    internal void CoverMazeSwap()
    {
        if (!IsAvailable || !expedition.IsOnExpedition)
            return;

        coveringMaze = true;
        fadeColor = Color.white;
        SetFrame(0f, 0f, 1f, false);
    }

    internal void RevealMazeSwap()
    {
        if (coveringMaze && expedition.IsOnExpedition)
            StartReveal(afterCapture: false);
        coveringMaze = false;
    }

    internal void SetCaptureProgress(float progress) => SetTransition(0f, progress);

    internal void BeginCaptureTransition()
    {
        UsesSnapshot = false;
        fadeColor = captureFadeColor;
    }

    internal void RevealAfterCapture() => StartReveal(afterCapture: true);

    private void StartReveal(bool afterCapture)
    {
        tintSelected = false;
        revealingCapture = afterCapture;
        fadeColor = afterCapture ? captureFadeColor : Color.white;
        revealStartedAt = Time.unscaledTime;
        SetFrame(0f, 0f, 1f, false);
    }

    internal void Clear()
    {
        coveringMaze = false;
        revealingCapture = false;
        tintSelected = false;
        revealStartedAt = -1f;
        UsesSnapshot = false;
        fadeColor = Color.white;
        amounts = Vector3.zero;
    }

    internal Material MaterialFor(Camera camera)
    {
        if ((!UsesSnapshot && amounts == Vector3.zero) || !IsAvailable || camera != target.ViewCamera)
            return null;

        material.SetVector(AmountsId, amounts);
        float outerRadius = Mathf.Max(tintInnerRadius + 0.01f, tintOuterRadius);
        material.SetVector(TintShapeId, new Vector4(
            tintIntensity, tintInnerRadius * tintInnerRadius, outerRadius * outerRadius, 0f));
        material.SetVector(WispsId, new Vector4(wispIntensity, wispPhase, 0f, 0f));
        material.SetFloat(CurlStrengthId, curlStrength);
        material.SetColor(FadeColorId, fadeColor);
        return material;
    }

    private void SetTransition(float warning, float progress)
    {
        float elapsed = progress * TransitionSeconds;
        float morph = Mathf.InverseLerp(SnapshotHoldSeconds, TransitionSeconds, elapsed);
        float fade = Mathf.InverseLerp(TransitionSeconds - ColorFadeSeconds, TransitionSeconds, elapsed);
        SetFrame(warning, morph, fade * fade, fade < 1f);
    }

    private void SetFrame(float warning, float morph, float fade, bool useSnapshot)
    {
        if (useSnapshot && !UsesSnapshot)
            SnapshotVersion++;
        UsesSnapshot = useSnapshot;
        amounts = new Vector3(warning, morph, fade);
    }
}

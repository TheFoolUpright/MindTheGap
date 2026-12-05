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

    [Header("Final-Second Fisheye")]
    [Tooltip("How much the maze bends during the final second of a timed refresh.")]
    [SerializeField, Range(0f, 0.5f)] private float fisheyeIntensity = 0.22f;
    [Tooltip("Radius where the bend reaches full strength. Smaller values bring the bend closer to the centre.")]
    [SerializeField, Range(0.05f, 1.42f)] private float fisheyeRadius = 0.95f;

    internal const float TransitionSeconds = 1f;
    private const float WarningFraction = 0.15f;
    private const float RevealSeconds = 0.4f;
    private static readonly int AmountsId = Shader.PropertyToID("_Amounts");
    private static readonly int TintId = Shader.PropertyToID("_Tint");
    private static readonly int TintShapeId = Shader.PropertyToID("_TintShape");
    private static readonly int FisheyeShapeId = Shader.PropertyToID("_FisheyeShape");

    internal static ExplorerTransitionPresentation Active { get; private set; }
    internal bool IsAvailable => isActiveAndEnabled && material != null && target.ViewCamera != null;
    internal bool IsDistortingView => amounts.y > 0f && amounts.z < 1f;

    private MazeRefresh maze;
    private ExpeditionController expedition;
    private ExplorerCaptureTarget target;
    private Material material;
    private Vector3 amounts;
    private bool tintSelected;
    private bool coveringMaze;
    private bool revealingCapture;
    private float revealStartedAt = -1f;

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

        float warningProgress = 1f - Mathf.Clamp01(remaining / warningSeconds);
        float warning = warningProgress * (2f - warningProgress);
        float transition = 1f - Mathf.Clamp01(remaining / Mathf.Min(TransitionSeconds, warningSeconds));
        SetProgress(warning, transition);
    }

    internal void CoverMazeSwap()
    {
        if (!IsAvailable || !expedition.IsOnExpedition)
            return;

        coveringMaze = true;
        amounts = new Vector3(0f, 0f, 1f);
    }

    internal void RevealMazeSwap()
    {
        if (coveringMaze && expedition.IsOnExpedition)
            StartReveal(afterCapture: false);
        coveringMaze = false;
    }

    internal void SetCaptureProgress(float progress) => SetProgress(0f, progress);

    internal void RevealAfterCapture() => StartReveal(afterCapture: true);

    private void StartReveal(bool afterCapture)
    {
        tintSelected = false;
        revealingCapture = afterCapture;
        revealStartedAt = Time.unscaledTime;
        amounts = new Vector3(0f, 0f, 1f);
    }

    internal void Clear()
    {
        coveringMaze = false;
        revealingCapture = false;
        tintSelected = false;
        revealStartedAt = -1f;
        amounts = Vector3.zero;
    }

    internal Material MaterialFor(Camera camera)
    {
        if (amounts == Vector3.zero || !IsAvailable || camera != target.ViewCamera)
            return null;

        material.SetVector(AmountsId, amounts);
        float outerRadius = Mathf.Max(tintInnerRadius + 0.01f, tintOuterRadius);
        material.SetVector(TintShapeId, new Vector4(
            tintIntensity, tintInnerRadius * tintInnerRadius, outerRadius * outerRadius, 0f));
        material.SetVector(FisheyeShapeId, new Vector4(
            fisheyeIntensity, fisheyeRadius * fisheyeRadius, 0f, 0f));
        return material;
    }

    private void SetProgress(float warning, float progress)
    {
        float spin = Mathf.SmoothStep(0f, 1f, progress);
        float white = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.55f, 1f, progress));
        amounts = new Vector3(warning, spin, white);
    }
}

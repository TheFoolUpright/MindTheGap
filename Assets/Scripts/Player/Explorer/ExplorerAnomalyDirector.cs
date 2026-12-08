using UnityEngine;

internal enum MazeAnomalyTier
{
    Low,
    Medium,
    High
}

[DisallowMultipleComponent]
[RequireComponent(typeof(MazeRefresh), typeof(ExpeditionController), typeof(ExplorerCaptureTarget))]
public sealed class ExplorerAnomalyDirector : MonoBehaviour
{
    internal static ExplorerAnomalyDirector Active { get; private set; }
    internal Camera ViewCamera => captureTarget.ViewCamera;
    internal int MazeGeneration => maze.CurrentGeneration;

    internal float EffectWeight
    {
        get
        {
            if (!isActiveAndEnabled || !expedition.IsOnExpedition || captureTarget.IsCapturePending ||
                !maze.isActiveAndEnabled || maze.TimerPaused || maze.IsRefreshing ||
                maze.CurrentRoot == null || maze.RefreshInterval <= 0f)
                return 0f;

            float warningSeconds = maze.RefreshInterval * ExplorerTransitionPresentation.WarningFraction;
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(maze.SecondsRemaining / warningSeconds));
        }
    }

    private MazeRefresh maze;
    private ExpeditionController expedition;
    private ExplorerCaptureTarget captureTarget;

    private void Awake()
    {
        maze = GetComponent<MazeRefresh>();
        expedition = GetComponent<ExpeditionController>();
        captureTarget = GetComponent<ExplorerCaptureTarget>();
    }

    private void OnEnable() => Active = this;

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
    }

    internal bool TryGetTier(out MazeAnomalyTier tier)
    {
        tier = MazeAnomalyTier.Low;
        if (EffectWeight <= 0f || ViewCamera == null || !ViewCamera.isActiveAndEnabled)
            return false;

        tier = TierAtProgress((maze.RefreshInterval - maze.SecondsRemaining) / maze.RefreshInterval);
        return true;
    }

    internal static float EffectiveChance(float normalChance)
    {
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (GameSessionState.Instance is { IsServer: true, ForceAnomaliesForTesting: true })
            return 1f;
        #endif

        return normalChance;
    }

    internal static MazeAnomalyTier TierAtProgress(float progress)
    {
        if (progress >= 2f / 3f)
            return MazeAnomalyTier.High;

        return progress >= 1f / 3f ? MazeAnomalyTier.Medium : MazeAnomalyTier.Low;
    }
}

using UnityEngine;
using UnityEngine.Events;


[RequireComponent(typeof(CutPath))]
public class CuttingProgress : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private CutterTool cutter;

    [Header("Movement Settings")]
    [SerializeField]
    private float directionThreshold = 0.015f;

    [SerializeField]
    private float resumeTolerance = 0.02f;

    // Check continuous contact about every centimetre during a fast frame.
    private const float SweepSpacing = 0.01f;

    [Header("Runtime State - DO NOT EDIT During Play")]
    [SerializeField] private float cutLength;
    [SerializeField] private bool completed;

    [Header("Events")]
    [SerializeField] private UnityEvent onCutCompleted = new UnityEvent(); 

    private CutPath path;
    private bool started;
    private bool tracking;

    // Spacing in metres along the accepted cut, including swept samples.
    private const float SparkSpacing = 0.015f;
    private float nextSparkLength;

    private float startDistance;
    private Pose previousPose;
    private uint previousActivation;
    private CutterTool previousCutter;

    // 0 = not chosen, 1 = forward, -1 = backward.
    private int direction;

    // They allow the UI to read the state of the cut without changing it.
    public bool HasStarted
    {
        get {return started;}
    }

    public float StartDistance
    {
        get {return startDistance;}
    }

    public int Direction
    {
        get {return direction;}
    }
    // End of the UI reading section ------------------

    // Returns the fraction of the path that has been cut, from 0 to 1.
    public float Progress
    {
        get
        {
            if (path == null)
                return 0f;

            float length = path.GetLength();

            if (length <= 0.00001f)
                return 0f;

            return Mathf.Clamp01(cutLength / length);
        }
    }

    public bool IsCompleted {get {return completed;}}

    public CutterTool Cutter => cutter;

    public void SetCutter(CutterTool sceneCutter)
    {
        cutter = sceneCutter;
    }

    private void Awake()
    {
        path = GetComponent<CutPath>();
    }

    private void OnDisable()
    {
        // Keep progress, but require contact with each other to be established again.
        tracking = false;
    }

    private void Update()
    {
        if (completed)
            return;

        if (cutter == null || !cutter.IsUseRequested)
        {
            tracking = false;
            return;
        }

        float cutLengthBeforeUpdate = cutLength;
        Pose current = GetToolPose();
        if (previousCutter != cutter || previousActivation != cutter.ActivationSequence)
            tracking = false;
        previousCutter = cutter;
        previousActivation = cutter.ActivationSequence;

        // Only a continuous stroke can bridge frames. Start or resume at a real pose.
        if (tracking)
        {
            float travel = Vector3.Distance(previousPose.position, current.position);
            if (cutter.BladeContact != null)
            {
                float angle = Quaternion.Angle(previousPose.rotation, current.rotation) * Mathf.Deg2Rad;
                travel += angle * cutter.BladeContact.WorldReach;
            }

            float spacing = Mathf.Clamp(path.EdgeTolerance * 0.5f, 0.001f, SweepSpacing);
            int steps = Mathf.Max(1, Mathf.CeilToInt(travel / spacing));
            for (int i = 1; i < steps && tracking && !completed; i++)
            {
                float t = (float)i / steps;
                Pose sample = new Pose(Vector3.Lerp(previousPose.position, current.position, t),
                    Quaternion.Slerp(previousPose.rotation, current.rotation, t));
                ProcessPose(sample);
            }
        }

        if (!completed)
            ProcessPose(current);
        previousPose = current;

        if (tracking && cutLength > cutLengthBeforeUpdate)
            cutter.ReportCutAdvance();
    }

    private Pose GetToolPose()
    {
        if (cutter.BladeContact != null)
            return cutter.BladeContact.CurrentPose;
        return new Pose(cutter.CuttingTip.position, cutter.CuttingTip.rotation);
    }

    private void ProcessPose(Pose pose)
    {
        if (!path.TryGetToolContact(cutter, pose, out Vector3 contactPoint, out float distance))
        {
            tracking = false;
            return;
        }

        float length = path.GetLength();
        if (length <= 0.00001f)
            return;

        // The first valid contact defines the starting point.
        if (!started)
        {
            started = true;
            tracking = true;

            startDistance = distance;
            return;
        }

        float frontier = startDistance + direction * cutLength;
        float offsetFromFrontier = GetSignedDistance(frontier, distance, length);

        if (!tracking)
        {
            if (!CanResumeFrom(offsetFromFrontier))
                return;

            tracking = true;
            return;
        }

        if (direction == 0)
        {
            // Ignore small hand movements before choosing a direction.
            if (Mathf.Abs(offsetFromFrontier) < directionThreshold)
                return;

            if (offsetFromFrontier > 0f)
                direction = 1;
            else
                direction = -1;
        }

        float advance = offsetFromFrontier * direction;

        if (advance <= 0f)
        {
            // Moving backward never removes or adds progress.
            if (-advance > resumeTolerance)
                tracking = false;

            return;
        }

        cutLength = Mathf.Min(cutLength + advance, length);
        if (cutLength >= nextSparkLength)
        {
            cutter.EmitCutSparks(contactPoint, -path.transform.forward);
            nextSparkLength = cutLength + SparkSpacing;
        }

        if (length - cutLength <= 0.00001f)
        {
            cutLength = length;
            completed = true;
            tracking = false;

            onCutCompleted.Invoke();
        }
    }

    public bool CanHighlightMarker()
    {
        if (!started || completed || cutter == null ||
            !cutter.IsHeldByHand || cutter.CuttingTip == null)
        {
            return false;
        }

        if (!path.TryGetToolContact(cutter, GetToolPose(), out _, out float distance))
            return false;

        float length = path.GetLength();
        float frontier = startDistance + direction * cutLength;
        float offset = GetSignedDistance(frontier, distance, length);

        if (tracking)
            return Mathf.Abs(offset) <= resumeTolerance;

        return CanResumeFrom(offset);
    }

    private bool CanResumeFrom(float offset)
    {
        // Resume near the marker from the already-cut side.
        return Mathf.Abs(offset) <= resumeTolerance &&
               (direction == 0 || offset * direction <= 0f);
    }

    // Returns the shortest signed distance around the closed perimeter.
    private float GetSignedDistance(float from, float to, float length)
    {
        return Mathf.Repeat(to - from + length * 0.5f, length) - length * 0.5f;
    }

    private void OnDrawGizmos()
    {
        if (!started)
            return;

        CutPath currentPath = GetComponent<CutPath>();

        if (currentPath == null)
            return;

        // Show the position where cutting must continue.
        Vector3 frontierPosition = currentPath.GetPointAtDistance(
            startDistance + direction * cutLength
        );

        if (completed)
            Gizmos.color = Color.green;
        else
            Gizmos.color = Color.cyan;

        Gizmos.DrawSphere(frontierPosition, 0.012f);
    }
}
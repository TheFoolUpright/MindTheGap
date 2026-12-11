using UnityEngine;
using UnityEngine.Serialization;

public class CutPath : MonoBehaviour
{
    // The old paths use 0.30 and 0.34 for height, the smaller side of each lid.
    [FormerlySerializedAs("height"), SerializeField]
    private float diameter = 0.30f;
    [SerializeField] private float edgeTolerance = 0.025f;
    [SerializeField] private float depthTolerance = 0.03f;
    [SerializeField] private CutterTool previewCutter;

    public float EdgeTolerance => edgeTolerance;
    public float DepthTolerance => depthTolerance;
    public float Radius
    {
        get
        {
            Vector3 scale = transform.lossyScale;
            return 0.5f * diameter * Mathf.Min(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
        }
    }

    public float GetLength() => 2f * Mathf.PI * Radius;

    public Vector3 GetPointAtDistance(float distance)
    {
        float r = Radius;
        if (r <= 0f)
            return transform.position;
        float angle = distance / r;
        return transform.position + r * (transform.right * Mathf.Cos(angle) + transform.up * Mathf.Sin(angle));
    }

    public bool TryGetToolContact(CutterTool tool, Pose pose, out Vector3 nearest, out float distance)
    {
        if (tool.BladeContact != null)
            return tool.BladeContact.TryContact(this, pose, out nearest, out distance);
        return TryGetContact(pose.position, out nearest, out distance);
    }

    public bool TryGetContact(Vector3 tip, out Vector3 nearest, out float distance)
    {
        Vector3 offset = tip - transform.position;
        float x = Vector3.Dot(offset, transform.right);
        float y = Vector3.Dot(offset, transform.up);
        float r = Radius;
        float angle = Mathf.Repeat(Mathf.Atan2(y, x), 2f * Mathf.PI);
        distance = angle * r;
        nearest = GetPointAtDistance(distance);
        return r > 0f && Mathf.Abs(Mathf.Sqrt(x * x + y * y) - r) <= edgeTolerance &&
            Mathf.Abs(Vector3.Dot(offset, transform.forward)) <= depthTolerance;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.yellow;
        Vector3 from = GetPointAtDistance(0f);
        float length = GetLength();
        for (int i = 1; i <= 64; i++)
        {
            Vector3 to = GetPointAtDistance(length * i / 64f);
            Gizmos.DrawLine(from, to);
            from = to;
        }

        if (previewCutter == null || previewCutter.CuttingTip == null)
            return;
        Pose pose = new Pose(previewCutter.CuttingTip.position, previewCutter.CuttingTip.rotation);
        if (previewCutter.BladeContact != null)
            pose = previewCutter.BladeContact.CurrentPose;
        bool hit = TryGetToolContact(previewCutter, pose, out Vector3 point, out _);
        if (!hit)
            return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawSphere(point, 0.005f);
    }
}

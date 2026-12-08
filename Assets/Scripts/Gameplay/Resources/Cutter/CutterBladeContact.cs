using UnityEngine;

// Local -Y points out through the exposed teeth. Local Z is the blade axle.
[RequireComponent(typeof(MeshCollider))]
[DisallowMultipleComponent]
public class CutterBladeContact : MonoBehaviour
{
    [SerializeField] private Transform bladeFront;
    [SerializeField, Min(0.001f)] private float radius = 0.0264f;
    [SerializeField, Min(0.0001f)] private float thickness = 0.00144f;
    [SerializeField, Range(30f, 180f)] private float exposedArc = 162f;
    [SerializeField, Range(0f, 85f)] private float maxTilt = 65f;

    private const int Segments = 12;
    private const float Epsilon = 0.00001f;
    private readonly Vector3[] outline = new Vector3[Segments + 2];
    private readonly Vector3[] normals = new Vector3[Segments + 4];
    private readonly float[] limits = new float[Segments + 4];
    private Mesh contactMesh;
    private bool geometryDirty = true;

    private void OnValidate()
    {
        geometryDirty = true;
    }

    public Pose CurrentPose => new Pose(transform.position, transform.rotation);

    public float WorldReach
    {
        get
        {
            Vector3 scale = transform.lossyScale;
            return radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y))
                + thickness * 0.5f * Mathf.Abs(scale.z);
        }
    }

    private void Awake()
    {
        RefreshGeometry();
    }

    private void RefreshGeometry()
    {
        if (!geometryDirty && (!Application.isPlaying || contactMesh != null))
            return;
        geometryDirty = false;
        BuildOutline();
        if (!Application.isPlaying)
            return;

        // Both the trigger and the swept seam test use this same convex profile.
        int count = outline.Length;
        var vertices = new Vector3[2 * count];
        var triangles = new int[(4 * count - 4) * 3];
        int index = 0;
        for (int i = 0; i < count; i++)
        {
            vertices[i] = outline[i] - Vector3.forward * (thickness * 0.5f);
            vertices[count + i] = outline[i] + Vector3.forward * (thickness * 0.5f);
            int next = (i + 1) % count;
            triangles[index++] = i;
            triangles[index++] = next;
            triangles[index++] = count + next;
            triangles[index++] = i;
            triangles[index++] = count + next;
            triangles[index++] = count + i;
        }
        for (int i = 1; i < count - 1; i++)
        {
            triangles[index++] = 0;
            triangles[index++] = i + 1;
            triangles[index++] = i;
            triangles[index++] = count;
            triangles[index++] = count + i;
            triangles[index++] = count + i + 1;
        }
        MeshCollider volume = GetComponent<MeshCollider>();
        volume.sharedMesh = null;
        if (contactMesh == null)
            contactMesh = new Mesh { name = "Exposed blade contact" };
        else
            contactMesh.Clear();
        contactMesh.vertices = vertices;
        contactMesh.triangles = triangles;
        contactMesh.RecalculateBounds();
        volume.sharedMesh = contactMesh;
    }

    private void OnDestroy()
    {
        if (contactMesh != null)
            Destroy(contactMesh);
    }

    private void BuildOutline()
    {
        outline[0] = Vector3.zero;
        for (int i = 0; i <= Segments; i++)
        {
            float angle = (-90f - exposedArc * 0.5f + exposedArc * i / Segments) * Mathf.Deg2Rad;
            outline[i + 1] = radius * new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
        }
    }

    // Clip a finite seam segment against the planes of the exposed blade.
    // The returned interval is the part of that side accessible to the blade.
    private bool ClipSide(Vector3 start, Vector3 delta, out float first, out float last)
    {
        first = 0f;
        last = 1f;
        for (int i = 0; i < normals.Length; i++)
        {
            float gap = limits[i] - Vector3.Dot(normals[i], start);
            float slope = Vector3.Dot(normals[i], delta);
            if (Mathf.Abs(slope) < Epsilon)
            {
                if (gap < -Epsilon)
                    return false;
                continue;
            }

            float crossing = gap / slope;
            if (slope > 0f)
                last = Mathf.Min(last, crossing);
            else
                first = Mathf.Max(first, crossing);
            if (first > last)
                return false;
        }
        return true;
    }

    private void SetPlane(int index, Vector3 normal, float extent, Vector3 lidUp,
        float edgeTolerance, float clearance)
    {
        normals[index] = normal;
        float vertical = Vector3.Dot(normal, lidUp);
        float lateral = Mathf.Sqrt(Mathf.Max(0f, 1f - vertical * vertical));
        // A little clearance above the lid and a lateral seam tolerance aid VR aiming.
        limits[index] = extent + edgeTolerance * lateral + clearance * Mathf.Max(0f, -vertical);
    }

    public bool TryContact(CutPath path, Pose pose, out Vector3 nearest, out float distance)
    {
        nearest = path.transform.position;
        distance = 0f;
        Quaternion inverse = Quaternion.Inverse(pose.rotation);
        // Both container prefabs author local +Z into the lid.
        Vector3 inward = path.transform.forward;
        if (Vector3.Dot(pose.rotation * Vector3.down, inward) < Mathf.Cos(maxTilt * Mathf.Deg2Rad))
            return false;

        Vector3 scale = transform.lossyScale;
        float reach = WorldReach;
        float pathRadius = (path.GetCorner(2) - nearest).magnitude;
        float range = pathRadius + reach + path.DepthTolerance + path.EdgeTolerance;
        if ((pose.position - nearest).sqrMagnitude > range * range)
            return false;

        float height = Vector3.Dot(pose.position - nearest, -inward);
        if (height > reach + path.DepthTolerance || height < -reach)
            return false;

        RefreshGeometry();

        Vector3 up = inverse * -inward;
        float halfThickness = thickness * 0.5f * Mathf.Abs(scale.z);
        float highest = 0f;
        float lowest = 0f;
        for (int i = 0; i < outline.Length; i++)
        {
            Vector3 a = Vector3.Scale(outline[i], scale);
            Vector3 b = Vector3.Scale(outline[(i + 1) % outline.Length], scale);
            Vector3 edge = b - a;
            Vector3 normal = new Vector3(edge.y, -edge.x, 0f).normalized;
            SetPlane(i, normal, Vector3.Dot(normal, a), up, path.EdgeTolerance, path.DepthTolerance);
            float elevation = Vector3.Dot(a, up);
            highest = Mathf.Max(highest, elevation);
            lowest = Mathf.Min(lowest, elevation);
        }

        float thicknessHeight = Mathf.Abs(up.z) * halfThickness;
        if (height + highest + thicknessHeight < -Epsilon ||
            height + lowest - thicknessHeight > path.DepthTolerance)
            return false;

        SetPlane(outline.Length, Vector3.forward, halfThickness, up, path.EdgeTolerance, path.DepthTolerance);
        SetPlane(outline.Length + 1, Vector3.back, halfThickness, up, path.EdgeTolerance, path.DepthTolerance);

        Vector3 front = pose.position;
        if (bladeFront != null)
        {
            Vector3 frontOffset = Quaternion.Inverse(transform.rotation) * (bladeFront.position - transform.position);
            front += pose.rotation * frontOffset;
        }

        bool found = false;
        float best = float.PositiveInfinity;
        float bestFront = float.PositiveInfinity;
        float perimeter = 0f;
        Vector3 start = path.GetCorner(0);
        for (int side = 0; side < 4; side++)
        {
            Vector3 end = path.GetCorner((side + 1) % 4);
            Vector3 delta = end - start;
            float length = delta.magnitude;
            if (length > Epsilon && ClipSide(inverse * (start - pose.position), inverse * delta,
                out float first, out float last))
            {
                float projection = Vector3.Dot(pose.position - start, delta) / (length * length);
                float t = Mathf.Clamp(projection, first, last);
                Vector3 point = start + t * delta;
                float score = (point - pose.position).sqrMagnitude;
                float frontT = Mathf.Clamp(Vector3.Dot(front - start, delta) / (length * length), first, last);
                float frontScore = (start + frontT * delta - front).sqrMagnitude;
                // At a corner, use the front teeth to break an otherwise ambiguous tie.
                if (score < best - 0.000001f ||
                    (Mathf.Abs(score - best) <= 0.000001f && frontScore < bestFront))
                {
                    best = score;
                    bestFront = frontScore;
                    nearest = point;
                    distance = perimeter + t * length;
                    found = true;
                }
            }
            perimeter += length;
            start = end;
        }
        return found;
    }

    private void OnDrawGizmosSelected()
    {
        RefreshGeometry();
        Gizmos.color = Color.green;
        Matrix4x4 previous = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        for (int i = 0; i < outline.Length; i++)
            Gizmos.DrawLine(outline[i], outline[(i + 1) % outline.Length]);
        Gizmos.matrix = previous;
        if (bladeFront != null)
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireSphere(bladeFront.position, 0.003f);
        }
    }
}

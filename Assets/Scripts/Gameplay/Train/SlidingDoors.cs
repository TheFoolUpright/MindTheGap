using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

/// <summary>
/// Slides a set of door leaves open and closed by offsetting their local positions.
/// Put one on each door group you want to control together (e.g. "doors", "end_door_front").
/// Use "Find Door Leaves" (component context menu) to auto-detect leaves below it:
/// pairs named "door_x_a" / "door_x_b" slide apart by their own width; a leaf named
/// "door_x_single" slides by its width towards the side its "door_x_track" rail extends to.
/// </summary>
public class SlidingDoors : MonoBehaviour
{
    [Serializable]
    public class Leaf
    {
        public Transform transform;
        [Tooltip("Local-space offset (in the leaf's parent space) applied when fully open.")]
        public Vector3 openOffset;

        [NonSerialized] public Vector3 closedPosition;
    }

    [Header("Leaves")]
    [SerializeField] private List<Leaf> leaves = new();
    [Tooltip("Pairs end in _a/_b and slide apart. A leaf ending in _single slides towards its matching door_<name>_track.")]
    [SerializeField] private string leafNamePattern = @"^door_(.+)_(a|b|single)$";
    [SerializeField] private string trackNamePattern = @"^door_(.+)_track$";
    [SerializeField] private bool addLeafColliders = true;

    [Header("Motion")]
    [SerializeField, Min(0.05f)] private float duration = 1.2f;
    [SerializeField] private AnimationCurve easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private bool startOpen;
    [Tooltip("Seconds to stay open before closing automatically. 0 = never.")]
    [SerializeField, Min(0f)] private float autoCloseDelay;

    [Header("Audio (optional)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip openClip;
    [SerializeField] private AudioClip closeClip;
    [Tooltip("Optional movement sounds shared by both directions.")]
    [SerializeField] private AudioClip[] movementClips;

    private float progress;       // 0 = closed, 1 = open
    private bool targetOpen;
    private float openedAt = -1f;

    /// <summary>Raised when the doors start moving. Argument: true if opening.</summary>
    public event Action<bool> MovementStarted;
    /// <summary>Raised when the doors stop moving. Argument: true if now fully open.</summary>
    public event Action<bool> MovementFinished;

    public bool IsOpen => targetOpen && progress >= 1f;
    public bool IsClosed => !targetOpen && progress <= 0f;
    public bool IsMoving => targetOpen ? progress < 1f : progress > 0f;
    public bool TargetOpen => targetOpen;
    public bool IsLocked { get; private set; }
    /// <summary>The leaves this component moves (read-only).</summary>
    public IReadOnlyList<Leaf> Leaves => leaves;

    private void Reset()
    {
        FindLeaves();
    }

    private void Awake()
    {
        if (leaves.Count == 0)
            FindLeaves();

        foreach (Leaf leaf in leaves)
        {
            if (leaf.transform != null)
                leaf.closedPosition = leaf.transform.localPosition;
        }

        targetOpen = startOpen;
        progress = startOpen ? 1f : 0f;
        ApplyProgress();
    }

    private void Update()
    {
        if (autoCloseDelay > 0f && IsOpen && openedAt >= 0f && Time.time - openedAt >= autoCloseDelay)
            Close();

        if (!IsMoving)
            return;

        float step = Time.deltaTime / duration;
        progress = Mathf.Clamp01(progress + (targetOpen ? step : -step));
        ApplyProgress();

        if (!IsMoving)
        {
            if (targetOpen)
                openedAt = Time.time;
            MovementFinished?.Invoke(targetOpen);
        }
    }

    public void Open() => SetOpen(true);
    public void Close() => SetOpen(false);
    public void Toggle() => SetOpen(!targetOpen);

    public void SetLocked(bool locked)
    {
        IsLocked = locked;
        if (locked)
            Close();
    }

    public void SetOpen(bool open)
    {
        if ((open && IsLocked) || open == targetOpen)
            return;

        targetOpen = open;
        openedAt = -1f;

        if (audioSource != null)
        {
            AudioClip clip = open ? openClip : closeClip;
            if (movementClips != null && movementClips.Length > 0)
                clip = movementClips[UnityEngine.Random.Range(0, movementClips.Length)] ?? clip;
            if (clip != null)
            {
                audioSource.Stop();
                audioSource.PlayOneShot(clip);
            }
        }

        MovementStarted?.Invoke(open);
    }

    private void ApplyProgress()
    {
        float t = easing.Evaluate(progress);
        foreach (Leaf leaf in leaves)
        {
            if (leaf.transform != null)
                leaf.transform.localPosition = leaf.closedPosition + leaf.openOffset * t;
        }
    }

    /// <summary>
    /// Finds child transforms matching <see cref="leafNamePattern"/>, pairs them by the
    /// first capture group, and sets each leaf to slide away from its partner by its width.
    /// Call while the doors are closed.
    /// </summary>
    [ContextMenu("Find Door Leaves")]
    public void FindLeaves()
    {
        var regex = new Regex(leafNamePattern, RegexOptions.IgnoreCase);
        var trackRegex = new Regex(trackNamePattern, RegexOptions.IgnoreCase);
        var pairs = new Dictionary<string, List<Transform>>();
        var singles = new Dictionary<string, Transform>();
        var tracks = new Dictionary<string, Transform>();

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            Match trackMatch = trackRegex.Match(t.name);
            if (trackMatch.Success)
            {
                tracks[trackMatch.Groups[1].Value] = t;
                continue;
            }

            Match match = regex.Match(t.name);
            if (!match.Success)
                continue;

            string key = match.Groups[1].Value;
            if (match.Groups[2].Value.Equals("single", StringComparison.OrdinalIgnoreCase))
            {
                singles[key] = t;
                continue;
            }

            if (!pairs.TryGetValue(key, out List<Transform> list))
                pairs[key] = list = new List<Transform>();
            list.Add(t);
        }

        leaves.Clear();

        foreach (KeyValuePair<string, Transform> single in singles)
        {
            Transform leaf = single.Value;
            if (!tracks.TryGetValue(single.Key, out Transform track))
            {
                Debug.LogWarning($"SlidingDoors: single door '{single.Key}' has no 'door_{single.Key}_track' to show which way it slides. Skipped.", this);
                continue;
            }

            if (!TryGetBoundsInSpace(leaf, leaf.parent, out Bounds leafBounds) ||
                !TryGetBoundsInSpace(track, leaf.parent, out Bounds trackBounds))
            {
                Debug.LogWarning($"SlidingDoors: single door '{single.Key}' has no meshes to measure. Skipped.", this);
                continue;
            }

            leaves.Add(MakeSingleLeaf(leaf, leafBounds, trackBounds));
            if (addLeafColliders)
                EnsureCollider(leaf);
        }

        foreach (KeyValuePair<string, List<Transform>> pair in pairs)
        {
            if (pair.Value.Count != 2)
            {
                Debug.LogWarning($"SlidingDoors: doorway '{pair.Key}' has {pair.Value.Count} leaves, expected 2. Skipped.", this);
                continue;
            }

            Transform a = pair.Value[0];
            Transform b = pair.Value[1];
            if (!TryGetBoundsInSpace(a, a.parent, out Bounds boundsA) ||
                !TryGetBoundsInSpace(b, b.parent, out Bounds boundsB))
            {
                Debug.LogWarning($"SlidingDoors: doorway '{pair.Key}' has no meshes to measure. Skipped.", this);
                continue;
            }

            Vector3 boundsBCenterInA = a.parent.InverseTransformPoint(b.parent.TransformPoint(boundsB.center));
            Vector3 boundsACenterInB = b.parent.InverseTransformPoint(a.parent.TransformPoint(boundsA.center));

            leaves.Add(MakeLeaf(a, boundsA, boundsBCenterInA));
            leaves.Add(MakeLeaf(b, boundsB, boundsACenterInB));

            if (addLeafColliders)
            {
                EnsureCollider(a);
                EnsureCollider(b);
            }
        }

        Debug.Log($"SlidingDoors: found {leaves.Count} door leaves.", this);
    }

    private static Leaf MakeLeaf(Transform leaf, Bounds bounds, Vector3 partnerCenter)
    {
        Vector3 away = bounds.center - partnerCenter;
        // Slide along the dominant axis only, so leaves stay in their track.
        Vector3 dir = DominantAxis(away);
        float width = Mathf.Abs(Vector3.Dot(bounds.size, dir));
        return new Leaf { transform = leaf, openOffset = dir * width };
    }

    /// <summary>
    /// A single leaf slides along its width axis (not its thickness, not vertical),
    /// towards the side its track extends to, by its own width.
    /// </summary>
    private static Leaf MakeSingleLeaf(Transform leaf, Bounds leafBounds, Bounds trackBounds)
    {
        Vector3 up = leaf.parent != null ? leaf.parent.InverseTransformDirection(Vector3.up) : Vector3.up;
        Vector3[] axes = { Vector3.right, Vector3.up, Vector3.forward };

        int vertical = 0, thickness = 0;
        for (int i = 1; i < 3; i++)
        {
            if (Mathf.Abs(Vector3.Dot(axes[i], up)) > Mathf.Abs(Vector3.Dot(axes[vertical], up))) vertical = i;
            if (leafBounds.size[i] < leafBounds.size[thickness]) thickness = i;
        }

        int slide = 3 - vertical - thickness;
        if (slide < 0 || slide > 2 || vertical == thickness)
            slide = vertical == 0 ? 2 : 0;

        float delta = trackBounds.center[slide] - leafBounds.center[slide];
        Vector3 dir = axes[slide] * Mathf.Sign(delta);
        float width = leafBounds.size[slide];
        return new Leaf { transform = leaf, openOffset = dir * width };
    }

    private static Vector3 DominantAxis(Vector3 v)
    {
        Vector3 abs = new(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
        if (abs.x >= abs.y && abs.x >= abs.z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
        if (abs.y >= abs.z) return new Vector3(0f, Mathf.Sign(v.y), 0f);
        return new Vector3(0f, 0f, Mathf.Sign(v.z));
    }

    private static bool TryGetBoundsInSpace(Transform root, Transform space, out Bounds bounds)
    {
        bounds = default;
        bool any = false;

        foreach (MeshFilter mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null)
                continue;

            Bounds mb = mf.sharedMesh.bounds;
            Vector3 min = mb.min, max = mb.max;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = new(
                    (i & 1) == 0 ? min.x : max.x,
                    (i & 2) == 0 ? min.y : max.y,
                    (i & 4) == 0 ? min.z : max.z);
                Vector3 world = mf.transform.TransformPoint(corner);
                Vector3 local = space != null ? space.InverseTransformPoint(world) : world;

                if (!any)
                {
                    bounds = new Bounds(local, Vector3.zero);
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(local);
                }
            }
        }

        return any;
    }

    private static void EnsureCollider(Transform leaf)
    {
        if (!TryGetBoundsInSpace(leaf, leaf, out Bounds local))
            return;

        if (!leaf.TryGetComponent(out BoxCollider box))
            box = leaf.gameObject.AddComponent<BoxCollider>();

        box.center = local.center;
        box.size = local.size;
    }
}

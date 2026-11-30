using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

public class FurnaceDoorInteraction : XRSimpleInteractable
{
    [SerializeField] private Transform furnaceModel;
    [SerializeField, Range(1f, 175f)] private float openAngle = 110f;
    [SerializeField, Min(0f)] private float grabStrength = 100f;
    [SerializeField, Min(0f)] private float grabDamping = 18f;

    [Header("Closing latch")]
    [SerializeField, Range(0.5f, 30f)] private float assistedClosingRange = 12f;
    [SerializeField, Range(0.1f, 10f)] private float closedTolerance = 3f;
    [SerializeField, Min(0f)] private float latchStrength = 900f;
    [SerializeField, Min(0f)] private float latchDamping = 60f;
    [SerializeField] private AudioSource latchAudio;
    [SerializeField] private AudioClip latchClip;
    [SerializeField, Range(0f, 1f)] private float latchHapticAmplitude = 0.2f;

    private Rigidbody doorBody;
    private HingeJoint hinge;
    private Transform hand;
    private BoxCollider handleCollider;
    private Vector3 grabOffset;
    private Vector3 closedHandleDirection;
    private Vector3 localHandleDirection;
    private Vector3 openingCenter;
    private Vector3 outwardDirection;
    private HapticImpulsePlayer lastHandHaptics;
    private bool latchEngaged = true;
    private bool closingRequested;

    public Vector3 OutwardDirection => transform.TransformDirection(outwardDirection);
    public Vector3 OpeningCenter => transform.TransformPoint(openingCenter);
    public bool IsHeld => hand != null;
    public float OpeningAngle => doorBody != null ? Mathf.Abs(SignedOpeningAngle) : 0f;
    public bool IsClosed => isActiveAndEnabled && doorBody != null && OpeningAngle <= closedTolerance;
    public bool IsWithinAssistedClosingRange => isActiveAndEnabled && doorBody != null &&
        OpeningAngle <= assistedClosingRange;
    public bool IsSeated => IsClosed && OpeningAngle <= Mathf.Min(closedTolerance, 0.75f) &&
        Mathf.Abs(Vector3.Dot(doorBody.angularVelocity, HingeAxis)) <= 0.12f;

    private Vector3 HingeAxis => doorBody.rotation * hinge.axis;
    private float SignedOpeningAngle => Vector3.SignedAngle(
        transform.TransformDirection(closedHandleDirection),
        doorBody.rotation * localHandleDirection, HingeAxis);

    public bool RequestAssistedClosure()
    {
        if (!IsWithinAssistedClosingRange)
            return false;

        closingRequested = true;
        return true;
    }

    protected override void Awake()
    {
        // The imported model's Door groups the panel and the handle.
        var assembly = furnaceModel != null ? furnaceModel.Find("Furnace") : null;
        var door = assembly != null ? assembly.Find("Door") : null;
        var panel = door != null ? door.Find("FurnaceDoor") : null;
        var handle = door != null ? door.Find("FunaceHandle") : null;
        var body = assembly != null ? assembly.Find("FurnaceContainer") : null;
        if (panel == null || handle == null || body == null ||
            !panel.TryGetComponent(out MeshFilter panelMesh) ||
            !handle.TryGetComponent(out MeshFilter handleMesh) ||
            !body.TryGetComponent(out MeshFilter bodyMesh))
        {
            Debug.LogError("The furnace door, handle, or body mesh is missing.", this);
            base.Awake();
            enabled = false;
            return;
        }

        var panelBounds = panelMesh.sharedMesh.bounds;
        Vector3 panelCenter = panel.TransformPoint(panelBounds.center);
        Vector3 panelNormal = panel.right;
        Vector3 bodyCenter = body.TransformPoint(bodyMesh.sharedMesh.bounds.center);
        Vector3 outward = Vector3.Dot(panelNormal, panelCenter - bodyCenter) >= 0f
            ? panelNormal
            : -panelNormal;
        openingCenter = transform.InverseTransformPoint(panelCenter);
        outwardDirection = transform.InverseTransformDirection(outward);
        Vector3 up = panel.up;
        Vector3 left = Vector3.Cross(up, outward);
        var hingePoint = panelBounds.center;
        hingePoint.z = Vector3.Dot(panel.forward, left) >= 0f ? panelBounds.max.z : panelBounds.min.z;
        Vector3 anchor = panel.TransformPoint(hingePoint);

        if (!panel.TryGetComponent(out BoxCollider panelCollider))
        {
            panelCollider = panel.gameObject.AddComponent<BoxCollider>();
            panelCollider.center = panelBounds.center;
            panelCollider.size = panelBounds.size;
        }

        foreach (var wall in BuildContainerWalls(body, bodyMesh.sharedMesh, outward))
            Physics.IgnoreCollision(wall, panelCollider);

        var handleBounds = handleMesh.sharedMesh.bounds;
        handleCollider = handle.GetComponent<BoxCollider>();
        if (handleCollider == null)
            handleCollider = handle.gameObject.AddComponent<BoxCollider>();
        handleCollider.center = handleBounds.center;
        handleCollider.size = handleBounds.size;
        handleCollider.isTrigger = true;
        colliders.Add(handleCollider);

        doorBody = door.gameObject.AddComponent<Rigidbody>();
        doorBody.useGravity = false;
        doorBody.angularDamping = 2f;
        doorBody.interpolation = RigidbodyInterpolation.Interpolate;
        doorBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        hinge = door.gameObject.AddComponent<HingeJoint>();
        hinge.anchor = door.InverseTransformPoint(anchor);
        hinge.axis = door.InverseTransformDirection(up);
        hinge.autoConfigureConnectedAnchor = false;
        hinge.connectedAnchor = anchor;
        hinge.limits = new JointLimits { min = 0f, max = openAngle };
        hinge.useLimits = true;

        Vector3 handleCenter = handle.TransformPoint(handleBounds.center);
        closedHandleDirection = Vector3.ProjectOnPlane(handleCenter - anchor, up).normalized;
        localHandleDirection = Quaternion.Inverse(doorBody.rotation) * closedHandleDirection;
        closedHandleDirection = transform.InverseTransformDirection(closedHandleDirection);
        base.Awake();
    }

    // A single box or convex collider fills the hollow container and keeps resources out of the
    // deposit zone, so the shell is built from boxes around the cavity, leaving the door side open.
    private static System.Collections.Generic.List<BoxCollider> BuildContainerWalls(
        Transform body, Mesh mesh, Vector3 worldOutward)
    {
        var walls = new System.Collections.Generic.List<BoxCollider>();
        foreach (var existing in body.GetComponents<Collider>())
            existing.enabled = false;

        if (!mesh.isReadable)
        {
            Debug.LogError("Enable Read/Write on the furnace model so the container colliders can be built.", body);
            return walls;
        }

        Vector3 localOut = body.InverseTransformDirection(worldOutward);
        int o = Mathf.Abs(localOut.x) >= Mathf.Abs(localOut.y)
            ? (Mathf.Abs(localOut.x) >= Mathf.Abs(localOut.z) ? 0 : 2)
            : (Mathf.Abs(localOut.y) >= Mathf.Abs(localOut.z) ? 1 : 2);
        float sign = localOut[o] >= 0f ? 1f : -1f;
        Bounds outer = mesh.bounds;
        Vector3[] vertices = mesh.vertices;

        // The cavity's back wall is the vertex plane just in front of the outer back face.
        const float epsilon = 0.0001f;
        float backDepth = float.MaxValue;
        float innerDepth = float.MaxValue;
        foreach (var v in vertices)
            backDepth = Mathf.Min(backDepth, v[o] * sign);
        foreach (var v in vertices)
        {
            float depth = v[o] * sign;
            if (depth > backDepth + epsilon)
                innerDepth = Mathf.Min(innerDepth, depth);
        }

        var cavityMin = Vector3.one * float.MaxValue;
        var cavityMax = Vector3.one * float.MinValue;
        int corners = 0;
        foreach (var v in vertices)
        {
            if (Mathf.Abs(v[o] * sign - innerDepth) > epsilon)
                continue;
            cavityMin = Vector3.Min(cavityMin, v);
            cavityMax = Vector3.Max(cavityMax, v);
            corners++;
        }

        if (corners < 4 || innerDepth == float.MaxValue)
        {
            Debug.LogError("Could not find the furnace container's cavity.", body);
            return walls;
        }

        // The cavity runs from its back wall out through the open front.
        float front = sign > 0f ? outer.max[o] : outer.min[o];
        cavityMin[o] = Mathf.Min(innerDepth * sign, front);
        cavityMax[o] = Mathf.Max(innerDepth * sign, front);

        for (int axis = 0; axis < 3; axis++)
        {
            AddWall(body, walls, outer, axis, outer.min[axis], cavityMin[axis], o, sign);
            AddWall(body, walls, outer, axis, cavityMax[axis], outer.max[axis], o, sign);
        }
        return walls;
    }

    private static void AddWall(Transform body, System.Collections.Generic.List<BoxCollider> walls,
        Bounds outer, int axis, float from, float to, int openAxis, float openSign)
    {
        if (to - from <= 0.0001f)
            return;

        // Never close off the door side.
        if (axis == openAxis && (openSign > 0f ? from >= outer.max[axis] - 0.0001f : to <= outer.min[axis] + 0.0001f))
            return;

        Vector3 center = outer.center;
        Vector3 size = outer.size;
        center[axis] = (from + to) * 0.5f;
        size[axis] = to - from;

        var wall = body.gameObject.AddComponent<BoxCollider>();
        wall.center = center;
        wall.size = size;
        walls.Add(wall);
    }

    public override bool IsHoverableBy(IXRHoverInteractor interactor)
    {
        return IsNearHand(interactor) && base.IsHoverableBy(interactor);
    }

    public override bool IsSelectableBy(IXRSelectInteractor interactor)
    {
        return (IsSelected(interactor) || IsNearHand(interactor)) &&
            base.IsSelectableBy(interactor);
    }

    private bool IsNearHand(IXRInteractor interactor)
    {
        if (interactor is XRDirectInteractor)
            return true;

        Vector3 handPosition = interactor.transform.position;
        return interactor is NearFarInteractor && handleCollider != null &&
            (handleCollider.ClosestPoint(handPosition) - handPosition).sqrMagnitude <= 0.15f * 0.15f;
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        hand = args.interactorObject.transform;
        Vector3 handleCenter = handleCollider.transform.TransformPoint(handleCollider.center);
        grabOffset = transform.InverseTransformVector(handleCenter - hand.position);
        lastHandHaptics = hand.GetComponentInParent<HapticImpulsePlayer>();
        closingRequested = false;
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        hand = null;
        base.OnSelectExited(args);
    }

    protected override void OnDisable()
    {
        hand = null;
        closingRequested = false;
        lastHandHaptics = null;
        base.OnDisable();
    }

    private void FixedUpdate()
    {
        Vector3 axis = HingeAxis;
        float angle = SignedOpeningAngle;
        float angularSpeed = Vector3.Dot(doorBody.angularVelocity, axis);
        if (Mathf.Abs(angle) > closedTolerance)
            latchEngaged = false;

        if (IsHeld)
        {
            Vector3 target = hand.position + transform.TransformVector(grabOffset);
            Vector3 targetDirection = Vector3.ProjectOnPlane(target - hinge.connectedAnchor, axis);
            if (targetDirection.sqrMagnitude < 0.0001f)
                return;

            Vector3 closedDirection = transform.TransformDirection(closedHandleDirection);
            float targetAngle = Mathf.Clamp(Vector3.SignedAngle(closedDirection, targetDirection, axis), 0f, openAngle);
            ApplyTorque(axis, targetAngle - angle, angularSpeed, grabStrength, grabDamping);
            return;
        }

        if (!IsWithinAssistedClosingRange)
        {
            closingRequested = false;
            return;
        }

        if (IsSeated)
        {
            if (!latchEngaged)
            {
                latchEngaged = true;
                if (latchAudio != null && latchClip != null)
                    latchAudio.PlayOneShot(latchClip);
                else if (latchClip != null)
                    AudioSource.PlayClipAtPoint(latchClip, hinge.connectedAnchor);

                if (lastHandHaptics != null)
                    lastHandHaptics.SendHapticImpulse(latchHapticAmplitude, 0.055f);
                else if (closingRequested)
                    HapticsUtility.SendHapticImpulse(latchHapticAmplitude, 0.055f, HapticsUtility.Controller.Both);
                lastHandHaptics = null;
            }
            closingRequested = false;
        }

        // Leave a stationary joint asleep at the stop and let a grab freely pull it open.
        if (Mathf.Abs(angle) > 0.08f || Mathf.Abs(angularSpeed) > 0.025f)
            ApplyTorque(axis, -angle, angularSpeed, latchStrength, latchDamping);
    }

    private void ApplyTorque(Vector3 axis, float errorDegrees, float speed, float strength, float damping)
    {
        float acceleration = errorDegrees * Mathf.Deg2Rad * strength - speed * damping;
        doorBody.AddTorque(axis * acceleration, ForceMode.Acceleration);
    }
}

using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public class FurnaceDoorInteraction : XRSimpleInteractable
{
    [SerializeField] private Transform furnaceModel;
    [SerializeField, Range(1f, 175f)] private float openAngle = 110f;
    [SerializeField, Min(0f)] private float grabStrength = 100f;
    [SerializeField, Min(0f)] private float grabDamping = 18f;

    private Rigidbody doorBody;
    private HingeJoint hinge;
    private Transform hand;
    private BoxCollider handleCollider;
    private Vector3 grabOffset;
    private Vector3 closedHandleDirection;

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
        Vector3 up = panel.up;
        Vector3 left = Vector3.Cross(up, outward);
        var hingePoint = panelBounds.center;
        hingePoint.z = Vector3.Dot(panel.forward, left) >= 0f ? panelBounds.max.z : panelBounds.min.z;
        Vector3 anchor = panel.TransformPoint(hingePoint);

        if (!panel.TryGetComponent<BoxCollider>(out _))
        {
            var panelCollider = panel.gameObject.AddComponent<BoxCollider>();
            panelCollider.center = panelBounds.center;
            panelCollider.size = panelBounds.size;
        }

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
        closedHandleDirection = transform.InverseTransformDirection(closedHandleDirection);
        base.Awake();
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
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        hand = null;
        base.OnSelectExited(args);
    }

    protected override void OnDisable()
    {
        hand = null;
        base.OnDisable();
    }

    private void FixedUpdate()
    {
        if (hand == null)
            return;

        Vector3 axis = doorBody.rotation * hinge.axis;
        Vector3 target = hand.position + transform.TransformVector(grabOffset);
        Vector3 targetDirection = Vector3.ProjectOnPlane(target - hinge.connectedAnchor, axis);
        if (targetDirection.sqrMagnitude < 0.0001f)
            return;

        Vector3 closedDirection = transform.TransformDirection(closedHandleDirection);
        float targetAngle = Mathf.Clamp(Vector3.SignedAngle(closedDirection, targetDirection, axis), 0f, openAngle);
        Vector3 handleCenter = handleCollider.transform.TransformPoint(handleCollider.center);
        float currentAngle = Vector3.SignedAngle(closedDirection, handleCenter - hinge.connectedAnchor, axis);
        float angularSpeed = Vector3.Dot(doorBody.angularVelocity, axis);
        float acceleration = (targetAngle - currentAngle) * Mathf.Deg2Rad * grabStrength - angularSpeed * grabDamping;
        doorBody.AddTorque(axis * acceleration, ForceMode.Acceleration);
    }
}

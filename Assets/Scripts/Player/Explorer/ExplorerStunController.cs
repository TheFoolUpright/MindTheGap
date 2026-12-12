using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

public sealed class ExplorerStunController : MonoBehaviour
{
    [SerializeField] private XROrigin rig;
    [SerializeField, Min(0f)] private float impactDuration = 0.3f;
    [SerializeField, Min(0f)] private float stunDuration = 2f;
    [SerializeField, Min(0f)] private float recoveryDuration = 0.7f;
    [SerializeField, Min(0f)] private float knockbackDistance = 0.5f;
    [SerializeField] private LayerMask supportingFloorLayers = 1;
    [SerializeField, Range(0f, 1f)] private float darkening = 0.82f;
    [SerializeField] private Behaviour[] additionalControls;

    private readonly List<Behaviour> suspended = new();
    private readonly RaycastHit[] floorHits = new RaycastHit[16];
    private CharacterController character;
    private Image overlay;
    private Vector3 direction;
    private float elapsed;
    private float attemptedDistance;
    private bool canMove;

    public bool IsStunned { get; private set; }
    public float Duration => impactDuration + stunDuration + recoveryDuration;

    public bool TryStun(Vector3 source)
    {
        if (IsStunned || !isActiveAndEnabled || rig == null || !rig.isActiveAndEnabled)
            return false;

        InGamePauseMenu.CloseForExplorerStun();
        IsStunned = true;
        elapsed = 0f;
        attemptedDistance = 0f;
        var origin = rig.Origin.transform;
        var head = rig.Camera;
        Vector3 position = head != null ? head.transform.position : origin.position;
        direction = Vector3.ProjectOnPlane(position - source, Vector3.up).normalized;
        character = rig.Origin.GetComponent<CharacterController>();
        if (character == null)
            character = rig.GetComponent<CharacterController>();
        canMove = character != null && character.enabled && direction != Vector3.zero && knockbackDistance > 0f;

        foreach (var provider in rig.GetComponentsInChildren<LocomotionProvider>(true))
            Suspend(provider);
        foreach (var interactor in rig.GetComponentsInChildren<XRBaseInteractor>(true))
        {
            // Unity unregisters the hand and cancels its selections. Holsters stay registered.
            if (interactor is not XRSocketInteractor)
                Suspend(interactor);
        }
        if (additionalControls != null)
        {
            foreach (var control in additionalControls)
                Suspend(control);
        }

        if (head != null && darkening > 0f && overlay == null)
            CreateOverlay(head);

        return true;
    }

    private void Suspend(Behaviour component)
    {
        if (component == null || component == this || !component.enabled)
            return;

        suspended.Add(component);
        component.enabled = false;
    }

    private void Update()
    {
        if (!IsStunned)
            return;

        if (rig == null || !rig.isActiveAndEnabled)
        {
            RestoreControls();
            return;
        }

        elapsed += Time.unscaledDeltaTime;
        float impactProgress = impactDuration > 0f ? Mathf.Clamp01(elapsed / impactDuration) : 1f;
        float recoveryProgress = Mathf.InverseLerp(impactDuration + stunDuration, Duration, elapsed);
        SetOverlay(darkening * Mathf.Min(1f, impactProgress * 3f) * (1f - recoveryProgress));

        if (canMove)
        {
            // Ease out over the impact and check small steps even on a slow frame.
            float distance = knockbackDistance * (1f - (1f - impactProgress) * (1f - impactProgress));
            while (canMove && attemptedDistance < distance)
            {
                float step = Mathf.Min(0.04f, distance - attemptedDistance);
                canMove = TryMove(step);
                attemptedDistance += step;
            }
        }

        if (elapsed >= Duration)
            RestoreControls();
    }

    private bool TryMove(float distance)
    {
        if (character == null || !character.enabled)
            return false;

        Vector3 motion = direction * distance;
        Transform origin = rig.Origin.transform;
        Vector3 feet = origin.position;
        if (rig.Camera != null)
            feet += Vector3.ProjectOnPlane(rig.Camera.transform.position - feet, Vector3.up);

        float radius = character.radius * Mathf.Max(Mathf.Abs(character.transform.lossyScale.x),
            Mathf.Abs(character.transform.lossyScale.z));
        Vector3 nextFeet = feet + motion;
        Vector3 side = Vector3.Cross(Vector3.up, direction) * (radius * 0.75f);
        if (!HasFloor(nextFeet) || !HasFloor(nextFeet + direction * radius) ||
            !HasFloor(nextFeet + side) || !HasFloor(nextFeet - side))
            return false;

        // Match the rig's room-scale body position during the constrained movement.
        Vector3 center = character.transform.InverseTransformPoint(feet);
        center.y += character.height * 0.5f + character.skinWidth;
        character.center = center;
        float stepOffset = character.stepOffset;
        float minMoveDistance = character.minMoveDistance;
        character.stepOffset = 0f;
        character.minMoveDistance = 0f;
        CollisionFlags hit = character.Move(motion);
        character.stepOffset = stepOffset;
        character.minMoveDistance = minMoveDistance;
        return (hit & (CollisionFlags.Sides | CollisionFlags.Above)) == 0;
    }

    private bool HasFloor(Vector3 feet)
    {
        int count = Physics.RaycastNonAlloc(feet + Vector3.up * 0.12f, Vector3.down, floorHits,
            0.28f, supportingFloorLayers, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = floorHits[i];
            if (!hit.collider.transform.IsChildOf(rig.transform) &&
                Vector3.Angle(hit.normal, Vector3.up) <= character.slopeLimit)
                return true;
        }
        return false;
    }

    private void CreateOverlay(Camera camera)
    {
        var screen = new GameObject("Stun Darkening", typeof(RectTransform), typeof(Canvas), typeof(Image));
        var rect = (RectTransform)screen.transform;
        rect.SetParent(camera.transform, false);
        float distance = camera.nearClipPlane + 0.05f;
        rect.localPosition = Vector3.forward * distance;
        rect.sizeDelta = Vector2.one * Mathf.Max(2f, distance * 8f);
        var canvas = screen.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        canvas.sortingOrder = 100;
        overlay = screen.GetComponent<Image>();
        overlay.raycastTarget = false;
        SetOverlay(0f);
    }

    private void SetOverlay(float alpha)
    {
        if (overlay == null)
            return;

        overlay.color = new Color(0f, 0f, 0f, alpha);
        overlay.enabled = alpha > 0f;
    }

    private void RestoreControls()
    {
        foreach (var component in suspended)
        {
            if (component != null)
                component.enabled = true;
        }
        suspended.Clear();
        SetOverlay(0f);
        IsStunned = false;
    }

    private void OnDisable() => RestoreControls();

    private void OnDestroy()
    {
        if (overlay != null)
            Destroy(overlay.gameObject);
    }
}

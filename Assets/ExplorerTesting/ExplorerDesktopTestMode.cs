using UnityEngine;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
#endif

[DisallowMultipleComponent]
public sealed class ExplorerDesktopTestMode : MonoBehaviour
{
#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [SerializeField, Min(0.1f)] private float moveSpeed = 3f;
    [SerializeField, Min(0.01f)] private float mouseSensitivity = 0.12f;
    [SerializeField, Min(0.1f)] private float eyeHeight = 1.65f;

    private readonly List<Behaviour> suspendedControls = new();

    private XROrigin rig;
    private CharacterController character;
    private Camera view;
    private UniversalAdditionalCameraData viewData;
    private ExplorerCaptureTarget captureTarget;
    private ExplorerStunController stun;

    private Vector3 previousHeadPosition;
    private Quaternion previousHeadRotation;
    private StereoTargetEyeMask previousTargetEye;
    private bool previousAllowXRRendering;
    private CursorLockMode previousCursorLock;
    private bool previousCursorVisible;

    private bool desktopActive;
    private float yaw;
    private float pitch;
    private float verticalSpeed;

    private void Start()
    {
        rig = GetComponentInChildren<XROrigin>();
        if (rig != null && rig.Origin != null)
        {
            view = rig.Camera;
            character = rig.Origin.GetComponent<CharacterController>();
        }

        if (view == null || character == null)
        {
            Debug.LogError(
                "Explorer Desktop Test Mode needs the Player with its XR Origin, Main Camera and CharacterController.",
                this);
            enabled = false;
            return;
        }

        view.TryGetComponent(out viewData);
        captureTarget = FindAnyObjectByType<ExplorerCaptureTarget>();
        stun = FindAnyObjectByType<ExplorerStunController>();
    }

    private void Update()
    {
        if (GameSessionState.Instance?.Phase == GamePhase.Finished)
        {
            if (desktopActive)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            return;
        }

        bool hasFocus = Application.isFocused;
        bool menuOpen = InGamePauseMenu.IsOpen;
        bool blocked = (stun != null && stun.IsStunned) ||
                       (captureTarget != null && captureTarget.IsCapturePending);
        Keyboard keyboard = Keyboard.current;

        if (hasFocus && !menuOpen && !blocked && keyboard != null &&
            keyboard.gKey.wasPressedThisFrame &&
            (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed))
        {
            if (desktopActive)
                StopDesktopMode();
            else
                StartDesktopMode();

            return;
        }

        if (!desktopActive)
            return;

        if (!hasFocus || menuOpen)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            return;
        }

        bool justLocked = Cursor.lockState != CursorLockMode.Locked;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (blocked || !character.enabled || keyboard == null)
        {
            verticalSpeed = 0f;
            return;
        }

        if (!justLocked && Mouse.current != null)
        {
            Vector2 delta = Mouse.current.delta.ReadValue() * mouseSensitivity;
            yaw = Mathf.Repeat(yaw + delta.x, 360f);
            pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
            view.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
        }

        // Keyboard controls use the physical US-layout key positions.
        Vector2 input = new Vector2(
            keyboard.dKey.ReadValue() - keyboard.aKey.ReadValue(),
            keyboard.wKey.ReadValue() - keyboard.sKey.ReadValue());
        input = Vector2.ClampMagnitude(input, 1f);

        Quaternion heading = Quaternion.Euler(0f, yaw, 0f);
        Vector3 velocity = heading * new Vector3(input.x, 0f, input.y) * moveSpeed;
        float deltaTime = Time.deltaTime;
        verticalSpeed = Mathf.Max(verticalSpeed + Physics.gravity.y * deltaTime, -25f);
        velocity.y = verticalSpeed;
        CollisionFlags contacts = character.Move(velocity * deltaTime);

        if ((contacts & CollisionFlags.Below) != 0 && verticalSpeed < 0f)
            verticalSpeed = -1f;
    }

    private void StartDesktopMode()
    {
        Transform head = view.transform;
        previousHeadPosition = head.localPosition;
        previousHeadRotation = head.localRotation;
        previousTargetEye = view.stereoTargetEye;
        previousCursorLock = Cursor.lockState;
        previousCursorVisible = Cursor.visible;

        // Keep the same head Transform used by the map, passage and enemies.
        foreach (var driver in view.GetComponents<TrackedPoseDriver>())
            Suspend(driver);
        foreach (var provider in rig.GetComponentsInChildren<LocomotionProvider>(true))
            Suspend(provider);

        if (viewData != null)
        {
            previousAllowXRRendering = viewData.allowXRRendering;
            viewData.allowXRRendering = false;
        }
        view.stereoTargetEye = StereoTargetEyeMask.None;

        yaw = head.eulerAngles.y;
        pitch = Mathf.Clamp(Mathf.DeltaAngle(0f, head.eulerAngles.x), -85f, 85f);
        head.SetPositionAndRotation(
            rig.Origin.transform.position + Vector3.up * eyeHeight,
            Quaternion.Euler(pitch, yaw, 0f));

        verticalSpeed = 0f;
        desktopActive = true;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Suspend(Behaviour control)
    {
        if (!control.enabled)
            return;

        suspendedControls.Add(control);
        control.enabled = false;
    }

    private void StopDesktopMode()
    {
        if (!desktopActive)
            return;

        desktopActive = false;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;

        if (view != null)
        {
            view.transform.SetLocalPositionAndRotation(previousHeadPosition, previousHeadRotation);
            view.stereoTargetEye = previousTargetEye;
        }
        if (viewData != null)
            viewData.allowXRRendering = previousAllowXRRendering;

        foreach (Behaviour control in suspendedControls)
        {
            if (control != null)
                control.enabled = true;
        }
        suspendedControls.Clear();
    }

    private void OnDisable()
    {
        StopDesktopMode();
    }
#endif
}

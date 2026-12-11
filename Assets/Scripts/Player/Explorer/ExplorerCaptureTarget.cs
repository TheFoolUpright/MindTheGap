using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;

// Put this beside EnemySpawn on GameMaze. The Explorer host owns this rig and bag.
[DisallowMultipleComponent]
[RequireComponent(typeof(ExpeditionController))]
public sealed class ExplorerCaptureTarget : MonoBehaviour
{
    [SerializeField] private XROrigin rig;
    [SerializeField] private Transform baseRespawn;
    [SerializeField] private BagInventoryDisplay bag;

    private ExpeditionController expedition;
    private BagInventorySlot[] slots;
    private CharacterController character;
    private ExplorerTransitionPresentation presentation;
    private Coroutine captureRoutine;

    public bool CanBeCaught => isActiveAndEnabled && !IsCapturePending && slots != null && slots.Length > 0 &&
        expedition.IsOnExpedition && rig != null && rig.isActiveAndEnabled &&
        rig.Camera != null && rig.Camera.isActiveAndEnabled && baseRespawn != null;
    public Vector3 HeadPosition => rig.Camera.transform.position;
    internal Camera ViewCamera => rig != null ? rig.Camera : null;
    internal bool IsCapturePending => captureRoutine != null;

    public bool TryGetTrackedHeadPosition(out Vector3 position)
    {
        if (rig != null && rig.isActiveAndEnabled && rig.Camera != null && rig.Camera.isActiveAndEnabled)
        {
            position = HeadPosition;
            return true;
        }

        position = default;
        return false;
    }

    public Vector3 FootPosition
    {
        get
        {
            Vector3 feet = HeadPosition;
            feet.y = rig.Origin.transform.position.y;
            return feet;
        }
    }

    private void Awake()
    {
        expedition = GetComponent<ExpeditionController>();
        presentation = GetComponent<ExplorerTransitionPresentation>();
    }

    private void OnDisable()
    {
        if (!IsCapturePending)
            return;

        StopCoroutine(captureRoutine);
        captureRoutine = null;
        if (presentation != null)
            presentation.Clear();
    }

    private void Start()
    {
        if (rig == null || rig.Origin == null || rig.Camera == null || baseRespawn == null || bag == null)
        {
            Debug.LogError("ExplorerCaptureTarget needs the Explorer XR Origin, a base respawn and the scene bag.", this);
            enabled = false;
            return;
        }

        slots = bag.GetComponentsInChildren<BagInventorySlot>(true);
        if (slots.Length == 0)
        {
            Debug.LogError("The assigned bag has no inventory slots.", this);
            enabled = false;
            return;
        }

        character = rig.Origin.GetComponent<CharacterController>();
        if (character == null)
            character = rig.GetComponent<CharacterController>();
    }

    public bool IsRigPart(Transform part)
    {
        return part.IsChildOf(rig.Origin.transform) || part.IsChildOf(rig.transform);
    }

    public bool TryCapture()
    {
        if (!CanBeCaught)
            return false;

        if (presentation == null || !presentation.IsAvailable)
            return CompleteCapture();

        presentation.BeginCaptureTransition();
        captureRoutine = StartCoroutine(CaptureWithTransition());
        return true;
    }

    private IEnumerator CaptureWithTransition()
    {
        float startedAt = Time.unscaledTime;
        while (expedition.IsOnExpedition)
        {
            float progress = Mathf.Clamp01(
                (Time.unscaledTime - startedAt) / ExplorerTransitionPresentation.TransitionSeconds);
            presentation.SetCaptureProgress(progress);
            // Present the fully covered frame before moving the rig.
            yield return null;
            if (progress >= 1f)
                break;
        }

        if (expedition.IsOnExpedition && CompleteCapture())
            presentation.RevealAfterCapture();
        else
            presentation.Clear();
        captureRoutine = null;
    }

    private bool CompleteCapture()
    {
        if (!TryMoveToBase())
            return false;

        foreach (BagInventorySlot slot in slots)
            slot.ClearStoredResources();

        // EndExpedition synchronously marks the Explorer safe and removes all active enemies.
        expedition.EndExpedition();
        return true;
    }

    private bool TryMoveToBase()
    {
        if (rig == null || rig.Origin == null || !rig.isActiveAndEnabled || ViewCamera == null || baseRespawn == null)
            return false;

        // Keep the player's tracked height and physical offset within the room.
        Vector3 headDestination = baseRespawn.position + (HeadPosition - FootPosition);
        bool wasEnabled = character != null && character.enabled;
        if (wasEnabled)
            character.enabled = false;

        bool moved = rig.MoveCameraToWorldLocation(headDestination);
        if (wasEnabled)
            character.enabled = true;

        return moved;
    }

    #if UNITY_EDITOR || DEVELOPMENT_BUILD
    internal bool TryReturnToBaseForTesting()
    {
        if (!isActiveAndEnabled || !TryMoveToBase())
            return false;

        if (IsCapturePending)
        {
            StopCoroutine(captureRoutine);
            captureRoutine = null;
            if (presentation != null)
                presentation.Clear();
        }

        expedition.EndExpedition();
        return true;
    }
    #endif
}

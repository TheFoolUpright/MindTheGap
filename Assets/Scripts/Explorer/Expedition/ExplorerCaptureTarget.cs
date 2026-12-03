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

    public bool CanBeCaught => isActiveAndEnabled && slots != null && slots.Length > 0 &&
        expedition.IsOnExpedition && rig != null && rig.isActiveAndEnabled &&
        rig.Camera != null && rig.Camera.isActiveAndEnabled && baseRespawn != null;
    public Vector3 HeadPosition => rig.Camera.transform.position;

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

        // Keep the player's tracked height and physical offset within the room.
        Vector3 headDestination = baseRespawn.position + (HeadPosition - FootPosition);
        bool wasEnabled = character != null && character.enabled;
        if (wasEnabled)
            character.enabled = false;

        bool moved = rig.MoveCameraToWorldLocation(headDestination);
        if (wasEnabled)
            character.enabled = true;

        if (!moved)
            return false;

        foreach (BagInventorySlot slot in slots)
            slot.ClearStoredResources();

        // EndExpedition synchronously marks the Explorer safe and removes all active enemies.
        expedition.EndExpedition();
        return true;
    }
}

using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Teleportation;

// Lets the Explorer climb back into the carriage. While their head is inside the
// boarding zone (a trigger box outside the door), the prompt shows; pressing A on
// the right controller teleports them to the boarding point through the rig's
// TeleportationProvider. Landing inside the carriage takes the head out of the
// zone, which hides the prompt again.
public sealed class CarriageBoarding : MonoBehaviour
{
    [SerializeField] private XROrigin rig;
    [Tooltip("Trigger box outside the carriage door. Keep it clear of the carriage interior.")]
    [SerializeField] private BoxCollider zone;
    [Tooltip("Where the player's feet land. The blue arrow is the way they end up facing.")]
    [SerializeField] private Transform boardingPoint;
    [Tooltip("World-space prompt. Turns to face the player while it is showing.")]
    [SerializeField] private Transform prompt;

    private TeleportationProvider teleporter;
    private Transform head;
    private bool wasPressed;

    private void Start()
    {
        teleporter = rig.GetComponentInChildren<TeleportationProvider>(true);
        head = rig.Camera.transform;
        prompt.gameObject.SetActive(false);
    }

    private void Update()
    {
        bool pressed = InputDevices.GetDeviceAtXRNode(XRNode.RightHand)
            .TryGetFeatureValue(CommonUsages.primaryButton, out bool down) && down;
        bool justPressed = pressed && !wasPressed;
        wasPressed = pressed;

        Vector3 headPosition = head.position;
        // ClosestPoint returns the point itself when it is inside the box.
        bool near = zone.ClosestPoint(headPosition) == headPosition;
        prompt.gameObject.SetActive(near);
        if (!near)
            return;

        Vector3 away = prompt.position - headPosition;
        away.y = 0f;
        prompt.rotation = Quaternion.LookRotation(away);

        if (justPressed && !InGamePauseMenu.IsOpen)
        {
            teleporter.QueueTeleportRequest(new TeleportRequest
            {
                destinationPosition = boardingPoint.position,
                destinationRotation = boardingPoint.rotation,
                matchOrientation = MatchOrientation.TargetUpAndForward,
            });
        }
    }

    private void OnDrawGizmos()
    {
        if (boardingPoint == null)
            return;

        Vector3 feet = boardingPoint.position;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(feet, 0.25f);
        Gizmos.DrawLine(feet, feet + boardingPoint.forward * 0.6f);
    }
}

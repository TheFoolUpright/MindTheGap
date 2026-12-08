
using UnityEngine;
using UnityEngine.AI;

public class ExplorerDoor : MazeDoor
{
    [Header("Door Appearance")]
    [SerializeField] private Renderer doorRenderer;
    [SerializeField] private Material closedMaterial;
    [SerializeField] private Material openMaterial;
    [SerializeField] private SlidingDoors slidingDoors;

    [Header("Blocking Components")]
    [SerializeField] private Collider[] blockingColliders;
    [SerializeField] private NavMeshObstacle navMeshObstacle;

    private DoorGlitchAnomaly glitch;

    internal bool IsVisuallyOpen => slidingDoors == null || slidingDoors.IsOpen;

    private void Awake() => glitch = GetComponent<DoorGlitchAnomaly>();

    protected override void OnStateChanged(MazeDoorState state)
    {
        if (glitch != null && glitch.isActiveAndEnabled)
            glitch.HandleDoorStateChanged(state);
    }

    protected override void UpdateAppearance()
    {
        bool isClosed = CurrentState == MazeDoorState.Closed;
        RefreshVisuals();

        // Open doors should not physically block movement.
        if (blockingColliders != null)
        {
            foreach (Collider col in blockingColliders)
            {
                if (col != null)
                    col.enabled = isClosed;
            }
        }

        // Open doors should not block NavMesh paths.
        if (navMeshObstacle != null)
            navMeshObstacle.enabled = isClosed;
    }

    internal void RefreshVisuals()
    {
        bool open = CurrentState == MazeDoorState.Open || (glitch != null && glitch.IsPreviewing);
        if (slidingDoors != null)
            slidingDoors.SetOpen(open);

        Material targetMaterial = open ? openMaterial : closedMaterial;
        if (doorRenderer != null && targetMaterial != null)
            doorRenderer.sharedMaterial = targetMaterial;
    }

    [ContextMenu("Preview Door/Open")]
    private void PreviewOpen()
    {
        if (Application.isPlaying)
            SetState(MazeDoorState.Open);
    }

    [ContextMenu("Preview Door/Closed")]
    private void PreviewClosed()
    {
        if (Application.isPlaying)
            SetState(MazeDoorState.Closed);
    }
}

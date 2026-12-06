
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

    protected override void UpdateAppearance()
    {
        bool isClosed = CurrentState == MazeDoorState.Closed;
        if (slidingDoors != null)
            slidingDoors.SetOpen(!isClosed);

        // Change the material.
        if (doorRenderer != null)
        {
            Material targetMaterial =
                isClosed ? closedMaterial : openMaterial;

            if (targetMaterial != null)
                doorRenderer.sharedMaterial = targetMaterial;
        }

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

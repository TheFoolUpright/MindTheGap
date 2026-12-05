
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MazeDoorNetworkBinding : MonoBehaviour
{
    [Header("Generated Maze or Map")]
    [SerializeField] private Transform generatedRoot;

    private MazeNetworkState mazeNetworkState;

    private readonly Dictionary<string, List<IMazeDoor>>
    doors = new();

    private Coroutine connectionCoroutine;

    private void OnEnable()
    {
        CacheDoors();
        connectionCoroutine = StartCoroutine(ConnectWhenReady());
    }

    private void OnDisable()
    {
        if (connectionCoroutine != null)
        {
            StopCoroutine(connectionCoroutine);
            connectionCoroutine = null;
        }

        if (mazeNetworkState != null)
        {
            mazeNetworkState.DoorStateChanged -= ApplyDoorState;
            mazeNetworkState = null;
        }
    }


    private void CacheDoors()
    {
        doors.Clear();

        if (generatedRoot == null)
        {
            Debug.LogError(
                "Generated Root is not assigned.", this);
            return;
        }

        foreach (MazeDoor door in
            generatedRoot.GetComponentsInChildren<MazeDoor>(true))
        {
            if (!doors.TryGetValue(door.DoorId, out var representations))
            {
                representations = new List<IMazeDoor>();
                doors.Add(door.DoorId, representations);
            }

            // Detect duplicate representations of the same type.
            bool duplicate = representations.Exists(
                existing => existing.GetType() == door.GetType()
            );

            if (duplicate)
            {
                Debug.LogWarning(
                    $"Duplicate {door.GetType().Name} ID: {door.DoorId}",
                    this);
                continue;
            }

            representations.Add(door);
        }
    }


    private IEnumerator ConnectWhenReady()
    {
        // GameSession and the role scenes load separately.
        // Wait until the shared network state is available.
        while (mazeNetworkState == null)
        {
            MazeNetworkState found =
                FindAnyObjectByType<MazeNetworkState>();

            if (found != null && found.IsSpawned)
            {
                mazeNetworkState = found;
                break;
            }

            yield return new WaitForSeconds(0.2f);
        }

        // Listen for future changes.
        mazeNetworkState.DoorStateChanged += ApplyDoorState;

        // Apply the current states immediately.
        mazeNetworkState.ApplyCurrentDoorStates(ApplyDoorState);

        connectionCoroutine = null;
    }

    private void ApplyDoorState(
    string doorId,
    MazeDoorState state)
    {
        if (!doors.TryGetValue(doorId, out var representations))
            return;

        foreach (IMazeDoor door in representations)
        {
            door.SetState(state);
        }
    }

    // Called by the refresh system: point at the new maze or map
    // and apply the current network state to its doors.
    public void SetRoot(Transform newRoot)
    {
        generatedRoot = newRoot;
        RefreshDoorReferences();
    }

    // Useful when replacing the generated maze during a refresh.
    public void RefreshDoorReferences()
    {
        CacheDoors();

        if (mazeNetworkState != null && mazeNetworkState.IsSpawned)
            mazeNetworkState.ApplyCurrentDoorStates(ApplyDoorState);
    }
}

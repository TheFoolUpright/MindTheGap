
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public struct FurnaceState
{
    // Required resources
    public int cubeGoal;
    public int pyramidGoal;

    // Already processed resources
    public int totalCubes;
    public int totalPyramids;

    // Resources inside the furnace, not yet processed
    public int pendingCubes;
    public int pendingPyramids;

    public bool GoalsMet => cubeGoal > 0 && pyramidGoal > 0 &&
                            totalCubes >= cubeGoal && totalPyramids >= pyramidGoal;
}

public class FurnaceController : MonoBehaviour
{

    [Header("Resource Goals")]
    [SerializeField, Min(1)] private int cubeGoal = 10;
    [SerializeField, Min(1)] private int pyramidGoal = 10;

    [Header("Activation")]
    [SerializeField] private FurnaceDoorInteraction door;
    [SerializeField] private FurnaceExplosion explosion;
    [SerializeField, Min(0.1f)] private float closingTimeout = 1f;

    private Coroutine pendingActivation;

    private readonly HashSet<FurnaceResource> contents = new();

    private int totalCubes;
    private int totalPyramids;

    public event Action<FurnaceState> StateChanged;

    // Raised after a batch of resources is burned, with the number of cubes and pyramids in it.
    public event Action<int, int> ContentsProcessed;

    public FurnaceState State
    {
        get
        {
            int pendingCubes = 0;
            int pendingPyramids = 0;

            foreach (FurnaceResource resource in contents)
            {
                if (resource == null)
                    continue;

                if (resource.ResourceType == FurnaceResourceType.Cube)
                    pendingCubes++;
                else
                    pendingPyramids++;
            }

            return new FurnaceState
            {
                cubeGoal = cubeGoal,
                pyramidGoal = pyramidGoal,

                totalCubes = totalCubes,
                totalPyramids = totalPyramids,

                pendingCubes = pendingCubes,
                pendingPyramids = pendingPyramids
            };
        }
    }

    public void AddResource(FurnaceResource resource)
    {
        if (resource == null || !contents.Add(resource))
            return;

        Debug.Log($"Furnace detected: {resource.ResourceType}");

        StateChanged?.Invoke(State);

    }

    public void RemoveResource(FurnaceResource resource)
    {
        if (contents.Remove(resource))
            StateChanged?.Invoke(State);
    }

    public void RequestActivation()
    {
        if (!isActiveAndEnabled || pendingActivation != null ||
            door == null || !door.isActiveAndEnabled || explosion == null || explosion.IsBusy)
            return;

        if (door.IsSeated)
            ProcessContents();
        else if (door.RequestAssistedClosure())
            pendingActivation = StartCoroutine(ProcessWhenClosed());
        else
            explosion.Play(door.OpeningCenter + door.OutwardDirection * 0.08f, door.OutwardDirection);
    }

    private IEnumerator ProcessWhenClosed()
    {
        float deadline = Time.unscaledTime + closingTimeout;
        while (true)
        {
            yield return null;
            if (Time.unscaledTime >= deadline || !door.IsWithinAssistedClosingRange)
                break;

            if (door.IsSeated && !door.IsHeld)
            {
                ProcessContents();
                break;
            }
        }

        pendingActivation = null;
    }

    private void OnDisable()
    {
        if (pendingActivation == null)
            return;

        StopCoroutine(pendingActivation);
        pendingActivation = null;
    }

    [ContextMenu("Process Furnace Contents")]
    public void ProcessContents()
    {
        if (contents.Count == 0)
            return;

        List<FurnaceResource> toConsume = new(contents);

        int addedCubes = 0;
        int addedPyramids = 0;

        foreach (FurnaceResource resource in toConsume)
        {
            if (resource == null)
                continue;

            if (resource.ResourceType == FurnaceResourceType.Cube)
                addedCubes++;
            else
                addedPyramids++;
        }

        contents.Clear();

        totalCubes += addedCubes;
        totalPyramids += addedPyramids;

        foreach (FurnaceResource resource in toConsume)
        {
            if (resource != null)
                Destroy(resource.gameObject);
        }

        Debug.Log(
            $"Furnace processed: {addedCubes} cubes, " +
            $"{addedPyramids} pyramids. " +
            $"Totals: {totalCubes} cubes, {totalPyramids} pyramids."
        );

        StateChanged?.Invoke(State);
        ContentsProcessed?.Invoke(addedCubes, addedPyramids);
    }
}


using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MazeLightNetworkBinding : MonoBehaviour
{
    [Header("Generated Maze or Map")]
    [SerializeField] private Transform generatedRoot;

    private MazeNetworkState mazeNetworkState;
    private Coroutine connectionCoroutine;

    private readonly Dictionary<int, List<IMazeLight>>
    lights = new();

    private void OnEnable()
    {
        CacheLights();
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
            mazeNetworkState.LightStateChanged -= ApplyLightState;
            mazeNetworkState = null;
        }
    }


    private void CacheLights()
    {
        lights.Clear();

        if (generatedRoot == null)
        {
            Debug.LogError(
                "Generated Root is not assigned.",
                this
            );

            return;
        }

        foreach (MazeLight light in
            generatedRoot.GetComponentsInChildren<MazeLight>(true))
        {
            if (!lights.TryGetValue(
                light.LightId, out var representations))
            {
                representations = new List<IMazeLight>();

                lights.Add(
                    light.LightId,
                    representations
                );
            }

            // Detect duplicate representations of the same type.
            bool duplicate = representations.Exists(
                existing => existing.GetType() == light.GetType()
            );

            if (duplicate)
            {
                Debug.LogWarning(
                    $"Duplicate {light.GetType().Name} ID: {light.LightId}",
                    this
                );

                continue;
            }

            representations.Add(light);
        }

        Debug.Log(
            $"[Light Binding] Found {lights.Count} unique light IDs.",
            this
        );
    }

    private IEnumerator ConnectWhenReady()
    {
        // GameSession and the role scenes load separately.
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

        // Subscribe to future changes.
        mazeNetworkState.LightStateChanged += ApplyLightState;

        // Apply the current state of every light immediately.
        mazeNetworkState.ApplyCurrentLightStates(ApplyLightState);

        connectionCoroutine = null;
    }

    private void ApplyLightState(
        int lightId,
        MazeLightState state)
    {
        if (!lights.TryGetValue(
            lightId, out var representations))
        {
            // Before the first maze is bound,
            // there are no lights to find.
            if (lights.Count > 0)
            {
                Debug.LogWarning(
                    $"[Light Binding] Could not find light {lightId}.",
                    this
                );
            }

            return;
        }

        foreach (IMazeLight light in representations)
        {
            light.SetState(state);
        }
    }

    // Called by the refresh system: point at the new maze or map
    // and apply the current network state to its lights.
    public void SetRoot(Transform newRoot)
    {
        generatedRoot = newRoot;
        RefreshLightReferences();
    }

    // We will use this when the maze is regenerated.
    public void RefreshLightReferences()
    {
        CacheLights();

        if (mazeNetworkState != null && mazeNetworkState.IsSpawned)
        {
            mazeNetworkState.ApplyCurrentLightStates(
                ApplyLightState
            );
        }
    }
}

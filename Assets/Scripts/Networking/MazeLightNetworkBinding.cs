
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class MazeLightNetworkBinding : MonoBehaviour
{
    [Header("Generated Maze or Map")]
    [SerializeField] private Transform generatedRoot;

    private MazeNetworkState mazeNetworkState;
    private Coroutine connectionCoroutine;

    private readonly Dictionary<int, ExplorerLight>
        explorerLights = new();

    private readonly Dictionary<int, NavigatorLightNode>
        navigatorLights = new();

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
            mazeNetworkState.LightStateChanged -= OnLightStateChanged;
            mazeNetworkState = null;
        }
    }

    private void CacheLights()
    {
        explorerLights.Clear();
        navigatorLights.Clear();

        if (generatedRoot == null)
        {
            Debug.LogError(
                "Generated Root is not assigned.",
                this
            );
            return;
        }

        // Find Explorer 3D lights.
        foreach (ExplorerLight light in
            generatedRoot.GetComponentsInChildren<ExplorerLight>(true))
        {
            if (!explorerLights.TryAdd(light.LightId, light))
            {
                Debug.LogWarning(
                    $"Duplicate Explorer light ID: {light.LightId}",
                    this
                );
            }
        }

        // Find Navigator map lights.
        foreach (NavigatorLightNode light in
            generatedRoot.GetComponentsInChildren<NavigatorLightNode>(true))
        {
            if (!navigatorLights.TryAdd(light.LightId, light))
            {
                Debug.LogWarning(
                    $"Duplicate Navigator light ID: {light.LightId}",
                    this
                );
            }
        }

        Debug.Log(
            $"[Light Binding] Found {explorerLights.Count} Explorer lights, " +
            $"{navigatorLights.Count} Navigator lights.",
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
        mazeNetworkState.LightStateChanged += OnLightStateChanged;

        // Apply the current state of every light immediately.
        mazeNetworkState.ApplyCurrentLightStates(ApplyLightState);

        connectionCoroutine = null;
    }

    private void OnLightStateChanged(int lightId, MazeLightState state)
    {
        ApplyLightState(lightId, state);

        // Only a live state transition on the Explorer host emits a pulse.
        // SetRoot and reconnects only replay the visuals.
        if (!mazeNetworkState.IsServer || state != MazeLightState.Broken ||
            generatedRoot == null || !explorerLights.TryGetValue(lightId, out ExplorerLight lamp))
            return;

        // The builder places ceiling lights above the centre of their maze cell.
        Vector3 floorPoint = generatedRoot.InverseTransformPoint(lamp.transform.position);
        floorPoint.y = 0f;
        Vector3 destination = generatedRoot.TransformPoint(floorPoint);
        foreach (EnemyManager enemy in generatedRoot.GetComponentsInChildren<EnemyManager>())
            enemy.ReactToOverload(destination);
    }

    private void ApplyLightState(int lightId, MazeLightState state)
    {
        bool found = false;

        // Explorer physical light.
        if (explorerLights.TryGetValue(
            lightId, out ExplorerLight explorerLight))
        {
            explorerLight.SetState(state);
            found = true;
        }

        // Navigator UI light.
        if (navigatorLights.TryGetValue(
            lightId, out NavigatorLightNode navigatorLight))
        {
            navigatorLight.SetState(state);
            found = true;
        }

        // Before the first maze is bound there's nothing to find, so stay quiet.
        if (!found && (explorerLights.Count > 0 || navigatorLights.Count > 0))
        {
            Debug.LogWarning(
                $"[Light Binding] Could not find light {lightId}.",
                this
            );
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

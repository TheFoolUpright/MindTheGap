
using System.Collections;
using UnityEngine;

public class LightOverloadHandler : MonoBehaviour
{
    [Header("Generated Maze")]
    [SerializeField] private Transform generatedRoot;

    private MazeNetworkState mazeNetworkState;
    private Coroutine connectionCoroutine;

    private void OnEnable()
    {
        connectionCoroutine =
            StartCoroutine(ConnectWhenReady());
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
            mazeNetworkState.LightOverloaded -=
                HandleLightOverloaded;

            mazeNetworkState = null;
        }
    }

    private IEnumerator ConnectWhenReady()
    {
        while (true)
        {
            MazeNetworkState found =
                FindAnyObjectByType<MazeNetworkState>();

            if (found != null && found.IsSpawned)
            {
                if (found.IsServer)
                {
                    mazeNetworkState = found;

                    mazeNetworkState.LightOverloaded +=
                        HandleLightOverloaded;
                }

                break;
            }

            yield return new WaitForSeconds(0.2f);
        }

        connectionCoroutine = null;
    }

    public void SetRoot(Transform newRoot)
    {
        generatedRoot = newRoot;
    }

    private void HandleLightOverloaded(int lightId)
    {
        if (mazeNetworkState == null ||
            !mazeNetworkState.IsSpawned ||
            !mazeNetworkState.IsServer ||
            generatedRoot == null)
        {
            return;
        }

        ExplorerLight lamp = FindLight(lightId);

        if (lamp == null)
            return;

        // Convert the ceiling light's position
        // into a destination on the maze floor.
        Vector3 floorPoint =
            generatedRoot.InverseTransformPoint(
                lamp.transform.position);

        floorPoint.y = 0f;

        Vector3 destination =
            generatedRoot.TransformPoint(floorPoint);

        // Notify enemies in the current maze.
        foreach (EnemyManager enemy in
            generatedRoot.GetComponentsInChildren<EnemyManager>())
        {
            enemy.ReactToOverload(destination);
        }
    }

    private ExplorerLight FindLight(int lightId)
    {
        foreach (ExplorerLight lamp in
            generatedRoot.GetComponentsInChildren<ExplorerLight>(true))
        {
            if (lamp.LightId == lightId)
                return lamp;
        }

        return null;
    }
}

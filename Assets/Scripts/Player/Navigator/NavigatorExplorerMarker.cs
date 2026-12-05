
using System.Collections;
using UnityEngine;

public class NavigatorExplorerMarker : MonoBehaviour
{
    [Header("Map References")]
    [SerializeField] private NavigatorMapBuilder mapBuilder;
    [SerializeField] private RectTransform explorerMarker;

    [Header("Movement")]
    [SerializeField, Min(0f)]
    private float followSpeed = 15f;

    [Header("Facing Direction")]
    [SerializeField] private float rotationOffset = -45f;

    private MazeNetworkState mazeNetworkState;
    private Coroutine connectionCoroutine;

    private Vector2 targetPosition;
    private bool hasTarget;

    private void OnEnable()
    {
        if (explorerMarker != null)
        {
            explorerMarker.gameObject.SetActive(false);

            // UI draws in hierarchy order: last child is on top.
            explorerMarker.SetAsLastSibling();
        }

        if (mapBuilder != null)
            mapBuilder.RuntimeLayoutChanged += OnMapLayoutChanged;

        connectionCoroutine = StartCoroutine(ConnectWhenReady());
    }

    // A position can arrive before the new map is in place and be judged
    // against the old map's bounds. If the Explorer then stands still, no
    // further update comes, so re-apply the last known position here.
    private void OnMapLayoutChanged(MazeLayoutData layout)
    {
        hasTarget = false; // snap instead of sliding across the new map

        // The new map was just added to the same parent; stay above it.
        explorerMarker.SetAsLastSibling();

        if (mazeNetworkState != null && mazeNetworkState.IsSpawned)
            OnExplorerPositionChanged(mazeNetworkState.ExplorerMazePosition);
    }

    private IEnumerator ConnectWhenReady()
    {
        while (mazeNetworkState == null)
        {
            MazeNetworkState found =
                FindAnyObjectByType<MazeNetworkState>();

            if (found != null && found.IsSpawned)
            {
                mazeNetworkState = found;
                break;
            }

            yield return new WaitForSecondsRealtime(0.2f);
        }

        // Subscribe to future position changes.
        mazeNetworkState.ExplorerPositionChanged +=
            OnExplorerPositionChanged;

        // Also apply the current position immediately.
        OnExplorerPositionChanged(
            mazeNetworkState.ExplorerMazePosition
        );

        mazeNetworkState.ExplorerFacingChanged +=
            OnExplorerFacingChanged;

        OnExplorerFacingChanged(
            mazeNetworkState.ExplorerFacingDegrees
        );

        connectionCoroutine = null;
    }

    private void OnExplorerPositionChanged(Vector2 mazePosition)
    {
        if (mazeNetworkState == null ||
            !mazeNetworkState.HasExplorerPosition ||
            mapBuilder == null ||
            mapBuilder.Layout == null ||
            explorerMarker == null)
        {
            HideMarker();
            return;
        }

        MazeLayoutData layout = mapBuilder.Layout;

        // mazePosition is in maze cell units (see ExplorerPositionPublisher):
        // (0,0) is the outer corner of cell (0,0), cell centres sit at +0.5.
        // Only display the Explorer inside the map boundaries.
        bool insideMaze =
            mazePosition.x >= 0f &&
            mazePosition.y >= 0f &&
            mazePosition.x < layout.Width &&
            mazePosition.y < layout.Height;

        if (!insideMaze)
        {
            HideMarker();
            return;
        }

        // Convert cells into Navigator UI units. The marker is anchored to
        // the bottom-left of the map, matching the generated walls.
        targetPosition = mazePosition * mapBuilder.UnitsPerCell;

        // Snap the marker to its first valid position.
        if (!hasTarget)
        {
            explorerMarker.anchoredPosition = targetPosition;
            hasTarget = true;
        }

        explorerMarker.gameObject.SetActive(true);
    }

    private void Update()
    {
        if (!hasTarget || explorerMarker == null)
            return;

        // Smooth movement between network updates.
        float t = 1f - Mathf.Exp(
            -followSpeed * Time.unscaledDeltaTime
        );

        explorerMarker.anchoredPosition = Vector2.Lerp(
            explorerMarker.anchoredPosition,
            targetPosition,
            t
        );
    }

    private void HideMarker()
    {
        hasTarget = false;

        if (explorerMarker != null)
            explorerMarker.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (mapBuilder != null)
            mapBuilder.RuntimeLayoutChanged -= OnMapLayoutChanged;

        if (connectionCoroutine != null)
        {
            StopCoroutine(connectionCoroutine);
            connectionCoroutine = null;
        }

        if (mazeNetworkState != null)
        {
            mazeNetworkState.ExplorerPositionChanged -=
                OnExplorerPositionChanged;

            mazeNetworkState = null;
        }

        HideMarker();
    }

    private void OnExplorerFacingChanged(float facingDegrees)
    {
        if (explorerMarker == null)
            return;

        explorerMarker.localRotation = Quaternion.Euler(
            0f,
            0f,
            -facingDegrees + rotationOffset
        );
    }

}

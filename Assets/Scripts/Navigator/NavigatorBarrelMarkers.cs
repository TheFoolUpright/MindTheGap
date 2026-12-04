using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavigatorMapBuilder), typeof(NavigatorMazeController))]
public class NavigatorBarrelMarkers : MonoBehaviour
{
    [SerializeField] private Image markerPrefab;
    [SerializeField] private Color markerColor = Color.green;

    private readonly Dictionary<int, Image> markers = new();
    private readonly HashSet<int> currentIds = new();
    private readonly List<int> removedIds = new();
    private NavigatorMapBuilder mapBuilder;
    private NavigatorMazeController mazeController;
    private MazeNetworkState mazeState;
    private int displayedGeneration = -1;
    private int displayedRevision = -1;

    private void Awake()
    {
        mapBuilder = GetComponent<NavigatorMapBuilder>();
        mazeController = GetComponent<NavigatorMazeController>();
    }

    private void LateUpdate()
    {
        if (mazeController.IsRefreshing)
        {
            ClearMarkers();
            return;
        }

        if (mazeState == null || !mazeState.IsSpawned)
        {
            ClearMarkers();
            mazeState = FindAnyObjectByType<MazeNetworkState>();
        }

        int generation = mazeController.AppliedGeneration;
        if (markerPrefab == null || mazeState == null || !mazeState.IsSpawned ||
            mazeState.StateGeneration != generation)
        {
            ClearMarkers();
            return;
        }

        if (displayedGeneration != generation)
            ClearMarkers();

        if (displayedRevision == mazeState.BarrelMarkerRevision)
            return;

        Transform mapRoot = mapBuilder.GeneratedRoot;
        if (mapRoot == null)
            return;

        displayedGeneration = generation;
        SyncMarkers(mapRoot);
        displayedRevision = mazeState.BarrelMarkerRevision;
    }

    private void SyncMarkers(Transform mapRoot)
    {
        currentIds.Clear();
        for (int i = 0; i < mazeState.BarrelMarkerCount; i++)
        {
            NetworkBarrelMarker barrel = mazeState.GetBarrelMarker(i);
            if (barrel.Generation != displayedGeneration)
                continue;

            currentIds.Add(barrel.Id);
            if (markers.ContainsKey(barrel.Id))
                continue;

            markers.Add(barrel.Id, CreateMarker(mapRoot, barrel));
        }

        removedIds.Clear();
        foreach (int id in markers.Keys)
        {
            if (!currentIds.Contains(id))
                removedIds.Add(id);
        }

        foreach (int id in removedIds)
        {
            RemoveMarker(markers[id]);
            markers.Remove(id);
        }
    }

    private Image CreateMarker(Transform mapRoot, NetworkBarrelMarker barrel)
    {
        Image marker = Instantiate(markerPrefab, mapRoot, false);
        marker.name = $"BarrelMarker_{barrel.Id}";
        marker.color = markerColor;

        // The container is offset inside the spawn cell. The map shows the cell center.
        Vector2 cell = barrel.CellPosition;
        Vector2 center = new Vector2(Mathf.Floor(cell.x) + 0.5f, Mathf.Floor(cell.y) + 0.5f);
        marker.rectTransform.anchoredPosition = center * mapBuilder.UnitsPerCell;

        return marker;
    }

    private void OnDisable()
    {
        ClearMarkers();
    }

    private void ClearMarkers()
    {
        foreach (Image marker in markers.Values)
            RemoveMarker(marker);

        markers.Clear();
        displayedGeneration = -1;
        displayedRevision = -1;
    }

    private void RemoveMarker(Image marker)
    {
        if (marker == null)
            return;

        marker.gameObject.SetActive(false);
        Destroy(marker.gameObject);
    }
}

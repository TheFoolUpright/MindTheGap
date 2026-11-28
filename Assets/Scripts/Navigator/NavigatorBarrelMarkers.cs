using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
[RequireComponent(typeof(NavigatorMapBuilder), typeof(NavigatorMazeController))]
public class NavigatorBarrelMarkers : MonoBehaviour
{
    [SerializeField] private Sprite markerSprite;
    [SerializeField] private Color markerColor = Color.green;
    [SerializeField, Min(0.01f)] private float markerDiameterInCells = 0.16f;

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
        if (markerSprite == null || mazeState == null || !mazeState.IsSpawned ||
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

            GameObject markerObject = new GameObject(
                $"BarrelMarker_{barrel.Id}", typeof(RectTransform), typeof(Image));
            Image marker = markerObject.GetComponent<Image>();
            marker.sprite = markerSprite;
            marker.color = markerColor;
            marker.raycastTarget = false;

            RectTransform rect = marker.rectTransform;
            rect.SetParent(mapRoot, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.sizeDelta = Vector2.one * (markerDiameterInCells * mapBuilder.UnitsPerCell);
            rect.anchoredPosition = barrel.CellPosition * mapBuilder.UnitsPerCell;
            markers.Add(barrel.Id, marker);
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

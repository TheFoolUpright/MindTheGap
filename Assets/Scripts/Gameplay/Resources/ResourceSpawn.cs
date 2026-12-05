using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(MazeRefresh))]
public class ResourceSpawn : MonoBehaviour
{
    private const int CubeThreshold = 35;
    private const int PyramidThreshold = 70;

    [SerializeField] private BagResource cubePrefab;
    [SerializeField] private BagResource pyramidPrefab;
    [SerializeField] private CutterTool cutter;

    private MazeRefresh mazeRefresh;

    private void Awake()
    {
        mazeRefresh = GetComponent<MazeRefresh>();

        if (cutter == null)
            Debug.LogWarning("ResourceSpawn: assign the scene's Cutter Tool.", this);
    }

    // Subscribe to the event when the object is enabled
    private void OnEnable()
    {
        mazeRefresh.LayoutWillRefresh += RemoveLooseResources;
    }
    // Unsubscribe from the event when the object is disabled to prevent memory leaks
    private void OnDisable()
    {
        mazeRefresh.LayoutWillRefresh -= RemoveLooseResources;
    }

    public void Populate(GameObject spawner)
    {
        if (cutter != null)
        {
            foreach (CuttingProgress cutting in spawner.GetComponentsInChildren<CuttingProgress>())
                cutting.SetCutter(cutter);
        }

        if (cubePrefab == null || pyramidPrefab == null)
        {
            Debug.LogWarning("ResourceSpawn: assign both resource prefabs.", this);
            return;
        }

        var spawnPoints = new List<Transform>();
        foreach (ResourceContainer container in spawner.GetComponentsInChildren<ResourceContainer>())
        {
            Transform points = container.transform.Find("Resources");
            if (points == null)
            {
                Debug.LogWarning("ResourceSpawn: missing Resources child.", container);
                continue;
            }

            spawnPoints.Clear();
            bool spawnedResource = false;
            foreach (Transform point in points)
            {
                if (!point.name.StartsWith("ResourcePoint", System.StringComparison.Ordinal))
                    continue;

                spawnPoints.Add(point);
                BagResource prefab = ResourceForRoll(Random.Range(0, 100));
                if (prefab == null)
                    continue;

                SpawnResource(container, point, prefab);
                spawnedResource = true;
            }

            if (spawnedResource)
                continue;

            if (spawnPoints.Count == 0)
            {
                Debug.LogWarning("ResourceSpawn: no ResourcePoint children under Resources.", container);
                continue;
            }

            // Only fill a fallback point when every normal roll was empty.
            Transform fallbackPoint = spawnPoints[Random.Range(0, spawnPoints.Count)];
            BagResource fallbackPrefab = ResourceForRoll(Random.Range(0, PyramidThreshold));
            SpawnResource(container, fallbackPoint, fallbackPrefab);
        }
    }

    private void SpawnResource(ResourceContainer container, Transform point, BagResource prefab)
    {
        BagResource resource = Instantiate(prefab, point.position, point.rotation, point);
        XRGrabInteractable grab = resource.GrabInteractable;
        grab.enabled = false;

        Rigidbody body = resource.GetComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;

        container.RegisterSpawnedResource(grab);
    }

    private BagResource ResourceForRoll(int roll)
    {
        if (roll < CubeThreshold)
            return cubePrefab;

        if (roll < PyramidThreshold)
            return pyramidPrefab;

        return null;
    }

    private void RemoveLooseResources(Transform previousLayout)
    {
        BagResource[] resources = FindObjectsByType<BagResource>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        foreach (BagResource resource in resources)
        {
            if (resource.gameObject.scene != gameObject.scene || resource.IsStored)
                continue;

            if (IsHeldByHand(resource.GrabInteractable))
            {
                if (resource.transform.IsChildOf(previousLayout))
                    resource.transform.SetParent(null, true);

                continue;
            }

            resource.gameObject.SetActive(false);
            Destroy(resource.gameObject);
        }
    }

    private static bool IsHeldByHand(XRGrabInteractable grab)
    {
        if (grab == null)
            return false;

        foreach (var interactor in grab.interactorsSelecting)
        {
            if (interactor is not XRSocketInteractor)
                return true;
        }

        return false;
    }
}

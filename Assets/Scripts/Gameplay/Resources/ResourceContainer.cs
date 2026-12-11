using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using System.Collections.Generic;

public class ResourceContainer : MonoBehaviour
{
    [Header("Lid")]
    [SerializeField] private XRGrabInteractable lid;
    [SerializeField] private Transform lidVisual;
    [SerializeField] private MeshCollider lidCollider;

    [Header("Opening Settings")]
    [SerializeField] private float lidSizeMultiplier = 1.03125f;
    [SerializeField] private float lidLift = 0.003f;

    [SerializeField] private bool waitForLidPickup;
    [SerializeField, Min(0f)] private float liftDuration = 0.2f;
    [SerializeField] private float liftAngle = 8f;

    [Header("Contents")]
    [SerializeField] private XRGrabInteractable[] resources;

    [Header("Navigator Map")] // for markers
    [SerializeField] private bool isNavigatorBarrel;

    [Header("Cutting Visuals")]
    [SerializeField] private GameObject cuttingUI;
    [SerializeField] private CuttingSeamUI seamUI;

    [Header("Cleanup")]
    [SerializeField] private float lidLifetime = 10f;
    [SerializeField] private float releaseDelay = 0.5f;

    private readonly List<XRGrabInteractable> spawnedResources = new List<XRGrabInteractable>();
    private bool opened;
    private float deleteTime = float.PositiveInfinity;
    private float releaseDeleteTime = -1f;
    private MazeNetworkState barrelMarkerState;
    private int barrelMarkerGeneration;
    private int barrelMarkerId;

    public bool IsNavigatorBarrel => isNavigatorBarrel;

    public void BindBarrelMarker(MazeNetworkState state, int generation, Vector2 cellPosition)
    {
        if (opened || barrelMarkerId != 0)
            return;

        barrelMarkerState = state;
        barrelMarkerGeneration = generation;
        barrelMarkerId = state.RegisterBarrelMarker(generation, cellPosition);
    }

    private void RemoveBarrelMarker()
    {
        if (barrelMarkerState != null && barrelMarkerId != 0)
            barrelMarkerState.RemoveBarrelMarker(barrelMarkerGeneration, barrelMarkerId);

        barrelMarkerId = 0;
    }

    public void RegisterSpawnedResource(XRGrabInteractable resource)
    {
        spawnedResources.Add(resource);
    }



    [ContextMenu("Open Container (Play Mode)")]
    private void OpenFromInspector()
    {
        if (!Application.isPlaying)
            return;

        Open();
    } // if we have no VR we can always open crates for testing without it
    public void Open()
    {
        // Opening must happen only once.
        if (opened)
            return;

        if (lid == null || lidVisual == null || lidCollider == null)
        {
            Debug.LogError(
                "ResourceContainer: assign all lid references.",
                this
            );

            return;
        }

        Rigidbody lidBody = lid.GetComponent<Rigidbody>();

        if (lidBody == null)
        {
            Debug.LogError(
                "ResourceContainer: the lid needs a Rigidbody.",
                this
            );

            return;
        }

        opened = true;

        if (waitForLidPickup)
        {
            lid.selectExited.AddListener(OnLidReleased);
            StartCoroutine(RaiseLid(lidBody));
        }
        else
        {
            // Resize only the horizontal dimensions.
            Vector3 visualScale = lidVisual.localScale;
            visualScale.x *= lidSizeMultiplier;
            visualScale.z *= lidSizeMultiplier;
            lidVisual.localScale = visualScale;

            // Add a small clearance before enabling physics.
            lidBody.position += transform.up * lidLift;

            lidBody.useGravity = true;
            lidBody.isKinematic = false;
            lid.enabled = true;
            deleteTime = Time.time + lidLifetime;
        }

        // Stop the UI script before hiding its canvases.
        if (seamUI != null)
            seamUI.enabled = false;

        if (cuttingUI != null)
            cuttingUI.SetActive(false);

        if (resources != null)
        {
            foreach (XRGrabInteractable resource in resources)
                ReleaseResource(resource);
        }

        foreach (XRGrabInteractable resource in spawnedResources)
        {
            if (resource == null)
                continue;

            resource.transform.SetParent(null, true);
            ReleaseResource(resource);
        }

        spawnedResources.Clear();

        RemoveBarrelMarker();
    }

    private IEnumerator RaiseLid(Rigidbody body)
    {
        body.isKinematic = true;
        Vector3 start = body.position;
        Vector3 end = start + transform.up * lidLift;
        Quaternion startRotation = body.rotation;
        Quaternion endRotation = Quaternion.AngleAxis(liftAngle, transform.right) * startRotation;
        float elapsed = 0f;
        while (elapsed < liftDuration)
        {
            float t = Mathf.SmoothStep(0f, 1f, elapsed / liftDuration);
            body.position = Vector3.Lerp(start, end, t);
            body.rotation = Quaternion.Slerp(startRotation, endRotation, t);
            yield return null;
            elapsed += Time.deltaTime;
        }
        body.position = end;
        body.rotation = endRotation;
        lid.enabled = true;
    }

    private void OnLidReleased(SelectExitEventArgs args)
    {
        if (lid == null || lid.isSelected)
            return;

        Rigidbody body = lid.GetComponent<Rigidbody>();
        body.isKinematic = false;
        body.useGravity = true;
        deleteTime = Time.time + lidLifetime;
        releaseDeleteTime = -1f;
    }

    private static void ReleaseResource(XRGrabInteractable resource)
    {
        if (resource == null)
            return;

        Rigidbody resourceBody = resource.GetComponent<Rigidbody>();
        if (resourceBody != null)
        {
            resourceBody.useGravity = true;
            resourceBody.isKinematic = false;
        }

        resource.enabled = true;
    }

    private void Update()
    {
        if (!opened || lid == null || Time.time < deleteTime)
            return;

        // Do not remove the lid while the player is holding it.
        if (lid.isSelected)
        {
            releaseDeleteTime = -1f;
            return;
        }

        // Allow a short delay before deletion, including after release.
        if (releaseDeleteTime < 0f)
            releaseDeleteTime = Time.time + releaseDelay;

        if (Time.time >= releaseDeleteTime)
            Destroy(lid.gameObject);
    }

    private void OnDestroy()
    {
        RemoveBarrelMarker();

        if (lid != null && waitForLidPickup)
            lid.selectExited.RemoveListener(OnLidReleased);

        // Also remove a detached or held lid when its crate is destroyed.
        if (opened && lid != null)
            Destroy(lid.gameObject);
    }
}
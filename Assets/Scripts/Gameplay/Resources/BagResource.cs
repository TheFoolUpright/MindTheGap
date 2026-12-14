using System;
using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(Resource))]
[RequireComponent(typeof(XRGrabInteractable))]
public class BagResource : MonoBehaviour
{
    private Resource resource;

    public ResourceType ResourceType => resource.Type;
    private XRGrabInteractable grabInteractable;
    private Rigidbody body;
    private Vector3 storedWorldScale;
    private Coroutine pendingDrop;

    public XRGrabInteractable GrabInteractable => grabInteractable;
    public bool IsHeld => grabInteractable.isSelected;
    public bool IsStored { get; private set; }

    public event Action<BagResource> Released;

    private void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
        body = GetComponent<Rigidbody>();
        resource = GetComponent<Resource>();
    }

    private void OnEnable()
    {
        grabInteractable.selectEntered.AddListener(OnSelectEntered);
        grabInteractable.selectExited.AddListener(OnSelectExited);
    }

    private void OnDisable()
    {
        CancelPendingDrop();
        grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
        grabInteractable.selectExited.RemoveListener(OnSelectExited);
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        CancelPendingDrop();
        if (args.interactorObject is not XRSocketInteractor && !IsStored)
            GameAudioManager.PlaySfx("PickUp");
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        // Ignore releases caused by disabling or destroying the object.
        if (args.isCanceled || grabInteractable.isSelected)
            return;

        Released?.Invoke(this);

        if (args.interactorObject is XRSocketInteractor || !isActiveAndEnabled || IsStored)
            return;

        CancelPendingDrop();
        pendingDrop = StartCoroutine(PlayDropAfterSlotCheck());
    }

    private IEnumerator PlayDropAfterSlotCheck()
    {
        // BagInventorySlot stores accepted resources in LateUpdate, disabling this object.
        yield return new WaitForEndOfFrame();
        pendingDrop = null;
        if (!IsHeld && !IsStored)
            GameAudioManager.PlaySfx("Drop");
    }

    private void CancelPendingDrop()
    {
        if (pendingDrop == null)
            return;

        StopCoroutine(pendingDrop);
        pendingDrop = null;
    }

    public void Store(Transform storageParent)
    {
        // Remember the size before inheriting the bag's transform.
        storedWorldScale = transform.lossyScale;

        IsStored = true;

        transform.SetParent(storageParent, true);
        gameObject.SetActive(false);
    }

    public void RestoreFromStorage(Vector3 position, Quaternion rotation)
    {
        // Detach before activation so the bag cannot become its parent again.
        transform.SetParent(null, true);
        transform.localScale = storedWorldScale;
        transform.SetPositionAndRotation(position, rotation);

        IsStored = false;
        gameObject.SetActive(true);

        // Remove any motion left over from the previous release.
        if (body != null && !body.isKinematic)
        {
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }
    }
}

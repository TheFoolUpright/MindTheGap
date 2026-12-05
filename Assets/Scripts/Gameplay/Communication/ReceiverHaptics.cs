using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(ReceiverController), typeof(XRGrabInteractable))]
public class ReceiverHaptics : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float amplitude = 0.35f;
    [SerializeField, Min(0f)] private float duration = 0.12f;

    private ReceiverController receiver;
    private XRGrabInteractable grabInteractable;

    private void Awake()
    {
        receiver = GetComponent<ReceiverController>();
        grabInteractable = GetComponent<XRGrabInteractable>();
    }

    private void OnEnable()
    {
        receiver.OnSymbolReceived += OnSymbolReceived;
    }

    private void OnDisable()
    {
        receiver.OnSymbolReceived -= OnSymbolReceived;
    }

    private void OnSymbolReceived(string symbol)
    {
        if (amplitude <= 0f || duration <= 0f)
            return;

        foreach (IXRSelectInteractor interactor in grabInteractable.interactorsSelecting)
        {
            if (interactor is XRSocketInteractor)
                continue;

            var haptics = interactor.transform.GetComponentInParent<HapticImpulsePlayer>();
            if (haptics != null && haptics.SendHapticImpulse(amplitude, duration))
                return;
        }

        // A holstered receiver can still notify the Explorer.
        HapticsUtility.SendHapticImpulse(amplitude, duration, HapticsUtility.Controller.Both);
    }
}

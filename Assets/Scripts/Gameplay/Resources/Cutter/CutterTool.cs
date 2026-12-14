using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

[RequireComponent(typeof(XRGrabInteractable))]
public class CutterTool : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Transform cuttingTip;

    [SerializeField] private CutterBladeContact bladeContact;

    public CutterBladeContact BladeContact => bladeContact;
    public uint ActivationSequence { get; private set; }

    private XRGrabInteractable grabInteractable;
    private IXRSelectInteractor holdingHand;
    private bool useRequested;

    [Header("Blade Animation")]
    [SerializeField] private Animator bladeAnimator;
    [SerializeField, Min(0.01f)] private float bladePlaybackSpeed = 1f;
    [SerializeField, Min(0.01f)] private float bladeStopTime = 0.35f;

    [Header("Cutting Effects")]
    [SerializeField] private ParticleSystem cutSparks;

    [Header("Cutting Haptics")]
    [Tooltip("Strength of the vibration while the cut advances. Set to zero to disable it.")]
    [SerializeField, Range(0f, 1f)] private float cutHapticAmplitude = 0.18f;

    // Refresh the motor before the previous short pulse expires.
    private const float CutPulseDuration = 0.06f;
    private const float CutPulseInterval = 0.04f;
    private float nextCutPulseTime;

    [Header("Cutting Audio")]
    [SerializeField] private AudioSource cuttingAudioSource;

    private int lastCutAdvanceFrame = -1;
    private bool cuttingAudioPaused;
    private AudioClip originalCuttingClip;
    private float originalCuttingVolume;

    // Public properties for other scripts to access the tool's state.
    public Transform CuttingTip
    {
        get { return cuttingTip; }
    }

    public bool IsHeldByHand
    {
        get { return isActiveAndEnabled && holdingHand != null; }
    }

    public bool IsUseRequested
    {
        // Checks whether the holding hand has activated the tool.
        // "get" lets other scripts read this value as a property.
        get
        {
            return IsHeldByHand && cuttingTip != null && useRequested && !InGamePauseMenu.IsOpen;
        }
    }
    // End of the public properties.

    private void Awake()
    {
        grabInteractable = GetComponent<XRGrabInteractable>();
        if (cuttingAudioSource != null)
        {
            originalCuttingClip = cuttingAudioSource.clip;
            originalCuttingVolume = cuttingAudioSource.volume;
        }

        if (cuttingTip == null)
        {
            Debug.LogWarning(
                "CutterTool: Where the heck is 'CuttingTip' O_o???",
                this
            );
        }
    }

    private void OnEnable()
    {
        nextCutPulseTime = 0f;
        grabInteractable.selectEntered.AddListener(OnSelectEntered);
        grabInteractable.selectExited.AddListener(OnSelectExited);
        grabInteractable.activated.AddListener(OnActivated);
        grabInteractable.deactivated.AddListener(OnDeactivated);

        if (bladeAnimator != null)
            bladeAnimator.speed = 0f;

        // Restore the holding hand if this component was re-enabled mid-grab.
        foreach (var interactor in grabInteractable.interactorsSelecting)
        {
            if (interactor is XRSocketInteractor)
                continue;

            holdingHand = interactor;
            break;
        }
    }

    private void Update() // just for blade animation
    {
        if (bladeAnimator == null)
            return;

        if (IsUseRequested)
        {
            bladeAnimator.speed = bladePlaybackSpeed;
            return;
        }

        float deceleration = bladePlaybackSpeed / Mathf.Max(0.01f, bladeStopTime);
        bladeAnimator.speed = Mathf.MoveTowards(
            bladeAnimator.speed,
            0f,
            deceleration * Time.deltaTime
        );
    }

    public void ReportCutAdvance()
    {
        lastCutAdvanceFrame = Time.frameCount;
        TrySendCutPulse();
    }

    private void TrySendCutPulse()
    {
        if (!IsUseRequested || cutHapticAmplitude <= 0f || Time.unscaledTime < nextCutPulseTime)
            return;

        HapticsUtility.Controller controller;
        switch (holdingHand.handedness)
        {
            case InteractorHandedness.Left:
                // Preserve both notification pulses and the silence between them.
                if (ReceiverHaptics.IsNotifying)
                    return;

                controller = HapticsUtility.Controller.Left;
                break;
            case InteractorHandedness.Right:
                controller = HapticsUtility.Controller.Right;
                break;
            default:
                return;
        }

        HapticsUtility.SendHapticImpulse(cutHapticAmplitude, CutPulseDuration, controller);
        nextCutPulseTime = Time.unscaledTime + CutPulseInterval;
    }

    private void LateUpdate()
    {
        if (cuttingAudioSource == null || !cuttingAudioSource.isActiveAndEnabled)
        {
            return;
        }

        // All cutting paths report progress in Update before the audio is checked.
        bool isCutting = IsUseRequested && lastCutAdvanceFrame == Time.frameCount;
        if (isCutting)
        {
            if (cuttingAudioSource.isPlaying)
                return;

            AudioClip clip = GameAudioManager.ResolveSfx("Cutter", originalCuttingClip, out float gain);
            if (clip == null)
                return;

            cuttingAudioSource.volume = originalCuttingVolume * gain;
            if (cuttingAudioPaused && cuttingAudioSource.clip == clip)
            {
                cuttingAudioSource.UnPause();
            }
            else
            {
                cuttingAudioSource.clip = clip;
                cuttingAudioSource.Play();
            }
            cuttingAudioPaused = false;
        }
        else if (cuttingAudioSource.isPlaying)
        {
            cuttingAudioSource.Pause();
            cuttingAudioPaused = true;
        }
    }

    public void EmitCutSparks(Vector3 contactPoint, Vector3 outward)
    {
        if (cutSparks == null)
            return;

        cutSparks.transform.SetPositionAndRotation(
            contactPoint, Quaternion.FromToRotation(Vector3.forward, outward));
        cutSparks.Emit(15);
    }

    private void OnDisable()
    {
        grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
        grabInteractable.selectExited.RemoveListener(OnSelectExited);
        grabInteractable.activated.RemoveListener(OnActivated);
        grabInteractable.deactivated.RemoveListener(OnDeactivated);

        holdingHand = null;
        useRequested = false;
        lastCutAdvanceFrame = -1;
        cuttingAudioPaused = false;

        if (cuttingAudioSource != null)
            cuttingAudioSource.Stop();
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        // In this rig, non-socket selectors are the player's hand interactors.
        if (args.interactorObject is XRSocketInteractor)
            return;

        holdingHand = args.interactorObject;
        nextCutPulseTime = 0f;
        useRequested = false;
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        // Releasing the tool always cancels use by that hand.
        if (ReferenceEquals(holdingHand, args.interactorObject))
        {
            holdingHand = null;
            useRequested = false;
        }
    }

    private void OnActivated(ActivateEventArgs args)
    {
        // Only the hand currently holding the tool may activate it.
        if (!InGamePauseMenu.IsOpen && holdingHand != null &&
            ReferenceEquals(holdingHand, args.interactorObject))
        {
            ActivationSequence++;
            useRequested = true;
        }
    }

    private void OnDeactivated(DeactivateEventArgs args)
    {
        if (ReferenceEquals(holdingHand, args.interactorObject))
            useRequested = false;
    }
}

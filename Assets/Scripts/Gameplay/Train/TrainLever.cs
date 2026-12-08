using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

public sealed class TrainLever : XRSimpleInteractable
{
    private enum LeverState { Off, Charged, Ready }

    [SerializeField] private FurnaceController furnace;
    [SerializeField] private Transform model;
    [SerializeField] private float chargedZAngle = -35f;
    [SerializeField] private float pulledZAngle = 35f;
    [SerializeField, Min(0.01f)] private float tiltDuration = 0.45f;

    [Header("Indicator Materials")]
    [SerializeField] private Material offMaterial;
    [SerializeField] private Material chargedMaterial;
    [SerializeField] private Material readyMaterial;

    [Header("Unlock Audio")]
    [SerializeField] private AudioSource unlockAudio;
    [SerializeField] private AudioClip unlockClip;

    private Transform handle;
    private Renderer lens;
    private Renderer ring;
    private Quaternion restingRotation;
    private Quaternion chargedRotation;
    private Quaternion pulledRotation;
    private GameSessionState session;
    private LeverState state;
    private BoxCollider gripCollider;
    private Transform hand;
    private Vector3 gripOffset;
    private Vector3 pullStartDirection;
    private Coroutine tilt;

    protected override void Awake()
    {
        if (furnace == null || model == null ||
            offMaterial == null || chargedMaterial == null || readyMaterial == null)
        {
            Debug.LogError("Assign the furnace, lever model and all three indicator materials.", this);
            base.Awake();
            enabled = false;
            return;
        }

        Transform indicator = null;
        foreach (Transform part in model.GetComponentsInChildren<Transform>(true))
        {
            switch (part.name)
            {
                case "Handle":
                case "handle":
                    // Prefer the exported pivot group when both the group and mesh are present.
                    if (handle == null || part.name == "Handle")
                        handle = part;
                    break;
                case "IndicatorLens":
                    indicator = part;
                    lens = part.GetComponent<Renderer>();
                    break;
                case "LeverLightRing":
                    ring = part.GetComponent<Renderer>();
                    break;
            }
        }

        if (handle == null || lens == null || ring == null)
        {
            Debug.LogError("Train lever model needs a handle, IndicatorLens and LeverLightRing.", this);
            base.Awake();
            enabled = false;
            return;
        }

        // Older exports have the lens beside the handle instead of inside its pivot.
        if (!indicator.IsChildOf(handle))
            indicator.SetParent(handle, true);

        restingRotation = handle.localRotation;
        Vector3 chargedAngles = handle.localEulerAngles;
        chargedAngles.z = chargedZAngle;
        chargedRotation = Quaternion.Euler(chargedAngles);
        chargedAngles.z = pulledZAngle;
        pulledRotation = Quaternion.Euler(chargedAngles);

        gripCollider = indicator.gameObject.AddComponent<BoxCollider>();
        Bounds gripBounds = lens.localBounds;
        gripCollider.center = gripBounds.center;
        gripCollider.size = gripBounds.size * 1.25f;
        gripCollider.isTrigger = true;
        colliders.Add(gripCollider);
        base.Awake();
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        furnace.StateChanged += OnFurnaceStateChanged;
        session = GameSessionState.Instance;
        if (session != null)
            session.OnPhaseChanged += OnSessionPhaseChanged;

        state = session != null && session.Phase == GamePhase.TrainReady
            ? LeverState.Ready
            : furnace.State.GoalsMet ? LeverState.Charged : LeverState.Off;

        ApplyLights();
        handle.localRotation = session != null && session.Phase == GamePhase.Finished
            ? pulledRotation
            : state == LeverState.Off ? restingRotation : chargedRotation;
    }

    protected override void OnDisable()
    {
        if (furnace != null)
            furnace.StateChanged -= OnFurnaceStateChanged;
        if (session != null)
            session.OnPhaseChanged -= OnSessionPhaseChanged;
        session = null;

        StopAllCoroutines();
        tilt = null;
        hand = null;
        base.OnDisable();
    }

    private void OnFurnaceStateChanged(FurnaceState furnaceState)
    {
        if (state != LeverState.Off || !furnaceState.GoalsMet)
            return;

        state = LeverState.Charged;
        ApplyLights();
        tilt = StartCoroutine(TiltHandle(chargedRotation));
    }

    private void OnSessionPhaseChanged(GamePhase phase)
    {
        if (phase != GamePhase.TrainReady || state == LeverState.Ready)
            return;

        state = LeverState.Ready;
        ApplyLights();
        if (unlockAudio != null && unlockClip != null)
            unlockAudio.PlayOneShot(unlockClip);
    }

    private void ApplyLights()
    {
        Material material = state switch
        {
            LeverState.Charged => chargedMaterial,
            LeverState.Ready => readyMaterial,
            _ => offMaterial
        };
        lens.sharedMaterial = material;
        ring.sharedMaterial = material;
    }

    public override bool IsSelectableBy(IXRSelectInteractor interactor)
    {
        if (state != LeverState.Ready || session == null || !session.IsServer ||
            session.Phase != GamePhase.TrainReady || tilt != null)
            return false;

        Vector3 handPosition = interactor.transform.position;
        bool nearHand = interactor is XRDirectInteractor ||
            (interactor is NearFarInteractor &&
             (gripCollider.ClosestPoint(handPosition) - handPosition).sqrMagnitude <= 0.15f * 0.15f);
        return (IsSelected(interactor) || nearHand) && base.IsSelectableBy(interactor);
    }

    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        hand = args.interactorObject.transform;
        Vector3 gripPosition = gripCollider.transform.TransformPoint(gripCollider.center);
        gripOffset = handle.parent.InverseTransformVector(gripPosition - hand.position);
        pullStartDirection = GetPullDirection();
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        base.OnSelectExited(args);
        hand = null;
        if (isActiveAndEnabled && session != null && session.Phase == GamePhase.TrainReady)
            tilt = StartCoroutine(TiltHandle(chargedRotation));
    }

    private void LateUpdate()
    {
        if (hand == null || session == null || session.Phase != GamePhase.TrainReady)
            return;

        Vector3 direction = GetPullDirection();
        if (direction.sqrMagnitude < 0.000001f)
            return;

        float travel = Mathf.DeltaAngle(chargedZAngle, pulledZAngle);
        float angle = Vector3.SignedAngle(pullStartDirection, direction, Vector3.forward);
        float progress = Mathf.Clamp01(angle / travel);
        handle.localRotation = Quaternion.Slerp(chargedRotation, pulledRotation, progress);

        if (progress >= 1f)
            session.TryDepart();
    }

    private Vector3 GetPullDirection()
    {
        Vector3 direction = handle.parent.InverseTransformPoint(hand.position)
            + gripOffset - handle.localPosition;
        direction.z = 0f;
        return direction;
    }

    private IEnumerator TiltHandle(Quaternion target)
    {
        Quaternion start = handle.localRotation;
        for (float time = 0f; time < tiltDuration; time += Time.deltaTime)
        {
            float blend = Mathf.SmoothStep(0f, 1f, time / tiltDuration);
            handle.localRotation = Quaternion.Slerp(start, target, blend);
            yield return null;
        }

        handle.localRotation = target;
        tilt = null;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;

[RequireComponent(typeof(FurnaceController))]
public class FurnacePushButton : MonoBehaviour
{
    [SerializeField] private Transform furnaceModel;
    [SerializeField, Min(0.001f)] private float travel = 0.016f;

    private readonly List<IXRInteractor> interactors = new();
    private Dictionary<IXRInteractor, (Vector3 Point, bool InContact)> currentTips = new();
    private Dictionary<IXRInteractor, (Vector3 Point, bool InContact)> previousTips = new();
    private XRInteractionManager interactionManager;
    private FurnaceController furnace;
    private Transform buttonCap;
    private Transform buttonSurface;
    private Bounds surfaceBounds;
    private Vector3 releasedPosition;
    private bool pressed;

    private void Awake()
    {
        furnace = GetComponent<FurnaceController>();
        buttonCap = furnaceModel != null ? furnaceModel.Find("ButtonAssembly/ButtonCap") : null;
        if (buttonCap != null)
            releasedPosition = buttonCap.localPosition;

        buttonSurface = buttonCap != null ? buttonCap.Find("button") : null;
        if (buttonSurface == null || !buttonSurface.TryGetComponent(out MeshFilter surfaceMesh))
        {
            Debug.LogError("The furnace button cap mesh is missing.", this);
            enabled = false;
            return;
        }

        surfaceBounds = surfaceMesh.sharedMesh.bounds;
    }

    private void LateUpdate()
    {
        if (interactionManager == null)
            interactionManager = FindFirstObjectByType<XRInteractionManager>();

        if (interactionManager == null)
            return;

        interactionManager.GetRegisteredInteractors(interactors);
        currentTips.Clear();

        // Measure against the cap's resting face even while the visible cap moves.
        Vector3 capDisplacement = buttonCap.parent.TransformVector(buttonCap.localPosition - releasedPosition);
        float surfaceScale = buttonSurface.TransformVector(Vector3.up).magnitude;
        float depth = 0f;
        foreach (var interactor in interactors)
        {
            Vector3 tip;
            switch (interactor)
            {
                case XRPokeInteractor poke:
                    tip = poke.GetAttachTransform(null).position;
                    break;
                case NearFarInteractor nearFar:
                    var caster = nearFar.nearInteractionCaster as InteractionCasterBase;
                    tip = caster != null && caster.castOrigin != null
                        ? caster.castOrigin.position
                        : nearFar.transform.position;
                    break;
                case XRDirectInteractor direct:
                    tip = direct.transform.position;
                    break;
                default:
                    continue;
            }

            Vector3 point = buttonSurface.InverseTransformPoint(tip + capDisplacement);
            float penetration = (surfaceBounds.max.y - point.y) * surfaceScale;
            bool inContact = penetration > 0f && penetration <= travel + 0.04f &&
                IsOverCap(point) && previousTips.TryGetValue(interactor, out var previous) &&
                (previous.InContact || CrossedCapFace(previous.Point, point));

            currentTips[interactor] = (point, inContact);
            if (inContact)
                depth = Mathf.Max(depth, penetration);
        }

        (previousTips, currentTips) = (currentTips, previousTips);
        Vector3 pressDirection = buttonSurface.TransformDirection(Vector3.down);
        buttonCap.localPosition = releasedPosition +
            buttonCap.parent.InverseTransformVector(pressDirection * Mathf.Min(depth, travel));

        if (pressed)
        {
            if (depth <= travel * 0.25f)
                pressed = false;
        }
        else if (depth >= travel * 0.75f)
        {
            pressed = true;
            furnace.RequestActivation();
        }
    }

    private bool CrossedCapFace(Vector3 previous, Vector3 current)
    {
        float face = surfaceBounds.max.y;
        if (previous.y < face)
            return false;

        // Check the crossing between frames so a fast poke can still press the cap.
        float crossing = (previous.y - face) / (previous.y - current.y);
        return IsOverCap(Vector3.Lerp(previous, current, crossing));
    }

    private bool IsOverCap(Vector3 point)
    {
        return point.x >= surfaceBounds.min.x && point.x <= surfaceBounds.max.x &&
            point.z >= surfaceBounds.min.z && point.z <= surfaceBounds.max.z;
    }

    private void OnDisable()
    {
        if (buttonCap != null)
            buttonCap.localPosition = releasedPosition;
        previousTips.Clear();
        currentTips.Clear();
        pressed = false;
    }
}

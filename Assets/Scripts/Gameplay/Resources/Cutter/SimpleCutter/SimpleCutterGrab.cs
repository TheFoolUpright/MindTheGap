using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

// Holding this backup tool powers the blade. CutterTool still owns the hand and socket state.
public sealed class SimpleCutterGrab : XRGrabInteractable
{
    protected override void OnSelectEntered(SelectEnterEventArgs args)
    {
        base.OnSelectEntered(args);
        if (args.interactorObject is XRSocketInteractor ||
            !(args.interactorObject is IXRActivateInteractor hand))
            return;

        base.OnActivated(new ActivateEventArgs { interactorObject = hand, interactableObject = this });
    }

    protected override void OnSelectExited(SelectExitEventArgs args)
    {
        if (!(args.interactorObject is XRSocketInteractor) &&
            args.interactorObject is IXRActivateInteractor hand)
            base.OnDeactivated(new DeactivateEventArgs { interactorObject = hand, interactableObject = this });

        base.OnSelectExited(args);
    }

    protected override void OnActivated(ActivateEventArgs args)
    {
        // A separate trigger press has no effect while the grip controls power.
    }

    protected override void OnDeactivated(DeactivateEventArgs args)
    {
        // Releasing the trigger must not stop a held saw.
    }
}

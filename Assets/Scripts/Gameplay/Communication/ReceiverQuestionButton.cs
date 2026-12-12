using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

// Explorer side: pressing the trigger while holding the receiver
// sends the Question symbol back to the Navigator.
[RequireComponent(typeof(XRGrabInteractable))]
public class ReceiverQuestionButton : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private XRGrabInteractable grabInteractable;
    [SerializeField] private ReceiverController receiverController;

    [Header("Button")]
    [Tooltip("Seconds before another Question can be sent.")]
    [SerializeField] private float cooldown = 0.5f;

    [Tooltip("Optional: the model's side button, nudged inward on press.")]
    [SerializeField] private Transform buttonVisual;
    [SerializeField] private Vector3 pressOffset = new(-0.004f, 0f, 0f);
    [SerializeField] private float pressDuration = 0.12f;

    private float nextAllowedTime;
    private Vector3 buttonRestPosition;
    private Coroutine pressRoutine;

    private void Awake()
    {
        if (grabInteractable == null)
            grabInteractable = GetComponent<XRGrabInteractable>();

        if (receiverController == null)
            receiverController = GetComponent<ReceiverController>();

        if (buttonVisual != null)
            buttonRestPosition = buttonVisual.localPosition;
    }

    private void OnEnable()
    {
        grabInteractable.activated.AddListener(OnActivated);
    }

    private void OnDisable()
    {
        grabInteractable.activated.RemoveListener(OnActivated);
    }

    private void OnActivated(ActivateEventArgs args)
    {
        if (InGamePauseMenu.IsOpen || Time.time < nextAllowedTime)
            return;

        nextAllowedTime = Time.time + cooldown;

        AnimateButton();

        ReceiverNetworkState network = ReceiverNetworkState.Instance;

        if (network != null && network.IsSpawned)
        {
            network.SendExplorerSymbol(ReceiverSymbols.Question);
        }
        else if (receiverController != null)
        {
            // No network (testing a scene on its own): show it locally.
            receiverController.AddSymbol(ReceiverSymbols.Question, true, System.DateTime.UtcNow);
        }
    }

    private void AnimateButton()
    {
        if (buttonVisual == null)
            return;

        if (pressRoutine != null)
            StopCoroutine(pressRoutine);

        pressRoutine = StartCoroutine(PressRoutine());
    }

    private IEnumerator PressRoutine()
    {
        buttonVisual.localPosition = buttonRestPosition + pressOffset;
        yield return new WaitForSeconds(pressDuration);
        buttonVisual.localPosition = buttonRestPosition;
        pressRoutine = null;
    }
}

using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

[RequireComponent(typeof(ReceiverController))]
public class ReceiverHaptics : MonoBehaviour
{
    [Header("Left Controller Notification")]
    [SerializeField, Range(0f, 1f)] private float amplitude = 0.35f;
    [Tooltip("Length of each pulse in seconds.")]
    [SerializeField, Min(0f)] private float duration = 0.12f;
    [Tooltip("Silence between pulses in seconds.")]
    [SerializeField, Min(0.03f)] private float pulseGap = 0.10f;

    private ReceiverController receiver;
    private int pendingNotifications;

    internal static bool IsNotifying { get; private set; }

    private void Awake()
    {
        receiver = GetComponent<ReceiverController>();
    }

    private void OnEnable()
    {
        receiver.OnSymbolReceived += OnSymbolReceived;
    }

    private void OnDisable()
    {
        receiver.OnSymbolReceived -= OnSymbolReceived;
        StopAllCoroutines();
        pendingNotifications = 0;
        IsNotifying = false;
    }

    private void OnSymbolReceived(string symbol)
    {
        if (amplitude <= 0f || duration <= 0f)
            return;

        // Keep rapid messages in order instead of overlapping their pulses.
        pendingNotifications++;
        if (pendingNotifications == 1)
            StartCoroutine(PlayNotifications());
    }

    private IEnumerator PlayNotifications()
    {
        IsNotifying = true;

        while (pendingNotifications > 0)
        {
            // Let the last cut pulse finish and keep consecutive pairs distinct.
            yield return new WaitForSecondsRealtime(0.10f);

            for (int pulse = 0; pulse < 2; pulse++)
            {
                HapticsUtility.SendHapticImpulse(amplitude, duration, HapticsUtility.Controller.Left);
                yield return new WaitForSecondsRealtime(duration + pulseGap);
            }

            pendingNotifications--;
        }

        IsNotifying = false;
    }
}

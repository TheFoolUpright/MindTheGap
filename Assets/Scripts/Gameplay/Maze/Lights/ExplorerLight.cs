
using UnityEngine;

public class ExplorerLight : MazeLight
{
    [Header("Light Components")]
    [SerializeField] private Light lightSource;

    // Optional visual indicator for a broken light.
    [SerializeField] private GameObject brokenIndicator;

    [Header("Lamp Visuals")]
    [Tooltip("The lamp's glowing face. Its material changes with the light's state.")]
    [SerializeField] private Renderer lensRenderer;

    [SerializeField] private Material lensOnMaterial;
    [SerializeField] private Material lensOffMaterial;
    [SerializeField] private Material lensBrokenMaterial;

    [Tooltip("Visible cone under the lamp, shown only while the light is on.")]
    [SerializeField] private GameObject beam;

    [Header("Light Audio")]
    [SerializeField] private AudioSource switchAudio;
    [SerializeField] private AudioSource humAudio;
    [SerializeField] private AudioClip switchOnClip;
    [SerializeField] private AudioClip switchOffClip;

    protected override void OnEnable()
    {
        base.OnEnable();
        if (Application.isPlaying && CurrentState == MazeLightState.On && humAudio != null)
            humAudio.Play();
    }

    private void OnDisable() => StopAudio();

    private void StopAudio()
    {
        if (humAudio != null)
            humAudio.Stop();
        if (switchAudio != null)
            switchAudio.Stop();
    }

    protected override void OnStateChanged(MazeLightState previous, MazeLightState current)
    {
        if (current == MazeLightState.On)
        {
            double humStart = AudioSettings.dspTime;
            if (switchAudio != null && switchOnClip != null)
            {
                switchAudio.Stop();
                switchAudio.PlayOneShot(switchOnClip);
                humStart += switchOnClip.length;
            }
            if (humAudio != null)
                humAudio.PlayScheduled(humStart);
        }
        else if (previous == MazeLightState.On)
        {
            StopAudio();
            if (current == MazeLightState.Off && switchAudio != null && switchOffClip != null)
                switchAudio.PlayOneShot(switchOffClip);
        }
    }

    protected override void UpdateAppearance()
    {
        bool on = CurrentState == MazeLightState.On;

        // Only an On light should emit light.
        if (lightSource != null)
        {
            lightSource.enabled = on;
        }

        if (beam != null && beam != gameObject)
        {
            beam.SetActive(on);
        }

        if (lensRenderer != null)
        {
            Material lens =
                CurrentState == MazeLightState.On ? lensOnMaterial :
                CurrentState == MazeLightState.Broken ? lensBrokenMaterial :
                lensOffMaterial;

            if (lens != null)
                lensRenderer.sharedMaterial = lens;
        }

        // Optional broken-light visual.
        if (brokenIndicator != null && IsSafeBrokenIndicator())
        {
            brokenIndicator.SetActive(
                CurrentState == MazeLightState.Broken
            );
        }
    }

    // Prevent the broken indicator from hiding the lamp itself.
    private bool IsSafeBrokenIndicator()
    {
        bool hidesLamp =
            brokenIndicator == gameObject ||
            transform.IsChildOf(brokenIndicator.transform) ||
            (lightSource != null &&
             lightSource.transform.IsChildOf(brokenIndicator.transform));

        if (hidesLamp)
        {
            Debug.LogWarning(
                $"{name}: Broken Indicator would hide the light itself. " +
                "Assign a separate child object instead.",
                this
            );
        }

        return !hidesLamp;
    }

    [ContextMenu("Preview Light/On")]
    private void PreviewOn()
    {
        if (Application.isPlaying)
            SetState(MazeLightState.On);
    }

    [ContextMenu("Preview Light/Off")]
    private void PreviewOff()
    {
        if (Application.isPlaying)
            SetState(MazeLightState.Off);
    }

    [ContextMenu("Preview Light/Broken")]
    private void PreviewBroken()
    {
        if (Application.isPlaying)
            SetState(MazeLightState.Broken);
    }

    [ContextMenu("Preview Light/Reset for Refresh")]
    private void PreviewReset()
    {
        if (Application.isPlaying)
            ResetForRefresh();
    }
}

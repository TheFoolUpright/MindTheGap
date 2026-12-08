
using System.Collections;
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

    // Intensity multipliers timed to the transients in LightSwitchOn.wav, in seconds.
    private static readonly AnimationCurve StartupIntensity = new AnimationCurve(
        new Keyframe(0f, 0.35f), new Keyframe(0.08f, 0.95f),
        new Keyframe(0.47f, 0.95f), new Keyframe(0.54f, 0.48f),
        new Keyframe(0.65f, 0.95f), new Keyframe(0.77f, 0.36f),
        new Keyframe(0.85f, 0.95f), new Keyframe(0.96f, 0.52f),
        new Keyframe(1.05f, 0.9f), new Keyframe(1.35f, 1f));

    private Coroutine startupFlicker;
    private float steadyIntensity;
    private LightDiscoAnomaly disco;

    internal Light LightSource => lightSource;
    internal bool IsStartingUp => startupFlicker != null;

    private void Awake() => disco = GetComponent<LightDiscoAnomaly>();

    protected override void OnEnable()
    {
        base.OnEnable();
        if (Application.isPlaying && CurrentState == MazeLightState.On && humAudio != null)
            humAudio.Play();
    }

    private void OnDisable()
    {
        StopPresentation();
        if (disco != null)
            disco.StopEffect();
    }

    private void StopPresentation()
    {
        if (startupFlicker != null)
        {
            StopCoroutine(startupFlicker);
            startupFlicker = null;
            if (lightSource != null)
                lightSource.intensity = steadyIntensity;
        }
        if (humAudio != null)
            humAudio.Stop();
        if (switchAudio != null)
            switchAudio.Stop();
    }

    protected override void OnStateChanged(MazeLightState previous, MazeLightState current)
    {
        if (current == MazeLightState.On)
        {
            PlayStartup();
        }

        if (disco != null && disco.isActiveAndEnabled)
            disco.HandleLightStateChanged(current);
        else if (previous == MazeLightState.On)
        {
            StopPresentation();
            if (current == MazeLightState.Off && switchAudio != null && switchOffClip != null)
                switchAudio.PlayOneShot(switchOffClip);
        }
    }

    private void PlayStartup()
    {
        if (switchAudio == null || switchOnClip == null)
        {
            if (humAudio != null)
                humAudio.Play();
            return;
        }

        // Use the same audio clock for the switch sound, flicker, and start of the hum.
        double startsAt = AudioSettings.dspTime + 0.06;
        float duration = switchOnClip.length / Mathf.Max(switchAudio.pitch, 0.01f);
        switchAudio.Stop();
        switchAudio.clip = switchOnClip;
        switchAudio.PlayScheduled(startsAt);
        if (humAudio != null)
            humAudio.PlayScheduled(startsAt + duration);
        if (lightSource != null)
        {
            steadyIntensity = lightSource.intensity;
            startupFlicker = StartCoroutine(Flicker(startsAt, duration));
        }
    }

    private IEnumerator Flicker(double startsAt, float duration)
    {
        // Apply the ignition brightness immediately, then follow the audio once it starts.
        float elapsed = 0f;
        do
        {
            lightSource.intensity = steadyIntensity *
                Mathf.Clamp01(StartupIntensity.Evaluate(elapsed));
            yield return null;
            elapsed = Mathf.Max(0f, (float)(AudioSettings.dspTime - startsAt));
        } while (elapsed < duration);

        lightSource.intensity = steadyIntensity;
        startupFlicker = null;
    }

    protected override void UpdateAppearance() => RefreshVisuals();

    internal void RefreshVisuals()
    {
        bool on = CurrentState == MazeLightState.On || (disco != null && disco.IsPreviewing);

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
            brokenIndicator.SetActive(!on && CurrentState == MazeLightState.Broken);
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

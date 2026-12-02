
using UnityEngine;

public class ExplorerLight : MonoBehaviour
{
    [Header("Light Identity")]
    [SerializeField] private int lightId;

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

    [Header("Light State")]
    [SerializeField]
    private MazeLightState currentState =
    MazeLightState.Off;

    public int LightId => lightId;
    public MazeLightState CurrentState => currentState;

    // Called by ExplorerMazeBuilder.
    public void Configure(int id)
    {
        lightId = id;
        ResetForRefresh();
    }

    private void OnEnable()
    {
        UpdateAppearance();
    }

    public void SetState(MazeLightState newState)
    {
        // Broken lights cannot be switched back on or off.
        if (currentState == MazeLightState.Broken &&
            newState != MazeLightState.Broken)
        {
            return;
        }

        currentState = newState;
        UpdateAppearance();
    }

    // Used when a new maze cycle begins.
    public void ResetForRefresh()
    {
        currentState = MazeLightState.Off;
        UpdateAppearance();
    }

    private void UpdateAppearance()
    {
        bool on = currentState == MazeLightState.On;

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
                currentState == MazeLightState.On ? lensOnMaterial :
                currentState == MazeLightState.Broken ? lensBrokenMaterial :
                lensOffMaterial;

            if (lens != null)
                lensRenderer.sharedMaterial = lens;
        }

        // Optional broken-light visual.
        if (brokenIndicator != null && IsSafeBrokenIndicator())
        {
            brokenIndicator.SetActive(
                currentState == MazeLightState.Broken
            );
        }
    }

    // The broken indicator must be a separate child object. If it is this
    // object (or a parent of the Light), hiding it would hide the whole lamp,
    // including the Point Light, so the light could never be seen.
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

    // Temporary testing commands.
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

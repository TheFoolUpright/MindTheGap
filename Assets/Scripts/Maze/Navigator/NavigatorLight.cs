
using UnityEngine;
using UnityEngine.UI;

public class NavigatorLight : MazeLight
{
    [Header("UI References")]
    [SerializeField] private Image nodeImage;
    [SerializeField] private Image iconImage;
    [SerializeField] private GameObject brokenOverlay;

    [Header("On Appearance")]
    [SerializeField]
    private Color onColor =
        new Color(1f, 0.8f, 0.2f);

    [Header("Off Appearance")]
    [SerializeField]
    private Color offColor =
        new Color(0.4f, 0.45f, 0.5f);

    [Header("Broken Appearance")]
    [SerializeField]
    private Color brokenColor =
        new Color(0.65f, 0.15f, 0.15f);

    protected override void UpdateAppearance()
    {
        Color color = CurrentState switch
        {
            MazeLightState.On => onColor,
            MazeLightState.Off => offColor,
            MazeLightState.Broken => brokenColor,
            _ => offColor
        };

        // Only the node is tinted.
        // The icon retains its own colour.
        if (nodeImage != null)
            nodeImage.color = color;

        if (brokenOverlay != null)
        {
            brokenOverlay.SetActive(
                CurrentState == MazeLightState.Broken
            );
        }
    }

    [ContextMenu("Preview Light/On")]
    private void PreviewOn()
    {
        ResetForRefresh();
        SetState(MazeLightState.On);
    }

    [ContextMenu("Preview Light/Off")]
    private void PreviewOff()
    {
        SetState(MazeLightState.Off);
    }

    [ContextMenu("Preview Light/Broken")]
    private void PreviewBroken()
    {
        SetState(MazeLightState.Broken);
    }

    [ContextMenu("Preview Light/Reset for Refresh")]
    private void PreviewReset()
    {
        ResetForRefresh();
    }
}

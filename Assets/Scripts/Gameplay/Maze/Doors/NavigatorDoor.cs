
using UnityEngine;
using UnityEngine.UI;

public class NavigatorDoor : MazeDoor
{
    [Header("Door Appearance")]
    [SerializeField] private Image segmentImage;
    [SerializeField] private Image nodeImage;
    [SerializeField] private Image iconImage;

    [SerializeField] private Sprite closedIcon;
    [SerializeField] private Sprite openIcon;

    [SerializeField]
    private Color closedColor =
        new Color(0.8f, 0.5f, 0.2f);

    [SerializeField]
    private Color openColor =
        new Color(0.2f, 0.8f, 0.5f);

    public void ToggleState()
    {
        SetState(CurrentState == MazeDoorState.Closed
            ? MazeDoorState.Open
            : MazeDoorState.Closed);
    }

    protected override void UpdateAppearance()
    {
        bool isClosed = CurrentState == MazeDoorState.Closed;

        // Hide the line when the door opens.
        if (segmentImage != null)
            segmentImage.enabled = isClosed;

        // Change the circular node color.
        if (nodeImage != null)
            nodeImage.color = isClosed ? closedColor : openColor;

        // Change the door icon.
        if (iconImage != null)
            iconImage.sprite = isClosed ? closedIcon : openIcon;
    }

    [ContextMenu("Preview Door/Open")]
    private void PreviewOpen()
    {
        SetState(MazeDoorState.Open);
    }

    [ContextMenu("Preview Door/Closed")]
    private void PreviewClosed()
    {
        SetState(MazeDoorState.Closed);
    }
}

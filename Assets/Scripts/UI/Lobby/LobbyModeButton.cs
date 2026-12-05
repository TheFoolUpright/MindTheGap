using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class LobbyModeButton : Button
{
    [Header("Active choice colors")]
    [SerializeField] private Color activeFill = new Color32(119, 98, 141, 255);
    [SerializeField] private Color activePressedFill = new Color32(43, 35, 51, 255);
    [SerializeField] private Color activeText = new Color32(255, 243, 214, 255);

    [SerializeField] private Color disabledText = new Color32(66, 66, 66, 255);

    private bool pointerInside;
    private bool selectedByPointer;
    private ColorBlock idleColors;
    private Color idleText;
    private bool activeMode;
    private TextMeshProUGUI label;

    protected override void OnEnable()
    {
        if (Application.isPlaying && label == null)
        {
            label = GetComponentInChildren<TextMeshProUGUI>(true);
            idleColors = colors;
            if (label != null)
                idleText = label.color;
        }

        base.OnEnable();
    }

    public void SetActiveMode(bool active)
    {
        if (activeMode == active)
            return;

        activeMode = active;
        var palette = idleColors;
        if (active)
        {
            palette.normalColor = activeFill;
            palette.pressedColor = activePressedFill;
        }

        colors = palette;
        DoStateTransition(currentSelectionState, true);
    }

    public override void OnSelect(BaseEventData eventData)
    {
        selectedByPointer = eventData is PointerEventData || pointerInside;
        base.OnSelect(eventData);
    }

    public override void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        base.OnPointerEnter(eventData);
    }

    public override void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        base.OnPointerExit(eventData);
    }

    protected override void OnDisable()
    {
        pointerInside = false;
        base.OnDisable();
    }

    protected override void DoStateTransition(SelectionState state, bool instant)
    {
        // Unity's focused-button state persists after a click and takes precedence over hover.
        if (state == SelectionState.Selected && selectedByPointer)
            state = pointerInside ? SelectionState.Highlighted : SelectionState.Normal;

        if (label != null)
        {
            bool darkFill = activeMode && (state == SelectionState.Normal || state == SelectionState.Pressed);
            label.color = state == SelectionState.Disabled ? disabledText : darkFill ? activeText : idleText;
        }

        base.DoStateTransition(state, instant);
    }
}

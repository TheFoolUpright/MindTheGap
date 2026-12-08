
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ReceiverDisplay : MonoBehaviour
{
    [System.Serializable]
    private struct SymbolSprite
    {
        public string symbolId;
        public Sprite sprite;
    }

    [System.Serializable]
    private struct MessageSlot
    {
        public Image background;
        public Image symbol;
        public TMP_Text timestamp;
    }

    [Header("References")]
    [SerializeField] private ReceiverController receiverController;
    [SerializeField] private MessageSlot[] messageSlots = new MessageSlot[3];

    [Header("Message Colors")]
    [SerializeField] private Color sentColor = new(0.52f, 0.30f, 0.73f);
    [SerializeField] private Color receivedColor = new(0.72f, 0.34f, 0.12f);

    [Header("Symbol Sprites")]
    [SerializeField] private SymbolSprite[] symbolSprites;

    private readonly Dictionary<string, Sprite> spriteLookup = new();

    internal int VisibleMessageCount => messageSlots.Length;

    internal Sprite GetDisplayedSymbol(int historyIndex)
    {
        Image image = messageSlots[messageSlots.Length - 1 - historyIndex].symbol;
        return image != null && image.isActiveAndEnabled ? image.sprite : null;
    }

    private void Awake()
    {
        foreach (SymbolSprite entry in symbolSprites)
        {
            if (string.IsNullOrEmpty(entry.symbolId))
                continue;

            spriteLookup[entry.symbolId] = entry.sprite;
        }
    }

    private void OnEnable()
    {
        if (receiverController == null)
            return;

        receiverController.OnHistoryChanged += UpdateDisplay;

        UpdateDisplay(receiverController.History);
    }

    private void OnDisable()
    {
        if (receiverController != null)
        {
            receiverController.OnHistoryChanged -= UpdateDisplay;
        }
    }

    private void UpdateDisplay(IReadOnlyList<ReceiverController.Message> history)
    {
        for (int i = 0; i < messageSlots.Length; i++)
        {
            MessageSlot slot = messageSlots[i];

            // Keep the empty slots in the layout so the latest message stays at the bottom.
            int historyIndex = messageSlots.Length - 1 - i;
            bool hasMessage = historyIndex < history.Count;
            slot.background.enabled = hasMessage;
            slot.timestamp.enabled = hasMessage;
            if (!hasMessage)
            {
                slot.symbol.enabled = false;
                continue;
            }

            ReceiverController.Message message = history[historyIndex];
            spriteLookup.TryGetValue(message.Symbol, out Sprite sprite);
            slot.symbol.sprite = sprite;
            slot.symbol.enabled = sprite != null;

            slot.background.color = message.IsOutgoing ? sentColor : receivedColor;
            Vector3 scale = slot.background.rectTransform.localScale;
            scale.x = Mathf.Abs(scale.x) * (message.IsOutgoing ? 1f : -1f);
            slot.background.rectTransform.localScale = scale;

            slot.timestamp.alignment = message.IsOutgoing
                ? TextAlignmentOptions.Left
                : TextAlignmentOptions.Right;
            slot.timestamp.text = message.SentAtUtc.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }
    }
}

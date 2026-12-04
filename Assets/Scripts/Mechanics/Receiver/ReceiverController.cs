
using System;
using System.Collections.Generic;
using UnityEngine;

public class ReceiverController : MonoBehaviour
{
    public readonly struct Message
    {
        public readonly string Symbol;
        public readonly bool IsOutgoing;
        public readonly DateTime SentAtUtc;

        public Message(string symbol, bool isOutgoing, DateTime sentAtUtc)
        {
            Symbol = symbol;
            IsOutgoing = isOutgoing;
            SentAtUtc = sentAtUtc;
        }
    }

    [Header("Receiver Settings")]
    [SerializeField] private int maxHistory = 3;

    [Header("Incoming Message Audio")]
    [SerializeField] private AudioSource notificationAudio;
    [SerializeField] private AudioClip incomingMessageClip;

    // Newest message is stored at index 0.
    private readonly List<Message> history = new();

    // UI components can subscribe to this event.
    public event Action<IReadOnlyList<Message>> OnHistoryChanged;

    // Raised only for messages sent by the other player.
    public event Action<string> OnSymbolReceived;

    public IReadOnlyList<Message> History => history.AsReadOnly();

    public void AddSymbol(string symbol, bool isOutgoing, DateTime sentAtUtc)
    {
        if (!ReceiverSymbols.IsValidSymbol(symbol))
        {
            Debug.LogWarning($"Invalid receiver symbol: {symbol}");
            return;
        }

        history.Insert(0, new Message(symbol, isOutgoing, sentAtUtc));

        // Remove the oldest symbol if the history is full.
        if (history.Count > maxHistory)
        {
            history.RemoveAt(history.Count - 1);
        }

        Debug.Log($"Receiver added symbol: {symbol}");

        // Notify the UI that the displayed history changed.
        OnHistoryChanged?.Invoke(History);

        if (isOutgoing)
            return;

        if (notificationAudio != null && incomingMessageClip != null)
            notificationAudio.PlayOneShot(incomingMessageClip);

        OnSymbolReceived?.Invoke(symbol);
    }

    public void ClearHistory()
    {
        history.Clear();
        OnHistoryChanged?.Invoke(History);
    }
}

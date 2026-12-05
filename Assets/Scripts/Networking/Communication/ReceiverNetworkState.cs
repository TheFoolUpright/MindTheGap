using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

public class ReceiverNetworkState : NetworkBehaviour
{
    public static ReceiverNetworkState Instance { get; private set; }

    // Each machine has its own local receiver.
    private ReceiverController localReceiver;

    public override void OnNetworkSpawn()
    {
        Instance = this;

        Debug.Log(
            $"ReceiverNetworkState spawned. Server: {IsServer}"
        );
    }

    public override void OnNetworkDespawn()
    {
        localReceiver = null;

        if (Instance == this)
            Instance = null;
    }

    // Called by the receiver in the local gameplay scene.
    public void RegisterLocalReceiver(ReceiverController receiver)
    {
        localReceiver = receiver;

        Debug.Log(
            $"Local receiver registered: {receiver.name}"
        );
    }

    public void UnregisterLocalReceiver(ReceiverController receiver)
    {
        if (localReceiver == receiver)
            localReceiver = null;
    }

    // Public entry point for Navigator inputs.
    public void SendSymbol(string symbol)
    {
        if (!IsSpawned || !IsClient)
        {
            Debug.LogWarning("Receiver network is not ready.");
            return;
        }

        if (IsServer)
        {
            Debug.LogWarning(
                "Only the Navigator sends receiver symbols."
            );
            return;
        }

        if (!ReceiverSymbols.IsValidSymbol(symbol))
        {
            Debug.LogWarning($"Invalid symbol: {symbol}");
            return;
        }

        Debug.Log($"Navigator requested symbol: {symbol}");

        SendSymbolRpc(new FixedString32Bytes(symbol), DateTime.UtcNow.Ticks);
    }

    // Called by the Explorer's receiver button. The Explorer is the host,
    // so it delivers straight to both players without a server request.
    public void SendExplorerSymbol(string symbol)
    {
        if (!IsSpawned || !IsServer || !ReceiverSymbols.IsValidSymbol(symbol))
            return;

        DeliverSymbolRpc(new FixedString32Bytes(symbol), DateTime.UtcNow.Ticks, true);
    }

    // The request travels from Navigator to Explorer host.
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void SendSymbolRpc(
        FixedString32Bytes symbol,
        long sentAtUtcTicks,
        RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;

        // Reject messages originating from the host.
        if (sender == NetworkManager.ServerClientId)
            return;

        string symbolName = symbol.ToString();

        if (!ReceiverSymbols.IsValidSymbol(symbolName))
        {
            Debug.LogWarning(
                $"Rejected invalid symbol: {symbolName}"
            );
            return;
        }

        Debug.Log(
            $"Explorer accepted symbol: {symbolName}"
        );

        if (sentAtUtcTicks < DateTime.MinValue.Ticks || sentAtUtcTicks > DateTime.MaxValue.Ticks)
            return;

        // Relay the accepted symbol and its original send time to both players.
        DeliverSymbolRpc(symbol, sentAtUtcTicks, false);
    }

    // Runs on the Explorer host and Navigator client.
    [Rpc(SendTo.ClientsAndHost)]
    private void DeliverSymbolRpc(FixedString32Bytes symbol, long sentAtUtcTicks, bool fromExplorer)
    {
        string symbolName = symbol.ToString();

        if (localReceiver == null)
        {
            Debug.LogWarning(
                "ReceiverNetworkState has no local receiver registered."
            );
            return;
        }

        bool isOutgoing = IsServer == fromExplorer;
        var sentAtUtc = new DateTime(sentAtUtcTicks, DateTimeKind.Utc);
        localReceiver.AddSymbol(symbolName, isOutgoing, sentAtUtc);

        Debug.Log(
            $"Receiver updated with: {symbolName}"
        );
    }
}

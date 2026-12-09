
using UnityEngine;
using UnityEngine.InputSystem;

// Number keys 1-9 and 0 send receiver symbols to the Explorer.
// Replaces the old IMGUI test buttons in ReceiverNetworkState.
public class NavigatorReceiverKeyboardInput : MonoBehaviour
{
    // Index 0 = key 1 ... index 8 = key 9, index 9 = key 0. Null = unassigned.
    // (Arrow keys are already used by NavigatorKeyboardInput, so directions live on 1-4.)
    private static readonly string[] KeySymbols =
    {
        ReceiverSymbols.Up,         // 1
        ReceiverSymbols.Down,       // 2
        ReceiverSymbols.Left,       // 3
        ReceiverSymbols.Right,      // 4
        ReceiverSymbols.Enemy,      // 5
        ReceiverSymbols.Resource,   // 6
        ReceiverSymbols.Return,     // 7
        ReceiverSymbols.Approve,    // 8
        ReceiverSymbols.Disapprove, // 9
        ReceiverSymbols.Cancel      // 0
    };

    internal static string GetSymbol(int index) => KeySymbols[index];

    private void Update()
    {
        ReceiverNetworkState receiverNetwork = ReceiverNetworkState.Instance;

        // Same rule as the old buttons: Navigator client only.
        if (receiverNetwork == null ||
            !receiverNetwork.IsSpawned ||
            !receiverNetwork.IsClient ||
            receiverNetwork.IsServer)
            return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        for (int i = 0; i < KeySymbols.Length; i++)
        {
            Key key = i == 9 ? Key.Digit0 : Key.Digit1 + i;

            if (KeySymbols[i] != null && keyboard[key].wasPressedThisFrame)
                receiverNetwork.SendSymbol(KeySymbols[i]);
        }
    }
}

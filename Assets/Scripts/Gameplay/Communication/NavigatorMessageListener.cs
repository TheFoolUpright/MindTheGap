using System;
using System.IO.Ports;
using UnityEngine;

public class NavigatorMessageListener : MonoBehaviour
{
    private const int Rows = 4;
    private const int Columns = 5;
    private const int SwitchCount = 4;
    private const float PortCheckInterval = 1f;
    private const float StateTimeout = 1f;

    [SerializeField] private SerialController serial;
    [SerializeField] private NavigatorCodeEntry codeEntry;
    [SerializeField] private NavigatorMapCursorPan mapCursor;

    private int lastSwitchMask = -1;
    private float lastStateTime;
    private float nextPortCheck;
    private bool connected;
    private bool warningLed;

    private void Update()
    {
        float now = Time.unscaledTime;
        if (now >= nextPortCheck)
        {
            nextPortCheck = now + PortCheckInterval;
            if (serial != null)
            {
                bool available = Array.Exists(SerialPort.GetPortNames(), port =>
                    string.Equals(port, serial.portName, StringComparison.OrdinalIgnoreCase));
                if (serial.enabled != available)
                {
                    serial.enabled = available;
                    if (!available)
                        OnConnectionEvent(false);
                }
            }
        }

        if (lastSwitchMask >= 0 && now - lastStateTime > StateTimeout)
            ResetInputState();
    }

    // Called by Ardity for each newline-terminated Arduino message.
    private void OnMessageArrived(string message)
    {
        string[] fields = message.Trim().Split('|');
        if (fields.Length != 3)
            return;

        if (fields[0] == "STATE" &&
            int.TryParse(fields[1], out int switchMask) && switchMask >= 0 && switchMask < (1 << SwitchCount) &&
            int.TryParse(fields[2], out int matrixMask) && matrixMask >= 0 && matrixMask < (1 << (Rows * Columns)))
        {
            ApplyState(switchMask, matrixMask);
        }
        else if (fields[0] == "BTN" && fields[2] == "DOWN" && TryReadButton(fields[1], out int row, out int column))
        {
            PressButton(row, column);
        }
    }

    private void OnConnectionEvent(bool success)
    {
        connected = success;
        warningLed = false;
        ResetInputState();
        if (success)
            Debug.Log($"Navigator controller connected on {serial.portName}.", this);
    }

    private void ResetInputState()
    {
        lastSwitchMask = -1;
        mapCursor?.SetControllerDirection(Vector2.zero);
    }

    private void ApplyState(int switchMask, int matrixMask)
    {
        lastStateTime = Time.unscaledTime;
        if (codeEntry != null)
        {
            for (int i = 0; i < SwitchCount; i++)
            {
                int bit = 1 << i;
                if (lastSwitchMask < 0 || ((lastSwitchMask ^ switchMask) & bit) != 0)
                {
                    // A2 is physically leftmost. The leftmost displayed bit is index 3.
                    int displayIndex = SwitchCount - 1 - i;
                    bool isOn = (switchMask & bit) != 0;
                    if (((codeEntry.ToggleMask & (1 << displayIndex)) != 0) != isOn)
                        codeEntry.SetSwitchState(displayIndex, isOn);
                }
            }
        }
        lastSwitchMask = switchMask;

        // Right pad: R4C1 Down, R4C2 Left, R4C3 Up, R4C4 Right.
        int rightPad = matrixMask >> (3 * Columns);
        int horizontal = ((rightPad >> 3) & 1) - ((rightPad >> 1) & 1);
        int vertical = ((rightPad >> 2) & 1) - (rightPad & 1);
        mapCursor?.SetControllerDirection(new Vector2(horizontal, vertical));
    }

    private static bool TryReadButton(string address, out int row, out int column)
    {
        row = 0;
        column = 0;
        if (address.Length != 4 || address[0] != 'R' || address[2] != 'C')
            return false;

        row = address[1] - '0';
        column = address[3] - '0';
        return row >= 1 && row <= Rows && column >= 1 && column <= Columns;
    }

    private void PressButton(int row, int column)
    {
        if (row <= 2)
        {
            // Both symbol rows are wired C5 through C1 from left to right.
            int symbolIndex = (row - 1) * Columns + Columns - column;
            ReceiverNetworkState receiver = ReceiverNetworkState.Instance;
            if (receiver != null && receiver.IsSpawned && receiver.IsClient && !receiver.IsServer)
                receiver.SendSymbol(NavigatorReceiverKeyboardInput.GetSymbol(symbolIndex));
            return;
        }

        if (row != 3 || codeEntry == null)
            return;

        switch (column)
        {
            case 1: codeEntry.PressDirection(ControlDirection.Right); break;
            case 2: codeEntry.PressDirection(ControlDirection.Up); break;
            case 3: codeEntry.PressDirection(ControlDirection.Left); break;
            case 4: codeEntry.PressDirection(ControlDirection.Down); break;
            case 5: codeEntry.ConfirmCode(); break;
        }
    }

    [ContextMenu("Toggle Controller Warning LED (Play Mode)")]
    private void ToggleWarningLed()
    {
        if (!Application.isPlaying || !connected || serial == null || !serial.isActiveAndEnabled)
            return;

        warningLed = !warningLed;
        serial.SendSerialMessage(warningLed ? "ALERT|1" : "ALERT|0");
    }
}


using System;
using System.Collections.Generic;
using UnityEngine;

public enum CodeConfirmResult
{
    Accepted,
    Invalid,
    Incomplete,
    Submitted
}

public class NavigatorCodeEntry : MonoBehaviour
{
    [Header("Code Manager")]
    [SerializeField] private NavigatorControlCodeManager codeManager;

    [Header("Code Entry Audio")]
    [SerializeField] private AudioSource codeAudio;
    [SerializeField] private AudioClip dialClick;
    [SerializeField] private AudioClip switchOnClick;
    [SerializeField] private AudioClip switchOffClick;
    [SerializeField] private AudioClip directionClick;
    [SerializeField] private AudioClip correctCode;
    [SerializeField] private AudioClip incorrectCode;

    private int dial;
    private int toggleMask;
    private GameSessionState session;

    private bool IsTrainCodeEntry => session != null && session.Phase == GamePhase.Endgame;
    private bool IsCodeEntryClosed => session != null &&
        (session.Phase == GamePhase.TrainReady || session.Phase == GamePhase.Finished);

    private readonly List<ControlDirection> directions = new();

    public int Dial => dial;
    public int ToggleMask => toggleMask;
    public IReadOnlyList<ControlDirection> Directions => directions;

    public string Feedback { get; private set; } = "Enter a code";

    // The future prototype UI can listen for input changes.
    public event Action InputChanged;

    // Later, networking can listen for successful actions.
    public event Action<ControlCodeMatch> ValidCodeEntered;

    // The display uses this to flash a message after Enter is pressed.
    public event Action<CodeConfirmResult> CodeConfirmed;

    private void Awake()
    {
        if (codeManager != null)
            dial = codeManager.DialMinimum;
    }

    private void OnEnable()
    {
        if (codeManager != null)
            codeManager.CodesRegenerated += OnCodesRegenerated;

        session = GameSessionState.Instance;
        if (session != null)
        {
            session.OnPhaseChanged += OnSessionPhaseChanged;
            if (IsTrainCodeEntry)
                OnSessionPhaseChanged(session.Phase);
        }
    }

    private void OnDisable()
    {
        if (codeManager != null)
            codeManager.CodesRegenerated -= OnCodesRegenerated;
        if (session != null)
            session.OnPhaseChanged -= OnSessionPhaseChanged;
        session = null;
    }

    // Simulates turning the physical dial.
    public void RotateDial(int steps)
    {
        if (codeManager == null)
            return;

        int min = IsTrainCodeEntry ? ControlCode.TrainDialMinimum : codeManager.DialMinimum;
        int max = IsTrainCodeEntry ? ControlCode.TrainDialMaximum : codeManager.DialMaximum;

        if (max < min)
            return;

        // Wrap at either end of the dial range.
        int previousDial = dial;
        if (steps > 0)
            dial = dial >= max ? min : dial + 1;
        else if (steps < 0)
            dial = dial <= min ? max : dial - 1;

        NotifyDial(previousDial);
    }

    // Useful later when hardware reports an absolute dial position.
    public void SetDial(int value)
    {
        if (codeManager == null)
            return;

        int previousDial = dial;
        dial = Mathf.Clamp(
            value,
            IsTrainCodeEntry ? ControlCode.TrainDialMinimum : codeManager.DialMinimum,
            IsTrainCodeEntry ? ControlCode.TrainDialMaximum : codeManager.DialMaximum
        );

        NotifyDial(previousDial);
    }

    private void NotifyDial(int previousDial)
    {
        if (previousDial != dial && !IsCodeEntryClosed)
            PlaySound(dialClick);
        Notify($"Dial: {dial}");
    }

    // Switch indices are 0, 1, 2, and 3.
    public void ToggleSwitch(int index)
    {
        if (index < 0 || index >= 4)
            return;

        bool isOn = (toggleMask & (1 << index)) != 0;

        SetSwitchState(index, !isOn);
    }

    public void SetSwitchState(int index, bool isOn)
    {
        if (index < 0 || index >= 4)
            return;

        int previousMask = toggleMask;
        if (isOn)
            toggleMask |= 1 << index;
        else
            toggleMask &= ~(1 << index);

        if (previousMask != toggleMask && !IsCodeEntryClosed)
            PlaySound(isOn ? switchOnClick : switchOffClick);

        string binary = Convert.ToString(toggleMask, 2).PadLeft(4, '0');

        Notify($"Switches: {binary}");
    }

    public void PressDirection(ControlDirection direction)
    {
        if (IsCodeEntryClosed || directions.Count >= MaxDirections)
            return;

        directions.Add(direction);
        PlaySound(directionClick);

        Notify(
            $"Directions: {directions.Count}/{MaxDirections} " +
            $"[{string.Join(" → ", directions)}]"
        );
    }

    public void UndoDirection()
    {
        if (directions.Count == 0)
            return;

        directions.RemoveAt(directions.Count - 1);

        Notify($"Removed last direction. {directions.Count} entered.");
    }

    public int MaxDirections => IsTrainCodeEntry ? ControlCode.TrainLength : ControlCode.MaxMazeLength;

    public bool IsEnteringTrainCode => IsTrainCodeEntry;


    public void ConfirmCode()
    {
        if (IsCodeEntryClosed)
            return;

        if (codeManager == null)
        {
            Notify("Code Manager not assigned.");
            return;
        }

        CodeConfirmResult result;

        if (IsTrainCodeEntry && directions.Count != ControlCode.TrainLength)
        {
            Notify($"Enter all {ControlCode.TrainLength} directions before confirming.");
            result = CodeConfirmResult.Incomplete;
        }
        else
        {
            ControlCode enteredCode = new ControlCode(
                dial,
                toggleMask,
                directions
            );

            if (IsTrainCodeEntry)
            {
                if (enteredCode.Equals(session.TrainCode))
                {
                    session.SubmitTrainCode(enteredCode);
                    Feedback = "Checking train start code.";
                    result = CodeConfirmResult.Submitted;
                }
                else
                {
                    Feedback = "Invalid train start code.";
                    result = CodeConfirmResult.Invalid;
                }
            }
            else if (codeManager.TryResolveCode(
                enteredCode,
                out ControlCodeMatch match))
            {
                string target = match.Action == ControlCodeAction.ToggleDoor
                    ? $"Door {match.DoorId}"
                    : $"Light {match.LightId}";

                Notify($"Correct code! {match.Action}: {target}");

                ValidCodeEntered?.Invoke(match);

                result = CodeConfirmResult.Accepted;
            }
            else
            {
                Notify("Invalid code.");
                result = CodeConfirmResult.Invalid;
            }
        }

        // Every confirmation starts a fresh directional sequence.
        directions.Clear();
        InputChanged?.Invoke();

        // Fire this last so the display's confirmation message
        // is not immediately dismissed by InputChanged.
        ReportConfirmation(result);
    }


    private void OnCodesRegenerated()
    {
        if (IsTrainCodeEntry || IsCodeEntryClosed)
            return;

        // A refresh invalidates any partially entered sequence.
        directions.Clear();

        // Dial and toggles stay where the physical controls are.
        Notify("New codes assigned. Direction sequence cleared.");
    }

    private void OnSessionPhaseChanged(GamePhase phase)
    {
        if (phase == GamePhase.Endgame)
        {
            directions.Clear();
            dial = Mathf.Clamp(dial, ControlCode.TrainDialMinimum, ControlCode.TrainDialMaximum);
            Notify("Train charged. Enter start code.");
        }
        else if (phase == GamePhase.TrainReady)
        {
            directions.Clear();
            Notify("Train start code accepted.");
            ReportConfirmation(CodeConfirmResult.Accepted);
        }
    }

    private void ReportConfirmation(CodeConfirmResult result)
    {
        if (result == CodeConfirmResult.Accepted)
            PlaySound(correctCode);
        else if (result == CodeConfirmResult.Invalid || result == CodeConfirmResult.Incomplete)
            PlaySound(incorrectCode);

        CodeConfirmed?.Invoke(result);
    }

    private void PlaySound(AudioClip clip)
    {
        if (codeAudio != null && clip != null)
            codeAudio.PlayOneShot(clip);
    }

    private void Notify(string message)
    {
        Feedback = message;
        InputChanged?.Invoke();
    }
}

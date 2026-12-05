using UnityEngine;

public abstract class MazeLight : MonoBehaviour, IMazeLight
{
    [Header("Light Identity")]
    [SerializeField] private int lightId;

    [Header("Light State")]
    [SerializeField]
    private MazeLightState currentState = MazeLightState.Off;

    public int LightId => lightId;
    public MazeLightState CurrentState => currentState;

    public void Configure(int id)
    {
        lightId = id;
        ResetForRefresh();
    }

    protected virtual void OnEnable()
    {
        UpdateAppearance();
    }

    public void SetState(MazeLightState newState)
    {
        // Broken lights cannot be repaired during a maze cycle.
        if (currentState == MazeLightState.Broken &&
            newState != MazeLightState.Broken)
        {
            return;
        }

        currentState = newState;
        UpdateAppearance();
    }

    public void ResetForRefresh()
    {
        currentState = MazeLightState.Off;
        UpdateAppearance();
    }

    protected abstract void UpdateAppearance();
}

using UnityEngine;

public abstract class MazeDoor : MonoBehaviour, IMazeDoor
{
    [Header("Door Identity")]
    [SerializeField] private int edgeX;
    [SerializeField] private int edgeY;
    [SerializeField] private bool isVertical;

    [Header("Door State")]
    [SerializeField]
    private MazeDoorState currentState = MazeDoorState.Closed;

    public int EdgeX => edgeX;
    public int EdgeY => edgeY;
    public bool IsVertical => isVertical;

    public MazeDoorState CurrentState => currentState;

    public string DoorId =>
        $"{(isVertical ? "V" : "H")}_{edgeX}_{edgeY}";

    public void Configure(int x, int y, bool vertical)
    {
        edgeX = x;
        edgeY = y;
        isVertical = vertical;
    }

    protected virtual void OnEnable()
    {
        UpdateAppearance();
    }

    public void SetState(MazeDoorState newState)
    {
        MazeDoorState previous = currentState;
        currentState = newState;
        UpdateAppearance();
        if (previous != newState && isActiveAndEnabled && Application.isPlaying)
            OnStateChanged(newState);
    }

    public void ResetForRefresh()
    {
        SetState(MazeDoorState.Closed);
    }

    protected virtual void OnStateChanged(MazeDoorState state) { }

    protected abstract void UpdateAppearance();
}

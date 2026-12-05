public interface IMazeDoor
{
    string DoorId { get; }

    void SetState(MazeDoorState newState);
}
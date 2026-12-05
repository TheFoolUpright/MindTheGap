public interface IMazeLight
{
    int LightId { get; }

    void SetState(MazeLightState newState);
}
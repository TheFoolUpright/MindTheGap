
using System;
using Unity.Netcode;

[Serializable]
public struct FurnaceState :
    INetworkSerializable,
    IEquatable<FurnaceState>
{
    // Required resources
    public int cubeGoal;
    public int pyramidGoal;

    // Already processed resources
    public int totalCubes;
    public int totalPyramids;

    // Resources inside the furnace
    public int pendingCubes;
    public int pendingPyramids;

    public bool GoalsMet =>
        cubeGoal > 0 &&
        pyramidGoal > 0 &&
        totalCubes >= cubeGoal &&
        totalPyramids >= pyramidGoal;

    public void NetworkSerialize<T>(
        BufferSerializer<T> serializer)
        where T : IReaderWriter
    {
        serializer.SerializeValue(ref cubeGoal);
        serializer.SerializeValue(ref pyramidGoal);
        serializer.SerializeValue(ref totalCubes);
        serializer.SerializeValue(ref totalPyramids);
        serializer.SerializeValue(ref pendingCubes);
        serializer.SerializeValue(ref pendingPyramids);
    }

    public bool Equals(FurnaceState other)
    {
        return cubeGoal == other.cubeGoal
            && pyramidGoal == other.pyramidGoal
            && totalCubes == other.totalCubes
            && totalPyramids == other.totalPyramids
            && pendingCubes == other.pendingCubes
            && pendingPyramids == other.pendingPyramids;
    }

    public override bool Equals(object obj)
    {
        return obj is FurnaceState other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(
            cubeGoal,
            pyramidGoal,
            totalCubes,
            totalPyramids,
            pendingCubes,
            pendingPyramids
        );
    }
}

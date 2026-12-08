using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public enum ControlDirection
{
    Up,
    Right,
    Down,
    Left
}

[Serializable]
public struct ControlCode : IEquatable<ControlCode>, INetworkSerializable
{
    // Each kind of code has its own number of directions, so the length
    // tells the players what a code is for.
    public const int LightToggleLength = 0;
    public const int LightOverloadLength = 4;
    public const int DoorLength = 2;
    public const int TrainLength = 7;

    // Longest code the Navigator can enter outside the train start.
    public const int MaxMazeLength = LightOverloadLength;

    // Two bits per direction must fit in directionBits.
    public const int MaxLength = 15;

    public const int TrainDialMinimum = 1;
    public const int TrainDialMaximum = 9;

    [SerializeField] private int dial;
    [SerializeField] private int toggleMask;
    [SerializeField] private int directionBits;
    [SerializeField] private int length;

    public int Dial => dial;
    public int ToggleMask => toggleMask;
    public int Length => length;

    public ControlCode(
        int dial,
        int toggleMask,
        IReadOnlyList<ControlDirection> directions)
    {
        if (toggleMask < 0 || toggleMask > 15)
            throw new ArgumentOutOfRangeException(nameof(toggleMask));

        if (directions == null || directions.Count > MaxLength)
            throw new ArgumentException($"Provide a list with up to {MaxLength} directions.", nameof(directions));

        this.dial = dial;
        this.toggleMask = toggleMask;
        length = directions.Count;
        directionBits = 0;

        for (int i = 0; i < length; i++)
        {
            int value = (int)directions[i];

            if (value < 0 || value > 3)
                throw new ArgumentException("Invalid direction.");

            // Store each direction in two consecutive bits.
            directionBits |= value << (i * 2);
        }
    }

    public ControlDirection GetDirection(int index)
    {
        if (index < 0 || index >= length)
            throw new ArgumentOutOfRangeException(nameof(index));

        return (ControlDirection)((directionBits >> (index * 2)) & 3);
    }

    public static ControlCode GenerateRandom(System.Random random, int minDial, int maxDial, int length)
    {
        var directions = new ControlDirection[length];
        for (int i = 0; i < directions.Length; i++)
            directions[i] = (ControlDirection)random.Next(0, 4);

        return new ControlCode(
            random.Next(minDial, maxDial + 1), random.Next(0, 16), directions);
    }

    // How many direction slots the entry display shows: the shortest code
    // length that still fits what has been entered.
    public static int SlotsFor(int entered, bool trainCode)
    {
        if (trainCode)
            return TrainLength;
        if (entered == LightToggleLength)
            return LightToggleLength;
        return entered <= DoorLength ? DoorLength : LightOverloadLength;
    }

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref dial);
        serializer.SerializeValue(ref toggleMask);
        serializer.SerializeValue(ref directionBits);
        serializer.SerializeValue(ref length);
    }

    public bool Equals(ControlCode other)
    {
        return dial == other.dial
            && toggleMask == other.toggleMask
            && directionBits == other.directionBits
            && length == other.length;
    }

    public override bool Equals(object obj)
    {
        return obj is ControlCode other && Equals(other);
    }

    public override int GetHashCode()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + dial;
            hash = hash * 31 + toggleMask;
            hash = hash * 31 + directionBits;
            hash = hash * 31 + length;
            return hash;
        }
    }

    public override string ToString()
    {
        string binary = Convert.ToString(toggleMask, 2).PadLeft(4, '0');
        if (length == LightToggleLength)
            return $"Dial: {dial} | Toggles: {binary}";

        string[] sequence = new string[length];

        for (int i = 0; i < length; i++)
            sequence[i] = GetDirection(i).ToString();

        return $"Dial: {dial} | Toggles: {binary} | " +
               $"Directions: {string.Join(" → ", sequence)}";
    }
}

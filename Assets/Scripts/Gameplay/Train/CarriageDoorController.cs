using System;
using UnityEngine;

/// <summary>
/// Decides when the explorer carriage's maze-side door is open, using the furnace's progress:
///  - HeldOpen:  start of the game. The door stays open.
///  - Automatic: once the furnace has processed a little fuel. Opens when the player comes near the
///               doorway and closes again once they walk away, like an automatic sliding door.
///  - Locked:    the furnace goal is reached. The door closes and stays shut.
/// Put it next to the <see cref="SlidingDoors"/> that moves the door leaves.
/// </summary>
public class CarriageDoorController : MonoBehaviour
{
    public enum DoorState { HeldOpen, Automatic, Locked }

    [SerializeField] private SlidingDoors doors;
    [SerializeField] private FurnaceController furnace;
    [Tooltip("Optional cabin light powered by the same furnace milestone as the door.")]
    [SerializeField] private Light poweredCabinLight;
    [Tooltip("Who opens the door by walking up to it. Empty = the main camera (the VR headset).")]
    [SerializeField] private Transform player;

    [Header("Automatic")]
    [Tooltip("Processed cubes + pyramids needed before the door starts closing on its own.")]
    [SerializeField, Min(1)] private int fuelToPowerDoor = 1;
    [Tooltip("Opens when the player is at least this close to the doorway (metres, ignoring height).")]
    [SerializeField, Min(0.1f)] private float openDistance = 2.5f;
    [Tooltip("Closes once the player is further than this. Keep it above Open Distance so the door doesn't flicker.")]
    [SerializeField, Min(0.1f)] private float closeDistance = 3.5f;

    [Header("End game")]
    [SerializeField] private bool lockWhenGoalReached = true;

    [Header("Startup Audio")]
    [SerializeField] private AudioSource startupAudio;
    [SerializeField] private AudioClip startupClip;

    private DoorState state = DoorState.HeldOpen;
    private Vector3 doorwayLocal;
    private bool hasDoorway;
    private bool goalsMet;

    public DoorState State => state;
    public bool IsCabinPowered => state != DoorState.HeldOpen;
    public bool IsCabinFullyCharged => goalsMet || state == DoorState.Locked;
    public event Action<DoorState> StateChanged;

    private void Reset()
    {
        doors = GetComponent<SlidingDoors>();
        furnace = FindFirstObjectByType<FurnaceController>();
    }

    private void Awake()
    {
        if (doors == null)
            doors = GetComponent<SlidingDoors>();
        if (furnace == null)
            furnace = FindFirstObjectByType<FurnaceController>();
    }

    private void OnEnable()
    {
        if (furnace != null)
        {
            goalsMet = furnace.State.GoalsMet;
            furnace.StateChanged += OnFurnaceChanged;
        }
    }

    private void OnDisable()
    {
        if (furnace != null)
            furnace.StateChanged -= OnFurnaceChanged;
    }

    private void Start()
    {
        FindDoorway();
        if (furnace != null)
            OnFurnaceChanged(furnace.State);
        ApplyState();
    }

    private void Update()
    {
        if (doors == null || state != DoorState.Automatic)
            return;

        if (player == null && Camera.main != null)
            player = Camera.main.transform;
        if (player == null || !hasDoorway)
            return;

        Vector3 offset = player.position - DoorwayCenter;
        offset.y = 0f;
        float distance = offset.magnitude;

        if (distance <= openDistance)
            doors.Open();
        else if (distance >= closeDistance)
            doors.Close();
    }

    private void OnFurnaceChanged(FurnaceState s)
    {
        goalsMet = s.GoalsMet;
        if (state == DoorState.Locked)
            return;

        if (lockWhenGoalReached && goalsMet)
            SetState(DoorState.Locked);
        else if (state == DoorState.HeldOpen && s.totalCubes + s.totalPyramids >= fuelToPowerDoor)
            SetState(DoorState.Automatic);
    }

    /// <summary>Switches state straight away (also handy for testing).</summary>
    public void SetState(DoorState next)
    {
        if (next == state)
            return;

        bool poweringUp = !IsCabinPowered && next != DoorState.HeldOpen;
        state = next;
        ApplyState();
        if (Application.isPlaying && poweringUp && startupAudio != null && startupClip != null)
            startupAudio.PlayOneShot(startupClip);
        StateChanged?.Invoke(state);
    }

    private void ApplyState()
    {
        if (poweredCabinLight != null)
            poweredCabinLight.enabled = IsCabinPowered;

        if (doors == null)
            return;

        doors.SetLocked(state == DoorState.Locked);
        if (state == DoorState.HeldOpen)
            doors.Open();
        // Automatic: Update() opens/closes from the player's distance.
    }

    private Vector3 DoorwayCenter => doors.transform.TransformPoint(doorwayLocal);

    /// <summary>Middle of the door leaves (pairs slide apart evenly, so this is the doorway whether open or shut).</summary>
    private void FindDoorway()
    {
        hasDoorway = false;
        if (doors == null)
            return;

        Bounds bounds = default;
        foreach (SlidingDoors.Leaf leaf in doors.Leaves)
        {
            if (leaf.transform == null)
                continue;
            foreach (Renderer r in leaf.transform.GetComponentsInChildren<Renderer>())
            {
                if (!hasDoorway) { bounds = r.bounds; hasDoorway = true; }
                else bounds.Encapsulate(r.bounds);
            }
        }

        if (hasDoorway)
            doorwayLocal = doors.transform.InverseTransformPoint(bounds.center);
    }

    [ContextMenu("Test: Furnace Powered (Automatic)")]
    private void TestAutomatic() => SetState(DoorState.Automatic);

    [ContextMenu("Test: Goal Reached (Locked)")]
    private void TestLocked() => SetState(DoorState.Locked);

    private void OnValidate()
    {
        if (closeDistance < openDistance)
            closeDistance = openDistance;
    }

    private void OnDrawGizmosSelected()
    {
        if (doors == null)
            return;
        if (!Application.isPlaying)
            FindDoorway();
        if (!hasDoorway)
            return;

        Vector3 c = DoorwayCenter;
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.8f);
        DrawCircle(c, openDistance);
        Gizmos.color = new Color(1f, 0.5f, 0.1f, 0.8f);
        DrawCircle(c, closeDistance);
    }

    private static void DrawCircle(Vector3 center, float radius)
    {
        const int steps = 48;
        Vector3 prev = center + new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= steps; i++)
        {
            float a = i * Mathf.PI * 2f / steps;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}

using UnityEngine;

/// <summary>
/// Swaps the furnace's indicator lens material to show what the furnace is doing:
///  - Door open (whatever is inside):      red
///  - Door closed, something inside:       green (ready to process)
///  - Door closed, empty:                  amber (idle)
/// Put it on the Furnace root next to the <see cref="FurnaceController"/>. If Lens is empty it
/// finds the "IndicatorLens" mesh from the model.
/// </summary>
public class FurnaceStatusLight : MonoBehaviour
{
    public enum LightState { Idle, DoorOpen, Ready }

    [SerializeField] private FurnaceController furnace;
    [SerializeField] private FurnaceDoorInteraction door;
    [Tooltip("The lens renderer. Empty = a child named \"IndicatorLens\".")]
    [SerializeField] private Renderer lens;

    [Header("Materials")]
    [SerializeField] private Material idleMaterial;      // amber
    [SerializeField] private Material doorOpenMaterial;  // red
    [SerializeField] private Material readyMaterial;     // green

    [Tooltip("The door counts as open once it swings past this many degrees.")]
    [SerializeField, Range(0.5f, 30f)] private float doorOpenAngle = 3f;

    private LightState current;
    private bool applied;

    public LightState Current => current;

    private void Reset()
    {
        furnace = GetComponent<FurnaceController>();
        door = GetComponentInChildren<FurnaceDoorInteraction>();
        lens = FindLens();
    }

    private void Awake()
    {
        if (furnace == null)
            furnace = GetComponent<FurnaceController>();
        if (door == null)
            door = GetComponentInChildren<FurnaceDoorInteraction>();
        if (lens == null)
            lens = FindLens();
    }

    private void OnEnable() => Refresh(force: true);

    private void Update() => Refresh(force: false);

    private void Refresh(bool force)
    {
        LightState next = Evaluate();
        if (applied && !force && next == current)
            return;

        current = next;
        applied = true;

        Material m = next switch
        {
            LightState.DoorOpen => doorOpenMaterial,
            LightState.Ready => readyMaterial,
            _ => idleMaterial
        };
        if (lens == null || m == null)
            return;

        Material[] slots = lens.sharedMaterials;
        for (int i = 0; i < slots.Length; i++)
            slots[i] = m;
        lens.sharedMaterials = slots;
    }

    private LightState Evaluate()
    {
        if (door != null && door.isActiveAndEnabled && door.OpeningAngle > doorOpenAngle)
            return LightState.DoorOpen;

        if (furnace != null)
        {
            FurnaceState s = furnace.State;
            if (s.pendingCubes + s.pendingPyramids > 0)
                return LightState.Ready;
        }

        return LightState.Idle;
    }

    private Renderer FindLens()
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (r.name == "IndicatorLens")
                return r;
        return null;
    }
}

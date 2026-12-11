using UnityEngine;

[ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(BoxCollider))]
public sealed class MetroTunnelFog : MonoBehaviour
{
    public static MetroTunnelFog Active { get; private set; }

    [Header("Tunnel Fog")]
    [SerializeField] private Color fogColor = new(0.06f, 0.29f, 0.22f);
    [SerializeField, Min(0f)] private float density = 0.085f;
    [SerializeField, Min(0f)] private float clearDistance = 2f;
    [SerializeField, Min(0.01f)] private float edgeFadeDistance = 1.5f;

    [Header("Maze Fog")]
    [SerializeField] private BoxCollider mazeBounds;
    [SerializeField] private Color mazeFogColor = new(0.15f, 0.20f, 0.22f);
    [SerializeField, Min(0f)] private float mazeDensity = 0.04f;

    [Header("Cabin Fog")]
    [SerializeField] private BoxCollider cabinExclusion;
    [SerializeField] private CarriageDoorController cabinPower;
    [Tooltip("Use synchronized furnace progress for the Navigator cabin.")]
    [SerializeField] private bool useNetworkCabinPower;
    [SerializeField] private Color cabinFogColor = new(0.082f, 0.098f, 0.12f);
    [SerializeField, Min(0f)] private float cabinDensity = 0.32f;
    [Tooltip("Cabin fog density after the first furnace burn, before the train is fully charged.")]
    [SerializeField, Min(0f)] private float poweredCabinDensity = 0.22f;
    [SerializeField, Min(0f)] private float cabinClearDistance = 0.35f;

    private BoxCollider fogBox;

    private void OnEnable()
    {
        fogBox = GetComponent<BoxCollider>();
        Active = this;
    }

    private void OnDisable()
    {
        if (Active == this)
            Active = null;
    }

    public bool ApplyTo(Material material, Camera camera)
    {
        Bounds tunnel = fogBox.bounds;
        Bounds maze = mazeBounds != null ? mazeBounds.bounds : default;
        bool tunnelEnabled = fogBox.enabled && density > 0f;
        bool mazeEnabled = mazeBounds != null && mazeBounds.enabled &&
            mazeBounds.gameObject.activeInHierarchy && mazeDensity > 0f;
        bool excludeCabin = cabinExclusion != null && cabinExclusion.enabled &&
            cabinExclusion.gameObject.activeInHierarchy;
        Bounds cabin = excludeCabin ? cabinExclusion.bounds : default;
        float activeCabinDensity = excludeCabin ? GetCabinDensity() : 0f;

        Vector3 viewer = camera.transform.position;
        // Keep the passage between the fog regions in view from either side.
        const float reachSquared = 16f;
        if (!(tunnelEnabled && tunnel.SqrDistance(viewer) <= reachSquared) &&
            !(mazeEnabled && maze.SqrDistance(viewer) <= reachSquared) &&
            !(activeCabinDensity > 0f && cabin.SqrDistance(viewer) <= reachSquared))
            return false;

        material.SetVector("_FogBoxMin", tunnel.min);
        material.SetVector("_FogBoxMax", tunnel.max);
        material.SetColor("_FogColor", fogColor);
        material.SetVector("_MazeBoxMin", maze.min);
        material.SetVector("_MazeBoxMax", maze.max);
        material.SetColor("_MazeFogColor", mazeFogColor);
        material.SetVector("_FogSettings", new Vector4(tunnelEnabled ? density : 0f,
            clearDistance, edgeFadeDistance, mazeEnabled ? mazeDensity : 0f));

        material.SetVector("_CabinBoxMin", new Vector4(cabin.min.x, cabin.min.y, cabin.min.z, excludeCabin ? 1f : 0f));
        material.SetVector("_CabinBoxMax", cabin.max);
        material.SetColor("_CabinFogColor", cabinFogColor);
        material.SetVector("_CabinFogSettings", new Vector4(activeCabinDensity,
            cabinClearDistance, 0f, 0f));
        return true;
    }

    private float GetCabinDensity()
    {
        if (cabinPower != null)
            return cabinPower.IsCabinFullyCharged ? 0f : DensityForPower(cabinPower.IsCabinPowered);

        if (!useNetworkCabinPower)
            return 0f;

        FurnaceNetworkState network = FurnaceNetworkState.Instance;
        FurnaceState state = network != null && network.IsSpawned ? network.CurrentState : default;
        return state.GoalsMet ? 0f : DensityForPower(state.totalCubes + state.totalPyramids >= 1);
    }

    private float DensityForPower(bool powered) =>
        powered ? Mathf.Min(poweredCabinDensity, cabinDensity) : cabinDensity;
}

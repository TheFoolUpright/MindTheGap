using System.Collections.Generic;
using System;
using Unity.Netcode;
using UnityEngine;

// The overall phase of a Mind the Gap game session.
public enum GamePhase : byte
{
    Initializing,
    Playing,
    Finished,
    Endgame,
    TrainReady
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
internal enum PlaytestShortcut : byte
{
    RefreshMaze,
    ToggleForcedAnomalies,
    StartEndgame
}
#endif

public struct GameSessionSnapshot : INetworkSerializable, IEquatable<GameSessionSnapshot>
{
    public GamePhase Phase;
    public ControlCode TrainCode;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Phase);
        serializer.SerializeValue(ref TrainCode);
    }

    public bool Equals(GameSessionSnapshot other) =>
        Phase == other.Phase && TrainCode.Equals(other.TrainCode);
}

public class GameSessionState : NetworkBehaviour
{
    public static GameSessionState Instance { get; private set; }

    // Publish the code alongside the phase so the Navigator receives them together.
    private readonly NetworkVariable<GameSessionSnapshot> snapshot = new(
        new GameSessionSnapshot { Phase = GamePhase.Initializing },
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private readonly System.Random random = new();
    public GamePhase Phase => snapshot.Value.Phase;
    public ControlCode TrainCode => snapshot.Value.TrainCode;

    // Other local scripts can subscribe to changes.
    public event Action<GamePhase> OnPhaseChanged;

    // The host tracks which players loaded their role scenes.
    private readonly HashSet<ulong> readyClients = new();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    [SerializeField] private bool showDebugUI = false;
    internal bool ForceAnomaliesForTesting { get; private set; }
#endif

    public override void OnNetworkSpawn()
    {
        Instance = this;

        // Listen for future updates.
        snapshot.OnValueChanged += HandlePhaseChanged;
        RememberFinishedSession(Phase);

        Debug.Log(
            $"GameSessionState spawned. " +
            $"Server: {IsServer}, " +
            $"Client: {IsClient}, " +
            $"Phase: {Phase}"
        );

        // Notify listeners of the initial state.
        OnPhaseChanged?.Invoke(Phase);
    }

    public override void OnNetworkDespawn()
    {
        snapshot.OnValueChanged -= HandlePhaseChanged;

        if (Instance == this)
        {
            Instance = null;
        }

        readyClients.Clear();
        #if UNITY_EDITOR || DEVELOPMENT_BUILD
        ForceAnomaliesForTesting = false;
        #endif
    }

    private void HandlePhaseChanged(
        GameSessionSnapshot previous,
        GameSessionSnapshot current)
    {
        RememberFinishedSession(current.Phase);
        Debug.Log(
            $"Game phase changed: {previous.Phase} -> {current.Phase}"
        );

        OnPhaseChanged?.Invoke(current.Phase);
    }

    private void RememberFinishedSession(GamePhase phase)
    {
        if (phase == GamePhase.Finished && NetworkManager.TryGetComponent(out GameSessionConnection connection))
            connection.MarkFinished();
    }

    // Only the Explorer host can change this state.
    public void SetPhase(GamePhase newPhase)
    {
        if (!IsSpawned || !IsServer)
        {
            Debug.LogWarning(
                "Only the active server can change game phase."
            );
            return;
        }

        if (newPhase == Phase)
            return;

        GameSessionSnapshot next = snapshot.Value;
        next.Phase = newPhase;
        if (newPhase == GamePhase.Endgame)
        {
            next.TrainCode = ControlCode.GenerateRandom(
                random, ControlCode.TrainDialMinimum, ControlCode.TrainDialMaximum,
                ControlCode.TrainLength);
        }
        snapshot.Value = next;

        if (newPhase == GamePhase.Playing && FurnaceNetworkState.Instance != null)
            TryBeginEndgame(FurnaceNetworkState.Instance.CurrentState);
    }

    public void TryBeginEndgame(FurnaceState furnace)
    {
        if (IsSpawned && IsServer && Phase == GamePhase.Playing && furnace.GoalsMet)
            SetPhase(GamePhase.Endgame);
    }

    // Call on the Explorer host after it accepts the Navigator's train code.
    public void MarkTrainReady()
    {
        if (IsSpawned && IsServer && Phase == GamePhase.Endgame)
            SetPhase(GamePhase.TrainReady);
    }

    public void TryDepart()
    {
        if (IsSpawned && IsServer && Phase == GamePhase.TrainReady)
            SetPhase(GamePhase.Finished);
    }

    public void SubmitTrainCode(ControlCode code)
    {
        if (IsSpawned && IsClient && !IsServer && Phase == GamePhase.Endgame)
            SubmitTrainCodeRpc(code);
    }

    [Rpc(SendTo.Server)]
    private void SubmitTrainCodeRpc(ControlCode code, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (IsServer && Phase == GamePhase.Endgame &&
            sender != NetworkManager.ServerClientId &&
            NetworkManager.ConnectedClients.ContainsKey(sender) &&
            code.Equals(TrainCode))
        {
            MarkTrainReady();
        }
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD

    internal void RequestPlaytestShortcut(PlaytestShortcut shortcut)
    {
        if (IsSpawned && IsClient && !IsServer && Phase == GamePhase.Playing)
            RequestPlaytestShortcutRpc(shortcut);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestPlaytestShortcutRpc(PlaytestShortcut shortcut, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!IsServer || Phase != GamePhase.Playing || sender == NetworkManager.ServerClientId ||
            !NetworkManager.ConnectedClients.ContainsKey(sender))
            return;

        switch (shortcut)
        {
            case PlaytestShortcut.RefreshMaze:
                FindFirstObjectByType<MazeRefresh>()?.RefreshFromShortcut();
                break;

            case PlaytestShortcut.ToggleForcedAnomalies:
                ForceAnomaliesForTesting = !ForceAnomaliesForTesting;
                LogAnomalyOverride(ForceAnomaliesForTesting);
                ReportAnomalyOverrideRpc(ForceAnomaliesForTesting);
                break;

            case PlaytestShortcut.StartEndgame:
                StartEndgameForTesting();
                break;
        }
    }

    [Rpc(SendTo.NotServer, InvokePermission = RpcInvokePermission.Server)]
    private void ReportAnomalyOverrideRpc(bool forced) => LogAnomalyOverride(forced);

    private void LogAnomalyOverride(bool forced)
    {
        Debug.Log(forced ? "Playtest: anomaly chances set to 100%." : "Playtest: normal anomaly chances restored.", this);
    }

    private void StartEndgameForTesting()
    {
        FurnaceController furnace = FindFirstObjectByType<FurnaceController>();
        ExplorerCaptureTarget explorer = FindFirstObjectByType<ExplorerCaptureTarget>();
        if (furnace == null || !furnace.CanCompleteGoalsForTesting ||
            FurnaceNetworkState.Instance is not { IsSpawned: true, IsServer: true } ||
            explorer == null || !explorer.TryReturnToBaseForTesting())
        {
            Debug.LogWarning("Playtest: the Explorer rig or furnace is not ready for the endgame shortcut.", this);
            return;
        }

        // Return the Explorer first because reaching the goals locks the carriage door.
        furnace.ProcessContents();
        furnace.CompleteGoalsForTesting();
    }

    private void OnGUI()
    {
        if (!showDebugUI)
            return;

        if (!IsSpawned) return;

        GUILayout.BeginArea(
            new Rect(20, 140, 350, 160),
            GUI.skin.box
        );

        GUILayout.Label("NETWORKED GAME STATE");
        GUILayout.Label($"Current phase: {Phase}");

        if (IsServer)
        {
            if (GUILayout.Button("Test: Start Playing"))
            {
                SetPhase(GamePhase.Playing);
            }

            if (Phase == GamePhase.Endgame && GUILayout.Button("Test: Train Ready"))
                MarkTrainReady();

            if (GUILayout.Button("Test: Finish Game"))
            {
                SetPhase(GamePhase.Finished);
            }
        }

        GUILayout.EndArea();
    }

#endif


    public void ReportLocalRoleSceneLoaded()
    {
        if (!IsSpawned)
            return;

        // The Explorer host can report directly.
        if (IsServer)
        {
            MarkClientSceneLoaded(NetworkManager.LocalClientId);
        }
        else
        {
            // The Navigator tells the host it has loaded.
            ReportRoleSceneLoadedRpc();
        }
    }

    [Rpc(SendTo.Server)]
    private void ReportRoleSceneLoadedRpc(RpcParams rpcParams = default)
    {
        MarkClientSceneLoaded(
            rpcParams.Receive.SenderClientId
        );
    }

    private void MarkClientSceneLoaded(ulong clientId)
    {
        if (!IsServer || Phase != GamePhase.Initializing)
            return;

        // Verify the reporting player is connected.
        bool connected = false;

        foreach (ulong id in NetworkManager.ConnectedClientsIds)
        {
            if (id == clientId)
            {
                connected = true;
                break;
            }
        }

        if (!connected)
            return;

        if (readyClients.Add(clientId))
        {
            Debug.Log(
                $"Role scene ready for client {clientId}."
            );
        }

        // Mind the Gap currently requires exactly two players.
        if (NetworkManager.ConnectedClientsIds.Count != 2)
            return;

        // Both connected players must be ready.
        foreach (ulong id in NetworkManager.ConnectedClientsIds)
        {
            if (!readyClients.Contains(id))
                return;
        }

        Debug.Log("Both role scenes loaded. Starting gameplay.");

        SetPhase(GamePhase.Playing);
    }



}

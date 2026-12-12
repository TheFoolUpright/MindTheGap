
using Unity.Netcode;
using Unity.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class Lobby : NetworkBehaviour
{
    public static Lobby Instance { get; private set; }

    public NetworkList<LobbyEntry> Players;

    private const double CountdownLeadTime = 0.65;
    private const float CountdownTimeout = 12f;
    public const float CountdownDuration = 3.7f;
    private readonly NetworkVariable<double> countdownStart = new(-1);
    private bool loadingGame;
    private bool navigatorFinished;
    private double observedCountdown = -1;
    private double localVisualStart;
    private double acknowledgedCountdown = -1;

    public bool TryGetCountdownElapsed(out float elapsed)
    {
        elapsed = -1f;
        if (!IsSpawned || countdownStart.Value < 0)
            return false;

        double now = NetworkManager.ServerTime.Time;
        double scheduledStart = countdownStart.Value;
        if (IsServer)
        {
            elapsed = (float)(now - scheduledStart);
            return true;
        }

        if (observedCountdown != scheduledStart)
        {
            observedCountdown = scheduledStart;
            // Preserve the full visual sequence even if the start arrives late.
            localVisualStart = System.Math.Max(scheduledStart, now);
        }

        elapsed = (float)(now - localVisualStart);
        return true;
    }

    public void NotifyCountdownPresented(float elapsed)
    {
        if (!IsSpawned || IsServer || elapsed < CountdownDuration ||
            countdownStart.Value < 0 || acknowledgedCountdown == countdownStart.Value)
            return;

        acknowledgedCountdown = countdownStart.Value;
        ConfirmCountdownFinishedRpc(acknowledgedCountdown);
    }

    [Rpc(SendTo.Server)]
    private void ConfirmCountdownFinishedRpc(double start, RpcParams rpcParams = default)
    {
        if (countdownStart.Value < 0 || start != countdownStart.Value)
            return;

        int playerIndex = FindPlayerIndex(rpcParams.Receive.SenderClientId);
        if (playerIndex >= 0 && Players[playerIndex].Role == PlayerRole.Navigator)
            navigatorFinished = true;
    }

    private void Awake()
    {
        Instance = this;
        Players = new NetworkList<LobbyEntry>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer) return;

        NetworkManager.OnClientConnectedCallback += OnClientJoined;
        NetworkManager.OnClientDisconnectCallback += OnClientLeft;

        // The host may already be connected when this
        // scene object becomes network-spawned.
        foreach (ulong id in NetworkManager.ConnectedClientsIds)
        {
            OnClientJoined(id);
        }
    }

    public override void OnNetworkDespawn()
    {
        if (!IsServer) return;

        NetworkManager.OnClientConnectedCallback -= OnClientJoined;
        NetworkManager.OnClientDisconnectCallback -= OnClientLeft;
    }

    public override void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        base.OnDestroy();
    }

    // SERVER: register a connected player.
    private void OnClientJoined(ulong clientId)
    {
        if (!IsServer) return;

        if (FindPlayerIndex(clientId) >= 0)
            return;

        // Mind the Gap only supports two players.
        if (Players.Count >= 2)
        {
            Debug.LogWarning("Lobby is full.");

            NetworkManager.DisconnectClient(clientId);
            return;
        }

        PlayerRole role =
            clientId == NetworkManager.ServerClientId
                ? PlayerRole.Explorer
                : PlayerRole.Navigator;

        LobbyEntry entry = new LobbyEntry
        {
            ClientId = clientId,
            Name = role == PlayerRole.Explorer
                ? new FixedString32Bytes("Explorer")
                : new FixedString32Bytes("Navigator"),
            Role = role,
            Ready = false
        };

        Players.Add(entry);

        Debug.Log($"{role} joined the lobby.");
    }

    // SERVER: remove a disconnected player.
    private void OnClientLeft(ulong clientId)
    {
        if (!IsServer) return;

        int index = FindPlayerIndex(clientId);

        if (index >= 0)
        {
            Players.RemoveAt(index);
            Debug.Log($"Client {clientId} left the lobby.");
        }
    }

    // CLIENT: request a Ready status change.
    public void ToggleReady()
    {
        if (!IsSpawned || countdownStart.Value >= 0) return;

        ToggleReadyRpc();
    }

    // SERVER: process the Ready request.
    [Rpc(SendTo.Server)]
    private void ToggleReadyRpc(RpcParams rpcParams = default)
    {
        if (countdownStart.Value >= 0) return;

        ulong senderId = rpcParams.Receive.SenderClientId;

        int index = FindPlayerIndex(senderId);

        if (index < 0) return;

        LobbyEntry entry = Players[index];

        entry.Ready = !entry.Ready;

        // Assigning the modified entry back updates
        // the NetworkList on all connected clients.
        Players[index] = entry;

        Debug.Log($"{entry.Role} ready: {entry.Ready}");
    }

    public bool CanStartGame()
    {
        return IsSpawned && IsServer && countdownStart.Value < 0 && HasReadyPlayers();
    }

    private bool HasReadyPlayers()
    {
        if (NetworkManager.ConnectedClientsIds.Count != 2) return false;

        if (Players.Count != 2) return false;

        bool hasExplorer = false;
        bool hasNavigator = false;

        foreach (LobbyEntry player in Players)
        {
            if (!player.Ready) return false;

            if (player.Role == PlayerRole.Explorer)
                hasExplorer = true;

            if (player.Role == PlayerRole.Navigator)
                hasNavigator = true;
        }

        return hasExplorer && hasNavigator;
    }

    public bool TryGetLocalPlayer(out LobbyEntry entry)
    {
        ulong localId = NetworkManager.LocalClientId;

        foreach (LobbyEntry player in Players)
        {
            if (player.ClientId == localId)
            {
                entry = player;
                return true;
            }
        }

        entry = default;
        return false;
    }

    private int FindPlayerIndex(ulong clientId)
    {
        for (int i = 0; i < Players.Count; i++)
        {
            if (Players[i].ClientId == clientId)
                return i;
        }

        return -1;
    }


    public void StartGame()
    {
        if (!IsServer)
        {
            Debug.LogWarning(
                "Only the Explorer host can start the game."
            );
            return;
        }

        if (!CanStartGame())
        {
            Debug.LogWarning(
                "Both players must be ready before starting."
            );
            return;
        }

        navigatorFinished = false;
        countdownStart.Value = NetworkManager.ServerTime.Time + CountdownLeadTime;
    }

    private void Update()
    {
        if (!IsServer || loadingGame || !TryGetCountdownElapsed(out float elapsed))
            return;

        if (!HasReadyPlayers())
        {
            countdownStart.Value = -1;
            return;
        }

        if (!navigatorFinished && elapsed >= CountdownTimeout)
        {
            countdownStart.Value = -1;
            Debug.LogWarning("Countdown canceled because the Navigator did not finish it.", this);
            return;
        }

        if (elapsed < CountdownDuration || !navigatorFinished)
            return;

        Debug.Log("Starting Mind the Gap game session...");

        SceneEventProgressStatus result =
            NetworkManager.SceneManager.LoadScene(
                "GameSession",
                LoadSceneMode.Single
            );

        loadingGame = result == SceneEventProgressStatus.Started;
        if (!loadingGame)
        {
            countdownStart.Value = -1;
            Debug.LogError(
                $"Failed to start scene transition: {result}"
            );
        }
    }

}

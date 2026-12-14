
using System;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

// Unity Gaming Services
using Unity.Services.Core;
using Unity.Services.Authentication;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;

public class LobbyManager : MonoBehaviour
{
    [Header("Local Network")]
    [SerializeField] private string serverAddress = "127.0.0.1";
    [SerializeField] private ushort port = 7777;

    [Header("Network Manager")]
    [SerializeField] private NetworkManager networkManager;

    private UnityTransport transport;
    private GameSessionConnection sessionConnection;

    // One Explorer host + one Navigator client.
    private const int MaxRelayClients = 1;
    private const int RelayAllocationConflictRetries = 5;

    [Header("Relay")]
    [Tooltip("dtls = encrypted UDP (recommended for desktop/VR). " +
             "wss = secure WebSockets over TCP 443 (only needed for WebGL " +
             "or networks that block UDP). Host and client should match.")]
    [SerializeField] private string relayConnectionType = "dtls";

    private string RelayConnectionType => relayConnectionType;
    private bool RelayUsesWebSockets =>
        relayConnectionType == "wss" || relayConnectionType == "ws";

    // Read by LobbyHUD.
    public string RelayJoinCode { get; private set; } = "";
    private string statusMessage = "";
    public bool StatusIsError { get; private set; }

    public string StatusMessage
    {
        get => statusMessage;
        private set
        {
            statusMessage = value;
            StatusIsError = false;
        }
    }

    private void SetErrorStatus(string message)
    {
        statusMessage = message;
        StatusIsError = true;
    }
    public bool IsConnecting { get; private set; }

    private void Awake()
    {
        if (networkManager == null)
            networkManager = NetworkManager.Singleton;

        if (networkManager == null)
            networkManager =
                FindFirstObjectByType<NetworkManager>();

        if (networkManager == null)
        {
            Debug.LogError(
                "LobbyManager: No NetworkManager found!");
            return;
        }

        transport =
            networkManager.GetComponent<UnityTransport>();
        if (!networkManager.TryGetComponent(out sessionConnection))
            sessionConnection = networkManager.gameObject.AddComponent<GameSessionConnection>();

        if (transport == null)
        {
            Debug.LogError(
                "LobbyManager: UnityTransport not found!");
        }
    }

    // ============================================
    // LOCAL NETWORK
    // ============================================

    public void SetServerAddress(string address)
    {
        serverAddress = address.Trim();
    }

    public void StartExplorerHost()
    {
        if (!CanStartConnection()) return;

        RelayJoinCode = "";

        transport.UseWebSockets = false;

        transport.SetConnectionData(
            "127.0.0.1",
            port,
            "0.0.0.0"
        );

        if (networkManager.StartHost())
        {
            sessionConnection.SetConnection(true, false, "");
            StatusMessage = "LAN host started.";
            Debug.Log(StatusMessage);
        }
        else
        {
            SetErrorStatus("Failed to start LAN host.");
            Debug.LogError(StatusMessage);
        }
    }

    public void JoinAsNavigator()
    {
        if (!CanStartConnection()) return;

        if (string.IsNullOrWhiteSpace(serverAddress))
        {
            SetErrorStatus("Enter a host IP address.");
            return;
        }

        RelayJoinCode = "";

        transport.UseWebSockets = false;
        transport.SetConnectionData(serverAddress, port);

        if (networkManager.StartClient())
        {
            sessionConnection.SetConnection(false, false, serverAddress);
            StatusMessage =
                $"Connecting to {serverAddress}:{port}...";
            Debug.Log(StatusMessage);
        }
        else
        {
            SetErrorStatus("Failed to start LAN client.");
            Debug.LogError(StatusMessage);
        }
    }

    // ============================================
    // UNITY RELAY
    // ============================================

    // Initialize Unity Services and sign in.
    // Each computer signs in independently.
    private async Task InitializeRelayServices()
    {
        await UnityServices.InitializeAsync();

        if (!AuthenticationService.Instance.IsSignedIn)
        {
            await AuthenticationService.Instance
                .SignInAnonymouslyAsync();
        }
    }

    // Called by the Explorer's Host button.
    public async void StartExplorerHostRelay()
    {
        if (!CanStartConnection()) return;

        IsConnecting = true;
        RelayJoinCode = "";
        StatusMessage = "Initializing Unity Services...";

        try
        {
            await InitializeRelayServices();

            StatusMessage = "Creating Relay allocation...";

            // Reserve one remote player connection.
            var allocation = await CreateRelayAllocation();

            // Generate the code for the Navigator.
            string joinCode =
                await RelayService.Instance
                    .GetJoinCodeAsync(allocation.AllocationId);

            LogRelayEndpoint(allocation.Region, allocation.ServerEndpoints);

            // Configure Unity Transport for Relay.
            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(
                    allocation,
                    RelayConnectionType
                )
            );

            transport.UseWebSockets = RelayUsesWebSockets;

            // Start NGO only after Relay is configured.
            if (networkManager.StartHost())
            {
                RelayJoinCode = joinCode;
                sessionConnection.SetConnection(true, true, joinCode);
                StatusMessage = "Relay host started.";

                Debug.Log(
                    $"Relay host started. Join code: {joinCode}");
            }
            else
            {
                SetErrorStatus("Failed to start Relay host.");
                Debug.LogError(StatusMessage);
            }
        }
        catch (OperationCanceledException) when (this == null)
        {
            // The lobby was unloaded while waiting to retry the allocation.
        }
        catch (Exception ex)
        {
            SetErrorStatus($"Relay host error: {ex.Message}");

            Debug.LogException(ex);
        }
        finally
        {
            IsConnecting = false;
        }
    }

    private async Task<Allocation> CreateRelayAllocation()
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return await RelayService.Instance.CreateAllocationAsync(MaxRelayClients);
            }
            catch (RelayServiceException ex) when (ex.Reason == RelayExceptionReason.Conflict &&
                                                    attempt < RelayAllocationConflictRetries)
            {
                StatusMessage = "Waiting for Relay to release the previous session...";
                await Task.Delay(TimeSpan.FromSeconds(2), destroyCancellationToken);
            }
        }
    }

    // Logs which Relay server this machine will try to reach,
    // so connectivity can be tested outside Unity.
    private void LogRelayEndpoint(
        string region,
        System.Collections.Generic.List<RelayServerEndpoint> endpoints)
    {
        foreach (var ep in endpoints)
        {
            if (ep.ConnectionType == RelayConnectionType)
            {
                Debug.Log(
                    $"Relay endpoint ({region}, {ep.ConnectionType}): " +
                    $"{ep.Host}:{ep.Port}");
            }
        }
    }

    // Called by the Navigator's Join button.
    public async void JoinAsNavigatorRelay(string joinCode)
    {
        if (!CanStartConnection()) return;

        joinCode = joinCode.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(joinCode))
        {
            SetErrorStatus("Enter a Relay join code.");
            return;
        }

        IsConnecting = true;
        StatusMessage = "Initializing Unity Services...";

        try
        {
            await InitializeRelayServices();

            StatusMessage = "Joining Relay allocation...";

            // Find the host's Relay allocation.
            var allocation =
                await RelayService.Instance
                    .JoinAllocationAsync(joinCode);

            LogRelayEndpoint(allocation.Region, allocation.ServerEndpoints);

            // Configure Unity Transport for Relay.
            transport.SetRelayServerData(
                AllocationUtils.ToRelayServerData(
                    allocation,
                    RelayConnectionType
                )
            );

            transport.UseWebSockets = RelayUsesWebSockets;

            if (networkManager.StartClient())
            {
                sessionConnection.SetConnection(false, true, joinCode);
                StatusMessage = "Connecting through Relay...";
                Debug.Log(StatusMessage);
            }
            else
            {
                SetErrorStatus("Failed to start Relay client.");
                Debug.LogError(StatusMessage);
            }
        }
        catch (Exception ex)
        {
            SetErrorStatus($"Relay join error: {ex.Message}");

            Debug.LogException(ex);
        }
        finally
        {
            IsConnecting = false;
        }
    }

    // ============================================
    // SHARED CONNECTION HELPERS
    // ============================================

    private bool CanStartConnection()
    {
        if (!ValidateNetworkSetup()) return false;

        if (IsConnecting || networkManager.IsListening || networkManager.ShutdownInProgress)
        {
            StatusMessage =
                "A connection is already in progress.";
            return false;
        }

        return true;
    }

    private bool ValidateNetworkSetup()
    {
        if (networkManager == null)
            networkManager = NetworkManager.Singleton;

        if (networkManager == null)
        {
            Debug.LogError("NetworkManager is missing.");
            return false;
        }

        if (transport == null)
            transport =
                networkManager.GetComponent<UnityTransport>();

        if (transport == null)
        {
            Debug.LogError("UnityTransport is missing.");
            return false;
        }

        return true;
    }

    public void Disconnect()
    {
        if (networkManager != null &&
            networkManager.IsListening)
        {
            networkManager.Shutdown();
        }

        RelayJoinCode = "";
        StatusMessage = "Disconnected.";
    }

    public void ShowReturnStatus(string message) => SetErrorStatus(message);

    // ============================================
    // NETWORK CALLBACKS
    // ============================================

    private void OnEnable()
    {
        if (networkManager != null)
        {
            networkManager.OnClientConnectedCallback +=
                OnClientConnected;

            networkManager.OnClientDisconnectCallback +=
                OnClientDisconnected;
        }
    }

    private void Start()
    {
        if (networkManager == null) return;

        // Avoid duplicate subscriptions.
        networkManager.OnClientConnectedCallback -=
            OnClientConnected;
        networkManager.OnClientConnectedCallback +=
            OnClientConnected;

        networkManager.OnClientDisconnectCallback -=
            OnClientDisconnected;
        networkManager.OnClientDisconnectCallback +=
            OnClientDisconnected;

        networkManager.OnTransportFailure -=
            OnTransportFailure;
        networkManager.OnTransportFailure +=
            OnTransportFailure;
    }

    private void OnDisable()
    {
        if (networkManager == null) return;

        networkManager.OnClientConnectedCallback -=
            OnClientConnected;

        networkManager.OnClientDisconnectCallback -=
            OnClientDisconnected;

        networkManager.OnTransportFailure -=
            OnTransportFailure;
    }

    private void OnTransportFailure()
    {
        RelayJoinCode = "";

        bool usingRelay = transport != null &&
            transport.Protocol ==
                UnityTransport.ProtocolType.RelayUnityTransport;

        SetErrorStatus(usingRelay
            ? $"Could not reach the Relay server ({relayConnectionType}). " +
              "Check your firewall/network or try the other Relay protocol."
            : "Network transport failed.");

        Debug.LogWarning(StatusMessage);
    }

    private void OnClientConnected(ulong clientId)
    {
        Debug.Log($"Client connected! ID: {clientId}");

        if (networkManager != null &&
            !networkManager.IsHost)
        {
            StatusMessage = "Connected to host!";
        }
    }

    private void OnClientDisconnected(ulong clientId)
    {
        Debug.LogWarning(
            $"Client disconnected! ID: {clientId}");

        // Keep a more specific error (e.g. transport failure).
        if (networkManager != null &&
            !networkManager.IsHost &&
            !StatusIsError)
        {
            StatusMessage = "Disconnected from host.";
        }
    }
}

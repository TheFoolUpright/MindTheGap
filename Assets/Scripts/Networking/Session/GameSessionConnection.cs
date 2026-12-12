using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

// Lives on the NetworkManager so the selected connection survives leaving the lobby.
[RequireComponent(typeof(NetworkManager))]
public sealed class GameSessionConnection : MonoBehaviour
{
    private const string HostEndedSession = "The Explorer ended the session.";
    private const string HostRestartedSession = "The Explorer ended the session. Ask for the new join code when they host again.";

    private static (bool SelectNavigator, bool UsesRelay, string Address, string Message)? pendingLobbyReturn;
    private NetworkManager network;
    private bool inGame;
    private bool finished;
    private bool leaving;

    public bool IsExplorer { get; private set; }
    public bool UsesRelay { get; private set; }
    public string Address { get; private set; } = "";
    public bool IsLeaving => leaving;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetLobbyReturn() => pendingLobbyReturn = null;

    public static (bool SelectNavigator, bool UsesRelay, string Address, string Message)? TakeLobbyReturn()
    {
        var result = pendingLobbyReturn;
        pendingLobbyReturn = null;
        return result;
    }

    private void Awake()
    {
        network = GetComponent<NetworkManager>();
        network.OnClientStopped += OnLocalConnectionStopped;
    }

    private void OnDestroy()
    {
        if (network != null)
            network.OnClientStopped -= OnLocalConnectionStopped;
    }

    public void SetConnection(bool isExplorer, bool usesRelay, string address)
    {
        IsExplorer = isExplorer;
        UsesRelay = usesRelay;
        Address = address;
    }

    public void BeginGame() => inGame = true;

    public void MarkFinished() => finished = true;

    public void ExitToMainMenu()
    {
        if (leaving)
            return;

        leaving = true;
        if (!finished && network.IsHost && !network.ShutdownInProgress)
        {
            for (int i = network.ConnectedClientsIds.Count - 1; i >= 0; i--)
            {
                ulong clientId = network.ConnectedClientsIds[i];
                if (clientId != NetworkManager.ServerClientId)
                    network.DisconnectClient(clientId, HostEndedSession);
            }
        }

        StartCoroutine(Leave("MainMenuScene"));
    }

    private void OnLocalConnectionStopped(bool wasHost)
    {
        // A remote Navigator disconnect does not stop the host's local connection.
        if (!inGame || leaving || finished)
            return;

        leaving = true;
        bool hostEnded = !wasHost && network.DisconnectReason == HostEndedSession;
        string message = wasHost
            ? "Connection lost. Host again to start a new session."
            : hostEnded
                ? (UsesRelay ? HostRestartedSession : HostEndedSession)
                : "Connection lost. Rejoin if the Explorer is still hosting.";
        string address = hostEnded && UsesRelay ? "" : Address;
        pendingLobbyReturn = (!wasHost, UsesRelay, address, message);
        StartCoroutine(Leave("LobbyScene"));
    }

    private IEnumerator Leave(string sceneName)
    {
        // Leave the stop callback before destroying the NetworkManager or loading a scene.
        yield return null;
        if (network.IsListening && !network.ShutdownInProgress)
            network.Shutdown();

        while (network.IsListening || network.ShutdownInProgress)
            yield return null;

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Destroy(gameObject);
        SceneManager.LoadScene(sceneName);
    }
}

using System.Collections;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Management;

// Lobby menu on a world-space canvas for both VR and desktop.
public class LobbyHUD : MonoBehaviour
{
    private enum ViewMode { Auto, ForceVR, ForceFlat }

    [SerializeField] private LobbyManager lobbyManager;
    [SerializeField] private LobbyCountdown countdown;

    [Header("View")]
    [Tooltip("Auto picks VR when an XR headset is active.")]
    [SerializeField] private ViewMode viewMode = ViewMode.Auto;
    [SerializeField] private GameObject xrRigPrefab;
    [SerializeField] private Camera flatCamera;

    [Header("Menu Placement")]
    [SerializeField] private Vector3 flatMenuPosition = new(0f, 1.4f, 2f);
    [SerializeField] private float vrMenuDistance = 1.6f;
    [SerializeField] private float vrMenuDrop = 0.15f;
    [SerializeField] private float lobbyRayDistance = 5f;

    [Header("Scene UI")]
    [SerializeField] private Canvas canvas;
    [SerializeField] private GameObject joinCodeBand;
    [SerializeField] private TextMeshProUGUI joinCodeLabel;
    [SerializeField] private GameObject connectionStatusPanel;
    [SerializeField] private TextMeshProUGUI statusLabel;
    [SerializeField] private TextMeshProUGUI navigatorStatusLabel;
    [SerializeField] private GameObject connectGroup;
    [SerializeField] private LobbyModeButton relayModeButton;
    [SerializeField] private LobbyModeButton lanModeButton;
    [SerializeField] private GameObject navigatorForm;
    [SerializeField] private LobbyModeButton navigatorButton;
    [SerializeField] private TMP_InputField addressField;
    [SerializeField] private Button joinButton;
    [SerializeField] private Button mainMenuButton;
    [SerializeField] private Button explorerButton;
    [SerializeField] private Button disconnectButton;
    [SerializeField] private GameObject connectingGroup;
    [SerializeField] private Button cancelButton;
    [SerializeField] private GameObject lobbyGroup;
    [SerializeField] private TextMeshProUGUI explorerStatusLabel;
    [SerializeField] private TextMeshProUGUI navigatorStatusLabelInLobby;
    [SerializeField] private LobbyModeButton readyButton;
    [SerializeField] private TextMeshProUGUI readyButtonLabel;
    [SerializeField] private Button startButton;
    [SerializeField] private TextMeshProUGUI waitingLabel;
    [SerializeField] private TextMeshProUGUI errorLabel;
    [SerializeField] private Color connectionErrorColor = new Color32(240, 68, 32, 255);

    private int connectionMode;
    private string serverAddress = "127.0.0.1";
    private string relayJoinCode = "";
    private Color statusTextColor;
    private Color navigatorStatusTextColor;

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (xrRigPrefab == null)
        {
            xrRigPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Other/VRTemplateAssets/Prefabs/Setup/Complete XR Origin Set Up Hands Variant.prefab");
        }
    }
#endif

    private void Start()
    {
        if (flatCamera == null)
            flatCamera = Camera.main;

        if (canvas == null)
        {
            Debug.LogError("LobbyHUD: assign the scene's Lobby Canvas.", this);
            enabled = false;
            return;
        }

        statusTextColor = statusLabel.color;
        navigatorStatusTextColor = navigatorStatusLabel.color;
        relayModeButton.onClick.AddListener(() => SetConnectionMode(0));
        lanModeButton.onClick.AddListener(() => SetConnectionMode(1));
        explorerButton.onClick.AddListener(OnHostClicked);
        navigatorButton.onClick.AddListener(() => SetNavigatorSelected(true));
        addressField.onValueChanged.AddListener(OnAddressChanged);
        addressField.onSubmit.AddListener(_ =>
        {
            if (addressField.isFocused)
                OnJoinClicked();
        });
        joinButton.onClick.AddListener(OnJoinClicked);
        mainMenuButton.onClick.AddListener(OnMainMenuClicked);
        readyButton.onClick.AddListener(OnReadyClicked);
        startButton.onClick.AddListener(OnStartClicked);
        cancelButton.onClick.AddListener(() => lobbyManager.Disconnect());
        disconnectButton.onClick.AddListener(() => lobbyManager.Disconnect());

        var lobbyReturn = GameSessionConnection.TakeLobbyReturn();
        if (lobbyReturn.HasValue)
        {
            var details = lobbyReturn.Value;
            connectionMode = details.UsesRelay ? 0 : 1;
            if (details.SelectNavigator)
            {
                if (details.UsesRelay)
                    relayJoinCode = details.Address;
                else
                    serverAddress = details.Address;
            }
            lobbyManager.ShowReturnStatus(details.Message);
        }
        SetNavigatorSelected(lobbyReturn.HasValue && lobbyReturn.Value.SelectNavigator);
        ApplyConnectionMode();

        bool isVR = viewMode == ViewMode.ForceVR || (viewMode == ViewMode.Auto && IsXRActive());
        if (isVR && xrRigPrefab != null)
            SetUpVR();
        else
            SetUpFlat();

        Refresh();
    }

    private void Update() => Refresh();

    // ============================================
    // VIEW SETUP
    // ============================================

    private static bool IsXRActive()
    {
        XRGeneralSettings settings = XRGeneralSettings.Instance;

        return settings != null &&
               settings.Manager != null &&
               settings.Manager.activeLoader != null;
        // Not XRSettings.isDeviceActive: over Quest Link the OpenXR session is
        // often not running yet when the lobby's Start() runs, so it reads false
        // and the lobby wrongly fell back to the flat camera (no controllers).
    }

    private void SetUpFlat()
    {
        canvas.transform.SetPositionAndRotation(flatMenuPosition, Quaternion.identity);

        if (flatCamera == null)
        {
            Debug.LogWarning("LobbyHUD: No flat camera found.");
            return;
        }

        // Back the camera off until the whole menu fits on screen.
        var rect = (RectTransform)canvas.transform;
        float halfHeight = rect.rect.height * Mathf.Abs(rect.lossyScale.y) * 0.55f;
        float halfWidth = rect.rect.width * Mathf.Abs(rect.lossyScale.x) * 0.55f;
        float halfFov = flatCamera.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float halfHorizontalFov = Mathf.Atan(Mathf.Tan(halfFov) * flatCamera.aspect);

        float distance = Mathf.Max(
            halfHeight / Mathf.Tan(halfFov),
            halfWidth / Mathf.Tan(halfHorizontalFov));

        flatCamera.transform.SetPositionAndRotation(
            flatMenuPosition - Vector3.forward * distance,
            Quaternion.identity);

        canvas.worldCamera = flatCamera;
    }

    private void SetUpVR()
    {
        // The flat camera would fight the rig's camera for the headset.
        if (flatCamera != null)
            flatCamera.gameObject.SetActive(false);

        GameObject rig = Instantiate(xrRigPrefab, Vector3.zero, Quaternion.identity);
        rig.name = xrRigPrefab.name;

        // The lobby has no floor, and the rig's gravity would make the player
        // fall away from the menu. Moving or turning isn't needed here, so turn
        // off every locomotion provider (move, turn, teleport, gravity).
        foreach (var provider in rig.GetComponentsInChildren<
                     UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>(true))
        {
            provider.enabled = false;
        }

        // In the game the far rays are limited to 1 m on purpose. The menu is
        // further away than that, so lengthen the rays on the lobby's copy only.
        foreach (var caster in rig.GetComponentsInChildren<
                     UnityEngine.XR.Interaction.Toolkit.Interactors.Casters.CurveInteractionCaster>(true))
        {
            caster.castDistance = Mathf.Max(caster.castDistance, lobbyRayDistance);
        }

        // XR rays need XRUIInputModule instead of the plain Input System module.
        EventSystem eventSystem = EventSystem.current != null
            ? EventSystem.current
            : FindFirstObjectByType<EventSystem>();

        if (eventSystem == null)
            eventSystem = new GameObject("EventSystem", typeof(EventSystem)).GetComponent<EventSystem>();

        var oldModule = eventSystem.GetComponent<InputSystemUIInputModule>();
        if (oldModule != null)
            DestroyImmediate(oldModule);

        if (eventSystem.GetComponent<XRUIInputModule>() == null)
            eventSystem.gameObject.AddComponent<XRUIInputModule>();

        canvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();

        Camera headCamera = rig.GetComponentInChildren<Camera>();
        headCamera.clearFlags = CameraClearFlags.SolidColor;
        headCamera.backgroundColor = flatCamera != null ? flatCamera.backgroundColor : new Color32(23, 23, 23, 255);
        canvas.worldCamera = headCamera;

        // Start in front of the rig origin, then re-centre once tracking is live.
        PlaceInFront(rig.transform.position + Vector3.up * 1.6f, Vector3.forward);
        StartCoroutine(CentreOnHeadWhenTracked(headCamera));
    }

    private IEnumerator CentreOnHeadWhenTracked(Camera headCamera)
    {
        if (headCamera == null)
            yield break;

        // Give the headset a moment to report a real pose.
        yield return new WaitForSeconds(0.5f);

        Transform head = headCamera.transform;
        Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);

        if (forward.sqrMagnitude < 0.01f)
            forward = Vector3.forward;

        PlaceInFront(head.position, forward.normalized);
    }

    private void PlaceInFront(Vector3 headPosition, Vector3 flatForward)
    {
        Vector3 position = headPosition + flatForward * vrMenuDistance;
        position.y = headPosition.y - vrMenuDrop;

        canvas.transform.SetPositionAndRotation(
            position,
            Quaternion.LookRotation(flatForward, Vector3.up));
    }

    private void Refresh()
    {
        NetworkManager net = NetworkManager.Singleton;
        Lobby lobby = Lobby.Instance;
        if (net != null && net.IsConnectedClient && lobby != null &&
            lobby.TryGetCountdownElapsed(out float elapsed))
        {
            if (elapsed >= 0f)
            {
                ShowOnly(null);
                errorLabel.gameObject.SetActive(false);
                countdown?.Render(canvas.transform, elapsed);
                lobby.NotifyCountdownPresented(elapsed);
            }
            else
            {
                readyButton.interactable = false;
                startButton.interactable = false;
            }

            return;
        }

        countdown?.Clear();
        if (lobbyManager == null || net == null)
        {
            ShowOnly(null);
            errorLabel.text = lobbyManager == null ? "LobbyManager not assigned." : "NetworkManager not found.";
            return;
        }

        if (lobbyManager.IsConnecting)
        {
            ShowConnecting(canCancel: false);
        }
        else if (!net.IsListening)
        {
            ShowOnly(connectGroup);
            mainMenuButton.interactable = !net.ShutdownInProgress;
        }
        else if (!net.IsConnectedClient || lobby == null || !lobby.IsSpawned)
        {
            ShowConnecting(canCancel: true);
        }
        else
        {
            ShowOnly(lobbyGroup);
            RefreshLobby(net, lobby);
        }

        bool hasStatus = connectGroup.activeSelf && !string.IsNullOrEmpty(lobbyManager.StatusMessage);
        bool joiningAsNavigator = navigatorForm.activeSelf;
        SetActive(connectionStatusPanel, hasStatus && !joiningAsNavigator);
        SetActive(navigatorStatusLabel.gameObject, hasStatus && joiningAsNavigator);
        if (hasStatus)
        {
            TextMeshProUGUI message = joiningAsNavigator ? navigatorStatusLabel : statusLabel;
            message.text = lobbyManager.StatusMessage;
            Color normalColor = joiningAsNavigator ? navigatorStatusTextColor : statusTextColor;
            message.color = lobbyManager.StatusIsError ? connectionErrorColor : normalColor;
        }
    }

    private void ShowConnecting(bool canCancel)
    {
        bool layoutChanged = !connectingGroup.activeSelf || cancelButton.gameObject.activeSelf != canCancel;
        ShowOnly(connectingGroup);
        SetActive(cancelButton.gameObject, canCancel);

        if (layoutChanged)
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)connectingGroup.transform.parent);
    }

    private void ShowOnly(GameObject group)
    {
        SetActive(connectGroup, group == connectGroup);
        SetActive(connectingGroup, group == connectingGroup);
        SetActive(lobbyGroup, group == lobbyGroup);
        SetActive(errorLabel.gameObject, group == null);
        if (group != connectGroup)
        {
            SetActive(connectionStatusPanel, false);
            SetActive(navigatorStatusLabel.gameObject, false);
        }
    }

    private static void SetActive(GameObject go, bool active)
    {
        if (go != null && go.activeSelf != active)
            go.SetActive(active);
    }

    private void RefreshLobby(NetworkManager net, Lobby lobby)
    {
        bool isHost = net.IsHost;
        string joinCode = lobbyManager.RelayJoinCode;
        bool showCode = isHost && !string.IsNullOrEmpty(joinCode);
        SetActive(joinCodeBand, showCode);
        if (showCode)
            joinCodeLabel.text = joinCode;

        LobbyEntry? explorer = null;
        LobbyEntry? navigator = null;
        foreach (LobbyEntry player in lobby.Players)
        {
            if (player.Role == PlayerRole.Explorer)
                explorer = player;
            else if (player.Role == PlayerRole.Navigator)
                navigator = player;
        }

        explorerStatusLabel.text = PlayerStatus(PlayerRole.Explorer, explorer, net.LocalClientId);
        navigatorStatusLabelInLobby.text = PlayerStatus(PlayerRole.Navigator, navigator, net.LocalClientId);

        if (lobby.TryGetLocalPlayer(out LobbyEntry me))
        {
            readyButton.interactable = true;
            readyButton.SetActiveMode(me.Ready);
            readyButtonLabel.text = me.Ready ? "Cancel Ready" : "Ready";
        }
        else
        {
            readyButton.interactable = false;
            readyButton.SetActiveMode(false);
            readyButtonLabel.text = "Registering player...";
        }

        bool canStart = isHost && lobby.CanStartGame();
        SetActive(startButton.gameObject, isHost);
        startButton.interactable = canStart;
        SetActive(waitingLabel.gameObject, isHost && !canStart);
        if (isHost && !canStart)
            waitingLabel.text = navigator.HasValue
                ? "Waiting for both players to be ready..."
                : "Waiting for the Navigator to join...";
    }

    private static string PlayerStatus(PlayerRole role, LobbyEntry? player, ulong localClientId)
    {
        if (!player.HasValue)
            return $"{role}  -  Waiting to join";

        LobbyEntry entry = player.Value;
        string local = entry.ClientId == localClientId ? " (you)" : "";
        return $"{role}{local}  -  {(entry.Ready ? "Ready" : "Not ready")}";
    }

    private void SetConnectionMode(int mode)
    {
        connectionMode = mode;
        ApplyConnectionMode();
    }

    private void ApplyConnectionMode()
    {
        bool relay = connectionMode == 0;
        relayModeButton.SetActiveMode(relay);
        lanModeButton.SetActiveMode(!relay);
        addressField.SetTextWithoutNotify(relay ? relayJoinCode : serverAddress);
        ((TextMeshProUGUI)addressField.placeholder).text = relay ? "Join code" : "Host IP address";
        joinButton.interactable = !string.IsNullOrWhiteSpace(addressField.text);
    }

    private void OnAddressChanged(string value)
    {
        joinButton.interactable = !string.IsNullOrWhiteSpace(value);
        if (connectionMode == 0)
            relayJoinCode = value;
        else
            serverAddress = value;
    }

    private void SetNavigatorSelected(bool selected)
    {
        navigatorForm.SetActive(selected);
        navigatorButton.SetActiveMode(selected);
    }

    private void OnHostClicked()
    {
        SetNavigatorSelected(false);
        if (connectionMode == 0)
            lobbyManager.StartExplorerHostRelay();
        else
            lobbyManager.StartExplorerHost();
    }

    private void OnJoinClicked()
    {
        if (!joinButton.isActiveAndEnabled || !joinButton.IsInteractable())
            return;

        if (connectionMode == 0)
        {
            lobbyManager.JoinAsNavigatorRelay(relayJoinCode);
        }
        else
        {
            lobbyManager.SetServerAddress(serverAddress);
            lobbyManager.JoinAsNavigator();
        }
    }

    private void OnMainMenuClicked()
    {
        NetworkManager net = NetworkManager.Singleton;
        if (lobbyManager.IsConnecting || (net != null && (net.IsListening || net.ShutdownInProgress)))
            return;

        // Netcode keeps its manager across scene loads. Reopening the lobby should start with a fresh transport.
        if (net != null)
            Destroy(net.gameObject);

        SceneManager.LoadScene("MainMenuScene");
    }

    private void OnReadyClicked()
    {
        if (Lobby.Instance != null)
            Lobby.Instance.ToggleReady();
    }

    private void OnStartClicked()
    {
        if (Lobby.Instance != null && Lobby.Instance.CanStartGame())
            Lobby.Instance.StartGame();
    }
}

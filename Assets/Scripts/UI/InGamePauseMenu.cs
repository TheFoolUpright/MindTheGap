using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;

[DefaultExecutionOrder(-100)]
public sealed class InGamePauseMenu : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private GraphicRaycaster desktopRaycaster;
    [SerializeField] private TrackedDeviceGraphicRaycaster vrRaycaster;
    [SerializeField] private GameObject backdrop;
    [SerializeField] private GameObject menuPage;
    [SerializeField] private GameObject confirmPage;
    [SerializeField] private GameObject optionsPage;
    [SerializeField] private TMP_Text joinHeading;
    [SerializeField] private TMP_Text joinAddress;
    [SerializeField] private TMP_Text copyLabel;
    [SerializeField] private TMP_Text confirmMessage;
    [SerializeField] private Button copyButton;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button exitButton;
    [SerializeField] private Button backButton;
    [SerializeField] private Button confirmExitButton;
    [SerializeField] private Button optionsButton;
    [SerializeField] private Button optionsBackButton;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;

    [Header("VR Placement")]
    [SerializeField, Min(0.1f)] private float vrDistance = 0.85f;
    [SerializeField, Min(0.0001f)] private float vrScale = 0.001f;

    private readonly List<Behaviour> suspended = new();
    private readonly List<XRBaseInteractor> filteredInteractors = new();
    private readonly Dictionary<CurveInteractionCaster, float> rayDistances = new();
    private readonly XRSelectFilterDelegate pauseSelectFilter = new((hand, target) => hand.IsSelecting(target));

    private GameSessionConnection connection;
    private InputAction explorerMenuAction;
    private XROrigin rig;
    private ExplorerStunController stun;
    private NavigatorMapCursorPan mapCursor;
    private XRUIInputModule desktopXRModule;
    private bool vr;

    private static InGamePauseMenu openMenu;
    public static bool IsOpen => openMenu != null;

    private void Awake() => SetVisible(false);

    private void Start()
    {
        var network = NetworkManager.Singleton;
        if (network == null || !network.TryGetComponent(out connection))
            return;

        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            if (connection.IsExplorer)
            {
                rig ??= root.GetComponentInChildren<XROrigin>();
                stun ??= root.GetComponentInChildren<ExplorerStunController>();
            }
            else
            {
                mapCursor ??= root.GetComponentInChildren<NavigatorMapCursorPan>();
            }
        }

        if (connection.IsExplorer)
        {
            explorerMenuAction = new InputAction("Pause", InputActionType.Button, "<XRController>{LeftHand}/menuButton");
            explorerMenuAction.Enable();
        }

        resumeButton.onClick.AddListener(() => Close());
        exitButton.onClick.AddListener(ShowConfirmation);
        backButton.onClick.AddListener(() => ShowMenu(resumeButton));
        confirmExitButton.onClick.AddListener(ExitToMainMenu);
        copyButton.onClick.AddListener(CopyAddress);
        optionsButton.onClick.AddListener(ShowOptions);
        optionsBackButton.onClick.AddListener(() => ShowMenu(optionsButton));
        musicSlider.onValueChanged.AddListener(GameAudioManager.SetMusicVolume);
        sfxSlider.onValueChanged.AddListener(GameAudioManager.SetSfxVolume);
        SetJoinDetails();
    }

    private void Update()
    {
        if (connection == null || connection.IsLeaving || GameSessionState.Instance?.Phase == GamePhase.Finished)
            return;

        bool menuPressed = explorerMenuAction?.WasPressedThisFrame() == true;
        if (menuPressed || Keyboard.current?.escapeKey.wasPressedThisFrame == true)
        {
            if (openMenu == this)
            {
                if (optionsPage.activeSelf)
                    ShowMenu(optionsButton);
                else if (confirmPage.activeSelf)
                    ShowMenu(resumeButton);
                else
                    Close();
            }
            else if (stun == null || !stun.IsStunned)
            {
                Open();
            }
        }
    }

    private void Open()
    {
        ConfigureCanvas();
        openMenu = this;
        SetVisible(true);
        ShowMenu(resumeButton);
        copyLabel.text = connection.UsesRelay ? "Copy Code" : "Copy Address";

        if (mapCursor != null)
            mapCursor.BeginPauseMenu();

        if (vr)
        {
            foreach (var provider in rig.GetComponentsInChildren<LocomotionProvider>(true))
                Suspend(provider);
            foreach (var interactor in rig.GetComponentsInChildren<XRBaseInteractor>(true))
            {
                if (interactor is XRSocketInteractor)
                    continue;

                interactor.selectFilters.Add(pauseSelectFilter);
                filteredInteractors.Add(interactor);
            }
            foreach (var caster in rig.GetComponentsInChildren<CurveInteractionCaster>(true))
            {
                rayDistances.Add(caster, caster.castDistance);
                caster.castDistance = Mathf.Max(caster.castDistance, 2f);
            }
            foreach (var raycaster in FindObjectsByType<TrackedDeviceGraphicRaycaster>(FindObjectsSortMode.None))
            {
                if (raycaster != vrRaycaster)
                    Suspend(raycaster);
            }
        }
        else if (EventSystem.current != null &&
                 EventSystem.current.currentInputModule is XRUIInputModule xrModule && !xrModule.enableMouseInput)
        {
            // Mouse input also lets a desktop test of the Explorer use the menu.
            desktopXRModule = xrModule;
            desktopXRModule.enableMouseInput = true;
        }
    }

    // A stun takes over the same locomotion providers. Restore them before it suspends them.
    public static void CloseForExplorerStun()
    {
        if (openMenu != null && openMenu.connection.IsExplorer)
            openMenu.Close();
    }

    public static void CloseForCredits()
    {
        if (openMenu != null)
            openMenu.Close(restoreCursor: false);
    }

    private void Close(bool restoreCursor = true)
    {
        if (openMenu != this)
            return;

        openMenu = null;
        SaveAndHideOptions();
        SetVisible(false);
        if (mapCursor != null)
            mapCursor.EndPauseMenu(restoreCursor);
        if (desktopXRModule != null)
            desktopXRModule.enableMouseInput = false;
        desktopXRModule = null;

        foreach (var interactor in filteredInteractors)
        {
            if (interactor != null)
                interactor.selectFilters.Remove(pauseSelectFilter);
        }
        filteredInteractors.Clear();
        foreach (var (caster, distance) in rayDistances)
        {
            if (caster != null)
                caster.castDistance = distance;
        }
        rayDistances.Clear();
        foreach (var component in suspended)
        {
            if (component != null)
                component.enabled = true;
        }
        suspended.Clear();
    }

    private void Suspend(Behaviour component)
    {
        if (!component.enabled)
            return;

        suspended.Add(component);
        component.enabled = false;
    }

    private void ConfigureCanvas()
    {
        Camera camera = rig != null ? rig.Camera : null;
        vr = camera != null && camera.stereoEnabled;
        canvas.renderMode = vr ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
        backdrop.SetActive(!vr);

        if (vr)
        {
            canvas.worldCamera = camera;
            transform.SetParent(camera.transform, false);
            transform.localPosition = Vector3.forward * vrDistance;
            transform.localScale = Vector3.one * vrScale;
            ((RectTransform)transform).sizeDelta = ((RectTransform)menuPage.transform).rect.size;
        }
    }

    private void SetVisible(bool visible)
    {
        canvas.enabled = visible;
        desktopRaycaster.enabled = visible && !vr;
        vrRaycaster.enabled = visible && vr;
    }

    private void SetJoinDetails()
    {
        bool relay = connection.UsesRelay;
        joinHeading.text = relay ? "RELAY JOIN CODE" : "LAN CONNECTION";
        string address = connection.Address;
        if (string.IsNullOrEmpty(address))
            address = connection.IsExplorer ? "Hosting on LAN" : "Address unavailable";
        joinAddress.text = address;
        if (!relay)
        {
            joinAddress.characterSpacing = 0f;
            joinAddress.fontSizeMax = Mathf.Min(joinAddress.fontSizeMax, 48f);
        }

        copyButton.gameObject.SetActive(!connection.IsExplorer && !string.IsNullOrEmpty(connection.Address));
        if (!connection.IsExplorer)
        {
            confirmMessage.text = relay
                ? "You can rejoin with the same code\nwhile the Explorer is still hosting."
                : "You can rejoin while the Explorer\nis still hosting on LAN.";
        }
    }

    private void CopyAddress()
    {
        GUIUtility.systemCopyBuffer = connection.Address;
        copyLabel.text = "Copied";
    }

    private void ExitToMainMenu()
    {
        backButton.interactable = false;
        confirmExitButton.interactable = false;
        connection.ExitToMainMenu();
    }

    private void ShowMenu(Button selectedButton)
    {
        SaveAndHideOptions();
        confirmPage.SetActive(false);
        menuPage.SetActive(true);
        SelectForDesktop(selectedButton);
    }

    private void ShowConfirmation()
    {
        menuPage.SetActive(false);
        confirmPage.SetActive(true);
        SelectForDesktop(backButton);
    }

    private void ShowOptions()
    {
        musicSlider.SetValueWithoutNotify(GameAudioManager.SavedMusicVolume);
        sfxSlider.SetValueWithoutNotify(GameAudioManager.SavedSfxVolume);
        menuPage.SetActive(false);
        optionsPage.SetActive(true);
        SelectForDesktop(musicSlider);
    }

    private void SaveAndHideOptions()
    {
        if (!optionsPage.activeSelf)
            return;

        GameAudioManager.SaveVolumes(musicSlider.value, sfxSlider.value);
        optionsPage.SetActive(false);
    }

    private void SelectForDesktop(Selectable selectable)
    {
        if (!vr && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(selectable.gameObject);
    }

    private void OnDestroy()
    {
        Close(restoreCursor: false);
        explorerMenuAction?.Dispose();
    }
}

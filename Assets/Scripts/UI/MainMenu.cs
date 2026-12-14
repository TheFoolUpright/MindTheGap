using System.Collections;

using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;

using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;

using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Casters;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Management;

[RequireComponent(typeof(Camera))]
public sealed class MainMenu : MonoBehaviour
{
    [SerializeField] private Canvas canvas;
    [SerializeField] private GameObject startButton;
    [SerializeField] private GameObject xrRigPrefab;

    [Header("Options")]
    [SerializeField] private GameObject buttonBlock;
    [SerializeField] private GameObject optionsButton;
    [SerializeField] private GameObject optionsPanel;
    [SerializeField] private Slider musicSlider;
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private AudioMixer audioMixer;

    private const string MusicKey = "MindTheGap.MusicVolume";
    private const string SfxKey = "MindTheGap.SfxVolume";

    // Keep the mixer loaded while switching from the menu through the lobby to gameplay.
    private static AudioMixer sessionMixer;
    private EventSystem menuEvents;
    private InputAction moveAction;

    private void Start()
    {
        sessionMixer = audioMixer;
        musicSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(MusicKey, 1f));
        sfxSlider.SetValueWithoutNotify(PlayerPrefs.GetFloat(SfxKey, 1f));
        ApplyMusicVolume(musicSlider.value);
        ApplySfxVolume(sfxSlider.value);

        var camera = GetComponent<Camera>();
        var root = (RectTransform)canvas.transform;
        if (xrRigPrefab != null && XRGeneralSettings.Instance?.Manager?.activeLoader != null)
        {
            SetUpVR(canvas, root, camera);
            return;
        }

        camera.orthographic = true;
        canvas.worldCamera = camera;
        canvas.gameObject.AddComponent<GraphicRaycaster>();
        var events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        menuEvents = events.GetComponent<EventSystem>();
        moveAction = events.GetComponent<InputSystemUIInputModule>().move.action;
        moveAction.performed += FocusFirstButton;
    }

    private void SetUpVR(Canvas canvas, RectTransform root, Camera flatCamera)
    {
        var rig = Instantiate(xrRigPrefab);
        var headCamera = rig.GetComponentInChildren<Camera>();
        flatCamera.enabled = false;
        if (flatCamera.TryGetComponent<AudioListener>(out var listener))
            listener.enabled = false;
        headCamera.clearFlags = CameraClearFlags.SolidColor;
        headCamera.backgroundColor = flatCamera.backgroundColor;

        // Keep the player stationary and let the same rig used by the lobby reach the menu.
        foreach (var provider in rig.GetComponentsInChildren<LocomotionProvider>(true))
            provider.enabled = false;
        foreach (var caster in rig.GetComponentsInChildren<CurveInteractionCaster>(true))
            caster.castDistance = Mathf.Max(caster.castDistance, 5f);

        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = headCamera;

        canvas.gameObject.AddComponent<TrackedDeviceGraphicRaycaster>();
        new GameObject("EventSystem", typeof(EventSystem), typeof(XRUIInputModule));

        PlaceInFront(root, rig.transform.position + Vector3.up * 1.6f, rig.transform.forward);
        StartCoroutine(CentreOnHead(root, headCamera.transform));
    }

    private static IEnumerator CentreOnHead(RectTransform root, Transform head)
    {
        yield return new WaitForSecondsRealtime(0.5f);
        var forward = Vector3.ProjectOnPlane(head.forward, Vector3.up);
        if (forward.sqrMagnitude > 0.001f)
            PlaceInFront(root, head.position, forward.normalized);
    }

    private static void PlaceInFront(RectTransform root, Vector3 eyePosition, Vector3 forward)
    {
        root.SetPositionAndRotation(eyePosition + forward * 1.6f - Vector3.up * 0.12f,
            Quaternion.LookRotation(forward, Vector3.up));
    }

    private void FocusFirstButton(InputAction.CallbackContext context)
    {
        if (menuEvents.currentSelectedGameObject == null && context.ReadValue<Vector2>() != Vector2.zero)
        {
            if (optionsPanel.activeSelf)
                menuEvents.SetSelectedGameObject(musicSlider.gameObject);
            else
                menuEvents.SetSelectedGameObject(startButton);
        }
    }

    public void OpenOptions()
    {
        buttonBlock.SetActive(false);
        optionsPanel.SetActive(true);
        menuEvents?.SetSelectedGameObject(musicSlider.gameObject);
    }

    public void CloseOptions()
    {
        PlayerPrefs.SetFloat(MusicKey, musicSlider.value);
        PlayerPrefs.SetFloat(SfxKey, sfxSlider.value);
        PlayerPrefs.Save();

        optionsPanel.SetActive(false);
        buttonBlock.SetActive(true);
        menuEvents?.SetSelectedGameObject(optionsButton);
    }

    public void ApplyMusicVolume(float value)
    {
        sessionMixer.SetFloat("MusicVolume", ToDecibels(value));
    }

    public void ApplySfxVolume(float value)
    {
        float decibels = ToDecibels(value);
        sessionMixer.SetFloat("WorldSfxVolume", decibels);
        sessionMixer.SetFloat("UIVolume", decibels);
        sessionMixer.SetFloat("AmbienceVolume", decibels);
    }

    private static float ToDecibels(float value)
    {
        return 20f * Mathf.Log10(Mathf.Clamp(value, 0.0001f, 1f));
    }

    private void OnDestroy()
    {
        if (moveAction != null)
            moveAction.performed -= FocusFirstButton;
    }

    public void OpenLobby()
    {
        SceneManager.LoadScene("LobbyScene");
    }

    public void ExitToDesktop()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

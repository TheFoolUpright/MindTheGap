using System.Collections;
using TMPro;
using Unity.Netcode;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

public sealed class TrainDeparturePresentation : MonoBehaviour
{
    [SerializeField] private AudioSource departureAudio;
    [SerializeField] private AudioClip fullyChargedClip;
    [SerializeField] private AudioClip startBeep;
    [SerializeField] private AudioClip departureSound;
    [SerializeField] private TMP_FontAsset titleFont;
    [SerializeField] private TMP_FontAsset bodyFont;
    [SerializeField, TextArea(2, 8)] private string credits = "Mary McEntee\nYehor";

    private static readonly Color Cream = new Color32(255, 243, 214, 255);
    private static readonly Color Amber = new Color32(252, 212, 89, 255);
    private static readonly Color SunsetCoral = new Color32(240, 68, 32, 255);
    private static readonly Color DeepCrimson = new Color32(157, 35, 64, 255);
    private static readonly Vector2 DesignSize = new Vector2(1080, 720);

    private IEnumerator Start()
    {
#if UNITY_EDITOR
        Transform preview = transform.Find(PreviewName);
        if (preview != null)
            Destroy(preview.gameObject);
#endif

        bool playedFullyCharged = false;
        while (GameSessionState.Instance == null || GameSessionState.Instance.Phase != GamePhase.Finished)
        {
            if (!playedFullyCharged && GameSessionState.Instance?.Phase == GamePhase.Endgame)
            {
                playedFullyCharged = true;
                if (departureAudio != null && fullyChargedClip != null)
                    departureAudio.PlayOneShot(fullyChargedClip);
            }
            yield return null;
        }

        GameSessionState session = GameSessionState.Instance;
        InGamePauseMenu.CloseForCredits();
        Camera camera = Camera.main;
        while (camera == null)
        {
            yield return null;
            camera = Camera.main;
        }

        bool vr = session.IsHost && camera.stereoEnabled;
        XROrigin rig = vr ? camera.GetComponentInParent<XROrigin>() : null;
        if (rig != null)
        {
            foreach (var provider in rig.GetComponentsInChildren<LocomotionProvider>(true))
                provider.enabled = false;
        }

        RectTransform root = CreateCanvas(camera, vr);
        Image black = CreateBackdrop(root, Color.clear);

        if (departureAudio != null && startBeep != null)
        {
            departureAudio.PlayOneShot(startBeep);
            yield return new WaitForSecondsRealtime(startBeep.length);
        }
        if (departureAudio != null && departureSound != null)
            departureAudio.PlayOneShot(departureSound);

        yield return new WaitForSecondsRealtime(0.55f);
        const float fadeSeconds = 1.15f;
        for (float time = 0f; time < fadeSeconds; time += Time.unscaledDeltaTime)
        {
            black.color = new Color(0f, 0f, 0f, Mathf.SmoothStep(0f, 1f, time / fadeSeconds));
            yield return null;
        }
        black.color = Color.black;

        if (vr)
        {
            // Move the text to a comfortable reading distance once the world is black.
            camera.cullingMask = 1 << root.gameObject.layer;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            root.localPosition = Vector3.forward * 1.65f;
            root.localScale = Vector3.one * 0.0015f;
        }

        RectTransform victory = CreatePage(root, "Victory");
        BuildVictory(victory);
        yield return new WaitForSecondsRealtime(2.5f);

        Destroy(victory.gameObject);
        BuildCredits(CreatePage(root, "Credits"), vr);

        // Require a fresh press so input held during the fade can't skip the credits.
        while (MenuInputHeld(vr))
            yield return null;
        while (!MenuInputHeld(vr))
            yield return null;

        NetworkManager network = NetworkManager.Singleton;
        if (network != null && network.TryGetComponent(out GameSessionConnection connection))
        {
            connection.ExitToMainMenu();
            yield break;
        }

        if (network != null && network.IsListening && !network.ShutdownInProgress)
            network.Shutdown();
        while (network != null && (network.IsListening || network.ShutdownInProgress))
            yield return null;

        SceneManager.LoadScene("MainMenuScene");
    }

    private void BuildVictory(RectTransform page)
    {
        const string message = "You Escaped!";
        const float titleY = 85f;
        // Match the font size, shadow colors and offsets in MainMenuScene.
        TMP_Text deepShadow = CreateText(page, "Title Shadow - Deep Crimson", titleFont, DeepCrimson, 92, titleY - 8, 140);
        deepShadow.rectTransform.anchoredPosition += Vector2.right * 6;
        deepShadow.text = message;
        TMP_Text coralShadow = CreateText(page, "Title Shadow - Sunset Coral", titleFont, SunsetCoral, 92, titleY - 4, 140);
        coralShadow.rectTransform.anchoredPosition += Vector2.right * 3;
        coralShadow.text = message;
        CreateText(page, "Title", titleFont, Cream, 92, titleY, 140).text = message;
        CreateText(page, "Body", bodyFont, Cream, 39, -54, 140).text = "The train has departed.";
    }

    private void BuildCredits(RectTransform page, bool vr)
    {
        CreateText(page, "Title", titleFont, Amber, 88, 85, 140).text = "Credits";
        CreateText(page, "Names", bodyFont, Cream, 39, -85, 230).text = credits;
        CreateText(page, "Menu Prompt", bodyFont, Amber, 24, -276, 54).text =
            vr ? "B   /   Main Menu" : "Esc   /   Main Menu";
    }

    private static RectTransform CreatePage(RectTransform parent, string name)
    {
        var page = new GameObject(name, typeof(RectTransform));
        page.layer = parent.gameObject.layer;
        var rect = (RectTransform)page.transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = DesignSize;
        return rect;
    }

    private static Image CreateBackdrop(RectTransform root, Color color)
    {
        Image black = new GameObject("Black", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        black.gameObject.layer = root.gameObject.layer;
        black.transform.SetParent(root, false);
        black.rectTransform.anchorMin = Vector2.zero;
        black.rectTransform.anchorMax = Vector2.one;
        black.rectTransform.offsetMin = Vector2.zero;
        black.rectTransform.offsetMax = Vector2.zero;
        black.color = color;
        black.raycastTarget = false;
        return black;
    }

    private RectTransform CreateCanvas(Camera camera, bool vr)
    {
        var canvasObject = new GameObject("Train Departure", typeof(RectTransform), typeof(Canvas));
        var canvas = canvasObject.GetComponent<Canvas>();
        var root = (RectTransform)canvasObject.transform;
        canvas.sortingOrder = short.MaxValue;

        if (!vr)
        {
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            root.SetParent(transform, false);
            var scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = DesignSize;
            scaler.matchWidthOrHeight = 0.5f;
            return root;
        }

        canvasObject.layer = LayerMask.NameToLayer("Endgame UI");
        camera.cullingMask |= 1 << canvasObject.layer;
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = camera;
        root.SetParent(camera.transform, false);
        root.sizeDelta = DesignSize;
        float distance = camera.nearClipPlane + 0.06f;
        root.localPosition = Vector3.forward * distance;
        root.localScale = Vector3.one * (distance * 8f / DesignSize.y);
        return root;
    }

    private static TMP_Text CreateText(
        RectTransform root, string name, TMP_FontAsset font, Color color,
        float fontSize, float y, float height)
    {
        var textObject = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.layer = root.gameObject.layer;
        var text = textObject.GetComponent<TextMeshProUGUI>();
        text.rectTransform.SetParent(root, false);
        text.rectTransform.anchoredPosition = new Vector2(0f, y);
        text.rectTransform.sizeDelta = new Vector2(880f, height);
        text.font = font;
        text.color = color;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;
        return text;
    }

    private static bool MenuInputHeld(bool vr)
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.isPressed)
            return true;

        return vr && InputDevices.GetDeviceAtXRNode(XRNode.RightHand)
            .TryGetFeatureValue(UnityEngine.XR.CommonUsages.secondaryButton, out bool pressed) && pressed;
    }

#if UNITY_EDITOR
    private const string PreviewName = "Departure Preview";

    [ContextMenu("Preview/Victory")]
    private void PreviewVictory() => ShowPreview(false);

    [ContextMenu("Preview/Credits")]
    private void PreviewCredits() => ShowPreview(true);

    [ContextMenu("Preview/Clear")]
    private void ClearPreview()
    {
        if (Application.isPlaying)
            return;

        Transform preview = transform.Find(PreviewName);
        if (preview != null)
            DestroyImmediate(preview.gameObject);
    }

    private void ShowPreview(bool showCredits)
    {
        if (Application.isPlaying)
            return;

        ClearPreview();
        RectTransform root = CreateCanvas(null, false);
        root.name = PreviewName;
        root.gameObject.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        // GameSession has no camera until a role scene loads.
        var previewCamera = new GameObject("Preview Camera", typeof(Camera)).GetComponent<Camera>();
        previewCamera.transform.SetParent(root, false);
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = Color.black;
        previewCamera.cullingMask = 0;
        previewCamera.depth = -100;
        previewCamera.stereoTargetEye = StereoTargetEyeMask.None;
        CreateBackdrop(root, Color.black);
        RectTransform page = CreatePage(root, showCredits ? "Credits" : "Victory");
        if (showCredits)
            BuildCredits(page, false);
        else
            BuildVictory(page);

        Canvas.ForceUpdateCanvases();
        UnityEditor.EditorApplication.QueuePlayerLoopUpdate();
    }
#endif
}

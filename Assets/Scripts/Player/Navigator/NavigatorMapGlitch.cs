using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal sealed class NavigatorMapGlitch
{
    internal const float RevealSeconds = 0.2f;
    private static readonly int SignalId = Shader.PropertyToID("_Signal");
    private static readonly Color Cyan = new Color32(3, 193, 254, 255);
    private static readonly Color Magenta = new Color32(243, 24, 126, 255);

    private readonly TextMeshProUGUI label;
    private readonly Color labelColor;
    private readonly TextMeshProUGUI cyanFringe;
    private readonly TextMeshProUGUI magentaFringe;
    private readonly RawImage interference;
    private readonly Material material;
    private RectTransform map;
    private Vector2 mapPosition;
    private float beganAt;
    private float revealAt = -1f;

    internal bool IsRunning { get; private set; }

    internal NavigatorMapGlitch(RectTransform overlay, TextMeshProUGUI label, Shader shader)
    {
        this.label = label;
        labelColor = label.color;
        GameObject graphic = new("Signal Interference", typeof(RectTransform), typeof(CanvasRenderer), typeof(RawImage));
        RectTransform rect = (RectTransform)graphic.transform;
        rect.SetParent(overlay, false);
        rect.SetAsFirstSibling();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        material = new Material(shader);
        interference = graphic.GetComponent<RawImage>();
        interference.material = material;
        interference.raycastTarget = false;
        interference.enabled = false;

        cyanFringe = CreateFringe(label, "Cyan Fringe");
        magentaFringe = CreateFringe(label, "Magenta Fringe");
    }

    private static TextMeshProUGUI CreateFringe(TextMeshProUGUI source, string name)
    {
        TextMeshProUGUI fringe = Object.Instantiate(source, source.transform.parent, false);
        fringe.gameObject.name = name;
        fringe.transform.SetSiblingIndex(source.transform.GetSiblingIndex());
        fringe.enabled = false;
        return fringe;
    }

    internal void Begin(RectTransform currentMap)
    {
        Stop();
        beganAt = Time.unscaledTime;
        IsRunning = true;
        TrackMap(currentMap);
        interference.enabled = true;
        Draw();
    }

    internal void TrackMap(RectTransform currentMap)
    {
        if (map != null)
            map.anchoredPosition = mapPosition;

        map = IsRunning ? currentMap : null;
        if (map != null)
            mapPosition = map.anchoredPosition;
    }

    internal void Reveal() => revealAt = Time.unscaledTime;

    internal void Draw()
    {
        if (!IsRunning)
            return;

        float age = Time.unscaledTime - beganAt;
        float intro = 1f - Mathf.SmoothStep(0f, 1f, age / 0.32f);
        float reveal = revealAt >= 0f ? Mathf.Clamp01((Time.unscaledTime - revealAt) / RevealSeconds) : 0f;
        float fade = 1f - Mathf.SmoothStep(0f, 1f, reveal);
        float settleBurst = Mathf.Sin(reveal * Mathf.PI) * 0.6f;
        float strength = Mathf.Clamp01(0.62f + intro * 0.38f + settleBurst) * fade;
        material.SetVector(SignalId, new Vector4(age, strength, fade, 0f));

        Color text = labelColor;
        text.a *= fade;
        label.color = text;

        float split = (1.5f + strength * 7f) * fade;
        float fringeOpacity = (0.48f + strength * 0.44f) * fade;
        DrawFringe(cyanFringe, Cyan, -split, fringeOpacity);
        DrawFringe(magentaFringe, Magenta, split, fringeOpacity);

        if (map != null)
        {
            float step = Mathf.Floor(age * 20f);
            float offset = Mathf.Sin(step * 9.17f + 1.4f) * (intro + settleBurst) * fade;
            map.anchoredPosition = mapPosition + new Vector2(map.rect.width * 0.012f * offset, 0f);
        }
    }

    private void DrawFringe(TextMeshProUGUI fringe, Color color, float offset, float opacity)
    {
        fringe.enabled = label.enabled;
        if (!fringe.enabled)
            return;

        color.a = labelColor.a * opacity;
        fringe.color = color;
        fringe.rectTransform.anchoredPosition = label.rectTransform.anchoredPosition + new Vector2(offset, 0f);
    }

    internal void Stop()
    {
        IsRunning = false;
        revealAt = -1f;
        TrackMap(null);
        if (label != null)
            label.color = labelColor;
        if (cyanFringe != null)
            cyanFringe.enabled = false;
        if (magentaFringe != null)
            magentaFringe.enabled = false;
        if (interference != null)
            interference.enabled = false;
    }

    internal void Dispose()
    {
        Stop();
        if (material != null)
            Object.Destroy(material);
    }
}

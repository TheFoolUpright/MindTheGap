using UnityEngine;

[RequireComponent(typeof(CutPath), typeof(CuttingProgress))]
public class CuttingSeamUI : MonoBehaviour
{
    // Keep the existing prefab references so the old rectangular canvases stay hidden.
    [System.Serializable]
    private class SideUI { public Canvas canvas; }
    [SerializeField, HideInInspector] private SideUI front, right, back, left;
    [SerializeField] private CutterTool cutter;
    [SerializeField] private float visibleDistance = 2f;
    [SerializeField] private bool alwaysVisible;
    [SerializeField, Min(0.001f)] private float lineWidth = 0.005f;
    [SerializeField, Min(0.001f)] private float markerDiameter = 0.016f;
    [SerializeField, Min(0f)] private float surfaceOffset = 0.002f;

    private CutPath path;
    private CuttingProgress progress;
    private Canvas ringCanvas;
    private RectTransform canvasRect;
    private CircularCutGraphic ring;

    private void Awake()
    {
        path = GetComponent<CutPath>();
        progress = GetComponent<CuttingProgress>();
        foreach (SideUI side in new[] { front, right, back, left })
        {
            if (side != null && side.canvas != null)
                side.canvas.gameObject.SetActive(false);
        }

        GameObject surface = new GameObject("Circular Seam Canvas", typeof(RectTransform), typeof(Canvas));
        surface.layer = gameObject.layer;
        canvasRect = (RectTransform)surface.transform;
        canvasRect.SetParent(transform, false);
        ringCanvas = surface.GetComponent<Canvas>();
        ringCanvas.renderMode = RenderMode.WorldSpace;
        ringCanvas.enabled = false;

        GameObject drawing = new GameObject("Circular Seam", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(CircularCutGraphic));
        drawing.layer = gameObject.layer;
        ring = drawing.GetComponent<CircularCutGraphic>();
        ring.rectTransform.SetParent(canvasRect, false);
        ring.rectTransform.anchorMin = Vector2.zero;
        ring.rectTransform.anchorMax = Vector2.one;
        ring.rectTransform.sizeDelta = Vector2.zero;
        ring.raycastTarget = false;
    }

    private void LateUpdate()
    {
        CutterTool active = cutter;
        if (active == null)
            active = progress.Cutter;
        bool show = !progress.IsCompleted && (alwaysVisible || (active != null && active.IsHeldByHand &&
            (active.transform.position - transform.position).sqrMagnitude <= visibleDistance * visibleDistance));
        ringCanvas.enabled = show;
        if (!show)
            return;

        float radius = path.Radius;
        if (radius <= 0f)
            return;
        // Render vertex coordinates in metres, including on scaled crate instances.
        Vector3 scale = transform.lossyScale;
        canvasRect.localScale = new Vector3(1f / Mathf.Max(Mathf.Abs(scale.x), 0.00001f),
            1f / Mathf.Max(Mathf.Abs(scale.y), 0.00001f), 1f);
        canvasRect.position = transform.position - surfaceOffset * transform.forward;
        float extent = 2f * radius + Mathf.Max(markerDiameter, lineWidth);
        canvasRect.sizeDelta = new Vector2(extent, extent);
        ring.SetStroke(radius, lineWidth, markerDiameter, progress.StartDistance / radius,
            progress.Direction * progress.Progress * 2f * Mathf.PI,
            progress.HasStarted, progress.CanHighlightMarker());
    }

    private void OnDisable()
    {
        if (ringCanvas != null)
            ringCanvas.enabled = false;
    }
}

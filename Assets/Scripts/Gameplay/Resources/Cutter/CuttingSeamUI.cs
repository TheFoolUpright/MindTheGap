using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CutPath), typeof(CuttingProgress))]
public class CuttingSeamUI : MonoBehaviour
{
    [SerializeField] private Canvas seamCanvas;
    [SerializeField] private Image cutArc;
    [SerializeField] private Image marker;
    [SerializeField] private Color readyColor = Color.cyan;
    [SerializeField] private CutterTool cutter;
    [SerializeField] private float visibleDistance = 2f;
    [SerializeField] private bool alwaysVisible;

    private CutPath path;
    private CuttingProgress progress;
    private Color idleColor;

    private void Awake()
    {
        path = GetComponent<CutPath>();
        progress = GetComponent<CuttingProgress>();
        if (seamCanvas == null || marker == null || cutArc == null)
        {
            Debug.LogWarning("Assign the cutting canvas, arc and marker on this crate.", this);
            enabled = false;
            return;
        }
        idleColor = marker.color;
        seamCanvas.enabled = false;
    }

    private void LateUpdate()
    {
        CutterTool active = cutter;
        if (active == null)
            active = progress.Cutter;

        bool nearby = active != null && active.IsHeldByHand &&
            (active.transform.position - transform.position).sqrMagnitude <= visibleDistance * visibleDistance;
        seamCanvas.enabled = !progress.IsCompleted && (alwaysVisible || nearby);
        if (!seamCanvas.enabled || path.Radius <= 0f)
            return;

        float start = progress.StartDistance / path.Radius;
        cutArc.rectTransform.localRotation = Quaternion.Euler(0f, 0f, start * Mathf.Rad2Deg);
        cutArc.fillClockwise = progress.Direction < 0;
        cutArc.fillAmount = progress.Progress;

        marker.enabled = progress.HasStarted;
        if (!marker.enabled)
            return;

        float endDistance = progress.StartDistance + progress.Direction * progress.Progress * path.GetLength();
        Vector3 offset = path.GetPointAtDistance(endDistance) - path.transform.position;
        marker.rectTransform.position = seamCanvas.transform.position + offset;
        marker.color = idleColor;
        if (progress.CanHighlightMarker())
            marker.color = readyColor;
    }

    private void OnDisable()
    {
        if (seamCanvas != null)
            seamCanvas.enabled = false;
    }
}

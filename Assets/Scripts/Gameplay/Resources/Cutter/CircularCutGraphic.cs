using UnityEngine;
using UnityEngine.UI;

public class CircularCutGraphic : MaskableGraphic
{
    private const int RingSegments = 96;
    private float radius, width, dotSize, start, sweep;
    private bool showDot, ready;

    public void SetStroke(float newRadius, float newWidth, float newDotSize, float newStart,
        float newSweep, bool newShowDot, bool newReady)
    {
        if (radius == newRadius && width == newWidth && dotSize == newDotSize &&
            start == newStart && sweep == newSweep && showDot == newShowDot && ready == newReady)
            return;
        radius = newRadius;
        width = newWidth;
        dotSize = newDotSize;
        start = newStart;
        sweep = newSweep;
        showDot = newShowDot;
        ready = newReady;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (radius <= 0f)
            return;
        AddArc(mesh, 0f, 2f * Mathf.PI, Color.white);
        if (sweep > 0f)
            AddArc(mesh, start, sweep, Color.green);
        else if (sweep < 0f)
            AddArc(mesh, start + sweep, -sweep, Color.green);
        if (!showDot)
            return;

        Color32 tint = Color.red;
        if (ready)
            tint = Color.cyan;
        Vector2 center = Unit(start + sweep) * radius;
        int first = mesh.currentVertCount;
        mesh.AddVert(center, tint, Vector2.zero);
        for (int i = 0; i <= 16; i++)
        {
            mesh.AddVert(center + Unit(2f * Mathf.PI * i / 16f) * (dotSize * 0.5f), tint, Vector2.zero);
            if (i > 0)
                mesh.AddTriangle(first, first + i + 1, first + i);
        }
    }

    private void AddArc(VertexHelper mesh, float angle, float length, Color32 tint)
    {
        int count = Mathf.Max(1, Mathf.CeilToInt(length * RingSegments / (2f * Mathf.PI)));
        for (int i = 0; i <= count; i++)
        {
            Vector2 unit = Unit(angle + length * i / count);
            int k = mesh.currentVertCount;
            mesh.AddVert(unit * Mathf.Max(0f, radius - width * 0.5f), tint, Vector2.zero);
            mesh.AddVert(unit * (radius + width * 0.5f), tint, Vector2.zero);
            if (i == 0)
                continue;
            mesh.AddTriangle(k - 2, k, k + 1);
            mesh.AddTriangle(k - 2, k + 1, k - 1);
        }
    }

    private static Vector2 Unit(float angle)
    {
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }
}

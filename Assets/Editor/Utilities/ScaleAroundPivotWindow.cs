using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

// Tools > Mind the Gap > Scale Around Pivot
// Scales objects by a factor around a pivot point instead of around their own
// origin, so an environment parented at (0,0,0) shrinks in place rather than
// sliding towards the world origin. Fully undoable (Ctrl+Z).
public class ScaleAroundPivotWindow : EditorWindow
{
    [SerializeField] private List<Transform> targets = new List<Transform>();
    [SerializeField] private Transform pivot;
    [SerializeField] private bool useBottomOfPivotCollider = true;
    [SerializeField] private float factor = 0.5f;

    private SerializedObject serialized;

    [MenuItem("Tools/Mind the Gap/Scale Around Pivot")]
    private static void Open()
    {
        var window = GetWindow<ScaleAroundPivotWindow>("Scale Around Pivot");

        foreach (GameObject selected in Selection.gameObjects)
        {
            if (selected.scene.IsValid() && !window.targets.Contains(selected.transform))
                window.targets.Add(selected.transform);
        }
    }

    private void OnEnable()
    {
        serialized = new SerializedObject(this);
    }

    private void OnGUI()
    {
        serialized.Update();

        EditorGUILayout.HelpBox(
            "Each target is scaled by the factor and moved so its distance from the " +
            "pivot is scaled too. The pivot point stays exactly where it is.\n\n" +
            "Tip: use MazeExit as the pivot so the tunnel stays connected to the maze.",
            MessageType.Info);

        EditorGUILayout.PropertyField(serialized.FindProperty("targets"), true);
        EditorGUILayout.PropertyField(serialized.FindProperty("pivot"));
        EditorGUILayout.PropertyField(serialized.FindProperty("useBottomOfPivotCollider"),
            new GUIContent("Use Bottom Of Pivot Box",
                "If the pivot has a BoxCollider, pivot at the bottom-centre of it " +
                "(keeps that floor height fixed)."));
        EditorGUILayout.PropertyField(serialized.FindProperty("factor"));

        serialized.ApplyModifiedProperties();

        Vector3 point = GetPivotPoint();
        EditorGUILayout.LabelField("Pivot point", point.ToString("F2"));

        using (new EditorGUI.DisabledScope(targets.Count == 0 || factor <= 0f))
        {
            if (GUILayout.Button($"Scale {targets.Count} object(s) by {factor}"))
                Apply(point);
        }
    }

    private Vector3 GetPivotPoint()
    {
        if (pivot == null)
            return Vector3.zero;

        if (useBottomOfPivotCollider && pivot.TryGetComponent(out BoxCollider box))
            return pivot.TransformPoint(box.center - new Vector3(0f, box.size.y * 0.5f, 0f));

        return pivot.position;
    }

    private void Apply(Vector3 point)
    {
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Scale Around Pivot");

        foreach (Transform t in targets)
        {
            if (t == null)
                continue;

            if (pivot != null && (t == pivot || pivot.IsChildOf(t)))
            {
                Debug.LogWarning(
                    $"Skipping {t.name}: it is (or contains) the pivot. " +
                    "Pick a pivot outside the objects being scaled.", t);
                continue;
            }

            Undo.RecordObject(t, "Scale Around Pivot");
            t.position = point + (t.position - point) * factor;
            t.localScale *= factor;
            EditorUtility.SetDirty(t);
        }

        Undo.CollapseUndoOperations(group);
        Debug.Log($"Scaled {targets.Count} object(s) by {factor} around {point:F2}.");
    }
}

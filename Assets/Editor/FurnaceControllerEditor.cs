using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FurnaceController))]
public sealed class FurnaceControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var furnace = (FurnaceController)target;
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(!furnace.CanCompleteGoalsForTesting))
        {
            if (GUILayout.Button("Test Endgame: Complete Both Goals"))
                furnace.CompleteGoalsForTesting();
        }
    }
}

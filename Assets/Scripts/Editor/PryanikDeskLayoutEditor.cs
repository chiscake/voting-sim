using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PryanikDeskLayout))]
public class PryanikDeskLayoutEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var layout = (PryanikDeskLayout)target;
        EditorGUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(layout.WrappedPrefab == null))
        {
            if (GUILayout.Button("Rebuild Layout (Edit Mode)", GUILayout.Height(32f)))
            {
                Undo.RegisterFullObjectHierarchyUndo(layout.gameObject, "Rebuild Pryanik Layout");
                layout.RebuildLayout();
                EditorSceneManagerMarkDirty(layout);
            }
        }

        EditorGUILayout.HelpBox(
            "Spacing is center-to-center in meters. Rebuild works in the Editor before Play.",
            MessageType.Info);
    }

    private static void EditorSceneManagerMarkDirty(Component c)
    {
        if (c == null || !c.gameObject.scene.IsValid())
            return;
        UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
    }
}

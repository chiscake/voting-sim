using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace VotingSim.Street.Editor
{
    /// <summary>
    /// Compact Editor window for spawning, drawing, rebuilding, and baking modular fence & traffic cone lines.
    /// Open via Tools/Voting Sim/Street Barrier Placer.
    /// </summary>
    public sealed class StreetBarrierPlacerWindow : EditorWindow
    {
        private Vector2 scrollPos;

        [MenuItem("Tools/Voting Sim/Street Barrier Placer")]
        public static void OpenWindow()
        {
            StreetBarrierPlacerWindow window = GetWindow<StreetBarrierPlacerWindow>("Barrier Placer");
            window.minSize = new Vector2(320f, 300f);
            window.Show();
        }

        private void OnGUI()
        {
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Street Barrier Placer", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Create a new Fence or Traffic Cones line and click Start -> End directly in Scene View.\n" +
                "- Fence length auto-snaps to whole sections (no cut/stretched sections).\n" +
                "- Endpoints snap to existing FencePost anchors without duplicate posts.\n" +
                "- Hold Shift to snap angle (45 deg). Press Esc or Right-Click to finish drawing.",
                MessageType.Info);

            EditorGUILayout.Space(6);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ New Fence Line (Draw)", GUILayout.Height(30)))
                CreateNewLine(BarrierMode.Fence);

            if (GUILayout.Button("+ New Traffic Cones (Draw)", GUILayout.Height(30)))
                CreateNewLine(BarrierMode.TrafficCones);
            EditorGUILayout.EndHorizontal();

            if (StreetBarrierLineEditor.IsDrawingAny)
            {
                EditorGUILayout.Space(4);
                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = new Color(0.95f, 0.4f, 0.4f);
                if (GUILayout.Button("Stop Drawing Mode (Esc)", GUILayout.Height(24)))
                    StreetBarrierLineEditor.StopDrawMode();
                GUI.backgroundColor = prevBg;
            }

            EditorGUILayout.Space(8);
            List<StreetBarrierLine> lines = StreetBarrierBuilder.FindAllLinesInActiveScene();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Barrier Lines in Scene ({lines.Count})", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(lines.Count == 0))
            {
                if (GUILayout.Button("Rebuild All", GUILayout.Width(90)))
                {
                    for (int i = 0; i < lines.Count; i++)
                        StreetBarrierBuilder.Rebuild(lines[i]);
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.EndHorizontal();

            scrollPos = EditorGUILayout.BeginScrollView(scrollPos);
            if (lines.Count == 0)
            {
                EditorGUILayout.LabelField("No StreetBarrierLine objects in the active scene yet.", EditorStyles.miniLabel);
            }
            else
            {
                for (int i = 0; i < lines.Count; i++)
                {
                    StreetBarrierLine line = lines[i];
                    if (line == null)
                        continue;

                    EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                    string tag = line.Mode == BarrierMode.Fence ? "[Fence]" : "[Cones]";
                    EditorGUILayout.LabelField($"{tag} {line.name}  ({line.GetTotalPathLength():0.0} m)");

                    if (GUILayout.Button("Select", GUILayout.Width(52)))
                    {
                        Selection.activeGameObject = line.gameObject;
                        SceneView.FrameLastActiveSceneView();
                    }

                    bool isDrawingThis = StreetBarrierLineEditor.IsDrawingLine(line);
                    Color prev = GUI.backgroundColor;
                    if (isDrawingThis)
                        GUI.backgroundColor = new Color(0.35f, 0.92f, 0.55f);

                    if (GUILayout.Button(isDrawingThis ? "Stop" : "Draw", GUILayout.Width(46)))
                    {
                        if (isDrawingThis)
                            StreetBarrierLineEditor.StopDrawMode();
                        else
                            StreetBarrierLineEditor.StartDrawMode(line, false);
                    }
                    GUI.backgroundColor = prev;

                    if (GUILayout.Button("Rebuild", GUILayout.Width(58)))
                    {
                        StreetBarrierBuilder.Rebuild(line);
                        SceneView.RepaintAll();
                    }

                    EditorGUILayout.EndHorizontal();
                }
            }
            EditorGUILayout.EndScrollView();
        }

        private static void CreateNewLine(BarrierMode mode)
        {
            string defaultName = mode == BarrierMode.Fence ? "FenceLine" : "TrafficConesLine";
            GameObject go = new GameObject(GameObjectUtility.GetUniqueNameForSibling(null, defaultName));
            Undo.RegisterCreatedObjectUndo(go, $"Create {defaultName}");

            Vector3 spawnPos = Vector3.zero;
            if (SceneView.lastActiveSceneView != null)
                spawnPos = SceneView.lastActiveSceneView.pivot;

            go.transform.position = spawnPos;

            StreetBarrierLine line = go.AddComponent<StreetBarrierLine>();
            line.Mode = mode;
            line.Points.Clear();
            line.Segments.Clear();
            StreetBarrierBuilder.EnsureDefaultPrefabs(line);

            StreetBarrierLineEditor.StartDrawMode(line, true);
        }
    }
}

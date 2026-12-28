using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace VotingSim.Street.Editor
{
    [CustomEditor(typeof(StreetBarrierLine))]
    public sealed class StreetBarrierLineEditor : UnityEditor.Editor
    {
        private static readonly int DrawControlHash = "VotingSim.StreetBarrierLine.Draw".GetHashCode();

        private static StreetBarrierLine activeDrawTarget;
        private static bool drawAwaitingFirstClick;
        private static bool isSubscribedToSceneGui;
        private static bool previousToolsHidden;

        private static bool hasHoverPoint;
        private static Vector3 hoverWorldPoint;
        private static bool hoverSnappedToPost;
        private static Vector3 hoverSnappedPostPos;

        private static bool rightMouseDownWithoutDrag;
        private static Vector2 rightMouseDownPos;

        private static Material ghostMaterial;

        private bool dragSnappedToPost;
        private Vector3 dragSnappedPostPos;

        private SerializedProperty modeProp;
        private SerializedProperty autoRebuildProp;
        private SerializedProperty fencePostPrefabProp;
        private SerializedProperty fenceSectionPrefabProp;
        private SerializedProperty fenceWicketPrefabProp;
        private SerializedProperty fenceGatePrefabProp;
        private SerializedProperty trafficConePrefabProp;

        private SerializedProperty sectionWidthProp;
        private SerializedProperty wicketWidthProp;
        private SerializedProperty gateWidthProp;
        private SerializedProperty postSnapRadiusProp;
        private SerializedProperty snapAngleProp;
        private SerializedProperty snapAngleStepProp;
        private SerializedProperty heightModeProp;
        private SerializedProperty snapToGroundProp;
        private SerializedProperty groundLayersProp;
        private SerializedProperty groundRaycastHeightProp;
        private SerializedProperty groundRaycastDistanceProp;
        private SerializedProperty addFenceCollidersProp;
        private SerializedProperty addWicketColliderProp;

        private SerializedProperty conePlacementModeProp;
        private SerializedProperty coneSpacingProp;
        private SerializedProperty coneCountProp;
        private SerializedProperty randomYawProp;
        private SerializedProperty randomOffsetProp;
        private SerializedProperty randomSeedProp;
        private SerializedProperty addConeCollidersProp;

        private bool showPrefabsFoldout;
        private bool showGroundFoldout;

        public static bool IsDrawingAny => activeDrawTarget != null;

        public static bool IsDrawingLine(StreetBarrierLine line)
        {
            return line != null && activeDrawTarget == line;
        }

        public static void StartDrawMode(StreetBarrierLine line, bool resetOnFirstClick = true)
        {
            if (line == null || line.IsPrefabAsset())
                return;

            if (!isSubscribedToSceneGui)
            {
                previousToolsHidden = Tools.hidden;
                SceneView.duringSceneGui += OnGlobalSceneGUI;
                AssemblyReloadEvents.beforeAssemblyReload += CleanupStaticResources;
                isSubscribedToSceneGui = true;
            }

            activeDrawTarget = line;
            drawAwaitingFirstClick = resetOnFirstClick;
            hasHoverPoint = false;
            hoverSnappedToPost = false;
            rightMouseDownWithoutDrag = false;

            Tools.hidden = true;
            Selection.activeGameObject = line.gameObject;

            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.Focus();

            SceneView.RepaintAll();
        }

        public static void StopDrawMode()
        {
            activeDrawTarget = null;
            drawAwaitingFirstClick = false;
            hasHoverPoint = false;
            hoverSnappedToPost = false;
            rightMouseDownWithoutDrag = false;

            if (isSubscribedToSceneGui)
            {
                SceneView.duringSceneGui -= OnGlobalSceneGUI;
                AssemblyReloadEvents.beforeAssemblyReload -= CleanupStaticResources;
                isSubscribedToSceneGui = false;
                Tools.hidden = previousToolsHidden;
            }

            DestroyGhostMaterial();
            SceneView.RepaintAll();
        }

        private static void CleanupStaticResources()
        {
            StopDrawMode();
        }

        private static void DestroyGhostMaterial()
        {
            if (ghostMaterial != null)
            {
                UnityEngine.Object.DestroyImmediate(ghostMaterial);
                ghostMaterial = null;
            }
        }

        private static Material GetOrCreateGhostMaterial()
        {
            if (ghostMaterial != null)
                return ghostMaterial;

            Shader shader = Shader.Find("Hidden/Internal-Colored");
            if (shader == null)
                return null;

            ghostMaterial = new Material(shader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };
            ghostMaterial.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            ghostMaterial.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            ghostMaterial.SetInt("_Cull", (int)CullMode.Off);
            ghostMaterial.SetInt("_ZWrite", 0);
            ghostMaterial.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            return ghostMaterial;
        }

        private void OnEnable()
        {
            modeProp = serializedObject.FindProperty("mode");
            autoRebuildProp = serializedObject.FindProperty("autoRebuild");

            fencePostPrefabProp = serializedObject.FindProperty("fencePostPrefab");
            fenceSectionPrefabProp = serializedObject.FindProperty("fenceSectionPrefab");
            fenceWicketPrefabProp = serializedObject.FindProperty("fenceWicketPrefab");
            fenceGatePrefabProp = serializedObject.FindProperty("fenceGatePrefab");
            trafficConePrefabProp = serializedObject.FindProperty("trafficConePrefab");

            sectionWidthProp = serializedObject.FindProperty("sectionWidth");
            wicketWidthProp = serializedObject.FindProperty("wicketWidth");
            gateWidthProp = serializedObject.FindProperty("gateWidth");
            postSnapRadiusProp = serializedObject.FindProperty("postSnapRadius");
            snapAngleProp = serializedObject.FindProperty("snapAngle");
            snapAngleStepProp = serializedObject.FindProperty("snapAngleStep");
            heightModeProp = serializedObject.FindProperty("heightMode");

            snapToGroundProp = serializedObject.FindProperty("snapToGround");
            groundLayersProp = serializedObject.FindProperty("groundLayers");
            groundRaycastHeightProp = serializedObject.FindProperty("groundRaycastHeight");
            groundRaycastDistanceProp = serializedObject.FindProperty("groundRaycastDistance");

            addFenceCollidersProp = serializedObject.FindProperty("addFenceColliders");
            addWicketColliderProp = serializedObject.FindProperty("addWicketCollider");

            conePlacementModeProp = serializedObject.FindProperty("conePlacementMode");
            coneSpacingProp = serializedObject.FindProperty("coneSpacing");
            coneCountProp = serializedObject.FindProperty("coneCount");
            randomYawProp = serializedObject.FindProperty("randomYaw");
            randomOffsetProp = serializedObject.FindProperty("randomOffset");
            randomSeedProp = serializedObject.FindProperty("randomSeed");
            addConeCollidersProp = serializedObject.FindProperty("addConeColliders");

            StreetBarrierLine line = target as StreetBarrierLine;
            if (line != null && !line.IsPrefabAsset())
            {
                if (!IsDrawingLine(line) && line.Points.Count >= 2)
                    line.EnsureSegmentsMatchPoints();
                StreetBarrierBuilder.EnsureDefaultPrefabs(line);
            }

            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            if (activeDrawTarget == null)
                DestroyGhostMaterial();
        }

        private void OnUndoRedo()
        {
            StreetBarrierLine line = target as StreetBarrierLine;
            if (line != null && !line.IsPrefabAsset() && line.AutoRebuild)
            {
                StreetBarrierBuilder.Rebuild(line);
                SceneView.RepaintAll();
            }
        }

        public override void OnInspectorGUI()
        {
            StreetBarrierLine line = (StreetBarrierLine)target;
            bool isPrefabAsset = line.IsPrefabAsset();

            if (isPrefabAsset)
            {
                EditorGUILayout.HelpBox(
                    "Editing and procedural generation are disabled on Prefab Assets. Place this object in a scene to edit.",
                    MessageType.Info);
                return;
            }

            if (!IsDrawingLine(line) && line.Points.Count >= 2)
                line.EnsureSegmentsMatchPoints();
            serializedObject.Update();

            DrawHeaderAndActions(line);
            DrawMissingPrefabNotice(line);

            EditorGUI.BeginChangeCheck();

            EditorGUILayout.Space(4);
            EditorGUILayout.PropertyField(modeProp, new GUIContent("Barrier Mode"));
            EditorGUILayout.PropertyField(autoRebuildProp, new GUIContent("Auto Rebuild"));

            EditorGUILayout.Space(6);
            if ((BarrierMode)modeProp.enumValueIndex == BarrierMode.Fence)
                DrawFenceSettings(line);
            else
                DrawConeSettings(line);

            EditorGUILayout.Space(4);
            showGroundFoldout = EditorGUILayout.Foldout(showGroundFoldout, "Ground Alignment", true);
            if (showGroundFoldout)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(snapToGroundProp);
                if (snapToGroundProp.boolValue)
                {
                    EditorGUILayout.PropertyField(groundLayersProp);
                    EditorGUILayout.PropertyField(groundRaycastHeightProp);
                    EditorGUILayout.PropertyField(groundRaycastDistanceProp);
                }
                EditorGUI.indentLevel--;
            }

            showPrefabsFoldout = EditorGUILayout.Foldout(showPrefabsFoldout, "Prefabs (Auto-assigned from Street/Models)", true);
            if (showPrefabsFoldout)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(fencePostPrefabProp);
                EditorGUILayout.PropertyField(fenceSectionPrefabProp);
                EditorGUILayout.PropertyField(fenceWicketPrefabProp);
                EditorGUILayout.PropertyField(fenceGatePrefabProp);
                EditorGUILayout.PropertyField(trafficConePrefabProp);
                if (GUILayout.Button("Auto-Assign Default Models"))
                {
                    Undo.RecordObject(line, "Auto-Assign Barrier Models");
                    StreetBarrierBuilder.EnsureDefaultPrefabs(line, true);
                    serializedObject.Update();
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                }
                EditorGUI.indentLevel--;
            }

            bool propsChanged = EditorGUI.EndChangeCheck();
            if (propsChanged)
            {
                serializedObject.ApplyModifiedProperties();
                if (line.Mode == BarrierMode.Fence)
                {
                    for (int s = 0; s < line.Points.Count - 1; s++)
                        StreetBarrierBuilder.ResyncSegmentPointLength(line, s, false);
                }

                if (line.AutoRebuild)
                    StreetBarrierBuilder.Rebuild(line);

                SceneView.RepaintAll();
            }

            EditorGUILayout.Space(6);
            if (line.Mode == BarrierMode.Fence)
                DrawFenceSegmentsInspector(line);
            else
                DrawConeSegmentsInspector(line);

            DrawPointsUtilityBar(line);
        }

        private void DrawHeaderAndActions(StreetBarrierLine line)
        {
            bool drawing = IsDrawingLine(line);
            int segCount = Mathf.Max(0, line.Points.Count - 1);
            string summary = line.Mode == BarrierMode.Fence
                ? $"Fence  |  {segCount} seg  |  {CountTotalSpans(line)} spans  |  {line.GetTotalPathLength():0.00} m"
                : $"Traffic Cones  |  {segCount} seg  |  {line.GetTotalPathLength():0.00} m";

            EditorGUILayout.HelpBox(summary, MessageType.None);

            EditorGUILayout.BeginHorizontal();
            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = drawing ? new Color(0.35f, 0.92f, 0.55f) : prevBg;
            if (GUILayout.Button(drawing ? "Stop Drawing (Esc)" : "Draw Line in Scene", GUILayout.Height(26)))
            {
                if (drawing)
                    StopDrawMode();
                else
                    StartDrawMode(line, true);
            }
            GUI.backgroundColor = prevBg;

            if (GUILayout.Button("Rebuild", GUILayout.Height(26), GUILayout.Width(74)))
            {
                StreetBarrierBuilder.Rebuild(line);
                SceneView.RepaintAll();
            }

            if (GUILayout.Button("Bake / Detach", GUILayout.Height(26), GUILayout.Width(96)))
            {
                if (EditorUtility.DisplayDialog(
                    "Bake / Detach Barrier Line",
                    "Detach generated meshes into a regular GameObject and remove StreetBarrierLine? FencePostAnchor markers will be preserved for future snapping.",
                    "Bake",
                    "Cancel"))
                {
                    StopDrawMode();
                    StreetBarrierBuilder.BakeAndDetach(line);
                    GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        private void DrawMissingPrefabNotice(StreetBarrierLine line)
        {
            if (line.Mode == BarrierMode.Fence)
            {
                if (line.FencePostPrefab == null || line.FenceSectionPrefab == null)
                {
                    EditorGUILayout.HelpBox(
                        "FencePost.fbx / FenceSection.fbx not yet found in Assets/Art/Exterior/Street/Models/ (or assign custom prefabs under Prefabs).",
                        MessageType.Warning);
                }
            }
            else if (line.TrafficConePrefab == null)
            {
                EditorGUILayout.HelpBox(
                    "TrafficCone.fbx not yet found in Assets/Art/Exterior/Street/Models/ (or assign a custom prefab under Prefabs).",
                    MessageType.Warning);
            }
        }

        private void DrawFenceSettings(StreetBarrierLine line)
        {
            EditorGUILayout.LabelField("Fence Layout & Snapping", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(sectionWidthProp, new GUIContent("Section Width (m)"));
            EditorGUILayout.PropertyField(wicketWidthProp, new GUIContent("Wicket Width (m)"));
            EditorGUILayout.PropertyField(gateWidthProp, new GUIContent("Gate Width (m)"));
            EditorGUILayout.PropertyField(postSnapRadiusProp, new GUIContent("Post Snap Radius (m)"));
            EditorGUILayout.PropertyField(snapAngleProp, new GUIContent("Snap Angle (or hold Shift)"));
            EditorGUILayout.PropertyField(snapAngleStepProp, new GUIContent("Angle Step (deg)"));
            EditorGUILayout.PropertyField(heightModeProp, new GUIContent("Height Mode"));
            EditorGUILayout.PropertyField(addFenceCollidersProp, new GUIContent("Add Fence/Gate Colliders"));
            EditorGUILayout.PropertyField(addWicketColliderProp, new GUIContent("Add Wicket Collider"));
        }

        private void DrawConeSettings(StreetBarrierLine line)
        {
            EditorGUILayout.LabelField("Traffic Cones Layout", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(conePlacementModeProp, new GUIContent("Placement Mode"));
            if ((ConePlacementMode)conePlacementModeProp.enumValueIndex == ConePlacementMode.BySpacing)
                EditorGUILayout.PropertyField(coneSpacingProp, new GUIContent("Cone Spacing (m)"));
            else
                EditorGUILayout.PropertyField(coneCountProp, new GUIContent("Cone Count"));

            EditorGUILayout.PropertyField(randomYawProp, new GUIContent("Random Yaw"));
            EditorGUILayout.PropertyField(randomOffsetProp, new GUIContent("Random XZ Offset (m)"));

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PropertyField(randomSeedProp, new GUIContent("Random Seed"));
            if (GUILayout.Button("Reroll", GUILayout.Width(60)))
            {
                randomSeedProp.intValue = UnityEngine.Random.Range(1, 999999);
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.PropertyField(addConeCollidersProp, new GUIContent("Add Cone Colliders"));
        }

        private void DrawFenceSegmentsInspector(StreetBarrierLine line)
        {
            line.EnsureSegmentsMatchPoints();
            EditorGUILayout.LabelField("Fence Segments & Spans (click span chip to cycle S / W / G)", EditorStyles.boldLabel);

            for (int s = 0; s < line.Segments.Count; s++)
            {
                List<FenceSpanType> spans = line.Segments[s].spans;
                float segLen = line.GetSegmentTotalWidth(s);

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField($"Segment {s + 1}  ({spans.Count} spans · {segLen:0.00} m)", EditorStyles.boldLabel);

                if (GUILayout.Button("-1", GUILayout.Width(28)))
                    ModifySegmentSpan(line, s, -1, FenceSpanType.Section);
                if (GUILayout.Button("+1", GUILayout.Width(28)))
                    ModifySegmentSpan(line, s, +1, FenceSpanType.Section);
                if (GUILayout.Button("+W", GUILayout.Width(32)))
                    ModifySegmentSpan(line, s, +1, FenceSpanType.Wicket);
                if (GUILayout.Button("+G", GUILayout.Width(32)))
                    ModifySegmentSpan(line, s, +1, FenceSpanType.Gate);
                EditorGUILayout.EndHorizontal();

                int perRow = 8;
                for (int i = 0; i < spans.Count; i++)
                {
                    if (i % perRow == 0)
                        EditorGUILayout.BeginHorizontal();

                    FenceSpanType st = spans[i];
                    Color prev = GUI.backgroundColor;
                    GUI.backgroundColor = GetSpanColor(st);
                    string label = st == FenceSpanType.Wicket ? $"{i + 1}:W" : st == FenceSpanType.Gate ? $"{i + 1}:G" : $"{i + 1}:S";

                    if (GUILayout.Button(label, GUILayout.Width(42)))
                    {
                        Undo.RecordObject(line, "Change Fence Span Type");
                        spans[i] = (FenceSpanType)(((int)st + 1) % 3);
                        StreetBarrierBuilder.ResyncSegmentPointLength(line, s, true);
                        EditorUtility.SetDirty(line);
                        if (line.AutoRebuild)
                            StreetBarrierBuilder.Rebuild(line);
                        SceneView.RepaintAll();
                    }

                    GUI.backgroundColor = prev;

                    if (i % perRow == perRow - 1 || i == spans.Count - 1)
                    {
                        GUILayout.FlexibleSpace();
                        EditorGUILayout.EndHorizontal();
                    }
                }

                EditorGUILayout.EndVertical();
            }
        }

        private void DrawConeSegmentsInspector(StreetBarrierLine line)
        {
            EditorGUILayout.LabelField("Cone Segments & Spans", EditorStyles.boldLabel);

            if (line.Points == null || line.Points.Count < 2)
            {
                EditorGUILayout.HelpBox("Draw or add at least 2 points in Scene View to configure cone segments.", MessageType.Info);
                return;
            }

            line.EnsureSegmentsMatchPoints();
            float spacing = line.ConeSpacing;

            for (int s = 0; s < line.Segments.Count; s++)
            {
                FenceSegmentData seg = line.Segments[s];
                float segLen = line.GetSegmentHorizontalLength(s);
                int effectiveCount = line.GetEffectiveSegmentConeCount(s);

                string status;
                if (seg.coneGap)
                {
                    status = "Gap";
                }
                else if (effectiveCount >= 2)
                {
                    float actualStep = segLen / (effectiveCount - 1);
                    string modeTag = seg.coneCountOverride > 0 ? "" : " auto";
                    status = $"{effectiveCount} cones{modeTag} · step {actualStep:0.00} m";
                }
                else
                {
                    status = $"{effectiveCount} cone";
                }

                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField($"Segment {s + 1}  ({segLen:0.00} m · {status})", EditorStyles.boldLabel);

                EditorGUILayout.BeginHorizontal();

                using (new EditorGUI.DisabledScope(!seg.coneGap && effectiveCount <= 1))
                {
                    if (GUILayout.Button("-", GUILayout.Width(28)))
                    {
                        Undo.RecordObject(line, "Decrease Segment Cone Count");
                        int targetCount = seg.coneGap ? 1 : Mathf.Max(1, effectiveCount - 1);
                        seg.coneGap = false;
                        seg.coneCountOverride = targetCount;
                        EditorUtility.SetDirty(line);
                        if (line.AutoRebuild)
                            StreetBarrierBuilder.Rebuild(line);
                        SceneView.RepaintAll();
                    }
                }

                if (GUILayout.Button("+", GUILayout.Width(28)))
                {
                    Undo.RecordObject(line, "Increase Segment Cone Count");
                    int targetCount = seg.coneGap
                        ? Mathf.Max(2, Mathf.FloorToInt((segLen + 0.001f) / spacing) + 1)
                        : effectiveCount + 1;
                    seg.coneGap = false;
                    seg.coneCountOverride = targetCount;
                    EditorUtility.SetDirty(line);
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                    SceneView.RepaintAll();
                }

                bool isAuto = !seg.coneGap && seg.coneCountOverride == 0;
                Color prevBg = GUI.backgroundColor;
                if (isAuto)
                    GUI.backgroundColor = new Color(0.45f, 0.85f, 1f);
                if (GUILayout.Button("Auto", GUILayout.Width(48)))
                {
                    Undo.RecordObject(line, "Set Cone Segment Auto");
                    seg.coneGap = false;
                    seg.coneCountOverride = 0;
                    EditorUtility.SetDirty(line);
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = prevBg;

                if (seg.coneGap)
                    GUI.backgroundColor = new Color(1f, 0.6f, 0.35f);
                if (GUILayout.Button("Gap", GUILayout.Width(44)))
                {
                    Undo.RecordObject(line, "Toggle Cone Segment Gap");
                    seg.coneGap = !seg.coneGap;
                    EditorUtility.SetDirty(line);
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                    SceneView.RepaintAll();
                }
                GUI.backgroundColor = prevBg;

                float nearestMultiple = Mathf.Max(1, Mathf.RoundToInt(segLen / spacing)) * spacing;
                bool canSnap = !seg.coneGap && Mathf.Abs(segLen - nearestMultiple) > 0.01f;
                using (new EditorGUI.DisabledScope(!canSnap))
                {
                    if (GUILayout.Button("Snap", GUILayout.Width(48)))
                    {
                        Undo.RecordObject(line, "Snap Cone Segment Length");
                        StreetBarrierBuilder.SnapConeSegmentToSpacing(line, s, true);
                        EditorUtility.SetDirty(line);
                        if (line.AutoRebuild)
                            StreetBarrierBuilder.Rebuild(line);
                        SceneView.RepaintAll();
                    }
                }

                GUILayout.FlexibleSpace();
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
            }
        }

        private void DrawPointsUtilityBar(StreetBarrierLine line)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(line.Points.Count < 2))
            if (GUILayout.Button("+ Add Corner"))
            {
                Undo.RecordObject(line, "Add Barrier Corner");
                line.EnsureValidPoints();
                int last = line.Points.Count - 1;
                Vector3 prevWorld = line.GetWorldPoint(last - 1);
                Vector3 lastWorld = line.GetWorldPoint(last);
                Vector3 dir = lastWorld - prevWorld;
                dir.y = 0f;
                dir = dir.sqrMagnitude > 1e-4f ? dir.normalized : Vector3.right;
                Vector3 perp = new Vector3(-dir.z, 0f, dir.x);
                float step = line.Mode == BarrierMode.Fence ? line.SectionWidth * 2f : 3f;
                Vector3 newWorld = lastWorld + perp * step;
                if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(newWorld, line, out float gy))
                    newWorld.y = gy;

                line.Points.Add(line.transform.InverseTransformPoint(newWorld));
                line.EnsureSegmentsMatchPoints();
                if (line.Mode == BarrierMode.Fence)
                {
                    int newSeg = line.Segments.Count - 1;
                    line.Segments[newSeg].spans = new List<FenceSpanType> { FenceSpanType.Section, FenceSpanType.Section };
                    StreetBarrierBuilder.ResyncSegmentPointLength(line, newSeg, false);
                }

                EditorUtility.SetDirty(line);
                if (line.AutoRebuild)
                    StreetBarrierBuilder.Rebuild(line);
                SceneView.RepaintAll();
            }

            using (new EditorGUI.DisabledScope(line.Points.Count <= 2))
            {
                if (GUILayout.Button("- Remove Last"))
                {
                    Undo.RecordObject(line, "Remove Last Barrier Point");
                    line.Points.RemoveAt(line.Points.Count - 1);
                    line.EnsureSegmentsMatchPoints();
                    EditorUtility.SetDirty(line);
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                    SceneView.RepaintAll();
                }
            }

            if (GUILayout.Button("Reverse"))
            {
                Undo.RecordObject(line, "Reverse Barrier Line");
                line.Points.Reverse();
                line.Segments.Reverse();
                for (int i = 0; i < line.Segments.Count; i++)
                    line.Segments[i].spans.Reverse();
                EditorUtility.SetDirty(line);
                if (line.AutoRebuild)
                    StreetBarrierBuilder.Rebuild(line);
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();
        }

        private void OnSceneGUI()
        {
            StreetBarrierLine line = (StreetBarrierLine)target;
            if (line == null || line.IsPrefabAsset())
                return;

            // Draw mode is driven globally by OnGlobalSceneGUI so Scene View cannot steal LMB clicks.
            if (IsDrawingLine(line))
                return;

            if (line.Points.Count >= 2)
                line.EnsureSegmentsMatchPoints();

            DrawLinePreview(line);
            HandlePointHandlesSceneGUI(line);
            DrawSceneHud(line, SceneView.currentDrawingSceneView);
        }

        /// <summary>
        /// Global SceneView hook used while Draw Mode is active.
        /// Guarantees LMB never selects other objects and always renders 3D ghost previews + top banner.
        /// </summary>
        private static void OnGlobalSceneGUI(SceneView sceneView)
        {
            StreetBarrierLine line = activeDrawTarget;
            if (line == null || line.IsPrefabAsset())
            {
                StopDrawMode();
                return;
            }

            StreetBarrierBuilder.EnsureDefaultPrefabs(line);

            Event e = Event.current;
            int controlId = GUIUtility.GetControlID(DrawControlHash, FocusType.Passive);

            Rect bannerRect = GetDrawBannerRect(sceneView);
            Rect hudRect = GetSceneHudRect(sceneView);
            bool pointerOverOverlay = bannerRect.Contains(e.mousePosition) || hudRect.Contains(e.mousePosition);

            // Prevent SceneView from picking/selecting other GameObjects on LMB while drawing.
            if (e.type == EventType.Layout && !pointerOverOverlay)
            {
                HandleUtility.AddDefaultControl(controlId);
            }

            // Esc cancels draw mode immediately.
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape)
            {
                StopDrawMode();
                e.Use();
                return;
            }

            // Short RMB click without drag finishes drawing, while RMB-drag still lets user fly the Scene camera.
            if (e.type == EventType.MouseDown && e.button == 1 && !e.alt)
            {
                rightMouseDownWithoutDrag = true;
                rightMouseDownPos = e.mousePosition;
            }
            else if (e.type == EventType.MouseDrag && e.button == 1 && rightMouseDownWithoutDrag)
            {
                if ((e.mousePosition - rightMouseDownPos).sqrMagnitude > 16f)
                    rightMouseDownWithoutDrag = false;
            }
            else if (e.type == EventType.MouseUp && e.button == 1 && !e.alt && rightMouseDownWithoutDrag)
            {
                rightMouseDownWithoutDrag = false;
                StopDrawMode();
                e.Use();
                return;
            }

            // Keep hover world position fresh on every mouse/repaint event so even the very first click works.
            if (e.type == EventType.MouseMove || e.type == EventType.MouseDown || e.type == EventType.MouseDrag || e.type == EventType.Repaint)
            {
                UpdateHoverPoint(sceneView, line, e.mousePosition);
            }

            // Handle LMB point placement (leaving Alt+LMB orbit and MMB pan untouched).
            if (!pointerOverOverlay && e.button == 0 && !e.alt && !e.control && !e.command)
            {
                if (e.type == EventType.MouseDown)
                {
                    GUIUtility.hotControl = controlId;
                    UpdateHoverPoint(sceneView, line, e.mousePosition);
                    if (hasHoverPoint)
                        CommitDrawClick(line, e.shift);

                    e.Use();
                    sceneView.Repaint();
                }
                else if (e.type == EventType.MouseDrag && GUIUtility.hotControl == controlId)
                {
                    e.Use();
                }
                else if (e.type == EventType.MouseUp && GUIUtility.hotControl == controlId)
                {
                    GUIUtility.hotControl = 0;
                    e.Use();
                }
            }
            else if (e.type == EventType.MouseMove)
            {
                sceneView.Repaint();
            }

            if (e.type == EventType.Repaint)
            {
                if (!drawAwaitingFirstClick)
                    DrawLinePreview(line);

                if (hasHoverPoint)
                {
                    if (drawAwaitingFirstClick)
                        DrawFirstPointGhost(line);
                    else if (line.Points.Count >= 1)
                        DrawLiveSegmentGhostAndPreview(line, line.GetWorldPoint(line.Points.Count - 1), hoverWorldPoint, e.shift);
                }
            }

            DrawActiveModeFrameAndBanner(line, sceneView, bannerRect);
            DrawSceneHud(line, sceneView);
        }

        private static void UpdateHoverPoint(SceneView sceneView, StreetBarrierLine line, Vector2 mousePos)
        {
            float fallbackY = line.Points.Count > 0
                ? line.GetWorldPoint(line.Points.Count - 1).y
                : line.transform.position.y;

            if (RaycastSceneGround(mousePos, line, fallbackY, out Vector3 hitPos))
            {
                hasHoverPoint = true;
                hoverWorldPoint = hitPos;
                hoverSnappedToPost = line.Mode == BarrierMode.Fence &&
                    StreetBarrierBuilder.TrySnapToExternalPost(hitPos, line, line.PostSnapRadius, out hoverSnappedPostPos);
            }
            else
            {
                hasHoverPoint = false;
                hoverSnappedToPost = false;
            }
        }

        private static void CommitDrawClick(StreetBarrierLine line, bool forceAngleSnap)
        {
            if (drawAwaitingFirstClick)
            {
                Vector3 startWorld = hoverSnappedToPost ? hoverSnappedPostPos : hoverWorldPoint;
                if (!hoverSnappedToPost && line.SnapToGround && StreetBarrierBuilder.SampleGroundY(startWorld, line, out float gy))
                    startWorld.y = gy;

                Undo.RecordObject(line, "Start Drawing Barrier Line");
                line.Points.Clear();
                line.Points.Add(line.transform.InverseTransformPoint(startWorld));
                line.Segments.Clear();
                drawAwaitingFirstClick = false;
                EditorUtility.SetDirty(line);
                return;
            }

            if (line.Points.Count == 0)
            {
                drawAwaitingFirstClick = true;
                return;
            }

            Vector3 anchor = line.GetWorldPoint(line.Points.Count - 1);
            Vector3 rawTarget = hoverSnappedToPost ? hoverSnappedPostPos : hoverWorldPoint;
            if (!hoverSnappedToPost && (line.SnapAngle || forceAngleSnap))
                rawTarget = StreetBarrierBuilder.ApplyAngleSnapXZ(anchor, rawTarget, line.SnapAngleStep);

            Vector3 flatDelta = rawTarget - anchor;
            flatDelta.y = 0f;
            if (flatDelta.sqrMagnitude < 0.04f)
                return;

            Undo.RecordObject(line, "Add Barrier Segment");
            int newSegIdx = line.Points.Count - 1;
            line.Points.Add(line.transform.InverseTransformPoint(rawTarget));
            line.EnsureSegmentsMatchPoints();

            if (line.Mode == BarrierMode.Fence)
            {
                StreetBarrierBuilder.SnapFenceSegmentEnd(
                    line,
                    newSegIdx,
                    hoverWorldPoint,
                    forceAngleSnap,
                    out _,
                    out _);
            }
            else if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(rawTarget, line, out float gy))
            {
                rawTarget.y = gy;
                line.SetWorldPoint(line.Points.Count - 1, rawTarget);
            }

            EditorUtility.SetDirty(line);
            if (line.AutoRebuild)
                StreetBarrierBuilder.Rebuild(line);
        }

        private static void DrawFirstPointGhost(StreetBarrierLine line)
        {
            Vector3 pos = hoverSnappedToPost ? hoverSnappedPostPos : hoverWorldPoint;
            if (!hoverSnappedToPost && line.SnapToGround && StreetBarrierBuilder.SampleGroundY(pos, line, out float gy))
                pos.y = gy;

            if (line.Mode == BarrierMode.Fence)
            {
                Color ghostColor = hoverSnappedToPost
                    ? new Color(0.15f, 1f, 0.65f, 0.52f)
                    : new Color(0.25f, 0.85f, 1f, 0.48f);

                DrawGhostPrefabOrFallback(line.FencePostPrefab, pos, Quaternion.identity, ghostColor, 0.14f, 1.35f);
                DrawPostSnapMarker(pos, hoverSnappedToPost ? "SNAP POST · ЛКМ: начало" : "ЛКМ: поставить первый столб");
            }
            else
            {
                Color coneColor = new Color(1f, 0.55f, 0.1f, 0.52f);
                DrawGhostPrefabOrFallback(line.TrafficConePrefab, pos, Quaternion.identity, coneColor, 0.34f, 0.62f);
                Handles.color = new Color(1f, 0.6f, 0.15f, 0.95f);
                Handles.DrawWireDisc(pos + Vector3.up * 0.04f, Vector3.up, 0.28f);
                Handles.Label(pos + Vector3.up * 0.78f, "ЛКМ: начало линии конусов", EditorStyles.whiteBoldLabel);
            }
        }

        private static void DrawLiveSegmentGhostAndPreview(
            StreetBarrierLine line,
            Vector3 anchor,
            Vector3 rawTarget,
            bool forceAngleSnap)
        {
            Vector3 targetPos = hoverSnappedToPost ? hoverSnappedPostPos : rawTarget;
            if (!hoverSnappedToPost && (line.SnapAngle || forceAngleSnap))
                targetPos = StreetBarrierBuilder.ApplyAngleSnapXZ(anchor, rawTarget, line.SnapAngleStep);

            Vector3 delta = targetPos - anchor;
            delta.y = 0f;
            float dist = delta.magnitude;

            if (dist < 0.05f)
            {
                DrawFirstPointGhost(line);
                return;
            }

            Vector3 dir = delta / dist;
            Vector3 lift = Vector3.up * 0.15f;

            if (line.Mode == BarrierMode.Fence)
            {
                int count = Mathf.Max(1, Mathf.RoundToInt(dist / line.SectionWidth));
                float exactLen = count * line.SectionWidth;
                Vector3 snappedEnd = anchor + dir * exactLen;
                if (hoverSnappedToPost && Mathf.Abs(exactLen - dist) <= 0.15f)
                    snappedEnd = hoverSnappedPostPos;
                else if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(snappedEnd, line, out float endGy))
                    snappedEnd.y = endGy;
                else
                    snappedEnd.y = anchor.y;

                Quaternion spanRot = Quaternion.LookRotation(Vector3.Cross(dir, Vector3.up), Vector3.up);
                Color postGhostColor = new Color(0.2f, 0.95f, 0.85f, 0.48f);
                Color sectionGhostColor = new Color(0.25f, 0.82f, 1f, 0.34f);

                float flatY = anchor.y;
                if (line.HeightMode == FenceHeightMode.Flat && line.Points.Count > 0)
                {
                    Vector3 first = line.GetWorldPoint(0);
                    flatY = (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(first, line, out float fy)) ? fy : first.y;
                }

                // Draw ghost posts and ghost sections along the candidate segment.
                for (int i = 0; i <= count; i++)
                {
                    Vector3 p = anchor + dir * (i * line.SectionWidth);
                    p.y = ResolveGhostY(line, p, anchor.y, snappedEnd.y, (float)i / count, flatY);

                    bool isEndSnap = i == count && hoverSnappedToPost;
                    Color pCol = isEndSnap ? new Color(0.15f, 1f, 0.55f, 0.58f) : postGhostColor;
                    DrawGhostPrefabOrFallback(line.FencePostPrefab, p, spanRot, pCol, 0.12f, 1.35f);

                    Handles.color = isEndSnap ? new Color(0.15f, 1f, 0.55f, 0.95f) : new Color(0.25f, 0.9f, 1f, 0.95f);
                    Handles.DrawWireDisc(p + Vector3.up * 0.04f, Vector3.up, 0.16f);

                    if (i < count)
                    {
                        Vector3 mid = anchor + dir * ((i + 0.5f) * line.SectionWidth);
                        mid.y = ResolveGhostY(line, mid, anchor.y, snappedEnd.y, (i + 0.5f) / count, flatY);
                        DrawGhostPrefabOrFallback(line.FenceSectionPrefab, mid, spanRot, sectionGhostColor, line.SectionWidth, 1.25f);
                    }
                }

                Handles.color = new Color(0.2f, 0.92f, 1f, 0.95f);
                Handles.DrawLine(anchor + lift, snappedEnd + lift, 3.5f);

                Vector3 labelPos = (anchor + snappedEnd) * 0.5f + Vector3.up * 1.65f;
                Handles.Label(labelPos, $"{count} секц. · {exactLen:0.00} м", EditorStyles.whiteBoldLabel);

                if (hoverSnappedToPost)
                    DrawPostSnapMarker(hoverSnappedPostPos, "SNAP POST");
            }
            else
            {
                if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(targetPos, line, out float tGy))
                    targetPos.y = tGy;

                Handles.color = new Color(1f, 0.55f, 0.1f, 0.95f);
                Handles.DrawLine(anchor + lift, targetPos + lift, 3.5f);

                Color coneGhostColor = new Color(1f, 0.55f, 0.1f, 0.48f);
                Quaternion coneRot = Quaternion.LookRotation(dir, Vector3.up);

                int previewCount;
                if (line.ConePlacementMode == ConePlacementMode.ByCount)
                {
                    previewCount = Mathf.Max(2, line.ConeCount);
                    for (int i = 0; i < previewCount; i++)
                    {
                        float t = (float)i / (previewCount - 1);
                        Vector3 p = Vector3.Lerp(anchor, targetPos, t);
                        if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(p, line, out float gy))
                            p.y = gy;
                        DrawGhostPrefabOrFallback(line.TrafficConePrefab, p, coneRot, coneGhostColor, 0.34f, 0.62f);
                    }
                }
                else
                {
                    float spacing = line.ConeSpacing;
                    previewCount = 0;
                    for (float d = 0f; d <= dist + 0.001f && previewCount < 120; d += spacing)
                    {
                        float t = Mathf.Clamp01(d / dist);
                        Vector3 p = Vector3.Lerp(anchor, targetPos, t);
                        if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(p, line, out float gy))
                            p.y = gy;
                        DrawGhostPrefabOrFallback(line.TrafficConePrefab, p, coneRot, coneGhostColor, 0.34f, 0.62f);
                        previewCount++;
                    }
                }

                Vector3 labelPos = (anchor + targetPos) * 0.5f + Vector3.up * 0.95f;
                Handles.Label(labelPos, $"~{previewCount} конус. · {dist:0.00} м", EditorStyles.whiteBoldLabel);
            }
        }

        private static float ResolveGhostY(
            StreetBarrierLine line,
            Vector3 probePos,
            float startY,
            float endY,
            float t,
            float flatY)
        {
            if (line.HeightMode == FenceHeightMode.Flat)
                return flatY;

            if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(probePos, line, out float gy))
                return gy;

            return Mathf.Lerp(startY, endY, Mathf.Clamp01(t));
        }

        private static void DrawGhostPrefabOrFallback(
            GameObject prefab,
            Vector3 worldPos,
            Quaternion worldRot,
            Color color,
            float fallbackWidth,
            float fallbackHeight)
        {
            Material mat = GetOrCreateGhostMaterial();
            if (prefab != null && mat != null)
            {
                MeshFilter[] filters = prefab.GetComponentsInChildren<MeshFilter>(true);
                if (filters != null && filters.Length > 0)
                {
                    Matrix4x4 rootTrs = Matrix4x4.TRS(worldPos, worldRot, Vector3.one);
                    Matrix4x4 prefabInv = prefab.transform.worldToLocalMatrix;

                    mat.SetColor("_Color", color);
                    mat.SetPass(0);

                    bool drewAny = false;
                    for (int i = 0; i < filters.Length; i++)
                    {
                        Mesh mesh = filters[i].sharedMesh;
                        if (mesh == null)
                            continue;

                        Matrix4x4 localToPrefab = prefabInv * filters[i].transform.localToWorldMatrix;
                        Matrix4x4 drawMatrix = rootTrs * localToPrefab;
                        int subMeshCount = Mathf.Max(1, mesh.subMeshCount);
                        for (int s = 0; s < subMeshCount; s++)
                            Graphics.DrawMeshNow(mesh, drawMatrix, s);

                        drewAny = true;
                    }

                    if (drewAny)
                        return;
                }
            }

            // Fallback wireframe silhouette when prefab is unassigned.
            Matrix4x4 prevMatrix = Handles.matrix;
            Handles.matrix = Matrix4x4.TRS(worldPos, worldRot, Vector3.one);
            Handles.color = new Color(color.r, color.g, color.b, 0.9f);
            Handles.DrawWireCube(new Vector3(0f, fallbackHeight * 0.5f, 0f), new Vector3(fallbackWidth, fallbackHeight, 0.14f));
            Handles.matrix = prevMatrix;
        }

        private static Rect GetDrawBannerRect(SceneView sceneView)
        {
            float width = 560f;
            float viewWidth = sceneView != null ? sceneView.position.width : 800f;
            float x = Mathf.Max(12f, (viewWidth - width) * 0.5f);
            return new Rect(x, 12f, Mathf.Min(width, viewWidth - 24f), 34f);
        }

        private static Rect GetSceneHudRect(SceneView sceneView)
        {
            float height = sceneView != null ? sceneView.position.height : 600f;
            return new Rect(12f, Mathf.Max(56f, height - 82f), 470f, 46f);
        }

        private static void DrawActiveModeFrameAndBanner(StreetBarrierLine line, SceneView sceneView, Rect bannerRect)
        {
            Handles.BeginGUI();

            Color accent = line.Mode == BarrierMode.Fence
                ? new Color(0.12f, 0.85f, 0.72f, 0.95f)
                : new Color(1f, 0.55f, 0.12f, 0.95f);

            // Subtle viewport border so Draw Mode is unmistakable at a glance.
            if (sceneView != null)
            {
                float w = sceneView.position.width;
                float h = sceneView.position.height;
                float t = 3f;
                EditorGUI.DrawRect(new Rect(0f, 0f, w, t), accent);
                EditorGUI.DrawRect(new Rect(0f, h - t - 22f, w, t), accent);
                EditorGUI.DrawRect(new Rect(0f, 0f, t, h), accent);
                EditorGUI.DrawRect(new Rect(w - t, 0f, t, h), accent);
            }

            // Top banner.
            EditorGUI.DrawRect(bannerRect, new Color(0.08f, 0.11f, 0.14f, 0.92f));
            EditorGUI.DrawRect(new Rect(bannerRect.x, bannerRect.y, 6f, bannerRect.height), accent);

            GUILayout.BeginArea(new Rect(bannerRect.x + 12f, bannerRect.y + 4f, bannerRect.width - 18f, bannerRect.height - 8f));
            GUILayout.BeginHorizontal();

            GUIStyle labelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                alignment = TextAnchor.MiddleLeft,
                normal = { textColor = Color.white }
            };

            string modeName = line.Mode == BarrierMode.Fence ? "ЗАБОР" : "КОНУСЫ";
            string stepHint = drawAwaitingFirstClick ? "ЛКМ: начало" : "ЛКМ: следующая точка";
            GUILayout.Label($"● РИСОВАНИЕ: {modeName}  —  {stepHint} · Shift: 45° · ПКМ / Esc: выход", labelStyle, GUILayout.Height(24f));

            Color prevBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.95f, 0.35f, 0.35f);
            if (GUILayout.Button("Выйти", GUILayout.Width(64f), GUILayout.Height(24f)))
            {
                StopDrawMode();
            }
            GUI.backgroundColor = prevBg;

            GUILayout.EndHorizontal();
            GUILayout.EndArea();

            Handles.EndGUI();
        }

        private void HandlePointHandlesSceneGUI(StreetBarrierLine line)
        {
            Event e = Event.current;
            dragSnappedToPost = false;

            for (int i = 0; i < line.Points.Count; i++)
            {
                Vector3 worldPos = line.GetWorldPoint(i);
                float handleSize = HandleUtility.GetHandleSize(worldPos) * 0.14f;

                Handles.color = i == 0
                    ? new Color(0.25f, 0.95f, 0.55f)
                    : i == line.Points.Count - 1
                        ? new Color(1f, 0.65f, 0.2f)
                        : new Color(0.35f, 0.8f, 1f);

                EditorGUI.BeginChangeCheck();
                Vector3 moved = Handles.FreeMoveHandle(
                    worldPos,
                    handleSize,
                    Vector3.zero,
                    Handles.SphereHandleCap);

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(line, "Move Barrier Point");

                    if (line.SnapToGround && StreetBarrierBuilder.SampleGroundY(moved, line, out float gy))
                        moved.y = gy;
                    else
                        moved.y = worldPos.y;

                    if (line.Mode == BarrierMode.Fence)
                    {
                        if (i == 0)
                        {
                            if (StreetBarrierBuilder.TrySnapToExternalPost(moved, line, line.PostSnapRadius, out Vector3 postPos))
                            {
                                moved = postPos;
                                dragSnappedToPost = true;
                                dragSnappedPostPos = postPos;
                            }

                            line.SetWorldPoint(0, moved);
                            StreetBarrierBuilder.ResyncSegmentPointLength(line, 0, true);
                        }
                        else
                        {
                            StreetBarrierBuilder.SnapFenceSegmentEnd(
                                line,
                                i - 1,
                                moved,
                                e.shift,
                                out dragSnappedToPost,
                                out dragSnappedPostPos);

                            if (i < line.Points.Count - 1)
                            {
                                Vector3 segStart = line.GetWorldPoint(i);
                                Vector3 segEnd = line.GetWorldPoint(i + 1);
                                Vector3 d = segEnd - segStart;
                                d.y = 0f;
                                StreetBarrierBuilder.FitSegmentSpansToDistance(line, i, d.magnitude);
                                StreetBarrierBuilder.ResyncSegmentPointLength(line, i, false);
                            }
                        }
                    }
                    else
                    {
                        if (i > 0 && (line.SnapAngle || e.shift))
                            moved = StreetBarrierBuilder.ApplyAngleSnapXZ(line.GetWorldPoint(i - 1), moved, line.SnapAngleStep);

                        line.SetWorldPoint(i, moved);
                    }

                    EditorUtility.SetDirty(line);
                    if (line.AutoRebuild)
                        StreetBarrierBuilder.Rebuild(line);
                }

                string tag = i == 0 ? "Start" : i == line.Points.Count - 1 ? "End" : $"P{i}";
                Handles.Label(worldPos + Vector3.up * (handleSize * 1.8f), tag, EditorStyles.whiteBoldLabel);
            }

            if (dragSnappedToPost)
                DrawPostSnapMarker(dragSnappedPostPos, "SNAP POST");
        }

        private static void DrawLinePreview(StreetBarrierLine line)
        {
            if (line.Points.Count < 2)
                return;

            for (int s = 0; s < line.Points.Count - 1; s++)
            {
                Vector3 a = line.GetWorldPoint(s);
                Vector3 b = line.GetWorldPoint(s + 1);
                Vector3 lift = Vector3.up * 0.12f;

                if (line.Mode == BarrierMode.Fence && s < line.Segments.Count)
                {
                    Vector3 delta = b - a;
                    delta.y = 0f;
                    if (delta.sqrMagnitude < 1e-5f)
                        continue;

                    Vector3 dir = delta.normalized;
                    List<FenceSpanType> spans = line.Segments[s].spans;
                    float cursor = 0f;

                    for (int i = 0; i < spans.Count; i++)
                    {
                        float w = line.GetSpanWidth(spans[i]);
                        Vector3 p0 = a + dir * cursor;
                        Vector3 p1 = a + dir * (cursor + w);
                        p0.y = Mathf.Lerp(a.y, b.y, cursor / Mathf.Max(0.01f, delta.magnitude));
                        p1.y = Mathf.Lerp(a.y, b.y, (cursor + w) / Mathf.Max(0.01f, delta.magnitude));

                        Handles.color = GetSpanColor(spans[i]);
                        Handles.DrawLine(p0 + lift, p1 + lift, 3f);

                        Handles.color = Color.white;
                        Handles.DrawLine(p0, p0 + Vector3.up * 0.45f, 2f);

                        cursor += w;
                    }

                    Handles.color = Color.white;
                    Handles.DrawLine(b, b + Vector3.up * 0.45f, 2f);

                    Vector3 mid = (a + b) * 0.5f + Vector3.up * 0.55f;
                    Handles.Label(mid, $"{spans.Count} spans · {line.GetSegmentTotalWidth(s):0.00} m", EditorStyles.whiteBoldLabel);
                }
                else
                {
                    bool isGap = s < line.Segments.Count && line.Segments[s].coneGap;
                    float segLen = Vector3.Distance(new Vector3(a.x, 0f, a.z), new Vector3(b.x, 0f, b.z));
                    Vector3 mid = (a + b) * 0.5f + Vector3.up * 0.45f;

                    if (isGap)
                    {
                        Handles.color = new Color(0.85f, 0.75f, 0.65f, 0.75f);
                        Handles.DrawDottedLine(a + lift, b + lift, 5f);
                        Handles.Label(mid, $"GAP · {segLen:0.00} m", EditorStyles.whiteBoldLabel);
                    }
                    else
                    {
                        Handles.color = new Color(1f, 0.55f, 0.1f);
                        Handles.DrawLine(a + lift, b + lift, 3f);
                        int cones = line.GetEffectiveSegmentConeCount(s);
                        Handles.Label(mid, $"{cones} cones · {segLen:0.00} m", EditorStyles.whiteBoldLabel);
                    }
                }
            }
        }

        private static void DrawPostSnapMarker(Vector3 pos, string text)
        {
            Handles.color = new Color(0.15f, 1f, 0.75f, 0.95f);
            Handles.DrawWireDisc(pos + Vector3.up * 0.08f, Vector3.up, 0.28f);
            Handles.DrawWireDisc(pos + Vector3.up * 0.08f, Vector3.up, 0.42f);
            Handles.Label(pos + Vector3.up * 1.55f, text, EditorStyles.whiteBoldLabel);
        }

        private static void DrawSceneHud(StreetBarrierLine line, SceneView sceneView)
        {
            Handles.BeginGUI();
            Rect rect = GetSceneHudRect(sceneView);

            GUILayout.BeginArea(rect, EditorStyles.helpBox);
            GUILayout.BeginHorizontal();

            bool drawing = IsDrawingLine(line);
            Color prev = GUI.backgroundColor;
            GUI.backgroundColor = drawing ? new Color(0.35f, 0.92f, 0.55f) : prev;
            if (GUILayout.Button(drawing ? "Stop (Esc)" : "Draw", GUILayout.Height(26), GUILayout.Width(76)))
            {
                if (drawing)
                    StopDrawMode();
                else
                    StartDrawMode(line, true);
            }
            GUI.backgroundColor = prev;

            if (line.Mode == BarrierMode.Fence && line.Segments.Count > 0)
            {
                int lastSeg = line.Segments.Count - 1;
                if (GUILayout.Button("-1 Sec", GUILayout.Height(26), GUILayout.Width(54)))
                    ModifySegmentSpan(line, lastSeg, -1, FenceSpanType.Section);
                if (GUILayout.Button("+1 Sec", GUILayout.Height(26), GUILayout.Width(54)))
                    ModifySegmentSpan(line, lastSeg, +1, FenceSpanType.Section);
                if (GUILayout.Button("+Wicket", GUILayout.Height(26), GUILayout.Width(64)))
                    ModifySegmentSpan(line, lastSeg, +1, FenceSpanType.Wicket);
                if (GUILayout.Button("+Gate", GUILayout.Height(26), GUILayout.Width(54)))
                    ModifySegmentSpan(line, lastSeg, +1, FenceSpanType.Gate);
            }

            if (GUILayout.Button("Rebuild", GUILayout.Height(26), GUILayout.Width(62)))
            {
                StreetBarrierBuilder.Rebuild(line);
                SceneView.RepaintAll();
            }

            GUILayout.EndHorizontal();
            GUILayout.EndArea();
            Handles.EndGUI();
        }

        private static void ModifySegmentSpan(StreetBarrierLine line, int segmentIndex, int delta, FenceSpanType addType)
        {
            line.EnsureSegmentsMatchPoints();
            if (segmentIndex < 0 || segmentIndex >= line.Segments.Count)
                return;

            List<FenceSpanType> spans = line.Segments[segmentIndex].spans;
            if (delta < 0 && spans.Count <= 1)
                return;

            Undo.RecordObject(line, delta > 0 ? "Add Fence Span" : "Remove Fence Span");
            if (delta > 0)
                spans.Add(addType);
            else
                spans.RemoveAt(spans.Count - 1);

            StreetBarrierBuilder.ResyncSegmentPointLength(line, segmentIndex, true);
            EditorUtility.SetDirty(line);

            if (line.AutoRebuild)
                StreetBarrierBuilder.Rebuild(line);

            SceneView.RepaintAll();
        }

        private static bool RaycastSceneGround(Vector2 guiPos, StreetBarrierLine line, float fallbackY, out Vector3 hitPos)
        {
            Ray ray = HandleUtility.GUIPointToWorldRay(guiPos);
            Transform excluded = line.transform.Find(StreetBarrierLine.GeneratedRootName);

            RaycastHit[] hits = Physics.RaycastAll(ray, 500f, line.GroundLayers, QueryTriggerInteraction.Ignore);
            float bestDist = float.MaxValue;
            bool found = false;
            hitPos = Vector3.zero;

            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].transform == null)
                    continue;
                if (excluded != null && hits[i].transform.IsChildOf(excluded))
                    continue;

                if (hits[i].distance < bestDist)
                {
                    bestDist = hits[i].distance;
                    hitPos = hits[i].point;
                    found = true;
                }
            }

            if (found)
                return true;

            Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, fallbackY, 0f));
            if (groundPlane.Raycast(ray, out float enter))
            {
                hitPos = ray.GetPoint(enter);
                return true;
            }

            return false;
        }

        private static int CountTotalSpans(StreetBarrierLine line)
        {
            int total = 0;
            for (int i = 0; i < line.Segments.Count; i++)
                total += line.Segments[i].spans.Count;
            return total;
        }

        private static Color GetSpanColor(FenceSpanType spanType)
        {
            switch (spanType)
            {
                case FenceSpanType.Wicket:
                    return new Color(0.45f, 0.92f, 0.55f);
                case FenceSpanType.Gate:
                    return new Color(1f, 0.72f, 0.3f);
                default:
                    return new Color(0.45f, 0.82f, 1f);
            }
        }
    }
}

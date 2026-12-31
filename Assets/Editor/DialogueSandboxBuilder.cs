using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Builds the self-contained test scene <c>Assets/Scenes/Tests/DialogueSandbox.unity</c>
/// and its test assets under <c>Assets/Data/Dialogue/Tests/</c> to verify:
/// token substitutions &amp; fallbacks, first/repeat NPC dialogue with turn-to-player,
/// story flags, conditional NPC variants, line skipping by condition, cues with
/// <see cref="DialogueCueListener"/> and conditional barks.
/// </summary>
public static class DialogueSandboxBuilder
{
    private const string ScenePath = "Assets/Scenes/Tests/DialogueSandbox.unity";
    private const string TestDataDir = "Assets/Data/Dialogue/Tests";
    private const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    private const string HudPrefabPath = "Assets/Prefabs/PlayerHUD.prefab";
    private const string EventSystemPrefabPath = "Assets/Prefabs/EventSystem.prefab";
    private const string MaleModelPrefabPath = "Assets/Prefabs/Characters/PlayerVariant_M_Casual_01.prefab";
    private const string FemaleModelPrefabPath = "Assets/Prefabs/Characters/PlayerVariant_F_Casual_01.prefab";

    [MenuItem("Voting Sim/Dialogue/Build Sandbox Scene")]
    private static void BuildFromMenu()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Debug.Log(Build());
    }

    public static string Build()
    {
        Directory.CreateDirectory(TestDataDir);
        Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
        AssetDatabase.Refresh();

        StoryFlag lampFlag = CreateOrLoadAsset<StoryFlag>(
            TestDataDir + "/Flag_Sandbox_LampLit.asset",
            f => f.description = "Set by NPC_CueAndFlag when lighting the sandbox cue lamp.");

        DialogueCue lampCue = CreateOrLoadAsset<DialogueCue>(
            TestDataDir + "/Cue_Sandbox_ToggleLamp.asset",
            c => c.description = "Turns on Sandbox_CueLamp via DialogueCueListener.");

        DialogueDefinition npcFirst = CreateOrOverwriteDialogue(
            "Sandbox_NpcFirst",
            DialogueBlockMode.Blocking,
            DialogueInputPreset.FullLock,
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Сосед ({firstName})",
                body = "Привет, <kw>{firstName}</kw>! Это первая встреча и проверка подстановок.",
                advanceMode = DialogueAdvanceMode.Manual
            },
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Сосед",
                body = "Кандидатов в сессии: <kw>{candidateCount}</kw>. Первый — <kw>{candidate:1}</kw>, второй — <kw>{candidate:2}</kw>.",
                advanceMode = DialogueAdvanceMode.Manual
            });

        DialogueDefinition npcRepeat = CreateOrOverwriteDialogue(
            "Sandbox_NpcRepeat",
            DialogueBlockMode.Blocking,
            DialogueInputPreset.FullLock,
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Сосед",
                body = "Мы уже говорили, <kw>{firstName}</kw>! Это повторная реплика.",
                advanceMode = DialogueAdvanceMode.Manual
            });

        DialogueDefinition cueInitial = CreateOrOverwriteDialogue(
            "Sandbox_CueNpc_Initial",
            DialogueBlockMode.Blocking,
            DialogueInputPreset.FullLock,
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Техник",
                body = "Смотри на <kw>лампу</kw> рядом: эта строка вызывает метку и ставит флаг!",
                advanceMode = DialogueAdvanceMode.Manual,
                cuesOnShow = new List<DialogueCue> { lampCue },
                setFlagsOnShow = new List<StoryFlag> { lampFlag }
            },
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Техник",
                body = "Эта строка показана, потому что флаг <kw>лампы</kw> уже активен.",
                advanceMode = DialogueAdvanceMode.Manual,
                condition = new DialogueCondition { requiredFlags = new List<StoryFlag> { lampFlag } }
            },
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Техник",
                body = "ОШИБКА: эта строка должна пропускаться, когда лампа включена!",
                advanceMode = DialogueAdvanceMode.Manual,
                condition = new DialogueCondition { forbiddenFlags = new List<StoryFlag> { lampFlag } }
            });

        DialogueDefinition cueAfterLamp = CreateOrOverwriteDialogue(
            "Sandbox_CueNpc_AfterLamp",
            DialogueBlockMode.Blocking,
            DialogueInputPreset.FullLock,
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Техник",
                body = "Лампа уже горит, <kw>{firstName}</kw>! Вариант по флагу сработал.",
                advanceMode = DialogueAdvanceMode.Manual
            },
            new DialogueLine
            {
                kind = DialogueLineKind.ExternalSpeech,
                speakerDisplayName = "Техник",
                body = "Теперь наступи на зелёную плитку позади нас — сработает условный <kw>барк</kw>.",
                advanceMode = DialogueAdvanceMode.Manual
            });

        DialogueDefinition conditionalBark = CreateOrOverwriteDialogue(
            "Sandbox_ConditionalBark",
            DialogueBlockMode.NonBlocking,
            DialogueInputPreset.None,
            new DialogueLine
            {
                kind = DialogueLineKind.InternalMonologue,
                speakerDisplayName = string.Empty,
                body = "Условный барк сработал: <kw>лампа</kw> действительно включена!",
                advanceMode = DialogueAdvanceMode.Timed,
                timedSecondsOverride = 4f
            });

        AssetDatabase.SaveAssets();

        string previousScene = EditorSceneManager.GetActiveScene().path;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Lighting
        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // Floor
        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.position = Vector3.zero;
        ground.transform.localScale = new Vector3(2.5f, 1f, 2.5f);

        // EventSystem, Player & HUD
        InstantiateIfPresent(EventSystemPrefabPath, Vector3.zero, Quaternion.identity);
        GameObject playerGo = InstantiateIfPresent(PlayerPrefabPath, new Vector3(0f, 0.05f, 0f), Quaternion.identity);
        GameObject hudGo = InstantiateIfPresent(HudPrefabPath, Vector3.zero, Quaternion.identity);
        if (playerGo != null && hudGo != null)
        {
            var pc = playerGo.GetComponent<PlayerController>();
            var keyHint = hudGo.GetComponentInChildren<VsKeyHint>(true);
            if (pc != null && keyHint != null)
            {
                pc.EditorSetInteractionKeyHint(keyHint);
                EditorUtility.SetDirty(pc);
            }
        }

        // NPC 1: First meeting, repeat & token substitution
        NpcDialogueInteractable npc1 = CreateNpc(
            "NPC_FirstAndRepeat",
            new Vector3(-2.4f, 0f, 4.5f),
            Quaternion.Euler(0f, 160f, 0f),
            MaleModelPrefabPath);
        ConfigureNpc(npc1, "sandbox_npc_first_repeat", npcFirst, npcRepeat, null);

        // NPC 2: Cue + Flag + Conditional variant + Line skip
        NpcDialogueInteractable npc2 = CreateNpc(
            "NPC_CueAndFlag",
            new Vector3(2.4f, 0f, 4.5f),
            Quaternion.Euler(0f, -160f, 0f),
            FemaleModelPrefabPath);
        ConfigureNpc(npc2, "sandbox_npc_cue_flag", cueInitial, cueInitial,
            new List<(DialogueCondition, DialogueDefinition)>
            {
                (new DialogueCondition { requiredFlags = new List<StoryFlag> { lampFlag } }, cueAfterLamp)
            });

        // Visual Cue Lamp with DialogueCueListener
        BuildCueLamp(new Vector3(4.1f, 0f, 4.5f), lampCue);

        // Conditional Bark Trigger with visible floor pad
        BuildConditionalBark(new Vector3(0f, 0f, 7.8f), conditionalBark, lampFlag);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);

        if (!string.IsNullOrEmpty(previousScene) && File.Exists(previousScene))
            EditorSceneManager.OpenScene(previousScene);

        return "DialogueSandbox built at " + ScenePath;
    }

    private static T CreateOrLoadAsset<T>(string path, System.Action<T> init) where T : ScriptableObject
    {
        var existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing != null)
            return existing;

        var asset = ScriptableObject.CreateInstance<T>();
        init?.Invoke(asset);
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static DialogueDefinition CreateOrOverwriteDialogue(
        string name,
        DialogueBlockMode mode,
        DialogueInputPreset preset,
        params DialogueLine[] lines)
    {
        string path = TestDataDir + "/" + name + ".asset";
        var asset = AssetDatabase.LoadAssetAtPath<DialogueDefinition>(path);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<DialogueDefinition>();
            AssetDatabase.CreateAsset(asset, path);
        }

        asset.id = name;
        asset.blockMode = mode;
        asset.inputPreset = preset;
        asset.lines = lines.ToList();
        EditorUtility.SetDirty(asset);
        return asset;
    }

    private static GameObject InstantiateIfPresent(string prefabPath, Vector3 position, Quaternion rotation)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null)
            return null;

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.SetPositionAndRotation(position, rotation);
        return instance;
    }

    private static NpcDialogueInteractable CreateNpc(
        string objectName,
        Vector3 position,
        Quaternion rotation,
        string modelPrefabPath)
    {
        var root = new GameObject(objectName);
        root.transform.SetPositionAndRotation(position, rotation);

        GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPrefabPath);
        if (modelPrefab != null)
        {
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
            visual.name = "Visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
        }
        else
        {
            GameObject fallback = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            fallback.name = "Visual";
            fallback.transform.SetParent(root.transform, false);
            fallback.transform.localPosition = new Vector3(0f, 1f, 0f);
            Object.DestroyImmediate(fallback.GetComponent<Collider>());
        }

        var collider = root.AddComponent<CapsuleCollider>();
        collider.center = new Vector3(0f, 0.9f, 0f);
        collider.radius = 0.35f;
        collider.height = 1.8f;

        return root.AddComponent<NpcDialogueInteractable>();
    }

    private static void ConfigureNpc(
        NpcDialogueInteractable npc,
        string npcId,
        DialogueDefinition firstMeeting,
        DialogueDefinition repeat,
        List<(DialogueCondition condition, DialogueDefinition dialogue)> variants)
    {
        var so = new SerializedObject(npc);
        so.FindProperty("npcId").stringValue = npcId;
        so.FindProperty("interactPrompt").stringValue = "[E] Поговорить";
        so.FindProperty("firstMeetingDialogue").objectReferenceValue = firstMeeting;
        so.FindProperty("repeatDialogue").objectReferenceValue = repeat;
        so.FindProperty("turnToPlayer").boolValue = true;

        SerializedProperty list = so.FindProperty("conditionalVariants");
        list.ClearArray();
        if (variants != null)
        {
            for (int i = 0; i < variants.Count; i++)
            {
                list.InsertArrayElementAtIndex(i);
                SerializedProperty elem = list.GetArrayElementAtIndex(i);
                elem.FindPropertyRelative("dialogue").objectReferenceValue = variants[i].dialogue;
                SerializedProperty condProp = elem.FindPropertyRelative("condition");
                condProp.FindPropertyRelative("phase").enumValueIndex = (int)variants[i].condition.phase;

                SerializedProperty reqFlags = condProp.FindPropertyRelative("requiredFlags");
                reqFlags.ClearArray();
                if (variants[i].condition.requiredFlags != null)
                {
                    for (int f = 0; f < variants[i].condition.requiredFlags.Count; f++)
                    {
                        reqFlags.InsertArrayElementAtIndex(f);
                        reqFlags.GetArrayElementAtIndex(f).objectReferenceValue = variants[i].condition.requiredFlags[f];
                    }
                }
            }
        }

        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BuildCueLamp(Vector3 position, DialogueCue cue)
    {
        var root = new GameObject("Sandbox_CueLamp");
        root.transform.position = position;

        GameObject pole = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pole.name = "Pole";
        pole.transform.SetParent(root.transform, false);
        pole.transform.localPosition = new Vector3(0f, 1.1f, 0f);
        pole.transform.localScale = new Vector3(0.12f, 1.1f, 0.12f);

        GameObject litBulb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        litBulb.name = "LitIndicator";
        litBulb.transform.SetParent(root.transform, false);
        litBulb.transform.localPosition = new Vector3(0f, 2.35f, 0f);
        litBulb.transform.localScale = Vector3.one * 0.45f;
        litBulb.SetActive(false);

        var pointLightGo = new GameObject("LampLight");
        pointLightGo.transform.SetParent(root.transform, false);
        pointLightGo.transform.localPosition = new Vector3(0f, 2.35f, 0f);
        var pointLight = pointLightGo.AddComponent<Light>();
        pointLight.type = LightType.Point;
        pointLight.color = new Color(1f, 0.9f, 0.35f);
        pointLight.intensity = 6f;
        pointLight.range = 8f;
        pointLightGo.SetActive(false);

        var listener = root.AddComponent<DialogueCueListener>();
        var so = new SerializedObject(listener);
        SerializedProperty bindings = so.FindProperty("bindings");
        bindings.ClearArray();
        bindings.InsertArrayElementAtIndex(0);
        SerializedProperty binding = bindings.GetArrayElementAtIndex(0);
        binding.FindPropertyRelative("cue").objectReferenceValue = cue;
        binding.FindPropertyRelative("onlyOnce").boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Bind UnityEvent persistent calls using reflection-safe helper via SerializedObject / UnityEventTools
        var serializedEvent = so.FindProperty("bindings").GetArrayElementAtIndex(0).FindPropertyRelative("onCue");
        // Apply directly on the live list instance via UnityEventTools
        var field = typeof(DialogueCueListener).GetField("bindings",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (field?.GetValue(listener) is List<DialogueCueListener.CueBinding> liveBindings && liveBindings.Count > 0)
        {
            UnityEvent ev = liveBindings[0].onCue;
            UnityEventTools.AddBoolPersistentListener(ev, litBulb.SetActive, true);
            UnityEventTools.AddBoolPersistentListener(ev, pointLightGo.SetActive, true);
            EditorUtility.SetDirty(listener);
        }
    }

    private static void BuildConditionalBark(Vector3 position, DialogueDefinition barkDialogue, StoryFlag requiredFlag)
    {
        var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "BarkPad_Conditional";
        pad.transform.position = new Vector3(position.x, 0.02f, position.z);
        pad.transform.localScale = new Vector3(3.5f, 0.04f, 3.5f);
        Object.DestroyImmediate(pad.GetComponent<Collider>());

        var triggerGo = new GameObject("Bark_Sandbox_Conditional");
        triggerGo.transform.position = new Vector3(position.x, 1.2f, position.z);
        var trigger = triggerGo.AddComponent<DialogueBarkTrigger>();

        var so = new SerializedObject(trigger);
        so.FindProperty("dialogue").objectReferenceValue = barkDialogue;
        so.FindProperty("barkId").stringValue = "sandbox_lamp_bark";
        so.FindProperty("size").vector3Value = new Vector3(3.5f, 3f, 3.5f);
        SerializedProperty reqFlags = so.FindProperty("condition.requiredFlags");
        reqFlags.ClearArray();
        reqFlags.InsertArrayElementAtIndex(0);
        reqFlags.GetArrayElementAtIndex(0).objectReferenceValue = requiredFlag;
        so.ApplyModifiedPropertiesWithoutUndo();
    }
}

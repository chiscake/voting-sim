using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Creates dialogue assets (fonts, material presets, settings, MVP lines) and wires them into the scenes.
/// Safe to re-run: existing dialogue texts and placed objects are kept.
/// </summary>
public static class DialogueContentBuilder
{
    private const string FontDir = "Assets/TextMesh Pro/Resources/Fonts & Materials";
    private const string SettingsPath = "Assets/Resources/Dialogue/DialogueSettings.asset";
    private const string DataDir = "Assets/Data/Dialogue";
    private const string ThemePath = "Assets/UI/Theme/VsUiThemeLight.asset";
    private const string ShaderPath = "Assets/Art/Shared/Shaders/DialogueArcDim.shader";
    private const string PasserbyModelPrefabPath = "Assets/Prefabs/Characters/PlayerVariant_M_Casual_01.prefab";

    [MenuItem("Voting Sim/Dialogue/Build MVP Content")]
    private static void BuildFromMenu()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Debug.Log(Build());
    }

    public static string Build()
    {
        string fonts = NunitoTmpFontBuilder.BuildMissing();
        if (fonts.StartsWith("ERR"))
            return fonts;

        Material speakerMaterial = BuildMaterial("Nunito SDF Black");
        Material bodyMaterial = BuildMaterial("Nunito SDF ExtraBold");
        BuildSettings(speakerMaterial, bodyMaterial);

        Definition("Home_News", DialogueBlockMode.Blocking, DialogueInputPreset.SeatedConversation,
            Tv("Добрый вечер! В эфире новости."),
            Tv("Сегодня в стране проходит <kw>голосование</kw>. Избирательные участки уже открыты."),
            Tv("Не забудьте взять с собой <kw>паспорт</kw>."));
        Definition("Home_ThoughtsAfterNews", DialogueBlockMode.Blocking,
            DialogueInputPreset.SeatedConversation,
            Thought("Точно, сегодня же выборы."),
            Thought("Сначала почитаю про <kw>кандидатов</kw> в телефоне — клавиша <kw>B</kw>."));
        Definition("Home_ThoughtsGoOut", DialogueBlockMode.NonBlocking, DialogueInputPreset.None,
            Thought("Так, с кандидатами понятно."),
            Thought("Пора взять <kw>паспорт</kw> и идти на участок."));
        Definition("Commission_Registration", DialogueBlockMode.Blocking,
            DialogueInputPreset.FullLock,
            Commission("Здравствуйте, {firstName}! Давайте ваш <kw>паспорт</kw>."),
            Commission("Сейчас найду вас в списке избирателей."),
            Commission("Получите <kw>бюллетень</kw>. Заполнить его нужно в <kw>кабинке</kw>."));
        Definition("Street_Passerby", DialogueBlockMode.NonBlocking, DialogueInputPreset.None,
            Line(DialogueLineKind.ExternalSpeech, "Прохожий",
                "Тоже на выборы? А я уже проголосовал!", DialogueAdvanceMode.Timed, 4f));
        Definition("Street_Passerby_First", DialogueBlockMode.Blocking, DialogueInputPreset.FullLock,
            Line(DialogueLineKind.ExternalSpeech, "Прохожий",
                "Привет, {firstName}! Тоже идёшь на <kw>избирательный участок</kw>?"),
            Line(DialogueLineKind.ExternalSpeech, "Прохожий",
                "В списке сегодня {candidateCount} кандидатов, например <kw>{candidate:1}</kw>. Участок прямо по улице."));
        Definition("Street_Passerby_Repeat", DialogueBlockMode.Blocking, DialogueInputPreset.FullLock,
            Line(DialogueLineKind.ExternalSpeech, "Прохожий",
                "Удачи на участке, {firstName}! Не забудь <kw>паспорт</kw>."));
        Definition("Street_Passerby_AfterVoting", DialogueBlockMode.Blocking, DialogueInputPreset.FullLock,
            Line(DialogueLineKind.ExternalSpeech, "Прохожий",
                "Уже проголосовал, {firstName}? Молодец, важный день!"));

        EnsureCommissionGreetingHasFirstName();
        AssetDatabase.SaveAssets();

        var report = new List<string> { fonts };
        string previousScene = EditorSceneManager.GetActiveScene().path;
        report.Add(WireHome());
        report.Add(WireStation());
        report.Add(WireStreet());
        if (!string.IsNullOrEmpty(previousScene))
            EditorSceneManager.OpenScene(previousScene);
        return string.Join("\n", report);
    }

    private static void EnsureCommissionGreetingHasFirstName()
    {
        DialogueDefinition reg = Load("Commission_Registration");
        if (reg == null || reg.lines == null || reg.lines.Count == 0)
            return;

        DialogueLine first = reg.lines[0];
        if (first != null && first.body == "Здравствуйте! Давайте ваш <kw>паспорт</kw>.")
        {
            first.body = "Здравствуйте, {firstName}! Давайте ваш <kw>паспорт</kw>.";
            EditorUtility.SetDirty(reg);
        }
    }

    private static Material BuildMaterial(string fontName)
    {
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/" + fontName + ".asset");
        string path = FontDir + "/" + fontName + " Dialogue.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(font.material);
            AssetDatabase.CreateAsset(material, path);
        }
        else
        {
            material.shader = font.material.shader;
            material.CopyPropertiesFromMaterial(font.material);
        }

        material.name = fontName + " Dialogue";
        material.EnableKeyword("OUTLINE_ON");
        material.EnableKeyword("UNDERLAY_ON");
        material.SetFloat(ShaderUtilities.ID_FaceDilate, 0.15f);
        material.SetColor(ShaderUtilities.ID_OutlineColor, new Color32(0x0B, 0x12, 0x20, 0xFF));
        material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.22f);
        material.SetColor(ShaderUtilities.ID_UnderlayColor, new Color(0f, 0f, 0f, 0.6f));
        material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, 0f);
        material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, -0.4f);
        material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.15f);
        material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.5f);
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void BuildSettings(Material speakerMaterial, Material bodyMaterial)
    {
        var settings = AssetDatabase.LoadAssetAtPath<DialogueSettings>(SettingsPath);
        if (settings == null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            AssetDatabase.Refresh();
            settings = ScriptableObject.CreateInstance<DialogueSettings>();
            AssetDatabase.CreateAsset(settings, SettingsPath);
        }

        settings.uiTheme = AssetDatabase.LoadAssetAtPath<VsUiTheme>(ThemePath);
        settings.arcShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        settings.speakerFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/Nunito SDF Black.asset");
        settings.speakerMaterial = speakerMaterial;
        settings.bodyFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontDir + "/Nunito SDF ExtraBold.asset");
        settings.bodyMaterial = bodyMaterial;
        EditorUtility.SetDirty(settings);
    }

    private static DialogueLine Line(DialogueLineKind kind, string speaker, string body,
        DialogueAdvanceMode mode = DialogueAdvanceMode.Manual, float seconds = 0f) =>
        new DialogueLine
        {
            kind = kind,
            speakerDisplayName = speaker,
            body = body,
            advanceMode = mode,
            timedSecondsOverride = seconds
        };

    private static DialogueLine Tv(string body) =>
        Line(DialogueLineKind.ExternalSpeech, "Телеведущий", body, DialogueAdvanceMode.Timed, 3f);

    private static DialogueLine Thought(string body) => Line(DialogueLineKind.InternalMonologue, string.Empty, body);

    private static DialogueLine Commission(string body) => Line(DialogueLineKind.ExternalSpeech, "Член комиссии", body);

    private static void Definition(string name, DialogueBlockMode mode, DialogueInputPreset preset,
        params DialogueLine[] lines)
    {
        string path = DataDir + "/" + name + ".asset";
        if (AssetDatabase.LoadAssetAtPath<DialogueDefinition>(path) != null)
            return;

        Directory.CreateDirectory(DataDir);
        AssetDatabase.Refresh();
        var asset = ScriptableObject.CreateInstance<DialogueDefinition>();
        asset.id = name;
        asset.blockMode = mode;
        asset.inputPreset = preset;
        asset.lines = lines.ToList();
        AssetDatabase.CreateAsset(asset, path);
    }

    // Load only after the scene is open: opening a scene unloads unreferenced assets.
    private static DialogueDefinition Load(string name) =>
        AssetDatabase.LoadAssetAtPath<DialogueDefinition>(DataDir + "/" + name + ".asset");

    private static string WireHome()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Home.unity");
        var runner = Object.FindAnyObjectByType<HomeIntroRunner>(FindObjectsInactive.Include);
        if (runner == null)
            runner = new GameObject("HomeIntroRunner").AddComponent<HomeIntroRunner>();

        Assign(runner,
            ("newsDialogue", Load("Home_News")),
            ("thoughtsAfterNews", Load("Home_ThoughtsAfterNews")),
            ("thoughtsGoOut", Load("Home_ThoughtsGoOut")));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Home: runner wired";
    }

    private static string WireStation()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/PollingStation.unity");
        DialogueDefinition registration = Load("Commission_Registration");
        var npcs = Object.FindObjectsByType<CommissionNpcInteractable>(FindObjectsInactive.Include);
        foreach (CommissionNpcInteractable npc in npcs)
            Assign(npc, ("registrationDialogue", registration));
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "PollingStation: commission NPCs wired = " + npcs.Length;
    }

    private static string WireStreet()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/Street.unity");
        SceneSpawnPoint spawn = Object.FindObjectsByType<SceneSpawnPoint>(FindObjectsInactive.Include)
            .FirstOrDefault(point => new SerializedObject(point).FindProperty("spawnId")?.stringValue == "BusStopArrival");

        var trigger = Object.FindAnyObjectByType<DialogueBarkTrigger>(FindObjectsInactive.Include);
        if (trigger == null)
        {
            if (spawn == null)
                return "Street: ERR spawn BusStopArrival not found, bark not placed";

            trigger = new GameObject("Bark_Passerby").AddComponent<DialogueBarkTrigger>();
            trigger.transform.SetPositionAndRotation(
                spawn.transform.position + spawn.transform.forward * 5f + Vector3.up * 1.2f,
                Quaternion.Euler(0f, spawn.transform.eulerAngles.y, 0f));

            var serialized = new SerializedObject(trigger);
            serialized.FindProperty("barkId").stringValue = "street_passerby";
            serialized.FindProperty("size").vector3Value = new Vector3(8f, 3f, 3f);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        Assign(trigger, ("dialogue", Load("Street_Passerby")));

        NpcDialogueInteractable passerbyNpc = Object.FindObjectsByType<NpcDialogueInteractable>(FindObjectsInactive.Include)
            .FirstOrDefault(n => n.gameObject.name == "NPC_Passerby");
        if (passerbyNpc == null && spawn != null)
        {
            var root = new GameObject("NPC_Passerby");
            Vector3 npcPos = spawn.transform.position + spawn.transform.forward * 4.5f + spawn.transform.right * 1.8f;
            root.transform.SetPositionAndRotation(
                npcPos,
                Quaternion.LookRotation(-spawn.transform.forward, Vector3.up));

            GameObject modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PasserbyModelPrefabPath);
            if (modelPrefab != null)
            {
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(modelPrefab, root.transform);
                visual.name = "Visual";
                visual.transform.localPosition = Vector3.zero;
                visual.transform.localRotation = Quaternion.identity;
            }

            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 0.9f, 0f);
            collider.radius = 0.35f;
            collider.height = 1.8f;

            passerbyNpc = root.AddComponent<NpcDialogueInteractable>();
        }

        if (passerbyNpc != null)
        {
            var so = new SerializedObject(passerbyNpc);
            so.FindProperty("npcId").stringValue = "street_passerby_npc";
            so.FindProperty("interactPrompt").stringValue = "[E] Поговорить";
            so.FindProperty("firstMeetingDialogue").objectReferenceValue = Load("Street_Passerby_First");
            so.FindProperty("repeatDialogue").objectReferenceValue = Load("Street_Passerby_Repeat");
            so.FindProperty("turnToPlayer").boolValue = true;

            SerializedProperty variants = so.FindProperty("conditionalVariants");
            if (variants.arraySize == 0)
            {
                variants.InsertArrayElementAtIndex(0);
                SerializedProperty entry = variants.GetArrayElementAtIndex(0);
                entry.FindPropertyRelative("condition.phase").enumValueIndex = (int)ElectionPhase.OnlyAfterVoting;
                entry.FindPropertyRelative("dialogue").objectReferenceValue = Load("Street_Passerby_AfterVoting");
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "Street: bark + NPC_Passerby wired at " + (passerbyNpc != null ? passerbyNpc.transform.position.ToString() : "none");
    }

    private static void Assign(Object target, params (string property, Object value)[] references)
    {
        var serialized = new SerializedObject(target);
        foreach (var (property, value) in references)
            serialized.FindProperty(property).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}

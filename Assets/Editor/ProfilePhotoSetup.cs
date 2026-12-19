using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ensures the ProfilePhoto layer, idle controller, test scene, and CharacterCreation session.
/// Menu: Tools → Voting Sim → Setup Profile Photo Capture
/// Batch: -executeMethod ProfilePhotoSetup.SetupBatch
/// </summary>
public static class ProfilePhotoSetup
{
    public const string LayerName = ProfilePhotoStudio.LayerName;
    public const int LayerIndex = 9;
    public const string TestScenePath = "Assets/Scenes/ProfilePhotoTest.unity";
    public const string IdleControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/ProfilePhotoIdle.controller";
    private const string CreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";
    private const string AnimPath = "Assets/Art/Quaternius/Characters/Animations/Animations.fbx";
    private const string CandidateAPath = "Assets/Art/Quaternius/Characters/Prefabs/man_1.prefab";
    private const string CandidateBPath = "Assets/Art/Quaternius/Characters/Prefabs/woman_1.prefab";

    [MenuItem("Tools/Voting Sim/Setup Profile Photo Capture")]
    public static void SetupFromMenu()
    {
        Debug.Log(Setup());
    }

    public static void SetupBatch()
    {
        string result = Setup();
        Debug.Log(result);
        if (Application.isBatchMode)
            EditorApplication.Exit(result.StartsWith("OK", System.StringComparison.Ordinal) ? 0 : 1);
    }

    public static string Setup()
    {
        if (!EnsureLayer())
            return "FAIL could not assign layer " + LayerName;

        RuntimeAnimatorController idle = EnsureIdleController();
        if (idle == null)
            return "FAIL missing idle clip / controller";

        string previous = SceneManager.GetActiveScene().path;
        try
        {
            BuildTestScene(idle);
            WireCharacterCreation(idle);
            AddSceneToBuildSettings(TestScenePath, enabled: false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "OK profile photo setup";
        }
        finally
        {
            if (!string.IsNullOrEmpty(previous) && File.Exists(previous) && previous != TestScenePath)
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }
    }

    private static bool EnsureLayer()
    {
        var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0)
            return false;

        var tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        if (layers == null || !layers.isArray)
            return false;

        int existing = LayerMask.NameToLayer(LayerName);
        if (existing >= 0)
            return true;

        if (LayerIndex >= layers.arraySize)
            return false;

        SerializedProperty slot = layers.GetArrayElementAtIndex(LayerIndex);
        if (!string.IsNullOrEmpty(slot.stringValue) && slot.stringValue != LayerName)
            return false;

        slot.stringValue = LayerName;
        tagManager.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        return LayerMask.NameToLayer(LayerName) == LayerIndex;
    }

    private static RuntimeAnimatorController EnsureIdleController()
    {
        var existing = AssetDatabase.LoadAssetAtPath<AnimatorController>(IdleControllerPath);
        AnimationClip clip = FindNeutralIdleClip();
        if (clip == null)
            return existing;

        if (existing == null)
        {
            existing = AnimatorController.CreateAnimatorControllerAtPathWithClip(IdleControllerPath, clip);
        }

        return existing;
    }

    private static AnimationClip FindNeutralIdleClip()
    {
        AnimationClip fallback = null;
        foreach (var clip in AssetDatabase.LoadAllAssetsAtPath(AnimPath))
        {
            var animation = clip as AnimationClip;
            if (animation == null)
                continue;
            if (animation.name.StartsWith("__preview__", System.StringComparison.Ordinal))
                continue;

            if (animation.name.IndexOf("Idle_Neutral", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return animation;

            if (fallback == null &&
                animation.name.IndexOf("Idle", System.StringComparison.OrdinalIgnoreCase) >= 0 &&
                animation.name.IndexOf("Gun", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                animation.name.IndexOf("Sword", System.StringComparison.OrdinalIgnoreCase) < 0)
            {
                fallback = animation;
            }
        }

        return fallback;
    }

    private static void BuildTestScene(RuntimeAnimatorController idle)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.62f, 0.64f, 0.68f);
        RenderSettings.ambientIntensity = 1f;

        var lightGo = new GameObject("Directional Light");
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.35f;
        light.shadows = LightShadows.None;
        lightGo.transform.rotation = Quaternion.Euler(42f, -28f, 0f);

        GameObject ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = new Vector3(1.4f, 1f, 1.1f);
        if (urpLit != null)
        {
            var mat = new Material(urpLit);
            mat.SetColor("_BaseColor", new Color(0.78f, 0.79f, 0.82f));
            mat.SetFloat("_Smoothness", 0.08f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        Transform aAnchor = CreateAnchor("CandidateAAnchor", new Vector3(-1.35f, 0f, 0f));
        Transform bAnchor = CreateAnchor("CandidateBAnchor", new Vector3(1.35f, 0f, 0f));
        Transform aPortrait = CreateAnchor("PortraitAAnchor", new Vector3(-0.35f, 1.18f, 0f));
        Transform bPortrait = CreateAnchor("PortraitBAnchor", new Vector3(2.35f, 1.18f, 0f));
        aAnchor.rotation = Quaternion.Euler(0f, 180f, 0f);
        bAnchor.rotation = Quaternion.Euler(0f, 180f, 0f);

        CreateLabel("LabelA", "man_1", new Vector3(-1.35f, 2.18f, 0f));
        CreateLabel("LabelB", "woman_1", new Vector3(1.35f, 2.18f, 0f));
        CreateLabel("LabelPhotoA", "sprite", new Vector3(-0.22f, 1.88f, 0f));
        CreateLabel("LabelPhotoB", "sprite", new Vector3(2.42f, 1.88f, 0f));

        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.70f, 0.74f, 0.80f);
        cam.fieldOfView = 36f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 40f;
        camGo.transform.position = new Vector3(0.5f, 1.32f, -5.35f);
        camGo.transform.LookAt(new Vector3(0.5f, 1.08f, 0f));
        camGo.AddComponent<AudioListener>();

        var sessionGo = new GameObject("ProfilePhotoSession");
        var session = sessionGo.AddComponent<ProfilePhotoSession>();
        var sessionSo = new SerializedObject(session);
        sessionSo.FindProperty("idleController").objectReferenceValue = idle;
        sessionSo.ApplyModifiedPropertiesWithoutUndo();

        var directorGo = new GameObject("ProfilePhotoTestDirector");
        var director = directorGo.AddComponent<ProfilePhotoTestDirector>();
        var so = new SerializedObject(director);
        so.FindProperty("candidateAPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CandidateAPath);
        so.FindProperty("candidateBPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(CandidateBPath);
        so.FindProperty("idleController").objectReferenceValue = idle;
        so.FindProperty("candidateAAnchor").objectReferenceValue = aAnchor;
        so.FindProperty("candidateBAnchor").objectReferenceValue = bAnchor;
        so.FindProperty("portraitAAnchor").objectReferenceValue = aPortrait;
        so.FindProperty("portraitBAnchor").objectReferenceValue = bPortrait;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.SaveScene(scene, TestScenePath);
    }

    private static void WireCharacterCreation(RuntimeAnimatorController idle)
    {
        if (!File.Exists(CreationScenePath))
        {
            Debug.LogError("[ProfilePhotoSetup] Missing " + CreationScenePath);
            return;
        }

        Scene scene = EditorSceneManager.OpenScene(CreationScenePath, OpenSceneMode.Single);
        var session = Object.FindAnyObjectByType<ProfilePhotoSession>(FindObjectsInactive.Include);
        if (session == null)
        {
            var go = new GameObject("ProfilePhotoSession");
            session = go.AddComponent<ProfilePhotoSession>();
        }

        var so = new SerializedObject(session);
        so.FindProperty("idleController").objectReferenceValue = idle;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(session);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static Transform CreateAnchor(string name, Vector3 position)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        return go.transform;
    }

    private static void CreateLabel(string name, string text, Vector3 position)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        // TextMesh is readable from the -Z gameplay camera with identity rotation.
        go.transform.rotation = Quaternion.identity;
        var tm = go.AddComponent<TextMesh>();
        tm.text = text;
        tm.fontSize = 42;
        tm.characterSize = 0.028f;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.alignment = TextAlignment.Center;
        tm.color = new Color(0.12f, 0.13f, 0.16f);
    }

    private static void AddSceneToBuildSettings(string scenePath, bool enabled)
    {
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        for (int i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path == scenePath)
                return;
        }

        scenes.Add(new EditorBuildSettingsScene(scenePath, enabled));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}

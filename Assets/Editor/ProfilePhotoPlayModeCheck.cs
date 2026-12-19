using System.Collections;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Play Mode verification for runtime profile photos.
/// Batch (xvfb, software GL, no -nographics): -executeMethod ProfilePhotoPlayModeCheck.Run
/// </summary>
[InitializeOnLoad]
public static class ProfilePhotoPlayModeCheck
{
    private const string TestScenePath = "Assets/Scenes/ProfilePhotoTest.unity";
    private const string CreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";
    private const string ShotDir = "/cursor/stores/self/media/profile-photo";
    private const string ArtifactDir = "/opt/cursor/artifacts/profile-photo";
    private const string LogPath = "/tmp/profile-photo-playchk.txt";
    private const string ActiveKey = "ProfilePhotoPlayModeCheck.Active";
    private const string PhaseKey = "ProfilePhotoPlayModeCheck.Phase";

    private static IEnumerator _flow;
    private static readonly System.Collections.Generic.Stack<IEnumerator> FlowStack = new System.Collections.Generic.Stack<IEnumerator>();
    private static double _waitUntil;
    private static readonly StringBuilder Log = new StringBuilder();
    private static bool _ok = true;

    static ProfilePhotoPlayModeCheck()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                SessionState.SetBool(ActiveKey, false);
                string phase = SessionState.GetString(PhaseKey, "test");
                _flow = phase == "player" ? PlayerFlow() : TestSceneFlow();
                FlowStack.Clear();
                FlowStack.Push(_flow);
                _waitUntil = 0;
            }
        };
    }

    public static void Run()
    {
        Directory.CreateDirectory(ShotDir);
        Directory.CreateDirectory(ArtifactDir);
        File.WriteAllText(LogPath, "");
        SessionState.SetString(PhaseKey, "test");
        EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Single);
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (_flow == null || !EditorApplication.isPlaying || EditorApplication.isCompiling)
            return;

        EditorApplication.QueuePlayerLoopUpdate();
        if (EditorApplication.timeSinceStartup < _waitUntil)
            return;

        bool more = true;
        try
        {
            while (FlowStack.Count > 0)
            {
                IEnumerator top = FlowStack.Peek();
                if (!top.MoveNext())
                {
                    FlowStack.Pop();
                    continue;
                }

                if (top.Current is IEnumerator nested)
                {
                    FlowStack.Push(nested);
                    continue;
                }

                _waitUntil = EditorApplication.timeSinceStartup + (top.Current is float f ? f : 0.0);
                return;
            }

            more = false;
        }
        catch (System.Exception e)
        {
            Out("EXCEPTION " + e);
            _ok = false;
            more = false;
        }

        if (more)
            return;

        _flow = null;
        string phase = SessionState.GetString(PhaseKey, "test");
        EditorApplication.isPlaying = false;
        if (_ok && phase == "test")
        {
            EditorApplication.delayCall += StartPlayerPhase;
            return;
        }

        Out(_ok ? "PLAYCHK PASS" : "PLAYCHK FAIL");
        File.WriteAllText(LogPath, Log.ToString());
        EditorApplication.delayCall += () => EditorApplication.Exit(_ok ? 0 : 6);
    }

    private static void StartPlayerPhase()
    {
        SessionState.SetString(PhaseKey, "player");
        EditorSceneManager.OpenScene(CreationScenePath, OpenSceneMode.Single);
        SessionState.SetBool(ActiveKey, true);
        EditorApplication.isPlaying = true;
    }

    private static IEnumerator TestSceneFlow()
    {
        yield return 0.6f;
        var director = Object.FindAnyObjectByType<ProfilePhotoTestDirector>();
        Check(director != null, "test director present", "missing ProfilePhotoTestDirector");
        if (director == null)
            yield break;

        float timeout = 12f;
        while (!director.Ready && timeout > 0f)
        {
            timeout -= 0.1f;
            yield return 0.1f;
        }

        Check(director.Ready, "test captures ready", "test captures not ready");
        Check(director.PlayerMaleInstance != null && director.PlayerFemaleInstance != null,
            "both player models spawned", "player models missing");
        Check(director.CandidateAInstance != null && director.CandidateBInstance != null,
            "both candidate models spawned", "candidate models missing");
        Check(director.PlayerMaleInstance != null && director.PlayerMaleInstance.GetComponent<CharacterPreviewPose>() != null,
            "male player uses preview pose", "male player missing preview pose");
        Check(director.PlayerFemaleInstance != null && director.PlayerFemaleInstance.GetComponent<CharacterPreviewPose>() != null,
            "female player uses preview pose", "female player missing preview pose");
        Check(director.CandidateAInstance != null && director.CandidateAInstance.GetComponent<CharacterPreviewPose>() != null,
            "candidate A uses straight pose", "candidate A missing straight pose");
        Check(director.CandidateBInstance != null && director.CandidateBInstance.GetComponent<CharacterPreviewPose>() != null,
            "candidate B uses straight pose", "candidate B missing straight pose");
        CheckShouldersSquare(director.PlayerMaleInstance, "male player");
        CheckShouldersSquare(director.PlayerFemaleInstance, "female player");
        CheckShouldersSquare(director.CandidateAInstance, "candidate A");
        CheckShouldersSquare(director.CandidateBInstance, "candidate B");
        CheckPhoto(director.PlayerMalePhoto, "player male");
        CheckPhoto(director.PlayerFemalePhoto, "player female");
        CheckPhoto(director.CandidateAPhoto, "candidate A");
        CheckPhoto(director.CandidateBPhoto, "candidate B");
        CheckGameplayCameraHidesBooth();

        SaveSprite(director.PlayerMalePhoto, "06-test-player-male-passport.png");
        SaveSprite(director.PlayerFemalePhoto, "07-test-player-female-passport.png");
        SaveSprite(director.CandidateAPhoto, "02-candidate-man2-sprite.png");
        SaveSprite(director.CandidateBPhoto, "03-candidate-woman2-sprite.png");
        ShotMainCamera("01-test-scene-models-and-sprites.png");
        ShotMainCameraAt("08-test-scene-players.png", new Vector3(-1.9f, 1.22f, -4.6f), new Vector3(-1.9f, 1.08f, 0f));
        ShotMainCameraAt("09-test-scene-candidates.png", new Vector3(2.9f, 1.22f, -4.6f), new Vector3(2.9f, 1.08f, 0f));
        yield return 0.1f;
    }

    private static IEnumerator PlayerFlow()
    {
        yield return 0.5f;
        var creation = Object.FindAnyObjectByType<CharacterCreationController>();
        Check(creation != null, "character creation present", "CharacterCreationController missing");
        if (creation == null)
            yield break;

        var first = GameObject.Find("FirstNameInput") ?? FindByNameContains("First");
        var last = GameObject.Find("LastNameInput") ?? FindByNameContains("Last");
        SetInput(creation, "firstNameInputField", "IVAN");
        SetInput(creation, "lastNameInputField", "PETROV");
        _ = first;
        _ = last;

        creation.SubmitCharacter();
        yield return 0.8f;

        Check(SceneManager.GetActiveScene().name == "Home",
            "loaded Home after confirm",
            "expected Home, got " + SceneManager.GetActiveScene().name);

        var session = ProfilePhotoSession.Instance;
        Check(session != null, "session survived scene load", "ProfilePhotoSession missing after Home load");
        if (session != null)
        {
            CheckPhoto(session.PlayerPhoto, "player");
            SaveSprite(session.PlayerPhoto, "04-player-capture-sprite.png");
        }

        ShotMainCamera("05-player-capture-after-home-load.png");
        yield return 0.1f;
    }

    private static void SetInput(CharacterCreationController creation, string fieldName, string value)
    {
        var so = new SerializedObject(creation);
        SerializedProperty prop = so.FindProperty(fieldName);
        var field = prop != null ? prop.objectReferenceValue as TMP_InputField : null;
        if (field == null)
        {
            Out("WARN missing input " + fieldName);
            _ok = false;
            return;
        }

        field.text = value;
    }

    private static GameObject FindByNameContains(string fragment)
    {
        var all = Object.FindObjectsByType<Transform>(FindObjectsInactive.Include);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].name.IndexOf(fragment, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return all[i].gameObject;
        }
        return null;
    }

    private static void CheckPhoto(ProfilePhoto photo, string label)
    {
        Check(photo != null && photo.IsValid, label + " photo valid", label + " photo missing");
        if (photo == null || photo.Texture == null)
            return;

        Check(photo.Texture.isReadable, label + " texture readable", label + " texture not readable");
        Check(photo.Texture.width == ProfilePhotoStudio.PhotoWidth && photo.Texture.height == ProfilePhotoStudio.PhotoHeight,
            label + " photo size " + photo.Texture.width + "x" + photo.Texture.height,
            label + " unexpected size");
        Check(HasVisibleSubject(photo.Texture), label + " photo has subject pixels", label + " photo looks empty");
    }

    private static bool HasVisibleSubject(Texture2D texture)
    {
        Color[] pixels = texture.GetPixels();
        int varied = 0;
        Color first = pixels[0];
        for (int i = 0; i < pixels.Length; i += 17)
        {
            Color c = pixels[i];
            if (Mathf.Abs(c.r - first.r) + Mathf.Abs(c.g - first.g) + Mathf.Abs(c.b - first.b) > 0.08f)
                varied++;
        }
        return varied > 20;
    }

    private static void CheckShouldersSquare(GameObject model, string label)
    {
        if (model == null)
        {
            Check(false, label + " shoulders square", label + " missing for shoulder check");
            return;
        }

        Animator animator = model.GetComponentInChildren<Animator>();
        Transform left = animator != null ? animator.GetBoneTransform(HumanBodyBones.LeftUpperArm) : null;
        Transform right = animator != null ? animator.GetBoneTransform(HumanBodyBones.RightUpperArm) : null;
        if (left == null || right == null)
        {
            Check(false, label + " shoulders square", label + " missing shoulder bones");
            return;
        }

        Vector3 line = right.position - left.position;
        line.y = 0f;
        if (line.sqrMagnitude < 0.0001f)
        {
            Check(false, label + " shoulders square", label + " shoulder line too short");
            return;
        }

        line.Normalize();
        float yaw = Mathf.Abs(Vector3.Dot(line, model.transform.forward));
        float heightDelta = Mathf.Abs(left.position.y - right.position.y);
        Out(label + " shoulder yaw " + yaw.ToString("0.000") + " height " + heightDelta.ToString("0.000"));
        Check(yaw < 0.08f && heightDelta < 0.03f,
            label + " shoulders square",
            label + " shoulders still rotated yaw " + yaw.ToString("0.000") + " height " + heightDelta.ToString("0.000"));
    }

    private static void CheckGameplayCameraHidesBooth()
    {
        int layer = LayerMask.NameToLayer(ProfilePhotoStudio.LayerName);
        Check(layer >= 0, "ProfilePhoto layer exists", "ProfilePhoto layer missing");
        Camera cam = Camera.main;
        Check(cam != null, "main camera present", "main camera missing");
        if (cam == null || layer < 0)
            return;

        bool hidden = (cam.cullingMask & (1 << layer)) == 0;
        Check(hidden, "gameplay camera excludes ProfilePhoto layer", "gameplay camera still sees ProfilePhoto layer");
    }

    private static void SaveSprite(ProfilePhoto photo, string fileName)
    {
        if (photo == null || photo.Texture == null)
            return;
        byte[] png = photo.Texture.EncodeToPNG();
        File.WriteAllBytes(Path.Combine(ShotDir, fileName), png);
        File.WriteAllBytes(Path.Combine(ArtifactDir, fileName), png);
        Out("wrote sprite " + fileName);
    }

    private static void ShotMainCameraAt(string fileName, Vector3 position, Vector3 lookAt)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            Out("WARN no camera for " + fileName);
            return;
        }

        Vector3 oldPos = cam.transform.position;
        Quaternion oldRot = cam.transform.rotation;
        cam.transform.position = position;
        cam.transform.LookAt(lookAt);
        ShotMainCamera(fileName);
        cam.transform.position = oldPos;
        cam.transform.rotation = oldRot;
    }

    private static void ShotMainCamera(string fileName)
    {
        Camera cam = Camera.main;
        if (cam == null)
        {
            Out("WARN no camera for " + fileName);
            return;
        }

        const int w = 1600, h = 900;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
        RenderTexture old = cam.targetTexture;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        cam.targetTexture = old;

        byte[] png = tex.EncodeToPNG();
        File.WriteAllBytes(Path.Combine(ShotDir, fileName), png);
        File.WriteAllBytes(Path.Combine(ArtifactDir, fileName), png);
        Object.Destroy(tex);
        rt.Release();
        Object.Destroy(rt);
        Out("wrote " + fileName);
    }

    private static void Out(string line)
    {
        Log.AppendLine(line);
        Debug.Log("[PLAYCHK] " + line);
        File.AppendAllText(LogPath, line + "\n");
    }

    private static void Check(bool condition, string pass, string fail)
    {
        if (condition)
            Out("PASS " + pass);
        else
        {
            Out("FAIL " + fail);
            _ok = false;
        }
    }
}

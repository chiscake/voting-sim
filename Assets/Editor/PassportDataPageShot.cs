using System.Collections;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Play Mode capture of the closed cover and the open data page.
/// Batch (software GL, no -nographics): -executeMethod PassportDataPageShot.Run
/// </summary>
[InitializeOnLoad]
public static class PassportDataPageShot
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string ShotDir = "/cursor/stores/self/media/passport";
    private const string LogPath = "/tmp/passport-datapage-shot.txt";
    private const string ActiveKey = "PassportDataPageShot.Active";
    private const string FemalePrefabPath = "Assets/Prefabs/Characters/PlayerVariant_F_Casual_01.prefab";
    private const string IdleControllerPath = "Assets/Art/Quaternius/Characters/Prefabs/ProfilePhotoIdle.controller";

    private static IEnumerator _flow;
    private static readonly System.Collections.Generic.Stack<IEnumerator> FlowStack = new System.Collections.Generic.Stack<IEnumerator>();
    private static double _waitUntil;
    private static readonly StringBuilder Log = new StringBuilder();
    private static bool _ok = true;
    private static PassportOpenable _passport;
    private static PlayerController _player;
    private static Camera _cam;
    private static float _camFov;

    static PassportDataPageShot()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(ActiveKey, false))
            {
                SessionState.SetBool(ActiveKey, false);
                _flow = Flow();
                FlowStack.Clear();
                FlowStack.Push(_flow);
                _waitUntil = 0;
            }
        };
    }

    public static void Run()
    {
        Directory.CreateDirectory(ShotDir);
        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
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
        Out(_ok ? "SHOT PASS" : "SHOT FAIL");
        File.WriteAllText(LogPath, Log.ToString());
        EditorApplication.isPlaying = false;
        EditorApplication.delayCall += () => EditorApplication.Exit(_ok ? 0 : 6);
    }

    private static IEnumerator Flow()
    {
        yield return 1.0f;
        _passport = Object.FindAnyObjectByType<PassportOpenable>();
        _player = Object.FindAnyObjectByType<PlayerController>();
        Check(_passport != null && _player != null, "found passport + player", "missing passport/player");
        if (_passport == null || _player == null)
            yield break;

        Transform coverFront = FindDeep(_passport.transform, "CoverFront");
        Transform pageRightCheck = FindDeep(_passport.transform, "PageRight");
        Transform pageLeftCheck = FindDeep(_passport.transform, "PageLeft");
        Check(coverFront != null && pageRightCheck != null && pageLeftCheck != null,
            "passport meshes present",
            "passport FBX children missing (CoverFront/PageRight/PageLeft)");
        if (coverFront == null || pageRightCheck == null || pageLeftCheck == null)
            yield break;

        Application.runInBackground = true;
        _cam = _player.GetComponentInChildren<Camera>();
        _camFov = _cam.fieldOfView;
        EnsureShotLight();

        SeedSession();
        var page = _passport.GetComponent<PassportDataPage>();
        Check(page != null, "PassportDataPage present", "PassportDataPage missing");
        if (page != null)
            page.Refresh();

        PlayerData data = PlayerData.Instance;
        Check(data != null && !string.IsNullOrEmpty(data.passportNumber), "session passport generated", "passport data missing");
        if (data != null)
        {
            string first = data.passportNumber + "|" + data.dateOfBirth + "|" + data.idNumber
                + "|" + data.placeOfBirth + "|" + data.issueDate + "|" + data.expiryDate + "|" + data.sex;
            data.GeneratePassportDataIfNeeded();
            string second = data.passportNumber + "|" + data.dateOfBirth + "|" + data.idNumber
                + "|" + data.placeOfBirth + "|" + data.issueDate + "|" + data.expiryDate + "|" + data.sex;
            Check(first == second, "generated fields stay fixed", "generated fields changed on second open");
            string sex = (data.sex ?? string.Empty).Trim().ToUpperInvariant();
            Check(sex == "M" || sex == "F", "sex is M or F", "sex value " + data.sex);
            Check(!string.IsNullOrEmpty(data.placeOfBirth) && data.placeOfBirth != "M" && data.placeOfBirth != "F",
                "place of birth is the generated place",
                "place of birth " + data.placeOfBirth);
            bool issueOk = System.DateTime.TryParseExact(data.issueDate, "dd.MM.yyyy",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var issue);
            bool expiryOk = System.DateTime.TryParseExact(data.expiryDate, "dd.MM.yyyy",
                System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var expiry);
            Check(issueOk && issue.Date <= System.DateTime.Today, "issue date is on or before today",
                "issue date " + data.issueDate);
            Check(expiryOk && issueOk && expiry.Date > issue.Date, "expiry is after issue",
                "expiry " + data.expiryDate + " issue " + data.issueDate);
            Check(expiryOk && expiry.Date > System.DateTime.Today, "expiry is after today",
                "expiry date " + data.expiryDate);
            string mrz = data.BuildMrz();
            string[] lines = mrz.Split('\n');
            Check(lines.Length == 2 && lines[0].Length == 44 && lines[1].Length == 44, "MRZ is 2x44", "MRZ shape " + mrz);
            Out("player " + data.lastName + " " + data.firstName + " " + data.sex);
            Out("passport " + data.passportNumber + " id " + data.idNumber + " dob " + data.dateOfBirth);
            Out("place " + data.placeOfBirth + " issue " + data.issueDate + " expiry " + data.expiryDate);
            Out("mrz\n" + mrz);
        }

        _passport.SetOpen(false, instant: true);
        yield return 0.4f;
        Bounds closed = RendererBounds();
        Transform p = _passport.transform;
        Vector3 side = p.TransformDirection(Vector3.forward);

        _cam.fieldOfView = 22f;
        Aim(closed.center + side * 0.24f + Vector3.up * 0.22f, closed.center);
        Shot("passport-cover.png");

        _cam.fieldOfView = 22f;
        Aim(closed.center + Vector3.up * 0.26f + side * 0.05f, closed.center);
        Shot("passport-cover-top.png");

        _passport.SetOpen(true, instant: true);
        yield return 0.5f;
        if (page != null)
            page.Refresh();
        yield return 0.2f;
        CheckDisplayedFields(data);

        Transform pageRight = FindDeep(_passport.transform, "PageRight");
        Transform pageLeft = FindDeep(_passport.transform, "PageLeft");
        Bounds open = RendererBounds();
        Vector3 dataCenter = pageRight != null ? pageRight.GetComponent<Renderer>().bounds.center : open.center;
        Vector3 spreadCenter = open.center;

        // Open and not rotated: pages left and right, text reading left to right.
        Vector3 pageUp = -p.TransformDirection(Vector3.forward);
        LookDown(spreadCenter, pageUp, 0.40f, 32f);
        if (page != null)
            page.OrientForView(_cam);
        Shot("passport-open-spread.png");

        // Open and turned 90 degrees. The camera stays fixed, so one page is
        // above the other. Drawn text turns with the reading view and stays upright.
        Quaternion openRotation = p.rotation;
        Vector3 heldUp = -p.TransformDirection(Vector3.forward);
        p.rotation = openRotation * Quaternion.Euler(0f, 90f, 0f);
        Physics.SyncTransforms();
        Bounds turned = RendererBounds();
        LookDown(turned.center, heldUp, 0.36f, 30f);
        if (page != null)
            page.OrientForView(_cam);
        Shot("passport-open-turned.png");

        Transform turnedRight = FindDeep(_passport.transform, "PageRight");
        Vector3 turnedData = turnedRight != null ? turnedRight.GetComponent<Renderer>().bounds.center : turned.center;
        LookDown(turnedData, -p.TransformDirection(Vector3.forward), 0.28f, 28f);
        Shot("passport-data-page.png");

        Check(pageLeft != null, "left page present for shot", "PageLeft missing for left-page shot");
        if (pageLeft != null)
        {
            Vector3 leftCenter = pageLeft.GetComponent<Renderer>().bounds.center;
            LookDown(leftCenter, -p.TransformDirection(Vector3.forward), 0.28f, 28f);
            Shot("passport-left-page.png");
        }

        p.rotation = openRotation;
        Physics.SyncTransforms();
        _cam.fieldOfView = _camFov;
        _passport.SetOpen(false, instant: true);
    }

    private static void EnsureShotLight()
    {
        if (GameObject.Find("PassportShotLight") != null)
            return;
        var go = new GameObject("PassportShotLight");
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.4f;
        light.color = Color.white;
        go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.58f);
    }

    private static void SeedSession()
    {
        PlayerData data = PlayerData.EnsureExists();
        data.SetCharacterData("Alena", "Kazlouskaya", "F", 0, null);

        ProfilePhotoSession session = ProfilePhotoSession.Ensure();
        var idle = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(IdleControllerPath);
        if (idle != null)
            session.SetIdleController(idle);

        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FemalePrefabPath);
        Check(prefab != null, "female prefab loaded", "missing " + FemalePrefabPath);
        if (prefab != null)
            session.CapturePlayer(prefab);

        Sprite captured = session.PlayerSprite;
        Check(captured != null && captured.texture != null && captured.texture.height > captured.texture.width,
            "passport crop sprite " + (captured != null && captured.texture != null
                ? captured.texture.width + "x" + captured.texture.height
                : "missing"),
            "ProfilePhotoSession.PlayerSprite is not the passport crop");
    }

    private static void LookDown(Vector3 target, Vector3 pageUp, float height, float fov)
    {
        _cam.fieldOfView = fov;
        Vector3 eye = target + Vector3.up * height;
        _cam.transform.position = eye;
        Vector3 up = pageUp.sqrMagnitude > 1e-6f ? pageUp : Vector3.forward;
        _cam.transform.rotation = Quaternion.LookRotation((target - eye).normalized, up);
        Physics.SyncTransforms();
    }

    private static void Aim(Vector3 eye, Vector3 target)
    {
        var cc = _player.GetComponent<CharacterController>();
        cc.enabled = false;
        Vector3 flat = target - eye;
        flat.y = 0f;
        _player.transform.rotation = Quaternion.LookRotation(flat.sqrMagnitude > 1e-6f ? flat : Vector3.forward, Vector3.up);
        _player.transform.position += eye - _cam.transform.position;
        float pitch = Mathf.Atan2(eye.y - target.y, flat.magnitude) * Mathf.Rad2Deg;
        var lookField = typeof(PlayerController).GetField("lookHandler", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        var look = lookField.GetValue(_player);
        look.GetType().GetField("verticalRotation", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(look, pitch);
        _cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        cc.enabled = true;
        Physics.SyncTransforms();
    }

    private static void Shot(string name)
    {
        const int w = 2400, h = 1500;
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        var old = _cam.targetTexture;
        _cam.targetTexture = rt;
        _cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        RenderTexture.active = null;
        _cam.targetTexture = old;
        string path = Path.Combine(ShotDir, name);
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.Destroy(tex);
        Object.Destroy(rt);
        Out("wrote " + path);
    }

    private static Bounds RendererBounds()
    {
        Bounds b = default;
        bool first = true;
        foreach (var r in _passport.GetComponentsInChildren<Renderer>())
        {
            if (r.GetComponent<CanvasRenderer>() != null)
                continue;
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }

        return b;
    }

    private static void CheckDisplayedFields(PlayerData data)
    {
        if (data == null || _passport == null)
        {
            Check(false, "displayed fields", "cannot read displayed passport fields");
            return;
        }

        string sex = FieldText("SexVal");
        string pob = FieldText("PobVal");
        string issue = FieldText("IssueVal");
        string expiry = FieldText("ExpVal");
        Out("shown sex=" + sex + " pob=" + pob + " issue=" + issue + " expiry=" + expiry);
        Check(sex == data.sex, "sex value sits in the sex slot", "sex slot shows " + sex);
        Check(pob == data.placeOfBirth, "place of birth sits in its own slot", "place slot shows " + pob);
        Check(issue == data.issueDate, "issue date sits in the issue slot", "issue slot shows " + issue);
        Check(expiry == data.expiryDate, "expiry date sits in the expiry slot", "expiry slot shows " + expiry);
    }

    private static string FieldText(string objectName)
    {
        Transform found = FindDeep(_passport.transform, objectName);
        TextMeshProUGUI label = found != null ? found.GetComponent<TextMeshProUGUI>() : null;
        return label != null ? label.text : string.Empty;
    }

    private static Transform FindDeep(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            var f = FindDeep(parent.GetChild(i), name);
            if (f != null)
                return f;
        }

        return null;
    }

    private static void Out(string line)
    {
        Log.AppendLine(line);
        Debug.Log("[SHOT] " + line);
    }

    private static void Check(bool condition, string pass, string fail)
    {
        if (condition) Out("ok   " + pass);
        else
        {
            _ok = false;
            Out("FAIL " + fail);
        }
    }
}

using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// Rebuilds MainMenu.unity as the greybox "passport desk" office. Every future art object is a
/// <c>Slot_*</c> root with a <c>Placeholder_Mesh</c> child: delete the child and drop the art prefab in.
/// Menu: Voting Sim → Build Main Menu Scene
/// </summary>
public static class MainMenuSceneBuilder
{
    const string ScenePath = "Assets/Scenes/MainMenu.unity";
    const string DataDir = "Assets/Data/MainMenu";
    const string MaterialDir = "Assets/Materials/MainMenu";
    const string SharedPrefabs = "Assets/Art/Shared/Prefabs/";
    const float DeskTop = 0.75f;
    const float SheetY = DeskTop + 0.0006f;
    // One canvas unit on paper: an A4 sheet is 1000 units wide.
    const float PaperUnit = 0.00021f;

    static VsUiTheme _theme;
    static Camera _camera;

    [MenuItem("Voting Sim/Build Main Menu Scene")]
    static void BuildFromMenu()
    {
        if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            Build();
    }

    public static void Build()
    {
        PhoneSettingsPageBuilder.Build();
        _theme = AssetDatabase.LoadAssetAtPath<VsUiTheme>("Assets/UI/Theme/VsUiThemeLight.asset");

        EnsureFolder(DataDir);
        EnsureFolder(MaterialDir);
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        Transform environment = Group("Environment");
        Transform props = Group("Props_Placeholders");
        Transform desk = Group("Desk_Interactive");
        Transform photo = Group("PhotoCorner");
        Transform cameraRig = Group("CameraRig");
        Transform menu = Group("MenuSystem");
        Transform lighting = Group("Lighting");

        BuildCamera(cameraRig);
        BuildRoom(environment);
        TMP_Text posterTitle = BuildProps(props);
        BuildDeskProps(desk);
        TMP_Text stampTitle;
        MenuPaperSheet mainSheet = BuildMainSheet(desk, out stampTitle);
        CreditsRefs creditsRefs;
        MenuPaperSheet credits = BuildCreditsSheet(desk, out creditsRefs);
        MenuPaperSheet exitSlip = BuildExitSlip(desk);
        BuildLighting(lighting);

        var audio = menu.gameObject.AddComponent<MenuAudioController>();
        MainMenuUiBuild.Assign(audio, "slots", LoadOrCreate<MenuAudioSlots>(DataDir + "/MenuAudioSlots.asset"));

        var creation = menu.gameObject.AddComponent<PassportDeskCharacterCreation>();
        BuildPhotoCorner(photo, creation, audio);

        var binder = menu.gameObject.AddComponent<MenuConfigBinder>();
        MainMenuUiBuild.Assign(binder, "config", LoadOrCreate<MenuConfig>(DataDir + "/MenuConfig.asset"));
        MainMenuUiBuild.AssignArray(binder, "titles", stampTitle, posterTitle);
        creditsRefs.AssignTo(binder);
        binder.Apply();

        MenuCameraRig rig = BuildAnchors(cameraRig);

        var paper = menu.gameObject.AddComponent<MenuPaperController>();
        MainMenuUiBuild.Assign(paper, "menuCamera", _camera);
        MainMenuUiBuild.Assign(paper, "menuAudio", audio);

        PhoneUIController phone = BuildPhone(desk);

        var flow = menu.gameObject.AddComponent<MenuFlowController>();
        MainMenuUiBuild.Assign(flow, "inputActions", AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/InputActions.inputactions"));
        MainMenuUiBuild.Assign(flow, "cameraRig", rig);
        MainMenuUiBuild.Assign(flow, "paper", paper);
        MainMenuUiBuild.Assign(flow, "menuAudio", audio);
        MainMenuUiBuild.Assign(flow, "creation", creation);
        MainMenuUiBuild.Assign(flow, "mainSheet", mainSheet);
        MainMenuUiBuild.Assign(flow, "creditsSheet", credits);
        MainMenuUiBuild.Assign(flow, "exitSlip", exitSlip);
        MainMenuUiBuild.Assign(flow, "phone", phone);
        MainMenuUiBuild.Assign(flow, "phoneSettings", phone.GetComponentInChildren<PhoneSettingsPageUI>(true));

        var settingsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/SettingsManager.prefab");
        MainMenuUiBuild.Assign(flow, "settingsManagerPrefab", settingsPrefab.GetComponent<SettingsManager>());
        PrefabUtility.InstantiatePrefab(settingsPrefab);

        new GameObject("PlayerData").AddComponent<PlayerData>();
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

        EditorSceneManager.SaveScene(scene, ScenePath);
        AssetDatabase.SaveAssets();
        Debug.Log("MainMenuSceneBuilder: built " + ScenePath);
    }

    // ---------------------------------------------------------------- room and props

    static void BuildCamera(Transform parent)
    {
        var go = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UniversalAdditionalCameraData));
        go.tag = "MainCamera";
        go.transform.SetParent(parent, false);
        _camera = go.GetComponent<Camera>();
        _camera.clearFlags = CameraClearFlags.SolidColor;
        _camera.backgroundColor = new Color(0.06f, 0.05f, 0.05f, 1f);
        _camera.nearClipPlane = 0.05f;
        _camera.farClipPlane = 30f;
        _camera.cullingMask &= ~LayerMask.GetMask("PhoneUI", "ProfilePhoto");
    }

    static void BuildRoom(Transform parent)
    {
        Material wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Shared/Materials/M_WhitePlaster.mat");
        if (wall == null)
            wall = Mat("Wall", new Color(0.83f, 0.8f, 0.72f));
        Material floor = Mat("Floor", new Color(0.36f, 0.24f, 0.15f));
        const float w = 4.5f, d = 4f, h = 2.8f, t = 0.1f;

        Box(parent, "Floor", new Vector3(0f, -t * 0.5f, 0f), new Vector3(w, t, d), floor);
        Box(parent, "Ceiling", new Vector3(0f, h + t * 0.5f, 0f), new Vector3(w, t, d), wall);
        Box(parent, "Wall_North", new Vector3(0f, h * 0.5f, d * 0.5f + t * 0.5f), new Vector3(w, h, t), wall);
        Box(parent, "Wall_South", new Vector3(0f, h * 0.5f, -d * 0.5f - t * 0.5f), new Vector3(w, h, t), wall);
        Box(parent, "Wall_East", new Vector3(w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), wall);

        // West wall around the 1.5 x 1.4 window opening.
        float west = -w * 0.5f - t * 0.5f;
        Box(parent, "Wall_West_Below", new Vector3(west, 0.425f, 0f), new Vector3(t, 0.85f, d), wall);
        Box(parent, "Wall_West_Above", new Vector3(west, 2.525f, 0f), new Vector3(t, 0.55f, d), wall);
        Box(parent, "Wall_West_Left", new Vector3(west, 1.55f, -1.075f), new Vector3(t, 1.4f, 1.85f), wall);
        Box(parent, "Wall_West_Right", new Vector3(west, 1.55f, 1.675f), new Vector3(t, 1.4f, 0.65f), wall);

        var whiteout = AssetDatabase.LoadAssetAtPath<GameObject>(SharedPrefabs + "WindowWhiteout.prefab");
        var outside = (GameObject)PrefabUtility.InstantiatePrefab(whiteout, parent);
        outside.transform.position = new Vector3(-w * 0.5f - 0.2f, 1.55f, 0.6f);
        outside.transform.rotation = Quaternion.Euler(0f, -90f, 0f) * outside.transform.rotation;
        outside.transform.localScale = Vector3.one * 0.2f;
    }

    static TMP_Text BuildProps(Transform parent)
    {
        Material wood = Mat("Wood", new Color(0.52f, 0.34f, 0.18f));
        Material dark = Mat("Dark", new Color(0.12f, 0.12f, 0.13f));
        Material fabric = Mat("Fabric", new Color(0.23f, 0.3f, 0.4f));
        Material poster = Mat("Poster", new Color(0.93f, 0.9f, 0.82f));

        Transform mesh = Slot(parent, "Slot_Desk", new Vector3(-0.7f, 0f, 0.4f), 0f, out _);
        Box(mesh, "Top", new Vector3(0f, DeskTop - 0.025f, 0f), new Vector3(1.4f, 0.05f, 0.7f), wood);
        foreach (float x in new[] { -0.65f, 0.65f })
        foreach (float z in new[] { -0.3f, 0.3f })
            Box(mesh, "Leg", new Vector3(x, 0.35f, z), new Vector3(0.06f, 0.7f, 0.06f), wood);
        Fit(mesh);

        Chair(parent, "Slot_Chair_Clerk", new Vector3(-0.7f, 0f, 1.15f), 180f, fabric, dark);
        Chair(parent, "Slot_Chair_Visitor", new Vector3(-1.65f, 0f, -0.45f), 60f, fabric, dark);

        mesh = Slot(parent, "Slot_Cabinet", new Vector3(-1.75f, 0f, 1.77f), 0f, out _);
        Box(mesh, "Body", new Vector3(0f, 1f, 0f), new Vector3(0.9f, 2f, 0.45f), wood);
        Box(mesh, "DoorGap", new Vector3(0f, 1f, -0.228f), new Vector3(0.01f, 1.9f, 0.005f), dark);
        Fit(mesh);

        mesh = Slot(parent, "Slot_Door", new Vector3(-1.3f, 0f, -1.95f), 0f, out _);
        Box(mesh, "Leaf", new Vector3(0f, 1.05f, 0f), new Vector3(0.9f, 2.1f, 0.1f), wood);
        Box(mesh, "Handle", new Vector3(0.33f, 1f, 0.065f), new Vector3(0.1f, 0.03f, 0.03f), dark);
        Fit(mesh);

        mesh = Slot(parent, "Slot_Window", new Vector3(-2.3f, 0.85f, 0.6f), 90f, out _);
        Box(mesh, "Sill", new Vector3(0f, 0f, 0f), new Vector3(1.55f, 0.05f, 0.18f), poster);
        Box(mesh, "Lintel", new Vector3(0f, 1.4f, 0f), new Vector3(1.5f, 0.05f, 0.12f), poster);
        foreach (float x in new[] { -0.725f, 0f, 0.725f })
            Box(mesh, "Mullion", new Vector3(x, 0.7f, 0f), new Vector3(0.05f, 1.4f, 0.08f), poster);
        Fit(mesh);

        mesh = Slot(parent, "Slot_Poster", new Vector3(-0.7f, 1.7f, 1.99f), 0f, out Transform posterSlot);
        Box(mesh, "Sheet", Vector3.zero, new Vector3(0.7f, 1f, 0.02f), poster);
        Fit(mesh);

        var titleGo = new GameObject("PosterTitle", typeof(TextMeshPro));
        titleGo.transform.SetParent(posterSlot, false);
        titleGo.transform.localPosition = new Vector3(0f, 0.2f, -0.012f);
        var title = titleGo.GetComponent<TextMeshPro>();
        title.rectTransform.sizeDelta = new Vector2(0.62f, 0.5f);
        title.font = _theme.fontH1;
        title.fontSize = 1f;
        title.alignment = TextAlignmentOptions.Center;
        title.color = MainMenuUiBuild.StampBlue;
        return title;
    }

    static void Chair(Transform parent, string name, Vector3 position, float yaw, Material seat, Material frame)
    {
        Transform mesh = Slot(parent, name, position, yaw, out _);
        Box(mesh, "Seat", new Vector3(0f, 0.45f, 0f), new Vector3(0.5f, 0.06f, 0.5f), seat);
        Box(mesh, "Back", new Vector3(0f, 0.69f, -0.22f), new Vector3(0.5f, 0.42f, 0.06f), seat);
        foreach (float x in new[] { -0.21f, 0.21f })
        foreach (float z in new[] { -0.21f, 0.21f })
            Box(mesh, "Leg", new Vector3(x, 0.21f, z), new Vector3(0.04f, 0.42f, 0.04f), frame);
        Fit(mesh);
    }

    static void BuildDeskProps(Transform parent)
    {
        Place(parent, "PaperA4Stack", new Vector3(-1.27f, DeskTop + 0.0005f, 0.6f), Quaternion.Euler(0f, 8f, 0f));
        Place(parent, "PenStand", new Vector3(-0.1f, DeskTop, 0.66f), Quaternion.identity);
        Place(parent, "BallpointPen", new Vector3(-0.1f, DeskTop + 0.006f, 0.66f), Quaternion.Euler(8f, 0f, 6f));
        Place(parent, "BallpointPen", new Vector3(-0.53f, DeskTop + 0.006f, 0.2f), Quaternion.Euler(90f, -6f, 0f));
    }

    static GameObject Place(Transform parent, string prefabName, Vector3 position, Quaternion rotation)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(SharedPrefabs + prefabName + ".prefab");
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        instance.transform.SetPositionAndRotation(position, rotation);
        return instance;
    }

    // ---------------------------------------------------------------- paper sheets

    static RectTransform Sheet(Transform parent, string name, Vector3 position, float yaw, Vector2 units, out MenuPaperSheet sheet)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        root.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        sheet = root.AddComponent<MenuPaperSheet>();

        GameObject paper = Place(root.transform, "PaperA4Sheet", position, root.transform.rotation);
        paper.transform.localScale = new Vector3(units.x * PaperUnit / 0.21f, 1f, units.y * PaperUnit / 0.297f);

        var go = new GameObject("PrintCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(root.transform, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = _camera;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = units;
        rect.localPosition = new Vector3(0f, 0.0009f, 0f);
        // Read from above: canvas +Z points into the paper, +Y to the far edge of the sheet.
        rect.localRotation = Quaternion.Euler(90f, 0f, 0f);
        rect.localScale = Vector3.one * PaperUnit;
        return rect;
    }

    static MenuPaperRow Row(RectTransform canvas, string name, string caption, MenuRowAction action,
        Vector2 position, Vector2 size, float fontSize)
    {
        RectTransform row = MainMenuUiBuild.Rect(name, canvas, position, size);
        var collider = row.gameObject.AddComponent<BoxCollider>();
        collider.size = new Vector3(size.x, size.y, 8f);

        Image highlight = MainMenuUiBuild.Image("Highlight", row, Vector2.zero, size, new Color(0f, 0f, 0f, 0.09f), true);

        float box = size.y * 0.62f;
        float boxX = size.x * 0.5f - box * 0.5f - 20f;
        MainMenuUiBuild.Text("Label", row, caption, _theme.fontH1, fontSize,
            new Vector2(-box * 0.5f, 0f), new Vector2(size.x - box - 80f, size.y),
            MainMenuUiBuild.Ink, TextAlignmentOptions.Left);
        RectTransform checkbox = MainMenuUiBuild.CheckboxFrame(row, new Vector2(boxX, 0f), box, 4f);
        RoundedCheckGraphic check = AddCheck(checkbox, new Vector2(-box * 0.3f, box * 0.06f),
            new Vector2(-box * 0.07f, -box * 0.27f), new Vector2(box * 0.38f, box * 0.4f), box * 0.11f,
            MainMenuUiBuild.PenBlue, true);

        var component = row.gameObject.AddComponent<MenuPaperRow>();
        var serialized = new SerializedObject(component);
        MainMenuUiBuild.Find(serialized, "action").enumValueIndex = (int)action;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        MainMenuUiBuild.Assign(component, "highlight", highlight);
        MainMenuUiBuild.Assign(component, "check", check);
        return component;
    }

    static MenuPaperSheet BuildMainSheet(Transform parent, out TMP_Text title)
    {
        RectTransform canvas = Sheet(parent, "MainSheet", new Vector3(-0.7f, SheetY, 0.31f), 0f,
            new Vector2(1000f, 1414f), out MenuPaperSheet sheet);

        // Blue "rubber stamp" with the game title.
        RectTransform stamp = MainMenuUiBuild.Rect("Stamp", canvas, new Vector2(0f, 500f), new Vector2(860f, 210f));
        stamp.localRotation = Quaternion.Euler(0f, 0f, 3f);
        foreach (float y in new[] { -102f, 102f })
            MainMenuUiBuild.Image("Rule", stamp, new Vector2(0f, y), new Vector2(860f, 8f), MainMenuUiBuild.StampBlue, true);
        foreach (float x in new[] { -426f, 426f })
            MainMenuUiBuild.Image("Side", stamp, new Vector2(x, 0f), new Vector2(8f, 210f), MainMenuUiBuild.StampBlue, true);
        // Centred on the visible glyphs inside the stamp frame after the office caption was removed.
        title = MainMenuUiBuild.Text("Title", stamp, "", _theme.fontDisplay, 72f, new Vector2(0f, 4.54f),
            new Vector2(820f, 110f), MainMenuUiBuild.StampBlue);

        var size = new Vector2(860f, 150f);
        MainMenuUiBuild.AssignArray(sheet, "rows",
            Row(canvas, "Row_Play", "ИГРАТЬ", MenuRowAction.Play, new Vector2(0f, 230f), size, 80f),
            Row(canvas, "Row_Settings", "НАСТРОЙКИ", MenuRowAction.Settings, new Vector2(0f, 50f), size, 80f),
            Row(canvas, "Row_Credits", "АВТОРЫ", MenuRowAction.Credits, new Vector2(0f, -130f), size, 80f),
            Row(canvas, "Row_Exit", "ВЫХОД", MenuRowAction.Exit, new Vector2(0f, -310f), size, 80f));

        MainMenuUiBuild.Text("Footer", canvas, "Отметьте один пункт", _theme.fontBody, 32f,
            new Vector2(0f, -620f), new Vector2(860f, 60f), MainMenuUiBuild.FadedInk);
        return sheet;
    }

    const string LogoPath = "Assets/Art/UI/MainMenu/T_BarsuLogo.png";
    const string GitHubIconPath = "Assets/Art/UI/MainMenu/T_GitHubMark.png";
    const string ExternalLinkIconPath = "Assets/Art/UI/MainMenu/T_ExternalLink.png";
    const int CreditRowSlots = 4;
    const int AttributionSlots = 3;
    static readonly Color RowHighlight = new Color(0f, 0f, 0f, 0.09f);

    /// <summary>Objects of the credits protocol that <see cref="MenuConfigBinder"/> fills from <see cref="MenuConfig"/>.</summary>
    sealed class CreditsRefs
    {
        public readonly System.Collections.Generic.List<GameObject> rows = new System.Collections.Generic.List<GameObject>();
        public readonly System.Collections.Generic.List<TMP_Text> roles = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<TMP_Text> names = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<MenuPaperLink> links = new System.Collections.Generic.List<MenuPaperLink>();
        public readonly System.Collections.Generic.List<GameObject> entries = new System.Collections.Generic.List<GameObject>();
        public readonly System.Collections.Generic.List<TMP_Text> prefixes = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<TMP_Text> linkTexts = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<TMP_Text> suffixes = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<TMP_Text> details = new System.Collections.Generic.List<TMP_Text>();
        public readonly System.Collections.Generic.List<MenuPaperLink> attributionLinks = new System.Collections.Generic.List<MenuPaperLink>();

        public void AssignTo(MenuConfigBinder binder)
        {
            MainMenuUiBuild.AssignArray(binder, "creditRows", rows.ToArray());
            MainMenuUiBuild.AssignArray(binder, "creditRoles", roles.ToArray());
            MainMenuUiBuild.AssignArray(binder, "creditNames", names.ToArray());
            MainMenuUiBuild.AssignArray(binder, "creditLinks", links.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionEntries", entries.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionPrefixes", prefixes.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionLinkTexts", linkTexts.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionSuffixes", suffixes.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionDetails", details.ToArray());
            MainMenuUiBuild.AssignArray(binder, "attributionLinks", attributionLinks.ToArray());
        }
    }

    static RoundedCheckGraphic AddCheck(RectTransform parent, Vector2 start, Vector2 corner, Vector2 end,
        float thickness, Color color, bool lit)
    {
        RectTransform rect = MainMenuUiBuild.Rect("Check", parent, Vector2.zero, parent.sizeDelta);
        var check = rect.gameObject.AddComponent<RoundedCheckGraphic>();
        check.color = color;
        check.raycastTarget = false;
        check.Configure(start, corner, end, thickness, lit);
        return check;
    }

    static Sprite UiSprite(string path)
    {
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
        if (sprite == null)
            Debug.LogError("MainMenuSceneBuilder: sprite not found at " + path);
        return sprite;
    }

    static Image SpriteImage(string name, Transform parent, Vector2 position, Vector2 size, Sprite sprite, Color color)
    {
        Image image = MainMenuUiBuild.Image(name, parent, position, size, color, true);
        image.sprite = sprite;
        image.preserveAspect = true;
        return image;
    }

    static MenuPaperLink LinkArea(string name, Transform parent, Vector2 position, Vector2 size, string url)
    {
        RectTransform rect = MainMenuUiBuild.Rect(name, parent, position, size);
        Image highlight = MainMenuUiBuild.Image("Highlight", rect, Vector2.zero, size, RowHighlight, true);
        var collider = rect.gameObject.AddComponent<BoxCollider>();
        collider.size = new Vector3(size.x, size.y, 8f);
        var link = rect.gameObject.AddComponent<MenuPaperLink>();
        MainMenuUiBuild.Assign(link, "highlight", highlight);
        link.SetUrl(url);
        highlight.canvasRenderer.SetAlpha(0f);
        return link;
    }

    static MenuPaperSheet BuildCreditsSheet(Transform parent, out CreditsRefs refs)
    {
        refs = new CreditsRefs();
        RectTransform canvas = Sheet(parent, "CreditsSheet", new Vector3(-1.07f, SheetY, 0.35f), -4f,
            new Vector2(1000f, 1414f), out MenuPaperSheet sheet);

        SpriteImage("Logo", canvas, new Vector2(0f, 612f), new Vector2(440f, 117f), UiSprite(LogoPath), MainMenuUiBuild.Ink);
        MainMenuUiBuild.Text("Title", canvas, "ПРОТОКОЛ", _theme.fontDisplay, 84f, new Vector2(0f, 482f),
            new Vector2(900f, 110f), MainMenuUiBuild.Ink);
        MainMenuUiBuild.Text("Subtitle", canvas, "состав избирательной комиссии", _theme.fontBody, 40f,
            new Vector2(0f, 386f), new Vector2(900f, 60f), MainMenuUiBuild.Ink);

        const float headerY = 318f;
        MainMenuUiBuild.Text("RolesHeader", canvas, "Должность", _theme.fontH2, 32f, new Vector2(-265f, headerY),
            new Vector2(390f, 50f), MainMenuUiBuild.FadedInk, TextAlignmentOptions.Left);
        MainMenuUiBuild.Text("NamesHeader", canvas, "Фамилия, имя", _theme.fontH2, 32f, new Vector2(90f, headerY),
            new Vector2(300f, 50f), MainMenuUiBuild.FadedInk, TextAlignmentOptions.Left);
        // The last column holds link icons; its header cell stays empty.
        MainMenuUiBuild.Text("SignaturesHeader", canvas, "", _theme.fontH2, 32f, new Vector2(360f, headerY),
            new Vector2(200f, 50f), MainMenuUiBuild.FadedInk, TextAlignmentOptions.Left);
        MainMenuUiBuild.Image("HeaderRule", canvas, new Vector2(0f, headerY - 35f), new Vector2(920f, 3f),
            MainMenuUiBuild.Ink, true);

        Sprite github = UiSprite(GitHubIconPath);
        RectTransform rowsRoot = MainMenuUiBuild.Rect("CreditRows", canvas, Vector2.zero, Vector2.zero);
        for (int i = 0; i < CreditRowSlots; i++)
        {
            float y = 232f - i * 74f;
            RectTransform row = MainMenuUiBuild.Rect("CreditRow_" + (i + 1), rowsRoot, new Vector2(0f, y), new Vector2(920f, 70f));
            refs.rows.Add(row.gameObject);
            refs.roles.Add(MainMenuUiBuild.Text("Role", row, "", _theme.fontBody, 30f, new Vector2(-265f, 0f),
                new Vector2(390f, 60f), MainMenuUiBuild.Ink, TextAlignmentOptions.Left));
            refs.names.Add(MainMenuUiBuild.Text("Name", row, "", _theme.fontBody, 30f, new Vector2(90f, 0f),
                new Vector2(300f, 60f), MainMenuUiBuild.Ink, TextAlignmentOptions.Left));
            MenuPaperLink link = LinkArea("GitHubLink", row, new Vector2(360f, 0f), new Vector2(64f, 64f), "");
            SpriteImage("Icon", link.transform, Vector2.zero, new Vector2(44f, 44f), github, MainMenuUiBuild.Ink);
            refs.links.Add(link);
        }

        RectTransform attributionRoot = MainMenuUiBuild.Rect("Attributions", canvas, Vector2.zero, Vector2.zero);
        for (int i = 0; i < AttributionSlots; i++)
        {
            float y = -110f - i * 92f;
            RectTransform entry = MainMenuUiBuild.Rect("Attribution_" + (i + 1), attributionRoot, new Vector2(0f, y),
                new Vector2(920f, 86f));
            refs.entries.Add(entry.gameObject);
            refs.prefixes.Add(LeftText("Prefix", entry, 16f, 32f, MainMenuUiBuild.Ink));
            MenuPaperLink link = LinkArea("Link", entry, new Vector2(0f, 16f), new Vector2(160f, 46f), "");
            refs.attributionLinks.Add(link);
            SpriteImage("ExternalIcon", link.transform, Vector2.zero, new Vector2(24f, 24f), UiSprite(ExternalLinkIconPath), MainMenuUiBuild.Ink);
            refs.linkTexts.Add(LeftText("LinkText", entry, 16f, 32f, MainMenuUiBuild.Ink));
            refs.suffixes.Add(LeftText("Suffix", entry, 16f, 32f, MainMenuUiBuild.Ink));
            refs.details.Add(MainMenuUiBuild.Text("Details", entry, "", _theme.fontBody, 24f, new Vector2(0f, -30f),
                new Vector2(900f, 34f), MainMenuUiBuild.FadedInk));
        }

        MainMenuUiBuild.AssignArray(sheet, "rows",
            Row(canvas, "Row_Back", "НАЗАД", MenuRowAction.Back, new Vector2(0f, -560f), new Vector2(620f, 120f), 60f));
        return sheet;
    }

    static TextMeshProUGUI LeftText(string name, Transform parent, float y, float fontSize, Color color)
    {
        TextMeshProUGUI text = MainMenuUiBuild.Text(name, parent, "", _theme.fontBody, fontSize, new Vector2(0f, y),
            new Vector2(300f, 46f), color, TextAlignmentOptions.Left);
        text.rectTransform.pivot = new Vector2(0f, 0.5f);
        return text;
    }


    static MenuPaperSheet BuildExitSlip(Transform parent)
    {
        RectTransform canvas = Sheet(parent, "ExitSlip", new Vector3(-0.35f, SheetY, 0.21f), 5f,
            new Vector2(667f, 476f), out MenuPaperSheet sheet);

        MainMenuUiBuild.Text("TearLine", canvas, "- - - - - - - - - - - - - - - - - - - - - - - -", _theme.fontBody, 30f,
            new Vector2(0f, 205f), new Vector2(640f, 40f), MainMenuUiBuild.FadedInk);
        MainMenuUiBuild.Text("Question", canvas, "Выйти из игры?", _theme.fontH1, 58f, new Vector2(0f, 111f),
            new Vector2(640f, 80f), MainMenuUiBuild.Ink);

        var size = new Vector2(520f, 96f);
        MainMenuUiBuild.AssignArray(sheet, "rows",
            Row(canvas, "Row_Yes", "ДА", MenuRowAction.ConfirmExit, new Vector2(0f, -14f), size, 56f),
            Row(canvas, "Row_No", "НЕТ", MenuRowAction.Back, new Vector2(0f, -124f), size, 56f));
        return sheet;
    }

    // ---------------------------------------------------------------- phone

    static PhoneUIController BuildPhone(Transform parent)
    {
        var host = new GameObject("Phone", typeof(PhoneUIController), typeof(PhoneScreenInputBridge));
        host.transform.SetParent(parent, false);

        // Portrait phone lying on the desk, its top edge away from the viewer.
        GameObject body = Place(host.transform, "Phone", new Vector3(-0.35f, DeskTop + 0.004f, 0.49f),
            Quaternion.Euler(0f, 180f, 0f));
        Transform screen = body.transform.Find("Screen");

        // A second screen mesh lights up with the UI, so the unlit phone keeps its dark glass.
        var live = Object.Instantiate(screen.gameObject, host.transform);
        live.name = "ScreenLive";
        live.transform.SetPositionAndRotation(screen.position, screen.rotation);
        var presenter = live.AddComponent<PhoneScreenPresenter>();
        var presenterObject = new SerializedObject(presenter);
        MainMenuUiBuild.Find(presenterObject, "displayMeshOffset").floatValue = 0.0003f;
        presenterObject.ApplyModifiedPropertiesWithoutUndo();

        var canvasPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/PhoneUI/PhoneCanvas.prefab");
        var rigInstance = (GameObject)PrefabUtility.InstantiatePrefab(canvasPrefab, host.transform);
        Canvas phoneCanvas = rigInstance.GetComponentInChildren<Canvas>(true);
        Camera uiCamera = rigInstance.GetComponentInChildren<Camera>(true);

        var controller = host.GetComponent<PhoneUIController>();
        MainMenuUiBuild.Assign(controller, "phoneView", live);
        MainMenuUiBuild.Assign(controller, "screenPresenter", presenter);
        MainMenuUiBuild.Assign(controller, "phoneCanvas", phoneCanvas);
        MainMenuUiBuild.Assign(controller, "phoneUiCamera", uiCamera);
        MainMenuUiBuild.Assign(controller, "inputBridge", host.GetComponent<PhoneScreenInputBridge>());
        MainMenuUiBuild.Assign(controller, "pausePage",
            rigInstance.GetComponentInChildren<PhonePausePageUI>(true).gameObject);
        MainMenuUiBuild.Assign(controller, "browserFeedPage",
            rigInstance.GetComponentInChildren<PhoneBrowserFeedUI>(true).gameObject);
        MainMenuUiBuild.Assign(controller, "settingsPage",
            rigInstance.GetComponentInChildren<PhoneSettingsPageUI>(true).gameObject);
        var serialized = new SerializedObject(controller);
        MainMenuUiBuild.Find(serialized, "phoneUiLayer").intValue = LayerMask.NameToLayer("PhoneUI");
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return controller;
    }

    // ---------------------------------------------------------------- photo corner

    static void BuildPhotoCorner(Transform parent, PassportDeskCharacterCreation creation, MenuAudioController audio)
    {
        Material paper = Mat("Backdrop", new Color(0.55f, 0.62f, 0.7f));
        Material metal = Mat("Dark", new Color(0.12f, 0.12f, 0.13f));
        Material glow = Mat("Softbox", new Color(0.97f, 0.96f, 0.92f));
        const float z = -0.65f;

        Transform mesh = Slot(parent, "Slot_BackdropRoll", new Vector3(2.18f, 0f, z), 0f, out _);
        Box(mesh, "Sheet", new Vector3(0f, 1.3f, 0f), new Vector3(0.02f, 2.6f, 2.7f), paper);
        Box(mesh, "FloorRoll", new Vector3(-0.6f, 0.004f, 0f), new Vector3(1.2f, 0.008f, 2.7f), paper);
        Box(mesh, "Stand_L", new Vector3(0f, 1.32f, 1.38f), new Vector3(0.04f, 2.64f, 0.04f), metal);
        Box(mesh, "Stand_R", new Vector3(0f, 1.32f, -1.33f), new Vector3(0.04f, 2.64f, 0.04f), metal);
        Box(mesh, "Crossbar", new Vector3(0f, 2.63f, 0.02f), new Vector3(0.06f, 0.06f, 2.75f), metal);
        Fit(mesh);

        Softbox(parent, "Slot_Softbox_L", new Vector3(1.1f, 0f, 0.55f), new Vector3(1.7f, 1.2f, z), metal, glow);
        Softbox(parent, "Slot_Softbox_R", new Vector3(0.9f, 0f, -1.75f), new Vector3(1.7f, 1.2f, z), metal, glow);

        mesh = Slot(parent, "Slot_CameraTripod", new Vector3(0.55f, 0f, 0.3f), 110f, out _);
        foreach (float yaw in new[] { 0f, 120f, 240f })
        {
            GameObject leg = Box(mesh, "Leg", Vector3.zero, new Vector3(0.025f, 1.3f, 0.025f), metal);
            leg.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(8f, 0f, 0f);
            leg.transform.localPosition = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0.645f, -0.09f);
        }
        Box(mesh, "CameraBody", new Vector3(0f, 1.36f, 0f), new Vector3(0.2f, 0.16f, 0.14f), metal);
        Box(mesh, "Lens", new Vector3(0f, 1.36f, 0.11f), new Vector3(0.09f, 0.09f, 0.1f), metal);
        Fit(mesh);

        var spawn = new GameObject("ModelSpawnPoint").transform;
        spawn.SetParent(parent, false);
        spawn.SetPositionAndRotation(new Vector3(1.7f, 0f, z), Quaternion.Euler(0f, -90f, 0f));

        BuildAnketa(parent, creation);
        MainMenuUiBuild.Assign(creation, "modelSpawnPoint", spawn);
        MainMenuUiBuild.Assign(creation, "characterCatalog", EnsureCharacterCatalog());
        MainMenuUiBuild.Assign(creation, "previewIdleController",
            AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(
                "Assets/Art/Quaternius/Characters/Prefabs/CharacterCreationIdle.controller"));
        MainMenuUiBuild.Assign(creation, "candidateCatalog", FindCandidateCatalog());
        MainMenuUiBuild.Assign(creation, "menuAudio", audio);
        var serialized = new SerializedObject(creation);
        MainMenuUiBuild.Find(serialized, "previewOnStart").boolValue = false;
        MainMenuUiBuild.Find(serialized, "gameSceneName").stringValue = "Home";
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    static void Softbox(Transform parent, string name, Vector3 position, Vector3 lookAt, Material stand, Material face)
    {
        Vector3 flat = lookAt - position;
        float yaw = Mathf.Atan2(flat.x, flat.z) * Mathf.Rad2Deg;
        Transform mesh = Slot(parent, name, position, yaw, out _);
        Box(mesh, "Base", new Vector3(0f, 0.02f, 0f), new Vector3(0.45f, 0.04f, 0.45f), stand);
        Box(mesh, "Pole", new Vector3(0f, 0.85f, -0.1f), new Vector3(0.035f, 1.7f, 0.035f), stand);
        Box(mesh, "Body", new Vector3(0f, 1.7f, 0f), new Vector3(0.6f, 0.6f, 0.3f), stand);
        Box(mesh, "Diffuser", new Vector3(0f, 1.7f, 0.165f), new Vector3(0.55f, 0.55f, 0.02f), face);
        Fit(mesh);
    }

    static void BuildAnketa(Transform parent, PassportDeskCharacterCreation creation)
    {
        var position = new Vector3(0.62f, 1.22f, -1.12f);
        var viewer = new Vector3(-0.25f, 1.32f, -0.65f);
        Quaternion facing = Quaternion.LookRotation(position - viewer, Vector3.up);

        Transform mesh = Slot(parent, "Slot_AnketaStand", new Vector3(position.x, 0f, position.z), 0f, out Transform slot);
        Material wood = Mat("Wood", new Color(0.52f, 0.34f, 0.18f));
        Box(mesh, "Base", new Vector3(0.03f, 0.015f, 0f), new Vector3(0.35f, 0.03f, 0.3f), wood);
        Box(mesh, "Pole", new Vector3(0.05f, 0.5f, 0f), new Vector3(0.04f, 0.98f, 0.04f), wood);
        GameObject board = Box(mesh, "Board", Vector3.zero, new Vector3(0.45f, 0.59f, 0.02f), wood);
        board.transform.SetPositionAndRotation(position + facing * new Vector3(0f, 0f, 0.012f), facing);
        Fit(mesh);

        var go = new GameObject("AnketaCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
            typeof(GraphicRaycaster), typeof(CanvasGroup));
        go.transform.SetParent(slot, false);
        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = _camera;
        go.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var rect = (RectTransform)go.transform;
        rect.sizeDelta = new Vector2(420f, 560f);
        rect.SetPositionAndRotation(position - facing * new Vector3(0f, 0f, 0.002f), facing);
        rect.localScale = Vector3.one * 0.001f;

        Image sheet = MainMenuUiBuild.Image("Paper", rect, Vector2.zero, new Vector2(420f, 560f),
            new Color(0.95f, 0.94f, 0.9f), true);
        sheet.raycastTarget = true;

        Color ink = MainMenuUiBuild.Ink;
        MainMenuUiBuild.Text("Title", rect, "АНКЕТА", _theme.fontDisplay, 40f, new Vector2(0f, 245f), new Vector2(380f, 50f), ink);
        // Surname and name move up into the space of the removed subtitle, leaving a gap above "Пол".
        Caption(rect, "Фамилия", 202f);
        TMP_InputField lastName = Input(rect, "LastNameInput", 167f);
        Caption(rect, "Имя", 126f);
        TMP_InputField firstName = Input(rect, "FirstNameInput", 91f);

        Caption(rect, "Пол", 25f);
        Button male = SexButton(rect, "MaleSexButton", "М", -60f, out GameObject maleMark);
        Button female = SexButton(rect, "FemaleSexButton", "Ж", 80f, out GameObject femaleMark);

        Caption(rect, "Внешность", -35f);
        Button previous = FormButton(rect, "PreviousButton", "‹", new Vector2(-110f, -80f), new Vector2(64f, 52f), 40f);
        TextMeshProUGUI variant = MainMenuUiBuild.Text("Variant", rect, "1 / 4", _theme.fontH2, 30f,
            new Vector2(0f, -80f), new Vector2(130f, 52f), ink);
        Button next = FormButton(rect, "NextButton", "›", new Vector2(110f, -80f), new Vector2(64f, 52f), 40f);

        Button submit = FormButton(rect, "DoneButton", "Начать", new Vector2(0f, -165f),
            new Vector2(360f, 62f), 27f);
        Button back = FormButton(rect, "BackButton", "Назад", new Vector2(0f, -235f), new Vector2(180f, 44f), 22f);

        UnityEventTools.AddPersistentListener(previous.onClick, creation.PreviousModel);
        UnityEventTools.AddPersistentListener(next.onClick, creation.NextModel);
        UnityEventTools.AddPersistentListener(submit.onClick, creation.SubmitCharacter);

        var backRelay = back.gameObject.AddComponent<MenuBackButton>();
        UnityEventTools.AddPersistentListener(back.onClick, backRelay.Back);

        MainMenuUiBuild.Assign(creation, "lastNameInputField", lastName);
        MainMenuUiBuild.Assign(creation, "firstNameInputField", firstName);
        MainMenuUiBuild.Assign(creation, "maleSexButton", male);
        MainMenuUiBuild.Assign(creation, "femaleSexButton", female);
        MainMenuUiBuild.Assign(creation, "maleMark", maleMark);
        MainMenuUiBuild.Assign(creation, "femaleMark", femaleMark);
        MainMenuUiBuild.Assign(creation, "submitButton", submit);
        MainMenuUiBuild.Assign(creation, "previousButton", previous);
        MainMenuUiBuild.Assign(creation, "nextButton", next);
        MainMenuUiBuild.Assign(creation, "variantLabel", variant);
        MainMenuUiBuild.Assign(creation, "formGroup", go.GetComponent<CanvasGroup>());
    }

    static void Caption(RectTransform parent, string text, float y)
    {
        MainMenuUiBuild.Text("Caption_" + text, parent, text, _theme.fontH2, 20f, new Vector2(0f, y),
            new Vector2(360f, 26f), MainMenuUiBuild.FadedInk, TextAlignmentOptions.Left);
    }

    static TMP_InputField Input(RectTransform parent, string name, float y)
    {
        Image background = MainMenuUiBuild.Image(name, parent, new Vector2(0f, y), new Vector2(360f, 44f), Color.white, true);
        background.raycastTarget = true;
        MainMenuUiBuild.Image("Underline", background.rectTransform, new Vector2(0f, -21f), new Vector2(360f, 2f),
            MainMenuUiBuild.Ink, true);

        RectTransform area = MainMenuUiBuild.Rect("Text Area", background.rectTransform, Vector2.zero, new Vector2(340f, 40f));
        area.gameObject.AddComponent<RectMask2D>();
        TextMeshProUGUI text = MainMenuUiBuild.Text("Text", area, "", _theme.fontBody, 26f, Vector2.zero,
            new Vector2(340f, 40f), MainMenuUiBuild.PenBlue, TextAlignmentOptions.Left);

        var field = background.gameObject.AddComponent<TMP_InputField>();
        field.textViewport = area;
        field.textComponent = text;
        field.fontAsset = _theme.fontBody;
        field.pointSize = 26f;
        field.characterLimit = 24;
        field.lineType = TMP_InputField.LineType.SingleLine;
        field.restoreOriginalTextOnEscape = false;
        field.customCaretColor = true;
        field.caretColor = MainMenuUiBuild.PenBlue;
        field.caretWidth = 2;
        field.navigation = new Navigation { mode = Navigation.Mode.None };
        return field;
    }

    static Button FormButton(RectTransform parent, string name, string caption, Vector2 position, Vector2 size, float fontSize)
    {
        Image background = MainMenuUiBuild.Image(name, parent, position, size, new Color(0.86f, 0.86f, 0.84f), true);
        background.raycastTarget = true;
        MainMenuUiBuild.Text("Label", background.rectTransform, caption, _theme.fontButton, fontSize, Vector2.zero, size,
            MainMenuUiBuild.Ink);
        var button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.82f, 0.88f, 1f);
        colors.selectedColor = new Color(0.82f, 0.88f, 1f);
        colors.pressedColor = new Color(0.66f, 0.74f, 0.95f);
        colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
        button.colors = colors;
        return button;
    }

    static Button SexButton(RectTransform parent, string name, string caption, float x, out GameObject mark)
    {
        Button button = FormButton(parent, name, "", new Vector2(x, 24f), new Vector2(110f, 44f), 26f);
        var rect = (RectTransform)button.transform;
        MainMenuUiBuild.Text("Letter", rect, caption, _theme.fontH2, 28f, new Vector2(-24f, 0f), new Vector2(50f, 44f),
            MainMenuUiBuild.Ink);
        RectTransform checkbox = MainMenuUiBuild.CheckboxFrame(rect, new Vector2(24f, 0f), 30f, 2.5f);
        RectTransform strokes = MainMenuUiBuild.Rect("Mark", checkbox, Vector2.zero, new Vector2(30f, 30f));
        AddCheck(strokes, new Vector2(-9f, 2f), new Vector2(-2f, -8f), new Vector2(12f, 12f), 3.5f,
            MainMenuUiBuild.PenBlue, true);
        mark = strokes.gameObject;
        return button;
    }

    // ---------------------------------------------------------------- camera and light

    static MenuCameraRig BuildAnchors(Transform parent)
    {
        var rig = parent.gameObject.AddComponent<MenuCameraRig>();
        MainMenuUiBuild.Assign(rig, "menuCamera", _camera);
        var serialized = new SerializedObject(rig);
        SerializedProperty anchors = MainMenuUiBuild.Find(serialized, "anchors");
        anchors.arraySize = 5;

        void Set(int index, MenuView view, string name, Vector3 position, Vector3 target, float fov, bool parallax)
        {
            var point = new GameObject("Anchor_" + name).transform;
            point.SetParent(parent, false);
            point.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
            SerializedProperty anchor = anchors.GetArrayElementAtIndex(index);
            anchor.FindPropertyRelative("view").enumValueIndex = (int)view;
            anchor.FindPropertyRelative("point").objectReferenceValue = point;
            anchor.FindPropertyRelative("fieldOfView").floatValue = fov;
            anchor.FindPropertyRelative("parallax").boolValue = parallax;
            if (view == MenuView.MainSheet)
            {
                _camera.transform.SetPositionAndRotation(point.position, point.rotation);
                _camera.fieldOfView = fov;
            }
        }

        Set(0, MenuView.MainSheet, "Overview", new Vector3(-0.7f, 1.31f, 0f), new Vector3(-0.7f, DeskTop, 0.32f), 40f, true);
        Set(1, MenuView.CreditsSheet, "CreditsSheet", new Vector3(-1.08f, 1.23f, 0.14f), new Vector3(-1.07f, DeskTop, 0.35f), 40f, false);
        Set(2, MenuView.ExitSlip, "ExitSlip", new Vector3(-0.35f, 1.03f, 0.09f), new Vector3(-0.35f, DeskTop, 0.212f), 38f, false);
        Set(3, MenuView.SettingsPhone, "SettingsPhone", new Vector3(-0.35f, 1.025f, 0.42f), new Vector3(-0.35f, DeskTop, 0.492f), 40f, false);
        Set(4, MenuView.PhotoCorner, "PhotoCorner", new Vector3(-0.25f, 1.32f, -0.65f), new Vector3(1.7f, 1f, -0.85f), 55f, false);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return rig;
    }

    static void BuildLighting(Transform parent)
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.4f, 0.37f, 0.33f);
        RenderSettings.fog = false;

        Lamp(parent, "Ceiling", LightType.Point, new Vector3(-0.4f, 2.45f, 0f), Vector3.zero, new Color(1f, 0.92f, 0.8f), 1.8f, 6f);
        Lamp(parent, "DeskLamp", LightType.Spot, new Vector3(-0.9f, 1.8f, 0.1f), new Vector3(-0.7f, DeskTop, 0.35f),
            new Color(1f, 0.87f, 0.68f), 0.5f, 3f);
        Lamp(parent, "Window", LightType.Point, new Vector3(-1.9f, 1.6f, 0.6f), Vector3.zero, new Color(0.82f, 0.9f, 1f), 0.8f, 3f);
        Lamp(parent, "PhotoKey", LightType.Spot, new Vector3(0.2f, 2.1f, 0.1f), new Vector3(1.7f, 1.1f, -0.65f),
            new Color(1f, 0.96f, 0.92f), 4f, 5f);
        Lamp(parent, "PhotoFill", LightType.Point, new Vector3(0.9f, 1.6f, -1.5f), Vector3.zero,
            new Color(0.92f, 0.95f, 1f), 0.9f, 3f);
    }

    static void Lamp(Transform parent, string name, LightType type, Vector3 position, Vector3 target, Color color,
        float intensity, float range)
    {
        var light = new GameObject(name, typeof(Light)).GetComponent<Light>();
        light.transform.SetParent(parent, false);
        light.transform.position = position;
        if (type == LightType.Spot)
        {
            light.transform.rotation = Quaternion.LookRotation(target - position);
            light.spotAngle = 70f;
            light.innerSpotAngle = 40f;
        }

        light.type = type;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        light.shadows = name == "PhotoKey" ? LightShadows.Soft : LightShadows.None;
    }

    // ---------------------------------------------------------------- assets and primitives

    public static PlayerCharacterCatalog EnsureCharacterCatalog()
    {
        EnsureFolder(DataDir);
        var catalog = LoadOrCreate<PlayerCharacterCatalog>(DataDir + "/PlayerCharacterCatalog.asset");
        foreach (var (property, sex) in new[] { ("malePrefabs", "M"), ("femalePrefabs", "F") })
        {
            var prefabs = new Object[4];
            for (int i = 0; i < prefabs.Length; i++)
            {
                string path = $"Assets/Prefabs/Characters/PlayerVariant_{sex}_Casual_{i + 1:00}.prefab";
                prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (prefabs[i] == null)
                    throw new System.IO.FileNotFoundException(path);
            }

            MainMenuUiBuild.AssignArray(catalog, property, prefabs);
        }

        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    static CandidateCatalog FindCandidateCatalog()
    {
        string path = AssetDatabase.GUIDToAssetPath("f6ceded7ef4cadefdbfaa14fd810e309");
        var catalog = AssetDatabase.LoadAssetAtPath<CandidateCatalog>(path);
        if (catalog == null)
            throw new System.IO.FileNotFoundException("CandidateCatalog");
        return catalog;
    }

    static T LoadOrCreate<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null)
            return asset;

        asset = ScriptableObject.CreateInstance<T>();
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;

        int slash = path.LastIndexOf('/');
        EnsureFolder(path.Substring(0, slash));
        AssetDatabase.CreateFolder(path.Substring(0, slash), path.Substring(slash + 1));
    }

    static Material Mat(string name, Color color)
    {
        string path = MaterialDir + "/M_Menu" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null)
            return material;

        material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", 0.15f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    static Transform Group(string name)
    {
        return new GameObject(name).transform;
    }

    /// <summary>Creates a slot root and returns its Placeholder_Mesh container.</summary>
    static Transform Slot(Transform parent, string name, Vector3 position, float yaw, out Transform slot)
    {
        slot = new GameObject(name).transform;
        slot.SetParent(parent, false);
        slot.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        var mesh = new GameObject("Placeholder_Mesh").transform;
        mesh.SetParent(slot, false);
        return mesh;
    }

    static GameObject Box(Transform parent, string name, Vector3 localPosition, Vector3 size, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        Object.DestroyImmediate(box.GetComponent<Collider>());
        box.transform.SetParent(parent, false);
        box.transform.localPosition = localPosition;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = material;
        return box;
    }

    // The collider lives on the slot root, so it survives swapping the placeholder for art.
    static void Fit(Transform placeholder)
    {
        Transform slot = placeholder.parent;
        Quaternion rotation = slot.rotation;
        slot.rotation = Quaternion.identity;
        var bounds = new Bounds(slot.position, Vector3.zero);
        bool first = true;
        foreach (Renderer renderer in placeholder.GetComponentsInChildren<Renderer>())
        {
            if (first)
                bounds = renderer.bounds;
            else
                bounds.Encapsulate(renderer.bounds);
            first = false;
        }

        var collider = slot.gameObject.AddComponent<BoxCollider>();
        collider.center = bounds.center - slot.position;
        collider.size = bounds.size;
        slot.rotation = rotation;
    }
}

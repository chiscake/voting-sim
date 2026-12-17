using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Creates stub candidate assets, colored-circle portrait import settings,
/// phone feed card / stand prefabs, and wires CharacterCreation + PhoneCanvas.
/// Menu: Voting Sim → Bootstrap Candidate Registry
/// </summary>
public static class CandidateRegistryBootstrap
{
    const string PortraitsDir = "Assets/Candidates/Portraits";
    const string DataDir = "Assets/Candidates/Data";
    const string CatalogDir = "Assets/Candidates/Catalog";
    const string PrefabsDir = "Assets/Prefabs/Candidates";
    const string CatalogPath = CatalogDir + "/DefaultCandidateCatalog.asset";
    const string SessionPrefabPath = PrefabsDir + "/ElectionSession.prefab";
    const string FeedCardPath = PrefabsDir + "/CandidateFeedCard.prefab";
    const string StandPrefabPath = PrefabsDir + "/CandidateStand.prefab";
    const string PhoneCanvasPath = "Assets/Prefabs/PhoneUI/PhoneCanvas.prefab";
    const string PlayerPrefabPath = "Assets/Prefabs/Player.prefab";
    const string IntroCardPath = PrefabsDir + "/IntroFeedCard.prefab";
    const string CharacterCreationScenePath = "Assets/Scenes/CharacterCreationScene.unity";

    struct StubDef
    {
        public string FileName;
        public string Id;
        public string DisplayName;
        public string Biography;
        public string PortraitFile;
    }

    static readonly StubDef[] Stubs =
    {
        new StubDef
        {
            FileName = "Candidate_01",
            Id = "cand_01",
            DisplayName = "Анна Волкова",
            Biography = "Учительница; обещает больше библиотек в школах.",
            PortraitFile = "Candidate_01_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_02",
            Id = "cand_02",
            DisplayName = "Борис Смирнов",
            Biography = "Инженер; программа — ремонт дорог у участков.",
            PortraitFile = "Candidate_02_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_03",
            Id = "cand_03",
            DisplayName = "Вера Козлова",
            Biography = "Врач; акцент на доступности поликлиник.",
            PortraitFile = "Candidate_03_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_04",
            Id = "cand_04",
            DisplayName = "Дмитрий Орлов",
            Biography = "Предприниматель; поддержка малого бизнеса.",
            PortraitFile = "Candidate_04_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_05",
            Id = "cand_05",
            DisplayName = "Елена Павлова",
            Biography = "Юрист; прозрачность работы комиссий.",
            PortraitFile = "Candidate_05_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_06",
            Id = "cand_06",
            DisplayName = "Игорь Новиков",
            Biography = "Студент-активист; молодёжные советы при управах.",
            PortraitFile = "Candidate_06_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_07",
            Id = "cand_07",
            DisplayName = "Мария Соколова",
            Biography = "Журналистка; программа — открытые отчёты участков.",
            PortraitFile = "Candidate_07_Portrait.png"
        },
        new StubDef
        {
            FileName = "Candidate_08",
            Id = "cand_08",
            DisplayName = "Никита Белов",
            Biography = "Архитектор; благоустройство дворов у школ.",
            PortraitFile = "Candidate_08_Portrait.png"
        }
    };

    [MenuItem("Voting Sim/Bootstrap Candidate Registry")]
    public static void BootstrapFromMenu()
    {
        string result = Bootstrap();
        Debug.Log(result);
    }

    public static void BootstrapBatch()
    {
        string result = Bootstrap();
        Debug.Log(result);
        if (!result.StartsWith("OK:"))
            EditorApplication.Exit(1);
        else
            EditorApplication.Exit(0);
    }

    public static string Bootstrap()
    {
        EnsureFolders();
        ConfigurePortraitImports();

        var candidates = new CandidateData[Stubs.Length];
        for (int i = 0; i < Stubs.Length; i++)
        {
            candidates[i] = CreateOrUpdateCandidate(Stubs[i]);
        }

        CandidateCatalog catalog = CreateOrUpdateCatalog(candidates);
        CandidateFeedCardView cardPrefab = CreateFeedCardPrefab();
        GameObject introCard = CreateIntroCardPrefab();
        CreateStandPrefab();
        CreateElectionSessionPrefab(catalog);
        WirePhoneCanvas(cardPrefab, introCard);
        // Do not open Player.prefab contents here: EditPrefabContentsScope / SaveAsPrefabAsset
        // strips nested PhoneScreenPresenter overrides and blanks the phone RT.
        // Player already has ElectionSession + defaultCatalog; Character Creation also assigns catalog.
        WireCharacterCreation(catalog);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        return "OK: Candidate registry bootstrapped (8 colored-circle portraits, catalog X=5, phone feed + stand stubs).";
    }

    static void EnsureFolders()
    {
        Directory.CreateDirectory(PortraitsDir);
        Directory.CreateDirectory(DataDir);
        Directory.CreateDirectory(CatalogDir);
        Directory.CreateDirectory(PrefabsDir);
        AssetDatabase.Refresh();
    }

    static void ConfigurePortraitImports()
    {
        foreach (var stub in Stubs)
        {
            string path = PortraitsDir + "/" + stub.PortraitFile;
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning("Portrait missing or not imported yet: " + path);
                continue;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
    }

    static CandidateData CreateOrUpdateCandidate(StubDef stub)
    {
        string assetPath = DataDir + "/" + stub.FileName + ".asset";
        var data = AssetDatabase.LoadAssetAtPath<CandidateData>(assetPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<CandidateData>();
            AssetDatabase.CreateAsset(data, assetPath);
        }

        string portraitPath = PortraitsDir + "/" + stub.PortraitFile;
        var portrait = AssetDatabase.LoadAssetAtPath<Sprite>(portraitPath);
        data.EditorSetStub(stub.Id, stub.DisplayName, portrait, stub.Biography);
        EditorUtility.SetDirty(data);
        return data;
    }

    static CandidateCatalog CreateOrUpdateCatalog(CandidateData[] candidates)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<CandidateCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<CandidateCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }

        catalog.EditorSetStub(candidates, 5);
        EditorUtility.SetDirty(catalog);
        return catalog;
    }

    static CandidateFeedCardView CreateFeedCardPrefab()
    {
        var root = new GameObject("CandidateFeedCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        var rootImage = root.GetComponent<Image>();
        rootImage.color = Color.white;
        var le = root.GetComponent<LayoutElement>();
        le.minHeight = 360f;
        le.preferredHeight = 400f;

        var portraitGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
        portraitGo.transform.SetParent(root.transform, false);
        var portraitRt = portraitGo.GetComponent<RectTransform>();
        portraitRt.anchorMin = new Vector2(0f, 1f);
        portraitRt.anchorMax = new Vector2(0f, 1f);
        portraitRt.pivot = new Vector2(0f, 1f);
        portraitRt.anchoredPosition = new Vector2(24f, -24f);
        portraitRt.sizeDelta = new Vector2(120f, 120f);
        var portraitImage = portraitGo.GetComponent<Image>();
        portraitImage.preserveAspect = true;

        var nameGo = new GameObject("Name", typeof(RectTransform));
        nameGo.transform.SetParent(root.transform, false);
        var nameRt = nameGo.GetComponent<RectTransform>();
        nameRt.anchorMin = new Vector2(0f, 1f);
        nameRt.anchorMax = new Vector2(1f, 1f);
        nameRt.pivot = new Vector2(0.5f, 1f);
        nameRt.anchoredPosition = new Vector2(80f, -24f);
        nameRt.offsetMin = new Vector2(160f, -90f);
        nameRt.offsetMax = new Vector2(-24f, -24f);
        var nameTmp = nameGo.AddComponent<TextMeshProUGUI>();
        nameTmp.fontSize = 42f;
        nameTmp.color = new Color(0.1f, 0.1f, 0.12f, 1f);
        nameTmp.alignment = TextAlignmentOptions.Left;

        var bioGo = new GameObject("Bio", typeof(RectTransform));
        bioGo.transform.SetParent(root.transform, false);
        var bioRt = bioGo.GetComponent<RectTransform>();
        bioRt.anchorMin = Vector2.zero;
        bioRt.anchorMax = Vector2.one;
        bioRt.offsetMin = new Vector2(24f, 24f);
        bioRt.offsetMax = new Vector2(-24f, -160f);
        var bioTmp = bioGo.AddComponent<TextMeshProUGUI>();
        bioTmp.fontSize = 34f;
        bioTmp.color = new Color(0.12f, 0.12f, 0.14f, 1f);
        bioTmp.alignment = TextAlignmentOptions.TopLeft;
        bioTmp.textWrappingMode = TextWrappingModes.Normal;

        var view = root.AddComponent<CandidateFeedCardView>();
        view.EditorAssign(portraitImage, nameTmp, bioTmp);

        var prefab = PrefabUtility.SaveAsPrefabAsset(root, FeedCardPath);
        Object.DestroyImmediate(root);
        return prefab.GetComponent<CandidateFeedCardView>();
    }

    static GameObject CreateIntroCardPrefab()
    {
        var card = new GameObject("IntroFeedCard", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        card.GetComponent<Image>().color = Color.white;
        var le = card.GetComponent<LayoutElement>();
        le.minHeight = 280f;
        le.preferredHeight = 320f;

        var body = new GameObject("Body", typeof(RectTransform));
        body.transform.SetParent(card.transform, false);
        var bodyRt = body.GetComponent<RectTransform>();
        bodyRt.anchorMin = Vector2.zero;
        bodyRt.anchorMax = Vector2.one;
        bodyRt.offsetMin = new Vector2(24f, 24f);
        bodyRt.offsetMax = new Vector2(-24f, -24f);
        var tmp = body.AddComponent<TextMeshProUGUI>();
        tmp.fontSize = 36f;
        tmp.color = new Color(0.12f, 0.12f, 0.14f, 1f);
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.textWrappingMode = TextWrappingModes.Normal;

        var prefab = PrefabUtility.SaveAsPrefabAsset(card, IntroCardPath);
        Object.DestroyImmediate(card);
        return prefab;
    }

    static void CreateStandPrefab()
    {
        var root = GameObject.CreatePrimitive(PrimitiveType.Cube);
        root.name = "CandidateStand";
        root.transform.localScale = new Vector3(0.6f, 1.2f, 0.2f);

        var canvasGo = new GameObject("StandCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasGo.transform.SetParent(root.transform, false);
        canvasGo.transform.localPosition = new Vector3(0f, 0.15f, -0.51f);
        canvasGo.transform.localScale = new Vector3(0.01f, 0.01f, 0.01f);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        var canvasRt = canvasGo.GetComponent<RectTransform>();
        canvasRt.sizeDelta = new Vector2(200f, 280f);

        var portraitGo = new GameObject("Portrait", typeof(RectTransform), typeof(Image));
        portraitGo.transform.SetParent(canvasGo.transform, false);
        var portraitRt = portraitGo.GetComponent<RectTransform>();
        portraitRt.anchorMin = new Vector2(0.5f, 1f);
        portraitRt.anchorMax = new Vector2(0.5f, 1f);
        portraitRt.pivot = new Vector2(0.5f, 1f);
        portraitRt.anchoredPosition = new Vector2(0f, -10f);
        portraitRt.sizeDelta = new Vector2(120f, 120f);
        var portraitImage = portraitGo.GetComponent<Image>();
        portraitImage.preserveAspect = true;

        var nameGo = new GameObject("Name", typeof(RectTransform));
        nameGo.transform.SetParent(canvasGo.transform, false);
        var nameRt = nameGo.GetComponent<RectTransform>();
        nameRt.anchorMin = new Vector2(0f, 0.35f);
        nameRt.anchorMax = new Vector2(1f, 0.55f);
        nameRt.offsetMin = Vector2.zero;
        nameRt.offsetMax = Vector2.zero;
        var nameTmp = nameGo.AddComponent<TextMeshProUGUI>();
        nameTmp.fontSize = 28f;
        nameTmp.alignment = TextAlignmentOptions.Center;
        nameTmp.color = Color.white;

        var bioGo = new GameObject("Bio", typeof(RectTransform));
        bioGo.transform.SetParent(canvasGo.transform, false);
        var bioRt = bioGo.GetComponent<RectTransform>();
        bioRt.anchorMin = new Vector2(0f, 0.05f);
        bioRt.anchorMax = new Vector2(1f, 0.35f);
        bioRt.offsetMin = new Vector2(8f, 0f);
        bioRt.offsetMax = new Vector2(-8f, 0f);
        var bioTmp = bioGo.AddComponent<TextMeshProUGUI>();
        bioTmp.fontSize = 18f;
        bioTmp.alignment = TextAlignmentOptions.Top;
        bioTmp.color = Color.white;
        bioTmp.textWrappingMode = TextWrappingModes.Normal;

        var display = root.AddComponent<CandidateStandDisplay>();
        display.EditorSetSlotIndex(0);
        display.EditorAssign(null, portraitImage, nameTmp, bioTmp);

        PrefabUtility.SaveAsPrefabAsset(root, StandPrefabPath);
        Object.DestroyImmediate(root);
    }

    static void CreateElectionSessionPrefab(CandidateCatalog catalog)
    {
        var go = new GameObject("ElectionSession");
        var session = go.AddComponent<ElectionSession>();
        session.EditorSetDefaultCatalog(catalog);
        PrefabUtility.SaveAsPrefabAsset(go, SessionPrefabPath);
        Object.DestroyImmediate(go);
    }

    static void WirePhoneCanvas(CandidateFeedCardView cardPrefab, GameObject introCard)
    {
        var root = PrefabUtility.LoadPrefabContents(PhoneCanvasPath);
        try
        {
            Transform browser = FindDeepChild(root.transform, "PhonePage_BrowserFeed");
            if (browser == null)
            {
                Debug.LogError("PhonePage_BrowserFeed not found in PhoneCanvas.");
                return;
            }

            Transform content = FindDeepChild(browser, "Content");
            var feed = browser.GetComponent<PhoneBrowserFeedUI>();
            if (feed == null)
                feed = browser.gameObject.AddComponent<PhoneBrowserFeedUI>();

            feed.EditorAssign(content, cardPrefab, introCard);
            PrefabUtility.SaveAsPrefabAsset(root, PhoneCanvasPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    static void WirePlayerElectionSession(CandidateCatalog catalog)
    {
        // EditPrefabContentsScope preserves nested prefab overrides (PhoneScreenPresenter, etc.).
        // LoadPrefabContents + SaveAsPrefabAsset previously stripped those overrides and blanked the phone RT.
        using (var edit = new PrefabUtility.EditPrefabContentsScope(PlayerPrefabPath))
        {
            var root = edit.prefabContentsRoot;
            var session = root.GetComponentInChildren<ElectionSession>(true);
            if (session == null)
            {
                var go = new GameObject("ElectionSession");
                go.transform.SetParent(root.transform, false);
                session = go.AddComponent<ElectionSession>();
            }

            session.EditorSetDefaultCatalog(catalog);

            // Sanity: nested Phone must still carry PhoneScreenPresenter for RT display.
            if (root.GetComponentInChildren<PhoneScreenPresenter>(true) == null)
                Debug.LogError("WirePlayerElectionSession: PhoneScreenPresenter missing after edit — phone UI will be blank.");
        }
    }

    static void WireCharacterCreation(CandidateCatalog catalog)
    {
        var scene = EditorSceneManager.OpenScene(CharacterCreationScenePath, OpenSceneMode.Single);
        var controllers = Object.FindObjectsByType<CharacterCreationController>(FindObjectsInactive.Include);
        if (controllers.Length == 0)
        {
            Debug.LogWarning("No CharacterCreationController in CharacterCreationScene.");
            return;
        }

        foreach (var controller in controllers)
        {
            var so = new SerializedObject(controller);
            var prop = so.FindProperty("candidateCatalog");
            if (prop != null)
            {
                prop.objectReferenceValue = catalog;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(controller);
            }
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    static Transform FindDeepChild(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name)
                return child;
        }
        return null;
    }
}

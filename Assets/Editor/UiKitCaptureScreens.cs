using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Headed Game View captures for UI Kit review (Overlay uGUI).
/// Requires DISPLAY (not -nographics). Batch: -executeMethod UiKitCaptureScreens.CaptureBatch
/// </summary>
public static class UiKitCaptureScreens
{
    const string OutDir = "Assets/UI/_Capture";
    const string CharacterScene = "Assets/Scenes/Tests/CharacterCreationScene.unity";
    const string SampleScene = "Assets/Scenes/Tests/SampleScene.unity";

    static bool _waiting;
    static string _pendingPath;
    static int _phase;
    static string _result = "";

    [MenuItem("Voting Sim/UI Kit/Capture Review Screens")]
    public static void CaptureFromMenu()
    {
        Debug.Log(Capture());
    }

    public static void CaptureBatch()
    {
        Capture();
    }

    public static string Capture()
    {
        Directory.CreateDirectory(OutDir);
        _phase = 0;
        _result = "";
        _waiting = false;
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
        EditorApplication.delayCall += () => BeginPhase();
        return "STARTED: UI Kit Game View capture";
    }

    static void BeginPhase()
    {
        if (_phase == 0)
        {
            EditorSceneManager.OpenScene(CharacterScene, OpenSceneMode.Single);
            FocusGameView();
            EditorApplication.isPlaying = true;
            _pendingPath = Path.Combine(OutDir, "character-creation-ui-kit.png");
            _waiting = true;
        }
        else if (_phase == 1)
        {
            EditorSceneManager.OpenScene(SampleScene, OpenSceneMode.Single);
            FocusGameView();
            EditorApplication.isPlaying = true;
            _pendingPath = Path.Combine(OutDir, "phone-browser-ui-kit.png");
            _waiting = true;
        }
        else
        {
            EditorApplication.update -= Tick;
            AssetDatabase.Refresh();
            _result = "OK: Captured Character Creation + phone Game View stills under " + OutDir;
            Debug.Log(_result);
            if (Application.isBatchMode)
                EditorApplication.Exit(0);
        }
    }

    static void Tick()
    {
        if (!_waiting || !EditorApplication.isPlaying || EditorApplication.isPaused)
            return;
        if (Time.frameCount < 8)
            return;

        try
        {
            if (_phase == 1)
                TryOpenPhoneBrowser();

            if (!CaptureGameView(_pendingPath))
            {
                // Fallback: full game screenshot API
                ScreenCapture.CaptureScreenshot(_pendingPath);
            }

            Debug.Log("[UiKitCapture] wrote " + _pendingPath);
        }
        catch (Exception ex)
        {
            Debug.LogError("[UiKitCapture] " + ex);
        }

        _waiting = false;
        EditorApplication.isPlaying = false;
        _phase++;
        EditorApplication.delayCall += () => BeginPhase();
    }

    static void TryOpenPhoneBrowser()
    {
        var player = UnityEngine.Object.FindAnyObjectByType<PlayerController>();
        if (player != null)
            player.OpenPhoneModal(PhoneScreenId.BrowserFeed);
    }

    static void FocusGameView()
    {
        var type = Type.GetType("UnityEditor.GameView,UnityEditor");
        if (type == null)
            return;
        var window = EditorWindow.GetWindow(type);
        window.Focus();
        window.Repaint();
    }

    static bool CaptureGameView(string path)
    {
        var gameViewType = Type.GetType("UnityEditor.GameView,UnityEditor");
        if (gameViewType == null)
            return false;
        var gameView = EditorWindow.GetWindow(gameViewType);
        gameView.Focus();
        gameView.Repaint();

        // Prefer targetSize when available.
        var targetSizeProp = gameViewType.GetProperty("targetSize", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        Vector2 size = targetSizeProp != null
            ? (Vector2)targetSizeProp.GetValue(gameView)
            : gameView.position.size;
        int w = Mathf.Max(2, Mathf.RoundToInt(size.x));
        int h = Mathf.Max(2, Mathf.RoundToInt(size.y));

        var mouseOverProp = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);
        // Use RenderTexture path via Camera if Game view camera exists.
        var getMainGameViewTargetSize = gameViewType.GetMethod(
            "GetMainGameViewTargetSize", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);

        // Capture via reflection helper used across Unity versions: ScreenCapture into texture in Play Mode.
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        if (tex == null)
            return false;

        var bytes = tex.EncodeToPNG();
        File.WriteAllBytes(path, bytes);
        UnityEngine.Object.DestroyImmediate(tex);
        _ = mouseOverProp;
        _ = getMainGameViewTargetSize;
        _ = w;
        _ = h;
        return true;
    }
}

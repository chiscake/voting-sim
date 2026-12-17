using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Play Mode Game-view captures for FPS camera wall/door clipping Self-QA in Home.
/// Menu: Voting Sim → QA → Capture Camera Clip After Shots
/// Batch: xvfb-run … unity -batchmode -force-glcore -executeMethod CameraClipSelfQa.CaptureAfterShots
/// (Do not use -nographics. Omit -quit; this method exits when done.)
/// </summary>
public static class CameraClipSelfQa
{
    private const string HomeScenePath = "Assets/Scenes/Home.unity";
    private const string OutputDir = "/cursor/stores/self/media/camera-clip";

    private static bool s_running;
    private static double s_playRequestedAt;
    private static bool s_spawnedRunner;

    [MenuItem("Voting Sim/QA/Capture Camera Clip After Shots")]
    public static void CaptureAfterShots()
    {
        if (s_running)
        {
            Debug.LogWarning("CameraClipSelfQa: already running.");
            return;
        }

        if (!Directory.Exists(OutputDir))
            Directory.CreateDirectory(OutputDir);

        Debug.Log("CameraClipSelfQa: starting…");
        EditorApplication.delayCall += StartAfterEditorReady;
    }

    private static void StartAfterEditorReady()
    {
        if (EditorApplication.isPlaying)
            EditorApplication.isPlaying = false;

        EditorSceneManager.OpenScene(HomeScenePath, OpenSceneMode.Single);
        Debug.Log("CameraClipSelfQa: Home scene open, requesting Play Mode.");

        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions =
            EnterPlayModeOptions.DisableDomainReload | EnterPlayModeOptions.DisableSceneReload;

        s_running = true;
        s_spawnedRunner = false;
        s_playRequestedAt = EditorApplication.timeSinceStartup;
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += Watchdog;
        EditorApplication.isPlaying = true;
    }

    private static void Watchdog()
    {
        if (!s_running) return;

        // Once playing, spawn the runner from update (safer than playModeStateChanged).
        if (EditorApplication.isPlaying && !s_spawnedRunner)
        {
            s_spawnedRunner = true;
            SpawnRunner();
            return;
        }

        if (EditorApplication.timeSinceStartup - s_playRequestedAt < 180.0) return;

        Debug.LogError("CameraClipSelfQa: timed out waiting for capture to finish.");
        CleanupHooks();
        s_running = false;
        if (Application.isBatchMode)
            EditorApplication.Exit(1);
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        Debug.Log($"CameraClipSelfQa: playModeState={state}");
    }

    private static void SpawnRunner()
    {
        try
        {
            Time.timeScale = 1f;
            Debug.Log("CameraClipSelfQa: spawning runner…");
            var host = new GameObject("CameraClipSelfQaHost");
            Object.DontDestroyOnLoad(host);
            var runner = host.AddComponent<CameraClipSelfQaRunner>();
            if (runner == null)
            {
                Debug.LogError("CameraClipSelfQa: AddComponent<CameraClipSelfQaRunner> returned null.");
                Finish(false);
                return;
            }

            runner.Begin(OutputDir, Finish);
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"CameraClipSelfQa: spawn failed: {ex}");
            Finish(false);
        }
    }

    private static void Finish(bool ok)
    {
        CleanupHooks();
        s_running = false;
        EditorApplication.isPlaying = false;
        Debug.Log(ok
            ? $"CameraClipSelfQa: wrote Game-view after shots to {OutputDir}"
            : "CameraClipSelfQa: failed — see errors above.");

        if (Application.isBatchMode)
            EditorApplication.Exit(ok ? 0 : 1);
    }

    private static void CleanupHooks()
    {
        EditorApplication.update -= Watchdog;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
    }
}

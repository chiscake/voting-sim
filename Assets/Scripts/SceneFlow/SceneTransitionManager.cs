using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Единая точка перехода между сценами, включая затемнение и сцены катсцен.
/// </summary>
public static class SceneTransitionManager
{
    /// <summary>ID точки появления игрока в следующей загружаемой сцене.</summary>
    public static string PendingSpawnPointId { get; private set; }

    /// <summary>Целевая сцена, которую должна загрузить запущенная сцена-катсцена.</summary>
    public static string PendingCutsceneTargetSceneName { get; private set; }

    /// <summary>Точка появления для целевой сцены после завершения катсцены.</summary>
    public static string PendingCutsceneTargetSpawnPointId { get; private set; }

    public static void LoadScene(string sceneName, string spawnPointId = null)
    {
        PendingSpawnPointId = string.IsNullOrEmpty(spawnPointId) ? null : spawnPointId;
        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// Асинхронная загрузка с той же точкой появления. Возвращает <c>null</c>, если сцену нельзя загрузить.
    /// </summary>
    public static AsyncOperation LoadSceneAsync(string sceneName, string spawnPointId = null)
    {
        PendingSpawnPointId = string.IsNullOrEmpty(spawnPointId) ? null : spawnPointId;
        return SceneManager.LoadSceneAsync(sceneName);
    }

    /// <summary>
    /// Затемняет экран, загружает сцену катсцены и передаёт ей целевую сцену со spawn id.
    /// Возвращает <c>false</c>, если сцена катсцены не может быть загружена.
    /// </summary>
    public static bool StartCutscene(
        string cutsceneSceneName,
        string targetSceneName,
        string targetSpawnPointId = null,
        float fadeToBlackSeconds = 0.7f,
        float blackHoldSeconds = 0.15f)
    {
        string trimmedCutscene = string.IsNullOrWhiteSpace(cutsceneSceneName) ? string.Empty : cutsceneSceneName.Trim();
        if (string.IsNullOrEmpty(trimmedCutscene) || !Application.CanStreamedLevelBeLoaded(trimmedCutscene))
        {
            Debug.LogWarning(
                "SceneTransitionManager: сцена катсцены '" + cutsceneSceneName +
                "' не может быть загружена. Проверьте имя и Build Settings.");
            return false;
        }

        PendingCutsceneTargetSceneName = string.IsNullOrWhiteSpace(targetSceneName) ? null : targetSceneName.Trim();
        PendingCutsceneTargetSpawnPointId = string.IsNullOrWhiteSpace(targetSpawnPointId) ? null : targetSpawnPointId.Trim();

        SceneFadeOverlay fade = SceneFadeOverlay.EnsureExists();
        fade.FadeToBlackAndLoadCutscene(trimmedCutscene, fadeToBlackSeconds, blackHoldSeconds);
        return true;
    }

    /// <summary>Возвращает запрошенную точку появления и очищает её.</summary>
    public static string ConsumePendingSpawnPointId()
    {
        string id = PendingSpawnPointId;
        PendingSpawnPointId = null;
        return id;
    }

    /// <summary>Возвращает целевую сцену и точку появления для текущей катсцены и очищает их.</summary>
    public static bool ConsumePendingCutsceneTarget(out string sceneName, out string spawnPointId)
    {
        sceneName = PendingCutsceneTargetSceneName;
        spawnPointId = PendingCutsceneTargetSpawnPointId;
        PendingCutsceneTargetSceneName = null;
        PendingCutsceneTargetSpawnPointId = null;
        return !string.IsNullOrEmpty(sceneName);
    }
}

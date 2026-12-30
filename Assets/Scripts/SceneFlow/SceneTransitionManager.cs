using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Единая точка перехода между сценами. Сюда позже добавятся плавные переходы (fade).
/// </summary>
public static class SceneTransitionManager
{
    /// <summary>ID точки появления игрока в следующей загружаемой сцене.</summary>
    public static string PendingSpawnPointId { get; private set; }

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

    /// <summary>Возвращает запрошенную точку появления и очищает её.</summary>
    public static string ConsumePendingSpawnPointId()
    {
        string id = PendingSpawnPointId;
        PendingSpawnPointId = null;
        return id;
    }
}

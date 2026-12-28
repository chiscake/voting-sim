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

    /// <summary>Возвращает запрошенную точку появления и очищает её.</summary>
    public static string ConsumePendingSpawnPointId()
    {
        string id = PendingSpawnPointId;
        PendingSpawnPointId = null;
        return id;
    }
}

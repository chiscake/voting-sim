using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Точка появления игрока в сцене. Выбор: запрошенный ID перехода → defaultAfterVoting
/// (если бюллетень уже в урне) → isDefault → позиция игрока в сцене.
/// </summary>
public class SceneSpawnPoint : MonoBehaviour
{
    [SerializeField] private string spawnId;
    [SerializeField] private bool isDefault;
    [SerializeField] private bool defaultAfterVoting;
    [Tooltip("When set, the player spawns already seated on this seat without playing the sit-down transition.")]
    [SerializeField] private SitInteractable initialSeat;
    [Tooltip("Upward pitch offset in degrees added to the initial TV aim when spawning seated (positive looks higher; 0 aims at the TV center).")]
    [SerializeField] private float initialLookUpDegrees = 9f;

    private static readonly List<SceneSpawnPoint> ActivePoints = new List<SceneSpawnPoint>();

    public string SpawnId => spawnId;
    public SitInteractable InitialSeat => initialSeat;
    public float InitialLookUpDegrees => initialLookUpDegrees;

    private void OnEnable()
    {
        if (!ActivePoints.Contains(this))
            ActivePoints.Add(this);
    }

    private void OnDisable()
    {
        ActivePoints.Remove(this);
    }

    public static SceneSpawnPoint ResolveForCurrentScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        string requestedId = SceneTransitionManager.ConsumePendingSpawnPointId();

        if (!string.IsNullOrEmpty(requestedId))
        {
            foreach (SceneSpawnPoint point in ActivePoints)
            {
                if (IsInScene(point, activeScene) &&
                    string.Equals(point.spawnId, requestedId, StringComparison.Ordinal))
                    return point;
            }
        }

        if (ElectionPhaseUtility.IsAfterVoting)
        {
            foreach (SceneSpawnPoint point in ActivePoints)
            {
                if (IsInScene(point, activeScene) && point.defaultAfterVoting)
                    return point;
            }
        }

        foreach (SceneSpawnPoint point in ActivePoints)
        {
            if (IsInScene(point, activeScene) && point.isDefault)
                return point;
        }

        return null;
    }

    private static bool IsInScene(SceneSpawnPoint point, Scene scene)
    {
        return point != null && point.gameObject.scene == scene;
    }
}

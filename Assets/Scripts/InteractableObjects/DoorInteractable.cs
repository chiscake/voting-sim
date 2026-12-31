using UnityEngine;

public class DoorInteractable : MonoBehaviour, IInteractable
{
    [Header("Door Mode Settings")]
    [Tooltip("Если включено — дверь загружает новую сцену. Если выключено — просто открывается/закрывается на месте.")]
    [SerializeField] private bool changeScene = false; // Галочка по умолчанию отключена (false)

    [Header("Scene Transition Settings")]
    [SerializeField] private string targetSceneName = "GameScene";
    [Tooltip("ID точки появления игрока (SceneSpawnPoint) в целевой сцене. Пусто — точка по умолчанию.")]
    [SerializeField] private string targetSpawnPointId;
    [Tooltip("В какой фазе прохождения дверью/переходом можно воспользоваться.")]
    [SerializeField] private ElectionPhase allowedPhase = ElectionPhase.Any;

    [Header("Cutscene Transition (Optional)")]
    [Tooltip("Если указано имя сцены катсцены — дверь загружает её с затемнением, а катсцена затем грузит целевую сцену.")]
    [SerializeField] private string cutsceneSceneName;
    [Tooltip("В какой фазе прохождения проигрывается катсцена. В остальных фазах дверь грузит целевую сцену напрямую.")]
    [SerializeField] private ElectionPhase cutsceneAllowedPhase = ElectionPhase.OnlyBeforeVoting;
    [Min(0f)] [SerializeField] private float cutsceneFadeToBlackSeconds = 0.7f;
    [Min(0f)] [SerializeField] private float cutsceneBlackHoldSeconds = 0.15f;

    [Header("Prompts")]
    [SerializeField] private string scenePromptText = "[E] Войти в дверь";
    [SerializeField] private string openPromptText = "[E] Открыть дверь";
    [SerializeField] private string closePromptText = "[E] Закрыть дверь";

    [Header("Door Open Logic (In-World)")]
    [SerializeField] private Animator doorAnimator;
    [SerializeField] private string openTriggerName = "Open";
    [SerializeField] private string closeTriggerName = "Close";

    private bool isOpen = false;
    private bool isTransitioning = false; // Защита от спама при переходе сцены

    private bool IsPhaseAllowed => ElectionPhaseUtility.IsSatisfied(allowedPhase);

    public string GetInteractPrompt()
    {
        if (isTransitioning || !IsPhaseAllowed) return "";

        if (changeScene)
        {
            return scenePromptText;
        }
        else
        {
            return isOpen ? closePromptText : openPromptText;
        }
    }

    public void Interact(PlayerController player)
    {
        if (isTransitioning || !IsPhaseAllowed) return;

        if (changeScene)
        {
            // РЕЖИМ 1: Загрузка новой сцены
            isTransitioning = true;

            if (doorAnimator != null)
            {
                doorAnimator.SetTrigger(openTriggerName);
            }

            if (player != null && player.interactionPromptText != null)
            {
                player.interactionPromptText.text = "";
            }

            if (!string.IsNullOrWhiteSpace(cutsceneSceneName) &&
                ElectionPhaseUtility.IsSatisfied(cutsceneAllowedPhase) &&
                SceneTransitionManager.StartCutscene(
                    cutsceneSceneName,
                    targetSceneName,
                    targetSpawnPointId,
                    cutsceneFadeToBlackSeconds,
                    cutsceneBlackHoldSeconds))
            {
                if (player != null)
                    player.BeginBodyControlLock();
                Debug.Log("Запуск сцены катсцены '" + cutsceneSceneName + "' перед загрузкой: " + targetSceneName);
                return;
            }

            Debug.Log($"Загрузка сцены: {targetSceneName}");
            SceneTransitionManager.LoadScene(targetSceneName, targetSpawnPointId);
        }
        else
        {
            // РЕЖИМ 2: Обычное открытие / закрытие двери
            isOpen = !isOpen;

            if (doorAnimator != null)
            {
                doorAnimator.SetTrigger(isOpen ? openTriggerName : closeTriggerName);
            }
            else
            {
                // Если нет аниматора, просто поворачиваем объект на 90 градусов (простой фоллбэк)
                transform.Rotate(0, isOpen ? 90f : -90f, 0);
            }

            Debug.Log(isOpen ? "Дверь открыта" : "Дверь закрыта");
        }
    }
}

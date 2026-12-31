using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen black fade overlay that survives scene loads (DontDestroyOnLoad).
/// Scripted transitions use it to fade gameplay to black, keep the screen black while loading
/// a cutscene scene underneath, and finally fade to black, load the next scene and reveal it.
/// </summary>
[RequireComponent(typeof(Canvas), typeof(CanvasGroup))]
public class SceneFadeOverlay : MonoBehaviour
{
    // Above the brightness overlay of SettingsManager (999) and the white scene flash (1000).
    private const int SortingOrder = 1001;

    private static SceneFadeOverlay active;

    private CanvasGroup group;
    private Coroutine transitionCoroutine;

    public static SceneFadeOverlay Instance => active;

    /// <summary>Returns the persistent overlay, creating it on first use.</summary>
    public static SceneFadeOverlay EnsureExists()
    {
        if (active != null)
            return active;

        var go = new GameObject(
            "SceneFadeOverlay",
            typeof(Canvas),
            typeof(GraphicRaycaster),
            typeof(CanvasGroup));
        DontDestroyOnLoad(go);
        return go.AddComponent<SceneFadeOverlay>();
    }

    private void Awake()
    {
        if (active != null && active != this)
        {
            Destroy(gameObject);
            return;
        }

        active = this;
        Build();
    }

    public float Alpha
    {
        get { return group != null ? group.alpha : 0f; }
        set
        {
            if (group != null)
                group.alpha = Mathf.Clamp01(value);
        }
    }

    public void SetAlpha(float alpha)
    {
        Alpha = alpha;
    }

    /// <summary>Fades the overlay to <paramref name="targetAlpha"/> (1 = full black) over unscaled time.</summary>
    public IEnumerator FadeTo(float targetAlpha, float seconds)
    {
        if (group == null)
            yield break;

        float start = group.alpha;
        targetAlpha = Mathf.Clamp01(targetAlpha);
        if (seconds <= 0f)
        {
            group.alpha = targetAlpha;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < seconds && group != null)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(start, targetAlpha, Mathf.Clamp01(elapsed / seconds));
            yield return null;
        }

        if (group != null)
            group.alpha = targetAlpha;
    }

    /// <summary>
    /// Fades to black, loads <paramref name="cutsceneSceneName"/> underneath and leaves the screen
    /// black (alpha = 1) so the cutscene scene can reveal its first shot smoothly.
    /// </summary>
    public void FadeToBlackAndLoadCutscene(
        string cutsceneSceneName,
        float fadeSeconds,
        float holdSeconds)
    {
        StopRunningTransition();
        transitionCoroutine = StartCoroutine(
            FadeToBlackAndLoadCutsceneRoutine(cutsceneSceneName, fadeSeconds, holdSeconds));
    }

    /// <summary>
    /// Fades to black, starts loading <paramref name="sceneName"/> underneath, activates it, reveals
    /// the new scene and destroys the overlay. Runs on this persistent object so it survives the unload.
    /// </summary>
    public void FadeToBlackAndLoadScene(
        string sceneName,
        string spawnPointId,
        float fadeSeconds,
        float holdSeconds,
        float revealSeconds)
    {
        StopRunningTransition();
        transitionCoroutine = StartCoroutine(
            FadeToBlackAndLoadRoutine(sceneName, spawnPointId, fadeSeconds, holdSeconds, revealSeconds));
    }

    private void StopRunningTransition()
    {
        if (transitionCoroutine != null)
        {
            StopCoroutine(transitionCoroutine);
            transitionCoroutine = null;
        }
    }

    private IEnumerator FadeToBlackAndLoadCutsceneRoutine(
        string cutsceneSceneName,
        float fadeSeconds,
        float holdSeconds)
    {
        yield return FadeTo(1f, fadeSeconds);
        if (holdSeconds > 0f)
            yield return new WaitForSecondsRealtime(holdSeconds);

        AsyncOperation load = SceneTransitionManager.LoadSceneAsync(cutsceneSceneName);
        if (load == null)
        {
            Debug.LogError("SceneFadeOverlay: SceneTransitionManager could not start loading cutscene '" + cutsceneSceneName + "'.", this);
            transitionCoroutine = null;
            Destroy(gameObject);
            yield break;
        }

        load.allowSceneActivation = false;
        while (load.progress < 0.9f)
            yield return null;

        load.allowSceneActivation = true;
        while (!load.isDone)
            yield return null;

        transitionCoroutine = null;
    }

    private IEnumerator FadeToBlackAndLoadRoutine(
        string sceneName,
        string spawnPointId,
        float fadeSeconds,
        float holdSeconds,
        float revealSeconds)
    {
        yield return FadeTo(1f, fadeSeconds);
        if (holdSeconds > 0f)
            yield return new WaitForSecondsRealtime(holdSeconds);

        AsyncOperation load = SceneTransitionManager.LoadSceneAsync(sceneName, spawnPointId);
        if (load == null)
        {
            Debug.LogError("SceneFadeOverlay: SceneTransitionManager could not start loading '" + sceneName + "'.", this);
            transitionCoroutine = null;
            Destroy(gameObject);
            yield break;
        }

        // Keep the black frame on screen until the new scene is ready, then activate it underneath.
        load.allowSceneActivation = false;
        while (load.progress < 0.9f)
            yield return null;

        load.allowSceneActivation = true;
        while (!load.isDone)
            yield return null;

        // The first frames of a new scene are long; skip them before fading.
        yield return null;
        yield return null;

        yield return FadeTo(0f, revealSeconds);
        transitionCoroutine = null;
        Destroy(gameObject);
    }

    private void Build()
    {
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.interactable = false;
        group.blocksRaycasts = false;

        if (transform.childCount > 0)
            return;

        var black = new GameObject("Black", typeof(RectTransform), typeof(Image));
        black.transform.SetParent(transform, false);

        var rect = (RectTransform)black.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        var image = black.GetComponent<Image>();
        image.color = Color.black;
        image.raycastTarget = false;
    }

    private void OnDestroy()
    {
        if (active == this)
            active = null;
    }
}

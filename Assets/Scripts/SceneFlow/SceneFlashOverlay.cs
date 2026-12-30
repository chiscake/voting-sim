using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Camera-flash transition: turns the screen white, loads the next scene underneath and fades out there.
/// </summary>
public class SceneFlashOverlay : MonoBehaviour
{
    private const float FlashInSeconds = 0.08f;
    private const float MinHoldSeconds = 0.2f;
    private const float FadeOutSeconds = 0.3f;
    // Above the brightness overlay of SettingsManager (999).
    private const int SortingOrder = 1000;

    private static SceneFlashOverlay _active;

    private CanvasGroup _group;

    public static void Run(Action underWhite, string sceneName, string spawnPointId = null)
    {
        if (_active != null)
            return;

        var go = new GameObject("SceneFlashOverlay", typeof(Canvas), typeof(GraphicRaycaster), typeof(CanvasGroup));
        DontDestroyOnLoad(go);
        _active = go.AddComponent<SceneFlashOverlay>();
        _active.Build();
        _active.StartCoroutine(_active.Play(underWhite, sceneName, spawnPointId));
    }

    private void Build()
    {
        var canvas = GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;

        _group = GetComponent<CanvasGroup>();
        _group.alpha = 0f;

        var white = new GameObject("White", typeof(RectTransform), typeof(Image));
        white.transform.SetParent(transform, false);
        var rect = (RectTransform)white.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        white.GetComponent<Image>().color = Color.white;
    }

    private IEnumerator Play(Action underWhite, string sceneName, string spawnPointId)
    {
        yield return Fade(0f, 1f, FlashInSeconds);
        // Let the white frame reach the screen before any heavy work.
        yield return null;

        try
        {
            underWhite?.Invoke();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }

        float holdUntil = Time.unscaledTime + MinHoldSeconds;
        AsyncOperation load = SceneTransitionManager.LoadSceneAsync(sceneName, spawnPointId);
        if (load == null)
        {
            Destroy(gameObject);
            yield break;
        }

        load.allowSceneActivation = false;
        while (load.progress < 0.9f || Time.unscaledTime < holdUntil)
            yield return null;

        load.allowSceneActivation = true;
        while (!load.isDone)
            yield return null;

        // The first frames of a new scene are long; skip them before fading.
        yield return null;
        yield return null;
        yield return Fade(1f, 0f, FadeOutSeconds);
        Destroy(gameObject);
    }

    private IEnumerator Fade(float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds; t += Mathf.Min(Time.unscaledDeltaTime, 1f / 30f))
        {
            _group.alpha = Mathf.Lerp(from, to, t / seconds);
            yield return null;
        }

        _group.alpha = to;
    }

    private void OnDestroy()
    {
        if (_active == this)
            _active = null;
    }
}

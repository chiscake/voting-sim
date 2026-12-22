using UnityEngine;

/// <summary>
/// Keeps the HUD crosshair on an integer pixel square. CanvasScaler
/// "Scale With Screen Size" yields a fractional scale, so a square
/// RectTransform can rasterize one pixel wider or taller depending on
/// how its edges land on the screen grid.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class CrosshairPixelSnap : MonoBehaviour
{
    private RectTransform rect;
    private Canvas canvas;
    private Vector2 authoredSize;
    private int lastScreenWidth;
    private int lastScreenHeight;
    private float lastScale;
    private bool hasAuthoredSize;

    private void Awake()
    {
        Cache();
    }

    private void OnEnable()
    {
        Cache();
        Canvas.willRenderCanvases += Apply;
        Apply();
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= Apply;
    }

    private void Cache()
    {
        if (rect == null)
            rect = GetComponent<RectTransform>();
        if (canvas == null)
            canvas = GetComponentInParent<Canvas>();
        if (!hasAuthoredSize && rect != null)
        {
            authoredSize = rect.sizeDelta;
            hasAuthoredSize = true;
        }
    }

    private void Apply()
    {
        Cache();
        if (rect == null)
            return;

        float scale = GetScale();
        if (Screen.width == lastScreenWidth
            && Screen.height == lastScreenHeight
            && Mathf.Approximately(scale, lastScale))
            return;

        int pixelSize = Mathf.Max(1, Mathf.RoundToInt(authoredSize.x * scale));
        float canvasSize = pixelSize / scale;
        rect.sizeDelta = new Vector2(canvasSize, canvasSize);

        // Integer division keeps both axes on the same pixel span even when
        // screen width and height have opposite parity.
        int left = (Screen.width - pixelSize) / 2;
        int bottom = (Screen.height - pixelSize) / 2;
        float snappedCenterX = left + pixelSize * 0.5f;
        float snappedCenterY = bottom + pixelSize * 0.5f;
        rect.anchoredPosition = new Vector2(
            (snappedCenterX - Screen.width * 0.5f) / scale,
            (snappedCenterY - Screen.height * 0.5f) / scale);

        lastScreenWidth = Screen.width;
        lastScreenHeight = Screen.height;
        lastScale = scale;
    }

    private float GetScale()
    {
        if (canvas != null && canvas.scaleFactor > 0.0001f)
            return canvas.scaleFactor;
        return 1f;
    }
}

using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Clickable link printed on a menu sheet (credits). Hover shows the same translucent highlight as menu rows;
/// a click opens <see cref="Url"/> in the browser. Hit testing is done by <see cref="MenuPaperController"/>.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class MenuPaperLink : MonoBehaviour
{
    [SerializeField] private string url;
    [SerializeField] private Graphic highlight;
    [SerializeField] private float fadeDuration = 0.08f;

    private bool _hovered;
    private float _alpha;

    public string Url => url;

    public void SetUrl(string value)
    {
        url = value ?? string.Empty;
    }

    private void Awake()
    {
        Apply();
    }

    private void OnDisable()
    {
        _hovered = false;
        _alpha = 0f;
        Apply();
    }

    public void SetHovered(bool hovered)
    {
        _hovered = hovered;
    }

    public void Open()
    {
        if (!string.IsNullOrWhiteSpace(url))
            Application.OpenURL(url);
    }

    private void Update()
    {
        float step = fadeDuration > 0.001f ? Time.unscaledDeltaTime / fadeDuration : 1f;
        float alpha = Mathf.MoveTowards(_alpha, _hovered ? 1f : 0f, step);
        if (Mathf.Approximately(alpha, _alpha))
            return;

        _alpha = alpha;
        Apply();
    }

    private void Apply()
    {
        if (highlight != null)
            highlight.canvasRenderer.SetAlpha(_alpha);
    }
}

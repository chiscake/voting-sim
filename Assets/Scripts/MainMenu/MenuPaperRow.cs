using UnityEngine;
using UnityEngine.UI;

public enum MenuRowAction
{
    Play,
    Settings,
    Credits,
    Exit,
    ConfirmExit,
    Back
}

/// <summary>
/// One ballot-style line printed on a menu sheet: label, checkbox and a pen tick drawn on focus.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class MenuPaperRow : MonoBehaviour
{
    [SerializeField] private MenuRowAction action;
    [SerializeField] private Graphic highlight;
    [SerializeField] private Graphic[] strokes;
    [SerializeField] private RoundedCheckGraphic check;
    [SerializeField] private float drawDuration = 0.15f;

    private float[] _strokeLengths;
    private float _totalLength;
    private float _draw;
    private float _alpha;
    private bool _focused;

    public MenuRowAction Action => action;

    private void Awake()
    {
        int count = strokes != null ? strokes.Length : 0;
        _strokeLengths = new float[count];
        for (int i = 0; i < count; i++)
        {
            _strokeLengths[i] = strokes[i].rectTransform.sizeDelta.y;
            _totalLength += _strokeLengths[i];
        }

        Apply();
    }

    public void SetFocused(bool focused)
    {
        _focused = focused;
    }

    private void Update()
    {
        float step = drawDuration > 0.001f ? Time.unscaledDeltaTime / drawDuration : 1f;
        float draw = _draw;
        float alpha = Mathf.MoveTowards(_alpha, _focused ? 1f : 0f, step);
        if (_focused)
            draw = Mathf.MoveTowards(draw, 1f, step);
        else if (alpha <= 0f)
            draw = 0f;

        if (Mathf.Approximately(draw, _draw) && Mathf.Approximately(alpha, _alpha))
            return;

        _draw = draw;
        _alpha = alpha;
        Apply();
    }

    // Strokes are drawn one after another, like a single pen movement.
    private void Apply()
    {
        if (highlight != null)
            highlight.canvasRenderer.SetAlpha(_alpha);

        if (check != null)
        {
            check.Progress = _draw;
            check.canvasRenderer.SetAlpha(_draw > 0f ? _alpha : 0f);
        }

        float remaining = _draw * _totalLength;
        for (int i = 0; strokes != null && i < strokes.Length; i++)
        {
            float length = Mathf.Clamp(remaining, 0f, _strokeLengths[i]);
            remaining -= length;
            RectTransform rt = strokes[i].rectTransform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, length);
            strokes[i].canvasRenderer.SetAlpha(length > 0f ? _alpha : 0f);
        }
    }
}

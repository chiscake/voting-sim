using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Tactile lip button: Primary / Secondary / Success / Danger × Normal / Hover / Pressed.
/// Lip is a sibling Image offset below the face (y = 4 normal, y = 1 pressed); face sinks 3px when pressed.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class VsButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private VsButtonVariant variant = VsButtonVariant.Primary;
    [SerializeField] private Image faceImage;
    [SerializeField] private Image lipImage;
    [SerializeField] private TextMeshProUGUI label;
    [SerializeField] private Button button;
    [SerializeField] private RectTransform faceRect;

    private VsButtonVisualState _state = VsButtonVisualState.Normal;
    private Vector2 _faceRestPos;
    private bool _hasRestPos;
    private bool _pointerInside;

    private void Awake()
    {
        CacheRefs();
        CaptureRest();
        ApplyVisual();
    }

    private void OnEnable()
    {
        CacheRefs();
        CaptureRest();
        ApplyVisual();
    }

    private void OnValidate()
    {
        CacheRefs();
        ApplyVisual();
    }

    public void Configure(VsUiTheme uiTheme, VsButtonVariant buttonVariant, string text = null)
    {
        theme = uiTheme;
        variant = buttonVariant;
        CacheRefs();
        if (text != null && label != null)
            label.text = text;
        CaptureRest();
        ApplyVisual();
    }

    public void SetLabel(string text)
    {
        if (label != null)
            label.text = text;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _pointerInside = true;
        if (!IsInteractable())
            return;
        if (_state != VsButtonVisualState.Pressed)
            SetState(VsButtonVisualState.Hover);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _pointerInside = false;
        SetState(VsButtonVisualState.Normal);
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (!IsInteractable())
            return;
        SetState(VsButtonVisualState.Pressed);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (!IsInteractable())
        {
            SetState(VsButtonVisualState.Normal);
            return;
        }

        SetState(_pointerInside ? VsButtonVisualState.Hover : VsButtonVisualState.Normal);
    }

    private bool IsInteractable()
    {
        return button == null || button.interactable;
    }

    private void SetState(VsButtonVisualState state)
    {
        _state = state;
        ApplyVisual();
    }

    private void CacheRefs()
    {
        if (faceRect == null)
            faceRect = transform.Find("Face") as RectTransform;
        if (faceImage == null && faceRect != null)
            faceImage = faceRect.GetComponent<Image>();
        if (lipImage == null)
        {
            var lip = transform.Find("Lip");
            if (lip != null)
                lipImage = lip.GetComponent<Image>();
        }

        if (label == null)
            label = GetComponentInChildren<TextMeshProUGUI>(true);
        if (button == null)
            button = GetComponent<Button>();
    }

    private void CaptureRest()
    {
        if (faceRect == null)
            return;
        _faceRestPos = faceRect.anchoredPosition;
        _hasRestPos = true;
    }

    private void ApplyVisual()
    {
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null)
            return;

        bool pressed = _state == VsButtonVisualState.Pressed;
        if (faceImage != null)
        {
            faceImage.color = t.FaceColor(variant, _state);
            if (t.roundedSprite != null)
                faceImage.sprite = t.roundedSprite;
            faceImage.type = Image.Type.Sliced;
        }

        if (lipImage != null)
        {
            lipImage.color = t.LipColor(variant, pressed);
            if (t.roundedSprite != null)
                lipImage.sprite = t.roundedSprite;
            lipImage.type = Image.Type.Sliced;
            var lipRt = lipImage.rectTransform;
            var face = faceRect != null ? faceRect : (RectTransform)transform;
            lipRt.anchorMin = face.anchorMin;
            lipRt.anchorMax = face.anchorMax;
            lipRt.pivot = face.pivot;
            lipRt.sizeDelta = face.sizeDelta;
            float lipY = pressed ? t.lipOffsetPressed : t.lipOffsetNormal;
            Vector2 basePos = _hasRestPos ? _faceRestPos : face.anchoredPosition;
            lipRt.anchoredPosition = new Vector2(basePos.x, basePos.y - lipY);
        }

        if (faceRect != null && _hasRestPos)
        {
            float sink = pressed ? t.buttonPressSink : 0f;
            faceRect.anchoredPosition = new Vector2(_faceRestPos.x, _faceRestPos.y - sink);
        }

        if (label != null)
        {
            if (t.fontButton != null)
            {
                label.font = t.fontButton;
                label.fontSharedMaterial = t.fontButton.material;
            }

            label.fontSize = t.buttonSize;
            label.characterSpacing = t.buttonTracking;
            label.color = t.LabelColor(variant);
            label.alignment = TextAlignmentOptions.Center;
        }

        if (button != null)
        {
            var colors = button.colors;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0f;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.pressedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
            button.colors = colors;
            button.transition = Selectable.Transition.ColorTint;
            if (faceImage != null)
                button.targetGraphic = faceImage;
        }
    }

#if UNITY_EDITOR
    public void EditorWire(VsUiTheme uiTheme, VsButtonVariant buttonVariant, Image face, Image lip, TextMeshProUGUI tmp, Button btn)
    {
        theme = uiTheme;
        variant = buttonVariant;
        faceImage = face;
        lipImage = lip;
        label = tmp;
        button = btn;
        faceRect = face != null ? face.rectTransform : null;
        CaptureRest();
        ApplyVisual();
    }
#endif
}

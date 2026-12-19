using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Keeps Character Creation chrome anchored to the viewport: form panel on the right with
/// vertical margins, preview navigation on the left. Re-applies when the root rect resizes.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public class VsCharacterCreationUILayout : MonoBehaviour
{
    [Header("Panels")]
    [SerializeField] private RectTransform formWindow;
    [SerializeField] private RectTransform previousButton;
    [SerializeField] private RectTransform nextButton;

    [Header("Metrics")]
    [SerializeField] private float rightMargin = 48f;
    [SerializeField] private float formWidth = 420f;
    [SerializeField] private float verticalMargin = 48f;
    [SerializeField] private float navButtonWidth = 140f;
    [SerializeField] private float navButtonHeight = 52f;
    [SerializeField] private float navCenterX = 0.34f;
    [SerializeField] private float navCenterY = 0.22f;

    [Header("Form column")]
    [SerializeField] private VsUiTheme theme;

    private RectTransform _root;
    private VerticalLayoutGroup _formLayout;

    private void Awake()
    {
        _root = (RectTransform)transform;
        CacheRefs();
        EnsureFormLayout();
        ApplyLayout();
    }

    private void OnRectTransformDimensionsChange()
    {
        if (_root == null)
            _root = (RectTransform)transform;
        ApplyLayout();
    }

    private void CacheRefs()
    {
        if (formWindow == null)
            formWindow = transform.Find("FormWindow") as RectTransform;
        if (previousButton == null)
            previousButton = transform.Find("PreviousButton") as RectTransform;
        if (nextButton == null)
            nextButton = transform.Find("NextButton") as RectTransform;
        if (theme == null)
            theme = VsUiTheme.Active;
    }

    private void EnsureFormLayout()
    {
        if (formWindow == null)
            return;

        var img = formWindow.GetComponent<Image>();
        if (img != null)
            img.raycastTarget = false;

        _formLayout = formWindow.GetComponent<VerticalLayoutGroup>();
        if (_formLayout == null)
            _formLayout = formWindow.gameObject.AddComponent<VerticalLayoutGroup>();

        float pad = theme != null ? theme.spaceLg : 24f;
        float gap = theme != null ? theme.spaceMd : 16f;
        _formLayout.padding = new RectOffset((int)pad, (int)pad, (int)pad, (int)pad);
        _formLayout.spacing = gap;
        _formLayout.childAlignment = TextAnchor.UpperCenter;
        _formLayout.childControlWidth = true;
        _formLayout.childControlHeight = true;
        _formLayout.childForceExpandWidth = true;
        _formLayout.childForceExpandHeight = false;

        ConfigureFormChild(formWindow.Find("LastName"), 48f);
        ConfigureFormChild(formWindow.Find("FirstName"), 48f);
        ConfigureFormChild(formWindow.Find("Sex"), 52f);
        ConfigureFormChild(formWindow.Find("DoneButton"), 52f);
        EnsureSexToggleRow(formWindow.Find("Sex"));
    }

    private void EnsureSexToggleRow(Transform sexRow)
    {
        if (sexRow == null)
            return;

        var layout = sexRow.GetComponent<HorizontalLayoutGroup>();
        if (layout == null)
            layout = sexRow.gameObject.AddComponent<HorizontalLayoutGroup>();

        float gap = theme != null ? theme.spaceSm : 10f;
        layout.spacing = gap;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = true;
        layout.padding = new RectOffset(0, 0, 0, 0);
    }

    private static void ConfigureFormChild(Transform child, float height)
    {
        if (child == null)
            return;

        var rt = child as RectTransform;
        if (rt != null)
        {
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(0f, height);
        }

        var le = child.GetComponent<LayoutElement>();
        if (le == null)
            le = child.gameObject.AddComponent<LayoutElement>();
        le.minHeight = height;
        le.preferredHeight = height;
        le.flexibleHeight = 0f;
    }

#if UNITY_EDITOR
    public void EditorApply(VsUiTheme uiTheme)
    {
        if (uiTheme != null)
            theme = uiTheme;
        CacheRefs();
        EnsureFormLayout();
        ApplyLayout();
    }
#endif

    public void ApplyLayout()
    {
        CacheRefs();
        if (formWindow != null)
        {
            formWindow.anchorMin = new Vector2(1f, 0f);
            formWindow.anchorMax = new Vector2(1f, 1f);
            formWindow.pivot = new Vector2(1f, 0.5f);
            formWindow.offsetMin = new Vector2(-(formWidth + rightMargin), verticalMargin);
            formWindow.offsetMax = new Vector2(-rightMargin, -verticalMargin);
        }

        LayoutNavButton(previousButton, -navButtonWidth * 0.5f - 8f);
        LayoutNavButton(nextButton, navButtonWidth * 0.5f + 8f);
    }

    private void LayoutNavButton(RectTransform button, float xOffset)
    {
        if (button == null || _root == null)
            return;

        float px = _root.rect.width * navCenterX + xOffset;
        float py = _root.rect.height * navCenterY;

        button.anchorMin = new Vector2(0f, 0f);
        button.anchorMax = new Vector2(0f, 0f);
        button.pivot = new Vector2(0.5f, 0.5f);
        button.sizeDelta = new Vector2(navButtonWidth, navButtonHeight);
        button.anchoredPosition = new Vector2(px, py);
    }
}
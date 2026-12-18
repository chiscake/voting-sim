using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Kit toggle track + thumb with Nunito caption label.
/// </summary>
[DisallowMultipleComponent]
public class VsToggle : MonoBehaviour
{
    [SerializeField] private VsUiTheme theme;
    [SerializeField] private Toggle toggle;
    [SerializeField] private Image track;
    [SerializeField] private Image thumb;
    [SerializeField] private TextMeshProUGUI label;

    private void Awake()
    {
        if (toggle != null)
            toggle.onValueChanged.AddListener(_ => Apply());
        Apply();
    }

    private void OnDestroy()
    {
        if (toggle != null)
            toggle.onValueChanged.RemoveListener(_ => Apply());
    }

    private void OnValidate() => Apply();

    public void Configure(VsUiTheme uiTheme, Toggle tgl, Image trackImage, Image thumbImage, TextMeshProUGUI caption)
    {
        theme = uiTheme;
        toggle = tgl;
        track = trackImage;
        thumb = thumbImage;
        label = caption;
        Apply();
    }

    public void Apply()
    {
        var t = theme != null ? theme : VsUiTheme.Active;
        if (t == null)
            return;

        bool on = toggle != null && toggle.isOn;
        if (track != null)
        {
            track.color = on ? t.bgPrimary : t.bgMuted;
            if (t.roundedSprite != null)
            {
                track.sprite = t.roundedSprite;
                track.type = Image.Type.Sliced;
            }
        }

        if (thumb != null)
        {
            thumb.color = t.bgSurface;
            if (t.roundedSprite != null)
            {
                thumb.sprite = t.roundedSprite;
                thumb.type = Image.Type.Sliced;
            }

            var rt = thumb.rectTransform;
            rt.anchorMin = new Vector2(on ? 1f : 0f, 0.5f);
            rt.anchorMax = new Vector2(on ? 1f : 0f, 0.5f);
            rt.pivot = new Vector2(on ? 1f : 0f, 0.5f);
            rt.anchoredPosition = new Vector2(on ? -4f : 4f, 0f);
        }

        if (label != null)
        {
            if (t.fontCaption != null)
            {
                label.font = t.fontCaption;
                label.fontSharedMaterial = t.fontCaption.material;
            }

            label.fontSize = t.captionSize;
            label.color = t.textPrimary;
        }
    }
}

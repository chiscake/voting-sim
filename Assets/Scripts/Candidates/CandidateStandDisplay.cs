using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CandidateStandDisplay : MonoBehaviour
{
    [SerializeField] private int slotIndex;
    [SerializeField] private Renderer portraitRenderer;
    [SerializeField] private Image portraitUiImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text bioText;

    private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");

    private void OnEnable()
    {
        if (ElectionSession.Instance != null)
        {
            ElectionSession.Instance.EnsureSelection();
            ElectionSession.Instance.SelectionChanged += Refresh;
        }
        CandidatePortraitProvider.PortraitsChanged += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        if (ElectionSession.Instance != null)
            ElectionSession.Instance.SelectionChanged -= Refresh;
        CandidatePortraitProvider.PortraitsChanged -= Refresh;
    }

    public void Refresh()
    {
        CandidateData data = null;
        var list = ElectionSession.Instance != null
            ? ElectionSession.Instance.SelectedCandidates
            : null;

        if (list != null && slotIndex >= 0 && slotIndex < list.Count)
            data = list[slotIndex];

        if (nameText != null)
            nameText.text = data != null ? data.DisplayName : string.Empty;
        if (bioText != null)
            bioText.text = data != null ? data.BallotBio : string.Empty;

        Sprite sprite = data != null ? CandidatePortraitProvider.GetSprite(data) : null;
        if (portraitUiImage != null)
        {
            portraitUiImage.sprite = sprite;
            portraitUiImage.enabled = sprite != null;
        }

        if (portraitRenderer != null && sprite != null)
        {
            var mat = portraitRenderer.material;
            if (mat.HasProperty(BaseMapId))
                mat.SetTexture(BaseMapId, sprite.texture);
            else if (mat.HasProperty("_MainTex"))
                mat.SetTexture("_MainTex", sprite.texture);
        }

        gameObject.name = data != null
            ? $"CandidateStand_{slotIndex}_{data.Id}"
            : $"CandidateStand_{slotIndex}_Empty";
    }

#if UNITY_EDITOR
    public void EditorSetSlotIndex(int index)
    {
        slotIndex = index;
    }

    public void EditorAssign(Renderer portraitWorld, Image portraitUi, TMP_Text name, TMP_Text bio)
    {
        portraitRenderer = portraitWorld;
        portraitUiImage = portraitUi;
        nameText = name;
        bioText = bio;
    }
#endif
}

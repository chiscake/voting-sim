using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CandidateFeedCardView : MonoBehaviour
{
    [SerializeField] private Image portraitImage;
    [SerializeField] private TMP_Text nameText;
    [SerializeField] private TMP_Text bioText;

    public void Bind(CandidateData data)
    {
        if (data == null)
            return;
        if (portraitImage != null)
            portraitImage.sprite = data.Portrait;
        if (nameText != null)
            nameText.text = data.DisplayName;
        if (bioText != null)
            bioText.text = data.Biography;
    }

#if UNITY_EDITOR
    public void EditorAssign(Image portrait, TMP_Text name, TMP_Text bio)
    {
        portraitImage = portrait;
        nameText = name;
        bioText = bio;
    }
#endif
}

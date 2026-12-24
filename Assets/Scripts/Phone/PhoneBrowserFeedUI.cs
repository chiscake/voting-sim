using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PhoneBrowserFeedUI : MonoBehaviour
{
    [SerializeField] private Transform contentRoot;
    [SerializeField] private CandidateFeedCardView candidateCardPrefab;
    [SerializeField] private GameObject introCardPrefab;
    [TextArea(2, 8)]
    [SerializeField] private string introTitle = "Выборы уже сегодня!";
    [TextArea(3, 12)]
    [SerializeField] private string introBody =
        "Познакомьтесь с кандидатами, которые участвуют в голосовании. Прочитайте их программы и решите, кому вы доверяете — в бюллетене они будут указаны в том же порядке.";

    private readonly List<GameObject> _spawned = new List<GameObject>();

    private void OnEnable()
    {
        if (ElectionSession.Instance != null)
        {
            ElectionSession.Instance.EnsureSelection();
            ElectionSession.Instance.SelectionChanged += Rebuild;
        }

        Rebuild();
    }

    private void OnDisable()
    {
        if (ElectionSession.Instance != null)
            ElectionSession.Instance.SelectionChanged -= Rebuild;
    }

    private void Rebuild()
    {
        ClearSpawned();

        // Remove leftover baked Article children from older prefab builds.
        if (contentRoot != null)
        {
            for (int i = contentRoot.childCount - 1; i >= 0; i--)
                Destroy(contentRoot.GetChild(i).gameObject);
        }

        SpawnIntro();
        SpawnCandidates();
    }

    private string BuildIntroText()
    {
        return string.IsNullOrEmpty(introTitle) ? introBody : "<b>" + introTitle + "</b>\n\n" + introBody;
    }

    private void SpawnIntro()
    {
        if (contentRoot == null)
            return;

        if (introCardPrefab != null)
        {
            var go = Instantiate(introCardPrefab, contentRoot);
            var tmp = go.GetComponentInChildren<TMP_Text>();
            if (tmp != null)
                tmp.text = BuildIntroText();
            _spawned.Add(go);
            return;
        }

        // Fallback: build a simple TMP block without prefab.
        var card = new GameObject("IntroArticle", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        card.transform.SetParent(contentRoot, false);
        card.GetComponent<Image>().color = Color.white;
        var le = card.GetComponent<LayoutElement>();
        le.minHeight = 280f;
        le.preferredHeight = 320f;
        var textGo = new GameObject("Body", typeof(RectTransform));
        textGo.transform.SetParent(card.transform, false);
        var tmpText = textGo.AddComponent<TextMeshProUGUI>();
        tmpText.text = BuildIntroText();
        var theme = VsUiTheme.Active;
        if (theme != null && theme.fontBody != null)
        {
            tmpText.font = theme.fontBody;
            tmpText.fontSharedMaterial = theme.fontBody.material;
            float phoneScale = theme.phoneFontScale > 0.01f ? theme.phoneFontScale : 1f;
            tmpText.fontSize = theme.bodySize * phoneScale;
            tmpText.color = theme.textSecondary;
        }
        else
        {
            tmpText.fontSize = 16f;
            tmpText.color = new Color(0.12f, 0.12f, 0.14f, 1f);
        }
        var rt = textGo.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(24f, 24f);
        rt.offsetMax = new Vector2(-24f, -24f);
        _spawned.Add(card);
    }

    private void SpawnCandidates()
    {
        if (contentRoot == null || candidateCardPrefab == null)
            return;

        IReadOnlyList<CandidateData> selected = ElectionSession.Instance != null
            ? ElectionSession.Instance.SelectedCandidates
            : System.Array.Empty<CandidateData>();

        for (int i = 0; i < selected.Count; i++)
        {
            var card = Instantiate(candidateCardPrefab, contentRoot);
            card.Bind(selected[i]);
            _spawned.Add(card.gameObject);
        }
    }

    private void ClearSpawned()
    {
        for (int i = 0; i < _spawned.Count; i++)
        {
            if (_spawned[i] != null)
                Destroy(_spawned[i]);
        }
        _spawned.Clear();
    }

#if UNITY_EDITOR
    public void EditorAssign(Transform content, CandidateFeedCardView cardPrefab, GameObject introPrefab)
    {
        contentRoot = content;
        candidateCardPrefab = cardPrefab;
        introCardPrefab = introPrefab;
    }
#endif
}

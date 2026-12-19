using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// World-space Belarus data page on the openable passport. Text is built at runtime
/// so the Shared prefab stays a thin wrapper around the FBX.
/// </summary>
[DefaultExecutionOrder(50)]
public class PassportDataPage : MonoBehaviour
{
    [SerializeField] private Font sansFont;
    [SerializeField] private Font sansBoldFont;
    [SerializeField] private Font mrzFont;
    [SerializeField] [Range(0.5f, 1f)] private float showAtProgress = 0.92f;

    private PassportOpenable _openable;
    private Canvas _dataCanvas;
    private Canvas _leftCanvas;
    private Image _photo;
    private TextMeshProUGUI _type;
    private TextMeshProUGUI _code;
    private TextMeshProUGUI _passportNo;
    private TextMeshProUGUI _surname;
    private TextMeshProUGUI _given;
    private TextMeshProUGUI _nationality;
    private TextMeshProUGUI _dob;
    private TextMeshProUGUI _id;
    private TextMeshProUGUI _sex;
    private TextMeshProUGUI _pob;
    private TextMeshProUGUI _issue;
    private TextMeshProUGUI _authority;
    private TextMeshProUGUI _expiry;
    private TextMeshProUGUI _mrz;
    private TMP_FontAsset _sans;
    private TMP_FontAsset _bold;
    private TMP_FontAsset _mrzFace;
    private bool _built;

    private static readonly Color Ink = new Color(0.08f, 0.09f, 0.12f, 1f);
    private static readonly Color LabelInk = new Color(0.18f, 0.2f, 0.24f, 1f);

    public void ConfigureFonts(Font sans, Font bold, Font mrz)
    {
        sansFont = sans;
        sansBoldFont = bold;
        mrzFont = mrz;
    }

    private void Awake()
    {
        _openable = GetComponent<PassportOpenable>();
        EnsureBuilt();
        Refresh();
        ApplyVisibility();
    }

    private void LateUpdate()
    {
        ApplyVisibility();
        if (_dataCanvas != null && _dataCanvas.gameObject.activeSelf)
            RefreshPhotoOnly();
    }

    public void Refresh()
    {
        EnsureBuilt();
        PassportFields.Fill(
            _type, _code, _passportNo, _surname, _given, _nationality,
            _dob, _id, _sex, _pob, _issue, _authority, _expiry, _photo, _mrz, null);

        PlayerData player = PlayerData.Instance;
        if (_pob != null && player != null && !string.IsNullOrEmpty(player.placeOfBirth))
            _pob.text = player.placeOfBirth;
    }

    private void RefreshPhotoOnly()
    {
        if (_photo == null)
            return;
        PlayerData player = PlayerData.Instance;
        Sprite portrait = player != null ? player.ResolvePortrait() : null;
        if (portrait != null && _photo.sprite != portrait)
            _photo.sprite = portrait;
    }

    private void ApplyVisibility()
    {
        bool show = _openable == null || _openable.Progress >= showAtProgress;
        if (_dataCanvas != null)
            _dataCanvas.gameObject.SetActive(show);
        if (_leftCanvas != null)
            _leftCanvas.gameObject.SetActive(show);
    }

    private void EnsureBuilt()
    {
        if (_built)
            return;

        ResolveFonts();
        Transform pageRight = FindDeep(transform, "PageRight");
        Transform pageLeft = FindDeep(transform, "PageLeft");
        if (pageRight == null)
        {
            Debug.LogError("PassportDataPage: PageRight missing", this);
            return;
        }

        _dataCanvas = BuildPageCanvas(pageRight, "PassportDataCanvas", printedFacePositiveY: true);
        BuildDataLayout(_dataCanvas.transform);

        if (pageLeft != null)
        {
            _leftCanvas = BuildPageCanvas(pageLeft, "PassportLeftCanvas", printedFacePositiveY: false);
            BuildLeftLayout(_leftCanvas.transform);
        }

        _built = true;
    }

    private void ResolveFonts()
    {
        if (sansFont == null)
            sansFont = FindFont("Nunito-Regular") ?? FindFont("Nunito");
        if (sansBoldFont == null)
            sansBoldFont = FindFont("Nunito-Bold") ?? sansFont;
        if (mrzFont == null)
            mrzFont = FindFont("LiberationMono-Regular") ?? FindFont("LiberationMono") ?? sansFont;

        _sans = PassportFonts.CreateFrom(sansFont);
        _bold = PassportFonts.CreateFrom(sansBoldFont);
        _mrzFace = PassportFonts.CreateFrom(mrzFont);
    }

    private static Font FindFont(string namePart)
    {
        Font[] fonts = Resources.FindObjectsOfTypeAll<Font>();
        for (int i = 0; i < fonts.Length; i++)
        {
            if (fonts[i] != null && fonts[i].name.IndexOf(namePart, System.StringComparison.OrdinalIgnoreCase) >= 0)
                return fonts[i];
        }

        return null;
    }

    private Canvas BuildPageCanvas(Transform page, string name, bool printedFacePositiveY)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(page, false);

        var mf = page.GetComponent<MeshFilter>();
        Bounds b = mf != null && mf.sharedMesh != null
            ? mf.sharedMesh.bounds
            : new Bounds(new Vector3(-0.0435f, 0f, 0f), new Vector3(0.087f, 0.0003f, 0.123f));

        float faceY = printedFacePositiveY ? b.max.y + 0.00018f : b.min.y - 0.00018f;
        go.transform.localPosition = new Vector3(b.center.x, faceY, b.center.z);
        // World-space uGUI is read from the canvas -Z side. Point canvas forward
        // into the page so the printed face is the front. The booklet stays
        // portrait with the spine on the long edge; the drawn page is rotated
        // 90 degrees so each page uses a horizontal layout. Open and unrotated,
        // the pages sit left and right. Turned 90 degrees, one page is above
        // the other and the horizontal text reads upright.
        Vector3 outward = printedFacePositiveY ? Vector3.up : Vector3.down;
        // PageLeft rides CoverFront through a 180 deg flip, and its local X does
        // not reverse relative to the printed face. Both pages use the same
        // text-up so the horizontal layout reads the same way on both pages.
        Vector3 textUp = Vector3.right;
        go.transform.localRotation = Quaternion.LookRotation(-outward, textUp);
        go.transform.localScale = Vector3.one * 0.0001f;

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 20;

        var rt = go.GetComponent<RectTransform>();
        float widthMm = Mathf.Max(0.05f, b.size.z) * 10000f;
        float heightMm = Mathf.Max(0.05f, b.size.x) * 10000f;
        rt.sizeDelta = new Vector2(widthMm, heightMm);
        rt.pivot = new Vector2(0.5f, 0.5f);

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;
        return canvas;
    }

    private void BuildDataLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();

        MakeLabel(root, "HeaderBy", "РЭСПУБЛІКА БЕЛАРУСЬ / РЕСПУБЛИКА БЕЛАРУСЬ", 18, _bold, TextAlignmentOptions.Center,
            new Vector2(0.04f, 0.948f), new Vector2(0.96f, 0.988f), LabelInk);
        MakeLabel(root, "HeaderEn", "REPUBLIC OF BELARUS", 14, _sans, TextAlignmentOptions.Center,
            new Vector2(0.04f, 0.918f), new Vector2(0.96f, 0.948f), LabelInk);

        MakeLabel(root, "DocTitle", "ПАШПАРТ\nПАСПОРТ\nPASSPORT", 14, _bold, TextAlignmentOptions.TopLeft,
            new Vector2(0.355f, 0.838f), new Vector2(0.56f, 0.912f), Ink);

        MakeCaption(root, "TypeCap", "ТЫП/ТИП/TYPE", 0.57f, 0.882f, 0.66f, 0.912f);
        _type = MakeValue(root, "TypeVal", 0.57f, 0.842f, 0.66f, 0.882f);

        MakeCaption(root, "CodeCap", "КОД/CODE", 0.67f, 0.882f, 0.77f, 0.912f);
        _code = MakeValue(root, "CodeVal", 0.67f, 0.842f, 0.77f, 0.882f);

        MakeCaption(root, "NoCap", "НУМАР/PASSPORT No.", 0.78f, 0.882f, 0.985f, 0.912f);
        _passportNo = MakeValue(root, "NoVal", 0.78f, 0.842f, 0.985f, 0.882f);

        var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        photoGo.transform.SetParent(root, false);
        Stretch(photoGo.GetComponent<RectTransform>(), 0.045f, 0.455f, 0.335f, 0.828f);
        _photo = photoGo.GetComponent<Image>();
        _photo.color = new Color(0.93f, 0.93f, 0.91f, 1f);
        _photo.preserveAspect = true;
        _photo.raycastTarget = false;

        MakeCaption(root, "SurnameCap", "ПРОЗВІШЧА/ФАМИЛИЯ/SURNAME", 0.355f, 0.808f, 0.985f, 0.838f);
        _surname = MakeValue(root, "SurnameVal", 0.355f, 0.768f, 0.985f, 0.808f);

        MakeCaption(root, "GivenCap", "ІМЯ/ИМЯ/GIVEN NAMES", 0.355f, 0.738f, 0.985f, 0.768f);
        _given = MakeValue(root, "GivenVal", 0.355f, 0.698f, 0.985f, 0.738f);

        MakeCaption(root, "NatCap", "ГРАМАДЗЯНСТВА/ГРАЖДАНСТВО/NATIONALITY", 0.355f, 0.668f, 0.985f, 0.698f);
        _nationality = MakeValue(root, "NatVal", 0.355f, 0.628f, 0.985f, 0.668f);

        MakeCaption(root, "DobCap", "ДАТА НАРАДЖЭННЯ/DATE OF BIRTH", 0.355f, 0.598f, 0.64f, 0.628f);
        _dob = MakeValue(root, "DobVal", 0.355f, 0.558f, 0.64f, 0.598f);

        MakeCaption(root, "IdCap", "ІДЭНТЫФІКАЦЫЙНЫ НУМАР/ID No.", 0.65f, 0.598f, 0.985f, 0.628f);
        _id = MakeValue(root, "IdVal", 0.65f, 0.558f, 0.985f, 0.598f);

        MakeCaption(root, "SexCap", "ПОЛ/SEX", 0.355f, 0.528f, 0.47f, 0.558f);
        _sex = MakeValue(root, "SexVal", 0.355f, 0.488f, 0.47f, 0.528f);

        MakeCaption(root, "PobCap", "МЕСЦА НАРАДЖЭННЯ/PLACE OF BIRTH", 0.48f, 0.528f, 0.985f, 0.558f);
        _pob = MakeValue(root, "PobVal", 0.48f, 0.448f, 0.985f, 0.528f);
        _pob.fontSize = 15f;

        MakeCaption(root, "IssueCap", "ДАТА ВЫДАЧЫ/DATE OF ISSUE", 0.045f, 0.400f, 0.33f, 0.438f);
        _issue = MakeValue(root, "IssueVal", 0.045f, 0.358f, 0.33f, 0.400f);

        MakeCaption(root, "AuthCap", "ОРГАН, ЯКІ ВЫДАЎ/AUTHORITY", 0.34f, 0.400f, 0.70f, 0.438f);
        _authority = MakeValue(root, "AuthVal", 0.34f, 0.338f, 0.70f, 0.400f);
        _authority.fontSize = 13f;
        _authority.textWrappingMode = TextWrappingModes.Normal;

        MakeCaption(root, "ExpCap", "ТЭРМІН ДЗЕЯННЯ/DATE OF EXPIRY", 0.71f, 0.400f, 0.985f, 0.438f);
        _expiry = MakeValue(root, "ExpVal", 0.71f, 0.358f, 0.985f, 0.400f);

        _mrz = MakeLabel(root, "Mrz", string.Empty, 18, _mrzFace, TextAlignmentOptions.Center,
            new Vector2(0.03f, 0.030f), new Vector2(0.97f, 0.155f), Ink);
        _mrz.characterSpacing = 0.2f;
        _mrz.lineSpacing = 16f;
        _mrz.enableAutoSizing = false;
        _mrz.fontSize = 18f;
        _mrz.textWrappingMode = TextWrappingModes.NoWrap;
        _mrz.overflowMode = TextOverflowModes.Overflow;
    }

    private void BuildLeftLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();
        MakeLabel(root, "LeftHeader", "РЭСПУБЛІКА БЕЛАРУСЬ / РЕСПУБЛИКА БЕЛАРУСЬ\nREPUBLIC OF BELARUS",
            20, _bold, TextAlignmentOptions.Top,
            new Vector2(0.08f, 0.86f), new Vector2(0.92f, 0.97f), LabelInk);
        MakeLabel(root, "Signature", "ПОДПІС УЛАДАЛЬНІКА\nПОДПИС ВЛАДЕЛЬЦА\nHOLDER'S SIGNATURE",
            16, _sans, TextAlignmentOptions.TopLeft,
            new Vector2(0.10f, 0.70f), new Vector2(0.78f, 0.84f), LabelInk);
        MakeLabel(root, "Issuer",
            "ОРГАН, ЯКІ ВЫДАЎ ПАШПАРТ\nОРГАН, ВЫДАВШИЙ ПАСПОРТ\nAUTHORITY ISSUING THE PASSPORT",
            15, _sans, TextAlignmentOptions.Center,
            new Vector2(0.10f, 0.04f), new Vector2(0.90f, 0.16f), LabelInk);
    }

    private void MakeCaption(RectTransform parent, string name, string text, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI caption = MakeLabel(parent, name, text, 11, _sans, TextAlignmentOptions.BottomLeft,
            new Vector2(x0, y0), new Vector2(x1, y1), LabelInk);
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.overflowMode = TextOverflowModes.Overflow;
    }

    private TextMeshProUGUI MakeValue(RectTransform parent, string name, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI value = MakeLabel(parent, name, string.Empty, 17, _bold, TextAlignmentOptions.TopLeft,
            new Vector2(x0, y0), new Vector2(x1, y1), Ink);
        value.textWrappingMode = TextWrappingModes.NoWrap;
        value.overflowMode = TextOverflowModes.Overflow;
        return value;
    }

    private TextMeshProUGUI MakeLabel(
        RectTransform parent, string name, string text, float size, TMP_FontAsset font,
        TextAlignmentOptions align, Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.font = font != null ? font : TMP_Settings.defaultFontAsset;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = align;
        tmp.text = text;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.richText = false;
        return tmp;
    }

    private static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0);
        rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    private static Transform FindDeep(Transform parent, string childName)
    {
        if (parent.name == childName)
            return parent;
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform found = FindDeep(parent.GetChild(i), childName);
            if (found != null)
                return found;
        }

        return null;
    }
}

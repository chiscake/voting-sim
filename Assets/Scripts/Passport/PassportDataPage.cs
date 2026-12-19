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
    private Transform _pageRight;
    private Transform _pageLeft;
    private Bounds _rightBounds;
    private Bounds _leftBounds;
    private Vector3 _dataTextUp = Vector3.back;
    private Vector3 _leftTextUp = Vector3.back;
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
        OrientDrawnText();
        if (_dataCanvas != null && _dataCanvas.gameObject.activeSelf)
            RefreshPhotoOnly();
    }

    public void OrientForView(Camera cam)
    {
        EnsureBuilt();
        if (cam == null)
            return;
        OrientCanvas(_dataCanvas, _pageRight, _rightBounds, printedFacePositiveY: true, cam, ref _dataTextUp);
        OrientCanvas(_leftCanvas, _pageLeft, _leftBounds, printedFacePositiveY: false, cam, ref _leftTextUp);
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
        _pageRight = FindDeep(transform, "PageRight");
        _pageLeft = FindDeep(transform, "PageLeft");
        if (_pageRight == null)
        {
            Debug.LogError("PassportDataPage: PageRight missing", this);
            return;
        }

        _rightBounds = PageBounds(_pageRight);
        _dataCanvas = BuildPageCanvas(_pageRight, "PassportDataCanvas", printedFacePositiveY: true, _rightBounds);
        BuildDataLayout(_dataCanvas.transform);

        if (_pageLeft != null)
        {
            _leftBounds = PageBounds(_pageLeft);
            _leftCanvas = BuildPageCanvas(_pageLeft, "PassportLeftCanvas", printedFacePositiveY: false, _leftBounds);
            BuildLeftLayout(_leftCanvas.transform);
        }

        _built = true;
        OrientDrawnText();
    }

    private static Bounds PageBounds(Transform page)
    {
        var mf = page.GetComponent<MeshFilter>();
        return mf != null && mf.sharedMesh != null
            ? mf.sharedMesh.bounds
            : new Bounds(new Vector3(-0.0435f, 0f, 0f), new Vector3(0.087f, 0.0003f, 0.123f));
    }

    // Keep the drawn text upright for the viewer. The page mesh stays put:
    // unrotated, text-up follows the spine; turned 90 degrees, text-up turns
    // with the reading view so the stacked pages still read horizontally.
    private void OrientDrawnText()
    {
        if (!_built)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        OrientCanvas(_dataCanvas, _pageRight, _rightBounds, printedFacePositiveY: true, cam, ref _dataTextUp);
        OrientCanvas(_leftCanvas, _pageLeft, _leftBounds, printedFacePositiveY: false, cam, ref _leftTextUp);
    }

    private static void OrientCanvas(
        Canvas canvas, Transform page, Bounds bounds, bool printedFacePositiveY, Camera cam, ref Vector3 textUp)
    {
        if (canvas == null || page == null)
            return;

        Vector3 outward = page.TransformDirection(printedFacePositiveY ? Vector3.up : Vector3.down);
        Vector3 projected = Vector3.ProjectOnPlane(cam.transform.up, outward);
        if (projected.sqrMagnitude < 1e-6f)
            projected = page.TransformDirection(textUp);
        projected.Normalize();

        Vector3 best = textUp;
        float bestDot = Vector3.Dot(page.TransformDirection(textUp), projected);
        Vector3[] axes = { Vector3.back, Vector3.forward, Vector3.right, Vector3.left };
        for (int i = 0; i < axes.Length; i++)
        {
            float dot = Vector3.Dot(page.TransformDirection(axes[i]), projected);
            if (dot > bestDot + 0.15f)
            {
                bestDot = dot;
                best = axes[i];
            }
        }

        textUp = best;
        bool alongSpine = Mathf.Abs(best.z) > 0.5f;
        RectTransform rt = canvas.GetComponent<RectTransform>();
        float widthMm = Mathf.Max(0.05f, alongSpine ? bounds.size.x : bounds.size.z) * 10000f;
        float heightMm = Mathf.Max(0.05f, alongSpine ? bounds.size.z : bounds.size.x) * 10000f;
        rt.sizeDelta = new Vector2(widthMm, heightMm);
        canvas.transform.rotation = Quaternion.LookRotation(-outward, page.TransformDirection(best));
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

    private Canvas BuildPageCanvas(Transform page, string name, bool printedFacePositiveY, Bounds b)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        go.transform.SetParent(page, false);

        float faceY = printedFacePositiveY ? b.max.y + 0.00018f : b.min.y - 0.00018f;
        go.transform.localPosition = new Vector3(b.center.x, faceY, b.center.z);
        // World-space uGUI is read from the canvas -Z side. Point canvas forward
        // into the page so the printed face is the front, then put text-up on the
        // page edge that reads as the top when the book lies open.
        Vector3 outward = printedFacePositiveY ? Vector3.up : Vector3.down;
        // PageLeft rides CoverFront through a 180 deg flip, and its local Z does
        // not reverse. Both pages therefore use the same local text-up so the
        // open spread reads the same way on the left and right pages.
        Vector3 textUp = Vector3.back;
        go.transform.localRotation = Quaternion.LookRotation(-outward, textUp);
        go.transform.localScale = Vector3.one * 0.0001f;

        var canvas = go.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 20;

        var rt = go.GetComponent<RectTransform>();
        float widthMm = Mathf.Max(0.05f, b.size.x) * 10000f;
        float heightMm = Mathf.Max(0.05f, b.size.z) * 10000f;
        rt.sizeDelta = new Vector2(widthMm, heightMm);
        rt.pivot = new Vector2(0.5f, 0.5f);

        var scaler = go.GetComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 12f;
        return canvas;
    }

    private void BuildDataLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();

        MakeLabel(root, "HeaderBy", "РЭСПУБЛІКА БЕЛАРУСЬ / РЕСПУБЛИКА БЕЛАРУСЬ", 26, _bold, TextAlignmentOptions.Center,
            new Vector2(0.04f, 0.948f), new Vector2(0.96f, 0.988f), LabelInk);
        MakeLabel(root, "HeaderEn", "REPUBLIC OF BELARUS", 20, _sans, TextAlignmentOptions.Center,
            new Vector2(0.04f, 0.918f), new Vector2(0.96f, 0.948f), LabelInk);

        MakeLabel(root, "DocTitle", "ПАШПАРТ\nПАСПОРТ\nPASSPORT", 20, _bold, TextAlignmentOptions.TopLeft,
            new Vector2(0.355f, 0.838f), new Vector2(0.56f, 0.912f), Ink);

        MakeCaption(root, "TypeCap", "ТЫП/ТИП/TYPE", 0.57f, 0.882f, 0.66f, 0.912f);
        _type = MakeValue(root, "TypeVal", 0.57f, 0.842f, 0.66f, 0.882f);

        MakeCaption(root, "CodeCap", "КОД/CODE", 0.67f, 0.882f, 0.77f, 0.912f);
        _code = MakeValue(root, "CodeVal", 0.67f, 0.842f, 0.77f, 0.882f);

        MakeCaption(root, "NoCap", "НУМАР/PASSPORT No.", 0.78f, 0.882f, 0.985f, 0.912f);
        _passportNo = MakeValue(root, "NoVal", 0.78f, 0.842f, 0.985f, 0.882f);

        var photoGo = new GameObject("Photo", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        photoGo.transform.SetParent(root, false);
        Stretch(photoGo.GetComponent<RectTransform>(), 0.045f, 0.395f, 0.335f, 0.828f);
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
        _pob.fontSize = 22f;

        MakeCaption(root, "IssueCap", "ДАТА ВЫДАЧЫ/DATE OF ISSUE", 0.045f, 0.355f, 0.33f, 0.388f);
        _issue = MakeValue(root, "IssueVal", 0.045f, 0.312f, 0.33f, 0.355f);

        MakeCaption(root, "AuthCap", "ОРГАН, ЯКІ ВЫДАЎ/AUTHORITY", 0.34f, 0.355f, 0.70f, 0.388f);
        _authority = MakeValue(root, "AuthVal", 0.34f, 0.292f, 0.70f, 0.355f);
        _authority.fontSize = 18f;
        _authority.textWrappingMode = TextWrappingModes.Normal;

        MakeCaption(root, "ExpCap", "ТЭРМІН ДЗЕЯННЯ/DATE OF EXPIRY", 0.71f, 0.355f, 0.985f, 0.388f);
        _expiry = MakeValue(root, "ExpVal", 0.71f, 0.312f, 0.985f, 0.355f);

        _mrz = MakeLabel(root, "Mrz", string.Empty, 28, _mrzFace, TextAlignmentOptions.Center,
            new Vector2(0.03f, 0.028f), new Vector2(0.97f, 0.178f), Ink);
        _mrz.characterSpacing = 0.2f;
        _mrz.lineSpacing = 18f;
        _mrz.enableAutoSizing = false;
        _mrz.fontSize = 28f;
        _mrz.textWrappingMode = TextWrappingModes.NoWrap;
        _mrz.overflowMode = TextOverflowModes.Overflow;
    }

    private void BuildLeftLayout(Transform canvas)
    {
        RectTransform root = canvas.GetComponent<RectTransform>();
        MakeLabel(root, "LeftHeader", "РЭСПУБЛІКА БЕЛАРУСЬ / РЕСПУБЛИКА БЕЛАРУСЬ\nREPUBLIC OF BELARUS",
            28, _bold, TextAlignmentOptions.Top,
            new Vector2(0.08f, 0.86f), new Vector2(0.92f, 0.97f), LabelInk);
        MakeLabel(root, "Signature", "ПОДПІС УЛАДАЛЬНІКА\nПОДПИС ВЛАДЕЛЬЦА\nHOLDER'S SIGNATURE",
            22, _sans, TextAlignmentOptions.TopLeft,
            new Vector2(0.10f, 0.70f), new Vector2(0.78f, 0.84f), LabelInk);
        MakeLabel(root, "Issuer",
            "ОРГАН, ЯКІ ВЫДАЎ ПАШПАРТ\nОРГАН, ВЫДАВШИЙ ПАСПОРТ\nAUTHORITY ISSUING THE PASSPORT",
            20, _sans, TextAlignmentOptions.Center,
            new Vector2(0.10f, 0.08f), new Vector2(0.90f, 0.22f), LabelInk);
    }

    private void MakeCaption(RectTransform parent, string name, string text, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI caption = MakeLabel(parent, name, text, 16, _sans, TextAlignmentOptions.BottomLeft,
            new Vector2(x0, y0), new Vector2(x1, y1), LabelInk);
        caption.textWrappingMode = TextWrappingModes.NoWrap;
        caption.overflowMode = TextOverflowModes.Overflow;
    }

    private TextMeshProUGUI MakeValue(RectTransform parent, string name, float x0, float y0, float x1, float y1)
    {
        TextMeshProUGUI value = MakeLabel(parent, name, string.Empty, 24, _bold, TextAlignmentOptions.TopLeft,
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

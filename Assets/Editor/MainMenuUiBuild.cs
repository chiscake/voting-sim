using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// uGUI construction helpers shared by the main menu scene and phone page builders.
/// </summary>
static class MainMenuUiBuild
{
    public static readonly Color Ink = new Color(0.05f, 0.05f, 0.07f, 1f);
    public static readonly Color FadedInk = new Color(0.33f, 0.33f, 0.36f, 1f);
    public static readonly Color StampBlue = new Color(0.12f, 0.24f, 0.66f, 0.92f);
    public static readonly Color PenBlue = new Color(0.11f, 0.23f, 0.68f, 0.96f);

    public static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    public static void Stretch(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    public static Image Image(string name, Transform parent, Vector2 position, Vector2 size, Color color, bool lit)
    {
        RectTransform rect = Rect(name, parent, position, size);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        if (lit)
            WorldUiMaterials.ApplyLit(image);
        return image;
    }

    public static TextMeshProUGUI Text(string name, Transform parent, string text, TMP_FontAsset font, float fontSize,
        Vector2 position, Vector2 size, Color color, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
    {
        RectTransform rect = Rect(name, parent, position, size);
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = fontSize;
        label.color = color;
        label.alignment = alignment;
        label.text = text;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    /// <summary>A pen stroke from one point to another; its length is the RectTransform height.</summary>
    public static Image Stroke(string name, Transform parent, Vector2 from, Vector2 to, float width)
    {
        Vector2 delta = to - from;
        Image image = Image(name, parent, from, new Vector2(width, delta.magnitude), PenBlue, true);
        RectTransform rect = image.rectTransform;
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = from;
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-delta.x, delta.y) * Mathf.Rad2Deg);
        return image;
    }

    /// <summary>Printed checkbox: ink frame drawn as four rules.</summary>
    public static RectTransform CheckboxFrame(Transform parent, Vector2 position, float size, float thickness)
    {
        RectTransform box = Rect("Checkbox", parent, position, new Vector2(size, size));
        float half = size * 0.5f - thickness * 0.5f;
        Image("Top", box, new Vector2(0f, half), new Vector2(size, thickness), Ink, true);
        Image("Bottom", box, new Vector2(0f, -half), new Vector2(size, thickness), Ink, true);
        Image("Left", box, new Vector2(-half, 0f), new Vector2(thickness, size), Ink, true);
        Image("Right", box, new Vector2(half, 0f), new Vector2(thickness, size), Ink, true);
        return box;
    }

    public static void Assign(Object target, string property, Object value)
    {
        var serialized = new SerializedObject(target);
        Find(serialized, property).objectReferenceValue = value;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    public static void AssignArray(Object target, string property, params Object[] values)
    {
        var serialized = new SerializedObject(target);
        SerializedProperty array = Find(serialized, property);
        array.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            array.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    public static SerializedProperty Find(SerializedObject serialized, string property)
    {
        SerializedProperty found = serialized.FindProperty(property);
        if (found == null)
            throw new System.InvalidOperationException(serialized.targetObject.GetType().Name + " has no property " + property);
        return found;
    }
}

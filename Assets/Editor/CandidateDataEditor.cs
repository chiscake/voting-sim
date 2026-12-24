using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CandidateData))]
public class CandidateDataEditor : Editor
{
    private const int WarnLength = 151;

    private SerializedProperty _id;
    private SerializedProperty _lastName;
    private SerializedProperty _firstName;
    private SerializedProperty _patronymic;
    private SerializedProperty _ballotBio;
    private SerializedProperty _feedHeadline;
    private SerializedProperty _feedDescription;
    private SerializedProperty _modelPrefab;
    private SerializedProperty _portrait;

    private void OnEnable()
    {
        _id = serializedObject.FindProperty("id");
        _lastName = serializedObject.FindProperty("lastName");
        _firstName = serializedObject.FindProperty("firstName");
        _patronymic = serializedObject.FindProperty("patronymic");
        _ballotBio = serializedObject.FindProperty("ballotBio");
        _feedHeadline = serializedObject.FindProperty("feedHeadline");
        _feedDescription = serializedObject.FindProperty("feedDescription");
        _modelPrefab = serializedObject.FindProperty("modelPrefab");
        _portrait = serializedObject.FindProperty("portrait");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var data = (CandidateData)target;

        EditorGUILayout.LabelField("Identity", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_id);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Full Name", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_lastName, new GUIContent("Last Name (Фамилия)"));
        EditorGUILayout.PropertyField(_firstName, new GUIContent("First Name (Имя)"));
        EditorGUILayout.PropertyField(_patronymic, new GUIContent("Patronymic (Отчество)"));
        EditorGUILayout.LabelField("Предпросмотр в бюллетене: " + data.BallotDisplayName, EditorStyles.miniLabel);

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Ballot (dry biography)", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_ballotBio, new GUIContent("Ballot Bio"));
        DrawBallotBioCounter();

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Phone Feed (campaign)", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_feedHeadline, new GUIContent("Feed Headline"));
        EditorGUILayout.PropertyField(_feedDescription, new GUIContent("Feed Description"));

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Visuals", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_modelPrefab, new GUIContent("Model Prefab"));
        EditorGUILayout.PropertyField(_portrait, new GUIContent("Portrait (fallback)"));

        serializedObject.ApplyModifiedProperties();
    }

    private void DrawBallotBioCounter()
    {
        string normalized = CandidateData.NormalizeBallotBio(_ballotBio.stringValue);
        int length = normalized.Length;
        int max = CandidateData.MaxBallotBioLength;

        Color previous = GUI.contentColor;
        string suffix = string.Empty;
        if (length >= max)
        {
            GUI.contentColor = new Color(1f, 0.35f, 0.35f);
            suffix = " — достигнут лимит, лишний текст будет обрезан";
        }
        else if (length >= WarnLength)
        {
            GUI.contentColor = new Color(1f, 0.8f, 0.25f);
            suffix = " — близко к лимиту";
        }

        EditorGUILayout.LabelField($"Длина для бюллетеня: {length} / {max}{suffix}");
        GUI.contentColor = previous;

        if (string.IsNullOrWhiteSpace(_ballotBio.stringValue))
            EditorGUILayout.HelpBox("Ballot Bio пуст — в бюллетене будет показана старая биография (biography).", MessageType.Info);
    }
}

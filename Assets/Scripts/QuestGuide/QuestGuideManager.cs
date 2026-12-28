using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Persistent, inspector-configured quest guide. It discovers QuestTarget components
/// in each active scene, highlights all targets for the current step, chooses the
/// shortest route when an ID has several scene objects, and draws one smooth line.
/// </summary>
[DefaultExecutionOrder(-900)]
[DisallowMultipleComponent]
public sealed class QuestGuideManager : MonoBehaviour
{
    public static QuestGuideManager Instance { get; private set; }

    [Header("Quest Sequence")]
    [SerializeField] private List<QuestGuideStep> steps = new List<QuestGuideStep>();
    [SerializeField] private string completionMessage = "Все задания выполнены!";

    [Header("Task UI")]
    [SerializeField] private TMP_Text currentTaskText;
    [SerializeField] private bool createDefaultTaskUI = true;
    [SerializeField, Min(10f)] private float taskFontSize = 24f;
    [SerializeField] private Color taskTextColor = Color.white;
    [SerializeField] private Color taskPanelColor = new Color(0.07f, 0.10f, 0.16f, 0.82f);

    [Header("Navigation Line")]
    [SerializeField] private Material lineMaterial;
    [SerializeField] private Color lineColor = new Color(0.20f, 0.82f, 0.95f, 1f);
    [SerializeField, Min(0.001f)] private float lineWidth = 0.025f;
    [SerializeField, Min(0f)] private float waypointHeightAboveSurface = 0.9f;
    [SerializeField, Min(0f)] private float fallbackPlayerWaistHeight = 0.9f;
    [SerializeField, Min(0f)] private float fallbackTargetHeightOffset = 0.9f;
    [SerializeField, Range(2, 32)] private int samplesPerSegment = 12;
    [SerializeField, Min(0.05f)] private float nearestTargetRecheckInterval = 0.25f;

    private readonly List<QuestTarget> _sceneTargets = new List<QuestTarget>();
    private readonly List<QuestTarget> _targetsForCurrentStep = new List<QuestTarget>();
    private readonly List<Vector3> _controlPoints = new List<Vector3>(16);
    private readonly List<Vector3> _samplePoints = new List<Vector3>(128);
    private readonly List<Vector3> _candidatePoints = new List<Vector3>(128);

    private int _currentStepIndex;
    private PlayerController _player;
    private QuestTarget _selectedTarget;
    private LineRenderer _lineRenderer;
    private GameObject _taskPanel;
    private Material _runtimeLineMaterial;
    private bool _isDuplicate;
    private bool _targetSelectionDirty = true;
    private float _nextTargetSelectionTime;

    public int CurrentStepIndex => _currentStepIndex;
    public int StepCount => steps != null ? steps.Count : 0;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            _isDuplicate = true;
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null)
            transform.SetParent(null);
        DontDestroyOnLoad(gameObject);

        EnsureLineRenderer();
        EnsureTaskText();
    }

    private void OnEnable()
    {
        if (_isDuplicate)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        if (_isDuplicate)
            return;

        ValidateSteps();
        RebuildSceneTargets(SceneManager.GetActiveScene());
        ResolvePlayer();
        RefreshCurrentStep();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;

        if (_runtimeLineMaterial != null)
        {
            if (Application.isPlaying)
                Destroy(_runtimeLineMaterial);
            else
                DestroyImmediate(_runtimeLineMaterial);
        }
    }

    private void LateUpdate()
    {
        if (_isDuplicate)
            return;

        if (_player == null)
        {
            ResolvePlayer();
            if (_player != null)
                RefreshCurrentStep();
        }

        if (_player == null || !HasCurrentStep())
        {
            HideLine();
            return;
        }

        if (_targetSelectionDirty || Time.unscaledTime >= _nextTargetSelectionTime ||
            (_selectedTarget != null && (!_selectedTarget.isActiveAndEnabled || !_selectedTarget.gameObject.activeInHierarchy)))
        {
            SelectNearestTarget();
            _targetSelectionDirty = false;
            _nextTargetSelectionTime = Time.unscaledTime + nearestTargetRecheckInterval;
        }

        if (_selectedTarget == null)
        {
            HideLine();
            return;
        }

        BuildControlPoints(_selectedTarget, GetPlayerWaistPosition(), _controlPoints);
        SampleCatmullRom(_controlPoints, _samplePoints);
        DrawLine(_samplePoints);
    }

    /// <summary>
    /// Called by PlayerInteractionHandler for a valid current-target interaction or a successful pickup.
    /// The ID is captured before Interact can begin a scene load, so doors can complete a step safely.
    /// </summary>
    public static bool NotifyTargetInteraction(int questId)
    {
        return Instance != null && Instance.TryCompleteCurrentStep(questId);
    }

    /// <summary>Completes a step from a scripted gameplay event that has no scene QuestTarget.</summary>
    public static bool NotifyQuestEvent(int questId)
    {
        return Instance != null && Instance.TryCompleteCurrentStep(questId);
    }

    /// <summary>Registers a QuestTarget that was enabled or spawned after the scene scan.</summary>
    public static void RegisterSceneTarget(QuestTarget target)
    {
        if (Instance != null)
            Instance.RegisterSceneTargetInternal(target);
    }

    /// <summary>Unregisters a QuestTarget that was disabled or destroyed.</summary>
    public static void UnregisterSceneTarget(QuestTarget target)
    {
        if (Instance != null)
            Instance.UnregisterSceneTargetInternal(target);
    }

    private void RegisterSceneTargetInternal(QuestTarget target)
    {
        if (target == null || !target.isActiveAndEnabled || !target.gameObject.activeInHierarchy)
            return;

        Scene targetScene = target.gameObject.scene;
        if (!targetScene.IsValid() || !targetScene.isLoaded || targetScene != SceneManager.GetActiveScene())
            return;

        if (!_sceneTargets.Contains(target))
            _sceneTargets.Add(target);

        // Refresh also handles scene objects that were discovered while inactive and enabled later.
        RefreshCurrentStep();
    }

    private void UnregisterSceneTargetInternal(QuestTarget target)
    {
        if (target == null)
            return;

        target.SetQuestHighlighted(false);
        _sceneTargets.Remove(target);
        _targetsForCurrentStep.Remove(target);
        if (_selectedTarget == target)
            _selectedTarget = null;

        _targetSelectionDirty = true;
    }

    public bool TryCompleteCurrentStep(int questId)
    {
        if (!HasCurrentStep() || steps[_currentStepIndex].QuestId != questId)
            return false;

        Debug.Log($"[QuestGuide] Completed step {_currentStepIndex + 1}: {steps[_currentStepIndex].TaskText}", this);
        _currentStepIndex++;
        RefreshCurrentStep();
        return true;
    }

    /// <summary>Starts the configured quest sequence from its first step for a new game.</summary>
    public static void ResetProgressForNewGame()
    {
        if (Instance == null)
            return;

        Instance._currentStepIndex = 0;
        Instance.RefreshCurrentStep();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RebuildSceneTargets(scene);
        ResolvePlayer();
        RefreshCurrentStep();
    }

    private void RebuildSceneTargets(Scene scene)
    {
        for (int i = 0; i < _sceneTargets.Count; i++)
        {
            if (_sceneTargets[i] != null)
                _sceneTargets[i].SetQuestHighlighted(false);
        }

        _sceneTargets.Clear();
        _targetsForCurrentStep.Clear();
        _selectedTarget = null;
        _targetSelectionDirty = true;
        _nextTargetSelectionTime = 0f;

        if (!scene.IsValid() || !scene.isLoaded)
            return;

        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            QuestTarget[] targets = roots[i].GetComponentsInChildren<QuestTarget>(true);
            for (int j = 0; j < targets.Length; j++)
            {
                QuestTarget target = targets[j];
                if (target == null || target.QuestId <= 0)
                    continue;

                _sceneTargets.Add(target);
            }
        }
    }

    private void RefreshCurrentStep()
    {
        UpdateTaskText();
        UpdateTargetHighlights();
        _selectedTarget = null;
        _targetSelectionDirty = true;
        _nextTargetSelectionTime = 0f;
    }

    private void UpdateTaskText()
    {
        EnsureTaskText();
        if (currentTaskText == null)
            return;

        string text;
        if (steps == null || steps.Count == 0)
            text = string.Empty;
        else if (HasCurrentStep())
            text = steps[_currentStepIndex].TaskText;
        else
            text = completionMessage;

        currentTaskText.text = text ?? string.Empty;
        bool shouldBeVisible = _player != null && !string.IsNullOrWhiteSpace(text);
        if (_taskPanel != null)
            _taskPanel.SetActive(shouldBeVisible);
        else
            currentTaskText.gameObject.SetActive(shouldBeVisible);
    }

    private void UpdateTargetHighlights()
    {
        _targetsForCurrentStep.Clear();

        int currentQuestId = HasCurrentStep() ? steps[_currentStepIndex].QuestId : -1;
        for (int i = 0; i < _sceneTargets.Count; i++)
        {
            QuestTarget target = _sceneTargets[i];
            if (target == null)
                continue;

            bool isCurrentTarget = _player != null && currentQuestId > 0 && target.QuestId == currentQuestId &&
                                   target.isActiveAndEnabled && target.gameObject.activeInHierarchy;
            target.SetQuestHighlighted(isCurrentTarget);

            if (isCurrentTarget)
                _targetsForCurrentStep.Add(target);
        }
    }

    private void SelectNearestTarget()
    {
        _selectedTarget = null;
        if (_player == null || !HasCurrentStep())
            return;

        Vector3 start = GetPlayerWaistPosition();
        float shortestLength = float.PositiveInfinity;

        for (int i = 0; i < _targetsForCurrentStep.Count; i++)
        {
            QuestTarget candidate = _targetsForCurrentStep[i];
            if (candidate == null || !candidate.isActiveAndEnabled || !candidate.gameObject.activeInHierarchy)
                continue;

            BuildControlPoints(candidate, start, _controlPoints);
            SampleCatmullRom(_controlPoints, _candidatePoints);
            float length = CalculatePolylineLength(_candidatePoints);

            if (length < shortestLength)
            {
                shortestLength = length;
                _selectedTarget = candidate;
            }
        }
    }

    private void BuildControlPoints(QuestTarget target, Vector3 start, List<Vector3> destination)
    {
        destination.Clear();
        destination.Add(start);

        Vector3 goal = target.GetNavigationEndPoint(fallbackTargetHeightOffset);
        target.AppendWaypoints(destination, waypointHeightAboveSurface, start, goal);
        destination.Add(goal);
        RemoveConsecutiveDuplicates(destination);
    }

    private void SampleCatmullRom(IList<Vector3> points, List<Vector3> destination)
    {
        destination.Clear();
        if (points == null || points.Count < 2)
            return;

        int samples = Mathf.Max(2, samplesPerSegment);
        for (int segment = 0; segment < points.Count - 1; segment++)
        {
            Vector3 p0 = points[Mathf.Max(0, segment - 1)];
            Vector3 p1 = points[segment];
            Vector3 p2 = points[segment + 1];
            Vector3 p3 = points[Mathf.Min(points.Count - 1, segment + 2)];

            for (int sample = 0; sample < samples; sample++)
            {
                float t = sample / (float)samples;
                destination.Add(EvaluateCatmullRom(p0, p1, p2, p3, t));
            }
        }

        destination.Add(points[points.Count - 1]);
    }

    private static Vector3 EvaluateCatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            (2f * p1) +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    private static void RemoveConsecutiveDuplicates(List<Vector3> points)
    {
        for (int i = points.Count - 1; i > 0; i--)
        {
            if ((points[i] - points[i - 1]).sqrMagnitude < 0.0001f)
                points.RemoveAt(i);
        }
    }

    private static float CalculatePolylineLength(IList<Vector3> points)
    {
        float length = 0f;
        for (int i = 1; i < points.Count; i++)
            length += Vector3.Distance(points[i - 1], points[i]);
        return length;
    }

    private Vector3 GetPlayerWaistPosition()
    {
        if (_player != null && _player.characterController != null)
            return _player.characterController.transform.TransformPoint(_player.characterController.center);

        return _player != null
            ? _player.transform.position + Vector3.up * fallbackPlayerWaistHeight
            : Vector3.zero;
    }

    private void ResolvePlayer()
    {
        _player = FindAnyObjectByType<PlayerController>();
    }

    private bool HasCurrentStep()
    {
        return steps != null && _currentStepIndex >= 0 && _currentStepIndex < steps.Count && steps[_currentStepIndex] != null;
    }

    private void EnsureLineRenderer()
    {
        GameObject lineObject = new GameObject("QuestGuideLine");
        lineObject.transform.SetParent(transform, false);
        _lineRenderer = lineObject.AddComponent<LineRenderer>();
        _lineRenderer.useWorldSpace = true;
        _lineRenderer.alignment = LineAlignment.View;
        _lineRenderer.textureMode = LineTextureMode.Stretch;
        _lineRenderer.numCornerVertices = 4;
        _lineRenderer.numCapVertices = 4;
        _lineRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _lineRenderer.receiveShadows = false;
        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;

        Material material = lineMaterial != null ? lineMaterial : CreateRuntimeLineMaterial();
        if (material != null)
        {
            // Walls and other solid objects must hide the navigation line.
            if (material.HasProperty("_ZTest"))
                material.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            _lineRenderer.sharedMaterial = material;
        }

        _lineRenderer.positionCount = 0;
        _lineRenderer.enabled = false;
    }

    private Material CreateRuntimeLineMaterial()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        if (shader == null)
            shader = Shader.Find("Sprites/Default");

        if (shader == null)
        {
            Debug.LogError("[QuestGuide] No compatible shader found for the navigation line. Assign a line material in the Inspector.", this);
            return null;
        }

        _runtimeLineMaterial = new Material(shader)
        {
            name = "Quest Guide Line (Runtime)",
            hideFlags = HideFlags.DontSave
        };

        if (_runtimeLineMaterial.HasProperty("_BaseColor"))
            _runtimeLineMaterial.SetColor("_BaseColor", Color.white);
        if (_runtimeLineMaterial.HasProperty("_Color"))
            _runtimeLineMaterial.SetColor("_Color", Color.white);
        if (_runtimeLineMaterial.HasProperty("_ZTest"))
            _runtimeLineMaterial.SetFloat("_ZTest", (float)CompareFunction.LessEqual);

        return _runtimeLineMaterial;
    }

    private bool TryBindSceneTaskView()
    {
        QuestGuideTaskTextView[] views = FindObjectsByType<QuestGuideTaskTextView>(
            FindObjectsInactive.Include);

        QuestGuideTaskTextView selected = null;
        for (int i = 0; i < views.Length; i++)
        {
            QuestGuideTaskTextView view = views[i];
            if (view == null || view.TaskText == null)
                continue;

            if (view.GetComponentInParent<PlayerController>(true) != null)
            {
                selected = view;
                break;
            }

            if (selected == null)
                selected = view;
        }

        if (selected == null)
            return false;

        currentTaskText = selected.TaskText;
        _taskPanel = selected.TaskPanel;
        return true;
    }

    private void EnsureTaskText()
    {
        if (currentTaskText != null || TryBindSceneTaskView())
            return;

        if (!createDefaultTaskUI)
            return;

        GameObject canvasObject = new GameObject(
            "QuestGuideCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject panelObject = new GameObject("CurrentTaskPanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        panelObject.transform.SetParent(canvasObject.transform, false);
        _taskPanel = panelObject;

        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0.5f, 1f);
        panelRect.anchorMax = new Vector2(0.5f, 1f);
        panelRect.pivot = new Vector2(0.5f, 1f);
        panelRect.anchoredPosition = new Vector2(0f, -36f);
        panelRect.sizeDelta = new Vector2(760f, 88f);

        Image panelImage = panelObject.GetComponent<Image>();
        panelImage.color = taskPanelColor;
        panelImage.raycastTarget = false;

        GameObject textObject = new GameObject("CurrentTaskText", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(panelObject.transform, false);

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(22f, 10f);
        textRect.offsetMax = new Vector2(-22f, -10f);

        TextMeshProUGUI text = textObject.GetComponent<TextMeshProUGUI>();
        TMP_FontAsset nunito = Resources.Load<TMP_FontAsset>("Fonts & Materials/Nunito SDF Regular");
        text.font = nunito != null ? nunito : TMP_Settings.defaultFontAsset;
        text.fontSize = taskFontSize;
        text.color = taskTextColor;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.Normal;
        text.raycastTarget = false;
        currentTaskText = text;
    }

    private void DrawLine(List<Vector3> points)
    {
        if (_lineRenderer == null || points == null || points.Count < 2)
        {
            HideLine();
            return;
        }

        _lineRenderer.startWidth = lineWidth;
        _lineRenderer.endWidth = lineWidth;
        _lineRenderer.startColor = lineColor;
        _lineRenderer.endColor = lineColor;
        _lineRenderer.positionCount = points.Count;
        for (int i = 0; i < points.Count; i++)
            _lineRenderer.SetPosition(i, points[i]);

        _lineRenderer.enabled = true;
    }

    private void HideLine()
    {
        if (_lineRenderer == null)
            return;

        _lineRenderer.positionCount = 0;
        _lineRenderer.enabled = false;
    }

    private void ValidateSteps()
    {
        if (steps == null)
            return;

        HashSet<int> seenIds = new HashSet<int>();
        for (int i = 0; i < steps.Count; i++)
        {
            QuestGuideStep step = steps[i];
            if (step == null)
            {
                Debug.LogWarning($"[QuestGuide] Step at Inspector index {i} is empty.", this);
                continue;
            }

            if (step.QuestId <= 0)
                Debug.LogWarning($"[QuestGuide] Step {i + 1} has an invalid ID. IDs must be greater than zero.", this);
            else if (!seenIds.Add(step.QuestId))
                Debug.LogWarning($"[QuestGuide] Quest ID {step.QuestId} is used by more than one step. Each step should have a unique ID; multiple scene objects may share that ID.", this);
        }
    }
}

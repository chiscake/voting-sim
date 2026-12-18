using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Maps gameplay-camera ray hits on the phone display quad to uGUI pointer events.
/// UV space matches the RT / display quad (origin bottom-left).
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public class PhoneScreenInputBridge : MonoBehaviour
{
    private const string TracePrefix = "[PhoneInput]";

    private static readonly RaycastHit[] HitBuffer = new RaycastHit[64];

    [SerializeField] private Camera gameplayCamera;
    [SerializeField] private Camera uiCamera;
    [SerializeField] private Canvas phoneCanvas;
    [SerializeField] private PhoneScreenPresenter screenPresenter;
    [SerializeField] private float maxRayDistance = 5f;

    [Header("Diagnostics")]
    [Tooltip("Log open/close wiring and periodic input path samples (helps intermittent dead-click bugs).")]
    [SerializeField] private bool traceInput = true;
    [Tooltip("Unscaled seconds between summary samples while the bridge is enabled.")]
    [SerializeField] private float traceInterval = 0.5f;

    private GraphicRaycaster _graphicRaycaster;
    private readonly List<RaycastResult> _raycastResults = new List<RaycastResult>(16);
    private PointerEventData _pointerData;
    private GameObject _currentHover;
    private GameObject _pressTarget;
    private bool _isPointerDown;
    private Vector2 _uiPixelPos;
    private Vector2 _lastUiPixelPos;
    private bool _bridgeEnabled;

    private float _nextTraceTime;
    private int _sampleFrames;
    private int _overScreenFrames;
    private int _uiHoverFrames;
    private int _failNoPresenter;
    private int _failNoCollider;
    private int _failColliderDisabled;
    private int _failNoPhysicsHit;
    private int _failHitOtherOnly;
    private int _failUv;
    private int _failNoEventSystem;
    private int _failNoMouse;
    private int _failEarlyOut;
    private string _lastOtherHitName = "-";
    private string _lastHoverName = "-";
    private bool _lastOverScreen;
    private bool _loggedFirstDeadWindow;

    public void Configure(
        Camera gameplayCam,
        Camera uiCam,
        Canvas canvas,
        PhoneScreenPresenter presenter)
    {
        gameplayCamera = gameplayCam;
        uiCamera = uiCam;
        phoneCanvas = canvas;
        screenPresenter = presenter;
        _graphicRaycaster = canvas != null ? canvas.GetComponent<GraphicRaycaster>() : null;
        if (_graphicRaycaster != null)
            _graphicRaycaster.ignoreReversedGraphics = false;

        if (traceInput)
            LogWiring("Configure");
    }

    // Back-compat for older builder wiring.
    public void Configure(Camera gameplayCam, Camera uiCam, Canvas canvas, Collider screen)
    {
        var presenter = screen != null
            ? screen.GetComponent<PhoneScreenPresenter>() ?? screen.GetComponentInParent<PhoneScreenPresenter>()
            : null;
        Configure(gameplayCam, uiCam, canvas, presenter);
    }

    public void SetBridgeEnabled(bool enabled)
    {
        if (_bridgeEnabled == enabled)
        {
            if (traceInput)
                Debug.Log($"{TracePrefix} SetBridgeEnabled({enabled}) no-op (already {_bridgeEnabled})", this);
            return;
        }

        if (traceInput)
            LogWiring($"SetBridgeEnabled {_bridgeEnabled} → {enabled}");

        _bridgeEnabled = enabled;
        if (!enabled)
        {
            ReleasePointer();
            ResetTraceCounters();
            _loggedFirstDeadWindow = false;
        }
        else
        {
            ResetTraceCounters();
            _nextTraceTime = Time.unscaledTime + traceInterval;
            _loggedFirstDeadWindow = false;
            // Pose is applied in LateUpdate; PhysX won't auto-sync while timeScale=0.
            Physics.SyncTransforms();
        }
    }

    private void LateUpdate()
    {
        if (!_bridgeEnabled)
            return;

        if (gameplayCamera == null || uiCamera == null || phoneCanvas == null)
        {
            _failEarlyOut++;
            MaybeTraceSummary("early-out: missing cam/canvas");
            return;
        }

        if (EventSystem.current == null)
        {
            _failNoEventSystem++;
            MaybeTraceSummary("no EventSystem.current");
            return;
        }

        if (Mouse.current == null)
        {
            _failNoMouse++;
            MaybeTraceSummary("no Mouse.current");
            return;
        }

        if (_pointerData == null)
            _pointerData = new PointerEventData(EventSystem.current);

        bool overScreen = TryGetUiPixelPosition(out _uiPixelPos);
        UpdatePointer(overScreen);
        _lastUiPixelPos = overScreen ? _uiPixelPos : _lastUiPixelPos;

        _sampleFrames++;
        if (overScreen)
            _overScreenFrames++;
        if (_currentHover != null)
            _uiHoverFrames++;

        if (overScreen != _lastOverScreen && traceInput)
        {
            Debug.Log(
                $"{TracePrefix} overScreen {_lastOverScreen} → {overScreen} uvPx={_uiPixelPos} hover={NameOf(_currentHover)} timeScale={Time.timeScale}",
                this);
            _lastOverScreen = overScreen;
        }

        // First sustained "looking at phone but no UI hit" window — dump immediately.
        if (traceInput && overScreen && _currentHover == null && !_loggedFirstDeadWindow && _sampleFrames >= 3)
        {
            _loggedFirstDeadWindow = true;
            LogWiring("DEAD_UI: overScreen but hover=null");
            DumpRaycastHits("DEAD_UI physics");
        }

        MaybeTraceSummary(null);
    }

    private bool TryGetUiPixelPosition(out Vector2 uiPixelPos)
    {
        uiPixelPos = default;
        if (screenPresenter == null)
        {
            _failNoPresenter++;
            return false;
        }

        // Presenter / display may still be waking up on the Show frame.
        if (screenPresenter.DisplayTransform == null ||
            !screenPresenter.gameObject.activeInHierarchy)
        {
            _failColliderDisabled++;
            return false;
        }

        Vector2 mouse = Mouse.current.position.ReadValue();
        Ray ray = gameplayCamera.ScreenPointToRay(mouse);

        // Geometry pick first — works at timeScale=0 (PhysX pose stays stale after LateUpdate).
        if (screenPresenter.TryRaycastDisplay(ray, maxRayDistance, out _, out Vector2 uv))
            return MapUvToUiPixels(uv, out uiPixelPos);

        // Diagnostics only: record what PhysX still sees (often Wall.* with a stale display collider).
        Collider displayCol = screenPresenter.DisplayCollider;
        int hitCount = Physics.RaycastNonAlloc(ray, HitBuffer, maxRayDistance, ~0, QueryTriggerInteraction.Ignore);
        if (hitCount <= 0)
        {
            _failNoPhysicsHit++;
            return false;
        }

        string nearestOther = null;
        float nearestOtherDist = float.MaxValue;
        bool sawDisplay = false;
        for (int i = 0; i < hitCount; i++)
        {
            RaycastHit hit = HitBuffer[i];
            if (displayCol != null && hit.collider == displayCol)
            {
                sawDisplay = true;
                continue;
            }

            if (hit.distance < nearestOtherDist)
            {
                nearestOtherDist = hit.distance;
                nearestOther = hit.collider != null ? hit.collider.name : "?";
            }
        }

        if (!sawDisplay)
        {
            _failHitOtherOnly++;
            if (!string.IsNullOrEmpty(nearestOther))
                _lastOtherHitName = nearestOther;
        }
        else
        {
            // Geom missed but PhysX hit display — UV/bounds mismatch; keep a counter signal.
            _failUv++;
        }

        return false;
    }

    private bool MapUvToUiPixels(Vector2 uv, out Vector2 uiPixelPos)
    {
        RenderTexture target = uiCamera.targetTexture;
        float w = target != null ? target.width : Mathf.Max(1, uiCamera.pixelWidth);
        float h = target != null ? target.height : Mathf.Max(1, uiCamera.pixelHeight);
        uiPixelPos = new Vector2(uv.x * w, uv.y * h);
        return true;
    }

    private void UpdatePointer(bool overScreen)
    {
        Vector2 pos = overScreen ? _uiPixelPos : new Vector2(-10000f, -10000f);
        Vector2 delta = overScreen ? _uiPixelPos - _lastUiPixelPos : Vector2.zero;

        _pointerData.Reset();
        _pointerData.position = pos;
        _pointerData.delta = delta;
        _pointerData.button = PointerEventData.InputButton.Left;
        _pointerData.scrollDelta = Mouse.current.scroll.ReadValue() * 0.1f;

        _raycastResults.Clear();
        if (overScreen)
        {
            if (_graphicRaycaster == null && phoneCanvas != null)
                _graphicRaycaster = phoneCanvas.GetComponent<GraphicRaycaster>();

            if (_graphicRaycaster != null)
                _graphicRaycaster.Raycast(_pointerData, _raycastResults);
            else
            {
                EventSystem.current.RaycastAll(_pointerData, _raycastResults);
                FilterToPhoneCanvas(_raycastResults);
            }
        }

        GameObject newHover = _raycastResults.Count > 0 ? _raycastResults[0].gameObject : null;
        if (newHover != null)
            _lastHoverName = newHover.name;
        HandleHover(newHover);

        bool pressed = Mouse.current.leftButton.isPressed;
        bool pressedThisFrame = Mouse.current.leftButton.wasPressedThisFrame;
        bool releasedThisFrame = Mouse.current.leftButton.wasReleasedThisFrame;

        if (pressedThisFrame && overScreen && newHover != null)
        {
            if (traceInput)
                Debug.Log($"{TracePrefix} pointerDown on {NameOf(newHover)} clickHandler={NameOf(ExecuteEvents.GetEventHandler<IPointerClickHandler>(newHover))}", this);

            _isPointerDown = true;
            _pressTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(newHover);
            if (_pressTarget == null)
                _pressTarget = newHover;

            _pointerData.pressPosition = pos;
            _pointerData.pointerPressRaycast = _raycastResults[0];
            _pointerData.pointerPress = ExecuteEvents.ExecuteHierarchy(newHover, _pointerData, ExecuteEvents.pointerDownHandler);
            _pointerData.rawPointerPress = newHover;

            GameObject dragHandler = ExecuteEvents.GetEventHandler<IBeginDragHandler>(newHover);
            if (dragHandler != null)
            {
                _pointerData.pointerDrag = dragHandler;
                ExecuteEvents.Execute(dragHandler, _pointerData, ExecuteEvents.beginDragHandler);
            }
        }
        else if (pressedThisFrame && traceInput)
        {
            Debug.Log(
                $"{TracePrefix} pointerDown ignored overScreen={overScreen} hover={NameOf(newHover)} uiHits={_raycastResults.Count}",
                this);
        }

        if (_isPointerDown && pressed && _pointerData.pointerDrag != null)
        {
            _pointerData.dragging = true;
            ExecuteEvents.Execute(_pointerData.pointerDrag, _pointerData, ExecuteEvents.dragHandler);
        }

        if (releasedThisFrame && _isPointerDown)
        {
            if (_pointerData.pointerDrag != null)
            {
                ExecuteEvents.Execute(_pointerData.pointerDrag, _pointerData, ExecuteEvents.endDragHandler);
                if (newHover != null)
                    ExecuteEvents.ExecuteHierarchy(newHover, _pointerData, ExecuteEvents.dropHandler);
            }

            if (_pointerData.pointerPress != null)
                ExecuteEvents.Execute(_pointerData.pointerPress, _pointerData, ExecuteEvents.pointerUpHandler);
            else if (_pressTarget != null)
                ExecuteEvents.Execute(_pressTarget, _pointerData, ExecuteEvents.pointerUpHandler);

            GameObject clickHandler = _pressTarget;
            bool willClick = clickHandler != null && (newHover == clickHandler || IsChildOf(newHover, clickHandler) ||
                                         (newHover != null && ExecuteEvents.GetEventHandler<IPointerClickHandler>(newHover) == clickHandler));
            if (traceInput)
                Debug.Log($"{TracePrefix} pointerUp willClick={willClick} press={NameOf(clickHandler)} hover={NameOf(newHover)}", this);

            if (willClick)
                ExecuteEvents.Execute(clickHandler, _pointerData, ExecuteEvents.pointerClickHandler);

            _pointerData.pointerDrag = null;
            _pointerData.dragging = false;
            _pointerData.pointerPress = null;
            _pressTarget = null;
            _isPointerDown = false;
        }

        if (overScreen && newHover != null && _pointerData.scrollDelta.sqrMagnitude > 0.0001f)
        {
            GameObject scrollHandler = ExecuteEvents.GetEventHandler<IScrollHandler>(newHover);
            if (scrollHandler != null)
                ExecuteEvents.ExecuteHierarchy(scrollHandler, _pointerData, ExecuteEvents.scrollHandler);
        }
    }

    private void HandleHover(GameObject newHover)
    {
        if (_currentHover == newHover)
            return;

        if (traceInput && (_currentHover != null || newHover != null))
            Debug.Log($"{TracePrefix} hover {NameOf(_currentHover)} → {NameOf(newHover)}", this);

        if (_currentHover != null)
            ExecuteEvents.ExecuteHierarchy(_currentHover, _pointerData, ExecuteEvents.pointerExitHandler);

        _currentHover = newHover;

        if (_currentHover != null)
            ExecuteEvents.ExecuteHierarchy(_currentHover, _pointerData, ExecuteEvents.pointerEnterHandler);
    }

    private void FilterToPhoneCanvas(List<RaycastResult> results)
    {
        for (int i = results.Count - 1; i >= 0; i--)
        {
            if (results[i].gameObject.GetComponentInParent<Canvas>() != phoneCanvas)
                results.RemoveAt(i);
        }
    }

    private static bool IsChildOf(GameObject child, GameObject parent)
    {
        if (child == null || parent == null)
            return false;
        return child == parent || child.transform.IsChildOf(parent.transform);
    }

    private void ReleasePointer()
    {
        if (_pointerData == null && EventSystem.current != null)
            _pointerData = new PointerEventData(EventSystem.current);

        if (_pointerData != null && _isPointerDown)
        {
            if (_pointerData.pointerDrag != null)
                ExecuteEvents.Execute(_pointerData.pointerDrag, _pointerData, ExecuteEvents.endDragHandler);
            if (_pressTarget != null)
                ExecuteEvents.Execute(_pressTarget, _pointerData, ExecuteEvents.pointerUpHandler);
        }

        if (_currentHover != null && _pointerData != null)
            ExecuteEvents.ExecuteHierarchy(_currentHover, _pointerData, ExecuteEvents.pointerExitHandler);

        _currentHover = null;
        _pressTarget = null;
        _isPointerDown = false;
        if (_pointerData != null)
        {
            _pointerData.pointerDrag = null;
            _pointerData.dragging = false;
            _pointerData.pointerPress = null;
        }
    }

    private void OnEnable()
    {
        if (traceInput)
            Debug.Log($"{TracePrefix} OnEnable bridgeEnabled={_bridgeEnabled}", this);
    }

    private void OnDisable()
    {
        if (traceInput)
            Debug.Log($"{TracePrefix} OnDisable (will force bridge off) wasEnabled={_bridgeEnabled}", this);
        SetBridgeEnabled(false);
    }

    private void MaybeTraceSummary(string note)
    {
        if (!traceInput || Time.unscaledTime < _nextTraceTime)
            return;

        _nextTraceTime = Time.unscaledTime + Mathf.Max(0.1f, traceInterval);

        var sb = new StringBuilder(256);
        sb.Append(TracePrefix).Append(" sample");
        if (!string.IsNullOrEmpty(note))
            sb.Append(" [").Append(note).Append(']');
        sb.Append(" frames=").Append(_sampleFrames)
            .Append(" overScreen=").Append(_overScreenFrames)
            .Append(" uiHover=").Append(_uiHoverFrames)
            .Append(" lastHover=").Append(_lastHoverName)
            .Append(" lastOtherHit=").Append(_lastOtherHitName)
            .Append(" fails{presenter=").Append(_failNoPresenter)
            .Append(" noCol=").Append(_failNoCollider)
            .Append(" colOff=").Append(_failColliderDisabled)
            .Append(" noPhys=").Append(_failNoPhysicsHit)
            .Append(" otherOnly=").Append(_failHitOtherOnly)
            .Append(" uv=").Append(_failUv)
            .Append(" noES=").Append(_failNoEventSystem)
            .Append(" noMouse=").Append(_failNoMouse)
            .Append(" early=").Append(_failEarlyOut)
            .Append('}')
            .Append(" timeScale=").Append(Time.timeScale)
            .Append(" fov=").Append(gameplayCamera != null ? gameplayCamera.fieldOfView.ToString("F1") : "-");

        Debug.Log(sb.ToString(), this);
        ResetTraceCounters();
    }

    private void ResetTraceCounters()
    {
        _sampleFrames = 0;
        _overScreenFrames = 0;
        _uiHoverFrames = 0;
        _failNoPresenter = 0;
        _failNoCollider = 0;
        _failColliderDisabled = 0;
        _failNoPhysicsHit = 0;
        _failHitOtherOnly = 0;
        _failUv = 0;
        _failNoEventSystem = 0;
        _failNoMouse = 0;
        _failEarlyOut = 0;
    }

    private void LogWiring(string reason)
    {
        Collider col = screenPresenter != null ? screenPresenter.DisplayCollider : null;
        var sb = new StringBuilder(512);
        sb.Append(TracePrefix).Append(' ').Append(reason)
            .Append(" bridge=").Append(_bridgeEnabled)
            .Append(" enabledSelf=").Append(isActiveAndEnabled)
            .Append(" timeScale=").Append(Time.timeScale)
            .Append("\n  gameplayCam=").Append(NameOf(gameplayCamera))
            .Append(" uiCam=").Append(NameOf(uiCamera))
            .Append(" uiCamOn=").Append(uiCamera != null && uiCamera.enabled)
            .Append(" uiCamActive=").Append(uiCamera != null && uiCamera.gameObject.activeInHierarchy)
            .Append(" rt=").Append(uiCamera != null && uiCamera.targetTexture != null ? uiCamera.targetTexture.name : "null")
            .Append("\n  canvas=").Append(NameOf(phoneCanvas))
            .Append(" canvasActive=").Append(phoneCanvas != null && phoneCanvas.gameObject.activeInHierarchy)
            .Append(" raycaster=").Append(_graphicRaycaster != null)
            .Append("\n  presenter=").Append(NameOf(screenPresenter))
            .Append(" displayCol=").Append(col != null ? col.name : "null")
            .Append(" colEnabled=").Append(col != null && col.enabled)
            .Append(" colActive=").Append(col != null && col.gameObject.activeInHierarchy)
            .Append("\n  eventSystem=").Append(EventSystem.current != null ? EventSystem.current.name : "null")
            .Append(" mouse=").Append(Mouse.current != null)
            .Append(" cursorLocked=").Append(Cursor.lockState);
        Debug.Log(sb.ToString(), this);
    }

    private void DumpRaycastHits(string reason)
    {
        if (gameplayCamera == null || Mouse.current == null)
            return;

        Vector2 mouse = Mouse.current.position.ReadValue();
        Ray ray = gameplayCamera.ScreenPointToRay(mouse);
        Collider want = screenPresenter != null ? screenPresenter.DisplayCollider : null;
        string geomLabel = "miss";
        if (screenPresenter != null &&
            screenPresenter.TryRaycastDisplay(ray, maxRayDistance, out Vector3 geomPt, out _))
            geomLabel = Vector3.Distance(ray.origin, geomPt).ToString("F3");
        int hitCount = Physics.RaycastNonAlloc(ray, HitBuffer, maxRayDistance, ~0, QueryTriggerInteraction.Ignore);
        var sb = new StringBuilder(256);
        sb.Append(TracePrefix).Append(' ').Append(reason)
            .Append(" geom=").Append(geomLabel)
            .Append(" worldHitCount=").Append(hitCount);
        for (int i = 0; i < hitCount; i++)
        {
            var h = HitBuffer[i];
            sb.Append("\n  [").Append(i).Append("] ").Append(h.collider != null ? h.collider.name : "?")
                .Append(" dist=").Append(h.distance.ToString("F3"))
                .Append(h.collider == want ? " <<DISPLAY" : "");
        }

        if (_raycastResults.Count > 0)
        {
            sb.Append("\n  uiHits=");
            for (int i = 0; i < _raycastResults.Count && i < 5; i++)
                sb.Append(' ').Append(_raycastResults[i].gameObject != null ? _raycastResults[i].gameObject.name : "?");
        }
        else
        {
            sb.Append("\n  uiHits=0 pos=").Append(_uiPixelPos);
        }

        Debug.Log(sb.ToString(), this);
    }

    private static string NameOf(Object obj) => obj != null ? obj.name : "null";
}

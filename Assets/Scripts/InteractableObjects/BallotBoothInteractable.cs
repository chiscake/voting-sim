using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Voting booth table interaction.
/// With the ballot held in hand, pressing E places a 3D A4 ballot sheet on the booth table,
/// smoothly tilts the player camera above the sheet, lets the voter toggle any combination of
/// checkboxes directly on the 3D sheet (0, 1, or multiple), and on clicking the Finish button
/// submits the result to <see cref="ElectionSession"/>, logs an info summary, returns the marked
/// ballot to the player's inventory, and smoothly restores the camera to the player's head.
/// </summary>
[DisallowMultipleComponent]
public class BallotBoothInteractable : MonoBehaviour, IInteractable
{
    private enum BoothState
    {
        Idle,
        Entering,
        Voting,
        Exiting
    }

    [Header("Items")]
    [SerializeField] private ItemData ballotItem;

    [Header("Placed Ballot")]
    [Tooltip("World Ballot prefab (with BallotSheetView on the root) placed on the booth table.")]
    [SerializeField] private GameObject placedBallotPrefab;
    [Tooltip("Ballot center position in booth-local space (table top is at y = 1.01).")]
    [SerializeField] private Vector3 ballotLocalPosition = new Vector3(0f, 1.012f, -0.25f);
    [Tooltip("Ballot rotation in booth-local space; 180 around Y faces the voter standing at +Z looking toward -Z.")]
    [SerializeField] private Vector3 ballotLocalEulerAngles = new Vector3(0f, 180f, 0f);
    [Tooltip("Scale multiplier applied to the placed ballot prefab (1 = native real-world A4: 210 x 297 mm).")]
    [SerializeField] private float placedBallotScale = 1f;

    [Header("Camera Framing")]
    [Tooltip("Height of the camera above the ballot surface (metres).")]
    [SerializeField] private float cameraHeightAboveBallot = 0.34f;
    [Tooltip("Offset back toward the voter (+Z in booth-local space) for a natural head-tilt angle (~75 deg).")]
    [SerializeField] private float cameraBackOffset = 0.09f;
    [Tooltip("Optional forward/back offset of the camera look point along booth-local Z.")]
    [SerializeField] private float cameraLookOffsetZ = 0f;
    [Tooltip("Duration (seconds) of the smooth camera transition to/from the ballot.")]
    [SerializeField] private float cameraTransitionDuration = 0.35f;

    [Header("Player Stand")]
    [Tooltip("Extra gap (metres) between the player capsule and the front edge of the booth table at the standing point.")]
    [SerializeField] private float standClearance = 0.12f;
    [Tooltip("Fallback front edge of the table top in booth-local Z (voter side is +Z), used when no Table collider is found.")]
    [SerializeField] private float fallbackTableFrontLocalZ = -0.05f;
    [Tooltip("Fallback player capsule radius (metres), used when the player has no CharacterController.")]
    [SerializeField] private float fallbackPlayerRadius = 0.32f;

    [Header("UI")]
    [SerializeField] private string finishButtonLabel = "Завершить";
    [SerializeField] private Font uiFont;

    [Header("Prompts")]
    [SerializeField] private string placePromptText = "[E] Положить бюллетень на стол";
    [SerializeField] private string takeInHandPromptText = "Возьмите бюллетень в руку";

    private BoothState _state = BoothState.Idle;
    private PlayerController _player;
    private Camera _camera;
    private int _savedSlotIndex = -1;
    private Vector3 _savedCamLocalPos;
    private Quaternion _savedCamLocalRot;

    private GameObject _placedBallot;
    private BallotSheetView _sheetView;
    private GameObject _finishCanvasGo;
    private RectTransform _finishButtonRect;
    private GameObject _temporaryEventSystemGo;
    private Coroutine _transitionRoutine;

    private PlayerCharacterControllerState _controllerState;
    private Vector3 _standWorldPos;
    private Quaternion _standWorldRot;
    private bool _bodyPlaced;

    private struct PlayerCharacterControllerState
    {
        public CharacterController Controller;
        public bool WasEnabled;
    }

    private PlayerController ResolvePlayer()
    {
        if (_player == null)
            _player = FindFirstObjectByType<PlayerController>();
        return _player;
    }

    public string GetInteractPrompt()
    {
        if (_state != BoothState.Idle || ballotItem == null)
            return string.Empty;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        if (inventory == null)
            return string.Empty;

        if (inventory.GetSelectedItemData() == ballotItem)
            return placePromptText;

        if (inventory.HasItem(ballotItem) && !string.IsNullOrEmpty(takeInHandPromptText))
            return takeInHandPromptText;

        return string.Empty;
    }

    public void Interact(PlayerController player)
    {
        if (_state != BoothState.Idle || player == null || ballotItem == null)
            return;

        PlayerInventoryHandler inventory = player.InventoryHandler;
        if (inventory == null || inventory.GetSelectedItemData() != ballotItem)
            return;

        if (player.mainCamera == null)
        {
            Debug.LogError("[BallotBoothInteractable] Player mainCamera is missing.", this);
            return;
        }

        _player = player;
        _camera = player.mainCamera;
        _savedSlotIndex = inventory.SelectedSlotIndex;

        if (!inventory.TryRemoveItem(ballotItem))
            return;

        if (ElectionSession.Instance != null && !ElectionSession.Instance.HasSelection)
            ElectionSession.Instance.EnsureSelection();

        _placedBallot = SpawnPlacedBallot(out _sheetView);
        if (_placedBallot == null || _sheetView == null)
        {
            inventory.TryAddItemAtSlot(ballotItem, _savedSlotIndex);
            Debug.LogError("[BallotBoothInteractable] Failed to spawn placed ballot with BallotSheetView.", this);
            return;
        }

        _savedCamLocalPos = _camera.transform.localPosition;
        _savedCamLocalRot = _camera.transform.localRotation;

        // Stop any current motion and lock body movement/look for the whole booth interaction.
        _player.BeginBodyControlLock();
        // The visible body model normally follows the camera's local X/Z offset; pin it to the root so
        // the camera flying over the sheet does not drag the body into the table.
        _player.SetBodyModelPinnedToRoot(true);

        _standWorldPos = ComputeStandWorldPosition(_player);
        _standWorldRot = ComputeFaceTableRotation();
        _bodyPlaced = false;
        SetCharacterControllerEnabled(false);
        _player.UnlockCursor();
        _player.SetCrosshairVisible(false);

        if (_player.interactionPromptText != null)
            _player.interactionPromptText.text = string.Empty;
        _player.InteractionKeyHint?.Clear();
        _player.InteractionHandler?.ClearOutline();

        ShowFinishUi();

        if (_transitionRoutine != null)
            StopCoroutine(_transitionRoutine);
        _transitionRoutine = StartCoroutine(EnterBoothRoutine());
    }

    private void Update()
    {
        if (_state != BoothState.Voting || _camera == null || _sheetView == null)
            return;

        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        Vector2 mousePos = mouse.position.ReadValue();
        bool pointerOverFinishButton = _finishButtonRect != null
            && RectTransformUtility.RectangleContainsScreenPoint(_finishButtonRect, mousePos, null);
        if (pointerOverFinishButton)
        {
            _sheetView.SetHoveredRow(-1);
            return;
        }
        BallotCheckboxTarget hitTarget = RaycastCheckbox(mousePos);
        _sheetView.SetHoveredRow(hitTarget != null ? hitTarget.RowIndex : -1);

        if (mouse.leftButton.wasPressedThisFrame && hitTarget != null)
        {
            _sheetView.MarkRow(hitTarget.RowIndex);
        }
    }

    private BallotCheckboxTarget RaycastCheckbox(Vector2 screenPosition)
    {
        Ray ray = _camera.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 3f, ~0, QueryTriggerInteraction.Collide);

        BallotCheckboxTarget best = null;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            var target = hits[i].collider.GetComponent<BallotCheckboxTarget>();
            if (target != null && target.Sheet == _sheetView && hits[i].distance < bestDist)
            {
                bestDist = hits[i].distance;
                best = target;
            }
        }

        return best;
    }

    private GameObject SpawnPlacedBallot(out BallotSheetView sheetView)
    {
        sheetView = null;
        GameObject prefab = placedBallotPrefab != null ? placedBallotPrefab : ballotItem.itemPrefab;
        if (prefab == null)
            return null;

        Vector3 worldPos = transform.TransformPoint(ballotLocalPosition);
        Quaternion worldRot = transform.rotation * Quaternion.Euler(ballotLocalEulerAngles);

        GameObject go = Instantiate(prefab, worldPos, worldRot);
        go.name = "Ballot_OnBoothTable";
        go.transform.localScale = Vector3.one * placedBallotScale;

        Rigidbody body = go.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.isKinematic = true;
            body.useGravity = false;
        }

        WorldItem worldItem = go.GetComponent<WorldItem>();
        if (worldItem != null)
            worldItem.enabled = false;

        Outline outline = go.GetComponent<Outline>();
        if (outline != null)
            outline.enabled = false;

        // Disable root/non-checkbox colliders so only checkbox hit targets receive clicks.
        Collider[] allColliders = go.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < allColliders.Length; i++)
        {
            if (allColliders[i].GetComponent<BallotCheckboxTarget>() == null)
                allColliders[i].enabled = false;
        }

        sheetView = go.GetComponent<BallotSheetView>();
        if (sheetView == null)
            sheetView = go.AddComponent<BallotSheetView>();

        sheetView.BindAndRefresh();
        sheetView.SetInteractive(true);
        return go;
    }

    /// <summary>
    /// Safe standing point in front of the booth table: centred on the booth X axis, on the voter side (+Z),
    /// at table front edge + player radius + <see cref="standClearance"/> along booth-local Z.
    /// The player's current world Y (floor height) is kept.
    /// </summary>
    private Vector3 ComputeStandWorldPosition(PlayerController player)
    {
        float radius = fallbackPlayerRadius;
        CharacterController cc = player.characterController != null
            ? player.characterController
            : player.GetComponent<CharacterController>();
        if (cc != null)
        {
            Vector3 s = cc.transform.lossyScale;
            radius = cc.radius * Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z));
        }

        float standLocalZ = ResolveTableFrontLocalZ() + radius + Mathf.Max(0f, standClearance);
        Vector3 world = transform.TransformPoint(new Vector3(0f, 0f, standLocalZ));
        world.y = player.transform.position.y;
        return world;
    }

    /// <summary>Voter-side edge of the table top in booth-local Z (largest local Z of the Table collider).</summary>
    private float ResolveTableFrontLocalZ()
    {
        float front = float.NegativeInfinity;
        foreach (BoxCollider box in GetComponentsInChildren<BoxCollider>(true))
        {
            if (box.transform == transform || !box.gameObject.name.StartsWith("Table", System.StringComparison.OrdinalIgnoreCase))
                continue;

            Vector3 c = box.center;
            Vector3 e = box.size * 0.5f;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + new Vector3(
                    (i & 1) == 0 ? -e.x : e.x,
                    (i & 2) == 0 ? -e.y : e.y,
                    (i & 4) == 0 ? -e.z : e.z);
                Vector3 local = transform.InverseTransformPoint(box.transform.TransformPoint(corner));
                front = Mathf.Max(front, local.z);
            }
        }

        return float.IsNegativeInfinity(front) ? fallbackTableFrontLocalZ : front;
    }

    /// <summary>Body rotation facing the table (toward booth-local -Z), yaw only.</summary>
    private Quaternion ComputeFaceTableRotation()
    {
        Vector3 face = -transform.forward;
        face.y = 0f;
        if (face.sqrMagnitude < 1e-6f)
            return _player != null ? _player.transform.rotation : Quaternion.identity;
        return Quaternion.LookRotation(face.normalized, Vector3.up);
    }

    private void SetCharacterControllerEnabled(bool enabled)
    {
        if (_player == null)
            return;

        CharacterController cc = _player.characterController != null
            ? _player.characterController
            : _player.GetComponent<CharacterController>();
        if (cc == null)
            return;

        if (!enabled)
        {
            if (_controllerState.Controller == null)
                _controllerState = new PlayerCharacterControllerState { Controller = cc, WasEnabled = cc.enabled };
            cc.enabled = false;
        }
        else if (_controllerState.Controller != null)
        {
            _controllerState.Controller.enabled = _controllerState.WasEnabled;
            _controllerState = default;
        }
    }

    private void PlaceBodyAtStand()
    {
        if (_player == null)
            return;
        _player.transform.SetPositionAndRotation(_standWorldPos, _standWorldRot);
        _bodyPlaced = true;
    }

    private IEnumerator EnterBoothRoutine()
    {
        _state = BoothState.Entering;

        Transform body = _player != null ? _player.transform : null;
        Vector3 bodyStartPos = body != null ? body.position : Vector3.zero;
        Quaternion bodyStartRot = body != null ? body.rotation : Quaternion.identity;

        Vector3 ballotWorldPos = transform.TransformPoint(ballotLocalPosition);
        Vector3 boothUp = transform.up;
        Vector3 boothTowardVoter = transform.forward;
        Vector3 boothTowardWall = -transform.forward;

        Vector3 targetPos = ballotWorldPos
                            + boothUp * cameraHeightAboveBallot
                            + boothTowardVoter * cameraBackOffset;
        Vector3 lookTarget = ballotWorldPos + boothTowardVoter * cameraLookOffsetZ;
        Quaternion targetRot = Quaternion.LookRotation((lookTarget - targetPos).normalized, boothTowardWall);

        Vector3 startPos = _camera.transform.position;
        Quaternion startRot = _camera.transform.rotation;

        float duration = Mathf.Max(0.01f, cameraTransitionDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float s = t * t * (3f - 2f * t);
            // Body moves to the safe stand point in parallel; the camera is a child of the body,
            // so its world pose is written after the body and stays independent of it.
            if (body != null)
                body.SetPositionAndRotation(
                    Vector3.Lerp(bodyStartPos, _standWorldPos, s),
                    Quaternion.Slerp(bodyStartRot, _standWorldRot, s));
            _camera.transform.position = Vector3.Lerp(startPos, targetPos, s);
            _camera.transform.rotation = Quaternion.Slerp(startRot, targetRot, s);
            yield return null;
        }

        PlaceBodyAtStand();
        SetCharacterControllerEnabled(true);
        _camera.transform.position = targetPos;
        _camera.transform.rotation = targetRot;
        _state = BoothState.Voting;
        _transitionRoutine = null;
    }

    private void LateUpdate()
    {
        // Keep the body fixed at the stand point while filling the ballot and while the camera returns.
        if ((_state == BoothState.Voting || _state == BoothState.Exiting) && _bodyPlaced && _player != null)
        {
            Transform body = _player.transform;
            if ((body.position - _standWorldPos).sqrMagnitude > 1e-8f || Quaternion.Angle(body.rotation, _standWorldRot) > 0.01f)
                body.SetPositionAndRotation(_standWorldPos, _standWorldRot);
        }
    }

    public void FinishVoting()
    {
        if (_state != BoothState.Voting && _state != BoothState.Entering)
            return;

        if (_transitionRoutine != null)
        {
            StopCoroutine(_transitionRoutine);
            _transitionRoutine = null;
        }

        // Body is never moved on exit; make sure it stands at the safe point and its controller is on.
        if (!_bodyPlaced)
            PlaceBodyAtStand();
        SetCharacterControllerEnabled(true);

        List<int> checkedIndices = _sheetView != null ? _sheetView.GetCheckedIndices() : new List<int>();
        BallotResult result = ElectionSession.Instance != null
            ? ElectionSession.Instance.SubmitBallot(checkedIndices)
            : null;

        LogBallotResult(result, checkedIndices);

        HideFinishUi();

        if (_placedBallot != null)
        {
            Destroy(_placedBallot);
            _placedBallot = null;
            _sheetView = null;
        }

        if (_player != null && _player.InventoryHandler != null && ballotItem != null)
            _player.InventoryHandler.TryAddItemAtSlot(ballotItem, _savedSlotIndex);

        _transitionRoutine = StartCoroutine(ExitBoothRoutine());
    }

    private IEnumerator ExitBoothRoutine()
    {
        _state = BoothState.Exiting;

        Vector3 startPos = _camera.transform.position;
        Quaternion startRot = _camera.transform.rotation;

        Transform parent = _camera.transform.parent;
        float duration = Mathf.Max(0.01f, cameraTransitionDuration);
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float s = t * t * (3f - 2f * t);

            Vector3 targetPos = parent != null ? parent.TransformPoint(_savedCamLocalPos) : _savedCamLocalPos;
            Quaternion targetRot = parent != null ? parent.rotation * _savedCamLocalRot : _savedCamLocalRot;

            _camera.transform.position = Vector3.Lerp(startPos, targetPos, s);
            _camera.transform.rotation = Quaternion.Slerp(startRot, targetRot, s);
            yield return null;
        }

        _camera.transform.localPosition = _savedCamLocalPos;
        _camera.transform.localRotation = _savedCamLocalRot;

        if (_player != null)
        {
            _player.SetBodyModelPinnedToRoot(false);
            _player.EndBodyControlLock();
            _player.LockCursor();
            _player.SetCrosshairVisible(true);
        }

        _bodyPlaced = false;
        _state = BoothState.Idle;
        _transitionRoutine = null;
    }

    private void LogBallotResult(BallotResult result, List<int> checkedIndices)
    {
        var sb = new StringBuilder();
        sb.Append("[BallotBooth] Заполнение бюллетеня завершено | ");

        if (result != null)
        {
            string validity = result.IsValid ? "Действительный" : "Недействительный";
            sb.Append($"Статус: {result.Status} ({validity}) | ");
        }

        if (checkedIndices == null || checkedIndices.Count == 0)
        {
            sb.Append("Отметки: нет (пустой бюллетень)");
        }
        else
        {
            sb.Append("Отметки: [");
            for (int i = 0; i < checkedIndices.Count; i++)
            {
                if (i > 0) sb.Append(", ");
                int idx = checkedIndices[i];
                string label = _sheetView != null ? _sheetView.DescribeRow(idx) : idx.ToString();
                sb.Append($"{idx}: {label}");
            }
            sb.Append(']');
        }

        Debug.Log(sb.ToString(), this);
    }

    private void ShowFinishUi()
    {
        HideFinishUi();

        if (EventSystem.current == null)
        {
            _temporaryEventSystemGo = new GameObject("BallotBoothEventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        }

        _finishCanvasGo = new GameObject("BallotBoothFinishCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Canvas canvas = _finishCanvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = _finishCanvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        var btnGo = new GameObject("FinishButton", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
        btnGo.transform.SetParent(_finishCanvasGo.transform, false);

        RectTransform btnRt = btnGo.GetComponent<RectTransform>();
        _finishButtonRect = btnRt;
        btnRt.anchorMin = new Vector2(1f, 0f);
        btnRt.anchorMax = new Vector2(1f, 0f);
        btnRt.pivot = new Vector2(1f, 0f);
        btnRt.sizeDelta = new Vector2(240f, 60f);
        btnRt.anchoredPosition = new Vector2(-40f, 36f);

        Image btnImg = btnGo.GetComponent<Image>();
        btnImg.color = new Color(0.12f, 0.25f, 0.56f, 0.96f);

        Button btn = btnGo.GetComponent<Button>();
        ColorBlock colors = btn.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(0.88f, 0.93f, 1f, 1f);
        colors.pressedColor = new Color(0.76f, 0.84f, 0.96f, 1f);
        btn.colors = colors;
        btn.onClick.AddListener(FinishVoting);

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(btnRt, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = Vector2.zero;
        txtRt.offsetMax = Vector2.zero;

        TextMeshProUGUI label = txtGo.GetComponent<TextMeshProUGUI>();
        label.text = finishButtonLabel;
        label.fontSize = 24f;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Color.white;
        label.raycastTarget = false;

        TMP_FontAsset themeFont = ResolveButtonFont();
        if (themeFont != null)
            label.font = themeFont;
    }

    private TMP_FontAsset ResolveButtonFont()
    {
        if (uiFont != null)
            return PassportFonts.CreateFrom(uiFont);

        TMP_FontAsset[] loaded = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        for (int i = 0; i < loaded.Length; i++)
        {
            if (loaded[i] != null && loaded[i].name.IndexOf("Nunito", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return loaded[i];
        }

        return TMP_Settings.defaultFontAsset;
    }

    private void HideFinishUi()
    {
        _finishButtonRect = null;
        if (_finishCanvasGo != null)
        {
            Destroy(_finishCanvasGo);
            _finishCanvasGo = null;
        }

        if (_temporaryEventSystemGo != null)
        {
            Destroy(_temporaryEventSystemGo);
            _temporaryEventSystemGo = null;
        }
    }

    private void OnDestroy()
    {
        HideFinishUi();

        if (_placedBallot != null)
        {
            Destroy(_placedBallot);
            _placedBallot = null;
        }

        if (_state != BoothState.Idle && _player != null)
        {
            if (_camera != null)
            {
                _camera.transform.localPosition = _savedCamLocalPos;
                _camera.transform.localRotation = _savedCamLocalRot;
            }
            SetCharacterControllerEnabled(true);
            _player.SetBodyModelPinnedToRoot(false);
            _player.isDrawingMode = false;
            _player.LockCursor();
            _player.SetCrosshairVisible(true);
            _state = BoothState.Idle;
        }
    }
}

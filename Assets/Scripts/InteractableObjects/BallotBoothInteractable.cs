using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Voting booth table interaction.
/// With the ballot held in hand, pressing E places a 3D A4 ballot sheet on the booth table,
/// smoothly tilts the player camera above the sheet, lets the voter toggle any combination of
/// checkboxes directly on the 3D sheet (0, 1, or multiple), and on clicking the Finish button
/// submits the result to <see cref="ElectionSession"/>, logs an info summary, returns the marked
/// ballot to the player's inventory, and smoothly restores the camera to the player's head.
/// Voting is finished by clicking the booth's pen stand, clicking the world-space "Finish" plaque
/// that appears on the table on the voter's side of the stand, or pressing Esc (optional).
/// </summary>
[DisallowMultipleComponent]
public class BallotBoothInteractable : MonoBehaviour, IInteractable, IQuestInteractionGate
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

    [Header("Pen Cursor")]
    [Tooltip("Pen of this booth (with BoothPenCursor) used as the 3D cursor while filling in the ballot. Empty = the normal system cursor is used.")]
    [SerializeField] private BoothPenCursor boothPen;

    [Header("Finish Controls")]
    [Tooltip("Pen stand of this booth. Clicking it finishes voting; the finish plaque is placed next to it and follows it when it is moved.")]
    [SerializeField] private Transform boothPenStand;
    [Tooltip("Esc finishes voting while the ballot is being filled in this booth.")]
    [SerializeField] private bool allowEscapeToFinish = true;
    [Tooltip("Append the Esc hint to the plaque label when Esc finishing is enabled.")]
    [SerializeField] private bool showEscapeHintOnButton = true;
    [SerializeField] private string escapeHintSuffix = " (Esc)";
    [Tooltip("Material of the plaque; use a URP Lit material so it is shaded in the booth shadow. Empty = a plain URP Lit paper-like material is created.")]
    [SerializeField] private Material finishButtonMaterial;
    [Tooltip("Plaque size in metres: width (booth X), thickness (up), depth (toward the voter).")]
    [SerializeField] private Vector3 finishButtonSize = new Vector3(0.064f, 0.002f, 0.02f);
    [Tooltip("Gap (metres) between the stand footprint edge and the plaque edge.")]
    [SerializeField] private float finishButtonGap = 0.011f;
    [Tooltip("Stand footprint half-size (metres) along booth Z, used when the stand has no collider.")]
    [SerializeField] private float fallbackStandHalfDepth = 0.025f;
    [Tooltip("Stand height (metres) used to lift the pen cursor over the stand when the stand has no collider.")]
    [SerializeField] private float fallbackStandHeight = 0.0384f;
    [SerializeField] private Color finishButtonTextColor = new Color(0.08f, 0.10f, 0.18f, 1f);
    [SerializeField] private Color finishOutlineColor = Color.white;
    [SerializeField, Range(0f, 10f)] private float finishOutlineWidth = 10f;

    [Header("UI")]
    [SerializeField] private string finishButtonLabel = "Завершить";
    [SerializeField] private Font uiFont;

    [Header("Prompts")]
    [SerializeField] private string placePromptText = "[E] Положить бюллетень на стол";
    [SerializeField] private string takeInHandPromptText = "Возьмите бюллетень в руку";

    [Header("Quest Guide")]
    [Tooltip("Quest step completed immediately when voting is finished. 0 disables.")]
    [SerializeField, Min(0)] private int finishVotingQuestId = 8;

    private BoothState _state = BoothState.Idle;
    private PlayerController _player;
    private Camera _camera;
    private int _savedSlotIndex = -1;
    private Vector3 _savedCamLocalPos;
    private Quaternion _savedCamLocalRot;

    private GameObject _placedBallot;
    private BallotSheetView _sheetView;
    private GameObject _finishButtonGo;
    private Collider _finishButtonCollider;
    private Outline _finishButtonOutline;
    private Outline _standOutline;
    private Collider[] _standColliders;
    private bool _finishHovered;
    private Coroutine _transitionRoutine;
    private bool _penCursorActive;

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
            _player = FindAnyObjectByType<PlayerController>();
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

    public bool CanCompleteQuestInteraction(QuestInteractionTrigger trigger)
    {
        if (trigger != QuestInteractionTrigger.Primary || _state != BoothState.Idle || ballotItem == null)
            return false;

        PlayerController player = ResolvePlayer();
        PlayerInventoryHandler inventory = player != null ? player.InventoryHandler : null;
        return inventory != null && inventory.GetSelectedItemData() == ballotItem;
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

        ShowFinishControls();
        BeginPenCursor();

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

        if (allowEscapeToFinish && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            FinishVoting();
            return;
        }

        Vector2 mousePos = mouse.position.ReadValue();
        // One ray decides what is under the cursor: the nearest of a checkbox, the pen stand and the finish plaque.
        RaycastPointer(mousePos, out BallotCheckboxTarget hitTarget, out bool overFinish, out bool overStand);
        SetFinishHovered(overFinish);
        UpdatePenElevation(overStand, overFinish);
        _sheetView.SetHoveredRow(!overFinish && hitTarget != null ? hitTarget.RowIndex : -1);

        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (overFinish)
                FinishVoting();
            else if (hitTarget != null)
                _sheetView.MarkRow(hitTarget.RowIndex);
        }
    }

    private void RaycastPointer(Vector2 screenPosition, out BallotCheckboxTarget checkbox, out bool overFinish, out bool overStand)
    {
        checkbox = null;
        overFinish = false;
        overStand = false;

        Ray ray = _camera.ScreenPointToRay(screenPosition);
        RaycastHit[] hits = Physics.RaycastAll(ray, 3f, ~0, QueryTriggerInteraction.Collide);

        float checkboxDist = float.PositiveInfinity;
        float finishDist = float.PositiveInfinity;
        float standDist = float.PositiveInfinity;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            var target = col.GetComponent<BallotCheckboxTarget>();
            if (target != null && target.Sheet == _sheetView && hits[i].distance < checkboxDist)
            {
                checkboxDist = hits[i].distance;
                checkbox = target;
            }
            else if (IsFinishCollider(col) && hits[i].distance < finishDist)
            {
                finishDist = hits[i].distance;
                if (IsStandCollider(col))
                    standDist = hits[i].distance;
            }
        }

        overFinish = finishDist < checkboxDist;
        if (overFinish)
            checkbox = null;
        overStand = overFinish && standDist <= finishDist;
    }

    private bool IsStandCollider(Collider col)
    {
        if (col == null || _standColliders == null)
            return false;
        for (int i = 0; i < _standColliders.Length; i++)
        {
            if (_standColliders[i] == col)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Lifts the pen cursor while it hovers the stand, so the pen does not pass through it:
    /// over the stand by the stand height, over the thin finish plaque by the plaque thickness.
    /// </summary>
    private void UpdatePenElevation(bool overStand, bool overFinish)
    {
        if (!_penCursorActive || boothPen == null)
            return;

        float extra = 0f;
        if (overStand)
            extra = GetStandHeight();
        else if (overFinish)
            extra = GetFinishPlaqueThickness();
        boothPen.SetExtraElevation(extra);
    }

    /// <summary>Height of the pen stand above the table, from its collider bounds.</summary>
    private float GetStandHeight()
    {
        if (_standColliders != null)
        {
            bool hasBounds = false;
            Bounds bounds = new Bounds();
            for (int i = 0; i < _standColliders.Length; i++)
            {
                Collider c = _standColliders[i];
                if (c == null || !c.enabled)
                    continue;
                if (!hasBounds) { bounds = c.bounds; hasBounds = true; }
                else bounds.Encapsulate(c.bounds);
            }
            if (hasBounds && bounds.size.y > 1e-4f)
                return bounds.size.y;
        }
        return fallbackStandHeight;
    }

    private float GetFinishPlaqueThickness()
    {
        if (_finishButtonCollider != null)
            return _finishButtonCollider.bounds.size.y;
        return Mathf.Max(0f, finishButtonSize.y);
    }

    private bool IsFinishCollider(Collider col)
    {
        if (col == null)
            return false;
        if (_finishButtonCollider != null && col == _finishButtonCollider)
            return true;
        if (_standColliders != null)
        {
            for (int i = 0; i < _standColliders.Length; i++)
            {
                if (_standColliders[i] == col)
                    return true;
            }
        }
        return false;
    }

    private void SetFinishHovered(bool hovered)
    {
        if (_finishHovered == hovered)
            return;
        _finishHovered = hovered;
        if (_standOutline != null)
            _standOutline.enabled = hovered;
        if (_finishButtonOutline != null)
            _finishButtonOutline.enabled = hovered;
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

        if (finishVotingQuestId > 0)
            QuestGuideManager.NotifyQuestEvent(finishVotingQuestId);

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

        HideFinishControls();
        EndPenCursor();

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

    /// <summary>
    /// Prepares the finish controls for this voting session: enables stand picking, adds a disabled
    /// outline to the stand, and creates the world-space finish plaque on the voter's side of the stand.
    /// </summary>
    private void ShowFinishControls()
    {
        HideFinishControls();

        if (boothPenStand == null)
            return;

        _standColliders = boothPenStand.GetComponentsInChildren<Collider>(true);
        _standOutline = EnsureOutline(boothPenStand.gameObject);
        CreateFinishButton();
    }

    private Outline EnsureOutline(GameObject go)
    {
        Outline outline = go.GetComponent<Outline>();
        if (outline == null)
            outline = go.AddComponent<Outline>();
        outline.OutlineMode = Outline.Mode.OutlineVisible;
        outline.OutlineColor = finishOutlineColor;
        outline.OutlineWidth = finishOutlineWidth;
        outline.enabled = false;
        return outline;
    }

    /// <summary>
    /// Builds the plaque as a child of the pen stand, so it always follows the stand.
    /// "Below the stand" means toward the voter: the booth camera is placed on the voter side
    /// (booth-local +Z) with its up toward the back wall, so the bottom of the screen is booth-local +Z.
    /// </summary>
    private void CreateFinishButton()
    {
        Vector3 towardVoter = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (towardVoter.sqrMagnitude < 1e-6f)
            towardVoter = transform.forward;
        towardVoter.Normalize();
        Quaternion rotation = Quaternion.LookRotation(towardVoter, Vector3.up);

        float standHalfDepth = fallbackStandHalfDepth;
        Bounds standBounds = default;
        bool hasBounds = false;
        if (_standColliders != null)
        {
            foreach (Collider c in _standColliders)
            {
                if (c == null)
                    continue;
                if (!hasBounds) { standBounds = c.bounds; hasBounds = true; }
                else standBounds.Encapsulate(c.bounds);
            }
        }
        if (hasBounds)
        {
            Vector3 e = standBounds.extents;
            standHalfDepth = Mathf.Abs(towardVoter.x) * e.x + Mathf.Abs(towardVoter.y) * e.y + Mathf.Abs(towardVoter.z) * e.z;
        }

        Vector3 size = new Vector3(
            Mathf.Max(0.005f, finishButtonSize.x),
            Mathf.Max(0.0005f, finishButtonSize.y),
            Mathf.Max(0.005f, finishButtonSize.z));

        Vector3 standCenter = hasBounds ? standBounds.center : boothPenStand.position;
        Vector3 plaqueCenter = standCenter + towardVoter * (standHalfDepth + Mathf.Max(0f, finishButtonGap) + size.z * 0.5f);
        // Rest the plaque on the table (the stand pivot is on the table top), slightly lifted to avoid z-fighting.
        plaqueCenter.y = boothPenStand.position.y + size.y * 0.5f + 0.0004f;

        _finishButtonGo = new GameObject("BoothFinishButton");
        Transform root = _finishButtonGo.transform;
        root.SetPositionAndRotation(plaqueCenter, rotation);
        root.SetParent(boothPenStand, true);

        GameObject plaque = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plaque.name = "Plaque";
        // CreatePrimitive adds a BoxCollider; keep it for the pointer raycast.
        plaque.transform.SetParent(root, false);
        plaque.transform.localScale = size;
        _finishButtonCollider = plaque.GetComponent<Collider>();

        MeshRenderer renderer = plaque.GetComponent<MeshRenderer>();
        if (finishButtonMaterial != null)
        {
            renderer.sharedMaterial = finishButtonMaterial;
        }
        else
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit != null)
            {
                var mat = new Material(lit) { name = "M_BoothFinishPlaque (Runtime)" };
                mat.SetColor("_BaseColor", new Color(0.96f, 0.95f, 0.92f, 1f));
                mat.SetFloat("_Smoothness", 0.15f);
                renderer.sharedMaterial = mat;
            }
        }

        _finishButtonOutline = EnsureOutline(_finishButtonGo);

        CreateFinishLabel(root, size);
    }

    private void CreateFinishLabel(Transform root, Vector3 size)
    {
        var canvasGo = new GameObject("LabelCanvas", typeof(RectTransform), typeof(Canvas));
        canvasGo.transform.SetParent(root, false);
        Canvas canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;

        RectTransform canvasRt = canvasGo.GetComponent<RectTransform>();
        const float unitsPerMetre = 1000f;
        canvasRt.sizeDelta = new Vector2(size.x * unitsPerMetre, size.z * unitsPerMetre);
        canvasRt.localScale = Vector3.one / unitsPerMetre;
        // Canvas local -Z is the printed face; LookRotation(-up, textUp) lays it flat facing up.
        // Text up points away from the voter (booth-local -Z), so the label reads upright for the voter.
        canvasRt.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.back);
        canvasRt.localPosition = new Vector3(0f, size.y * 0.5f + 0.0003f, 0f);

        var txtGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        txtGo.transform.SetParent(canvasRt, false);
        RectTransform txtRt = txtGo.GetComponent<RectTransform>();
        txtRt.anchorMin = Vector2.zero;
        txtRt.anchorMax = Vector2.one;
        txtRt.offsetMin = new Vector2(2f, 1f);
        txtRt.offsetMax = new Vector2(-2f, -1f);

        TextMeshProUGUI label = txtGo.GetComponent<TextMeshProUGUI>();
        label.text = allowEscapeToFinish && showEscapeHintOnButton ? finishButtonLabel + escapeHintSuffix : finishButtonLabel;
        label.fontStyle = FontStyles.Bold;
        label.alignment = TextAlignmentOptions.Center;
        label.color = finishButtonTextColor;
        label.raycastTarget = false;
        label.enableAutoSizing = true;
        label.fontSizeMin = 4f;
        label.fontSizeMax = 14f;
        label.textWrappingMode = TextWrappingModes.NoWrap;

        TMP_FontAsset font = ResolveButtonFont();
        if (font != null)
            label.font = font;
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

    /// <summary>Removes the finish plaque and turns off both finish outlines.</summary>
    private void HideFinishControls()
    {
        _finishHovered = false;
        if (_standOutline != null)
            _standOutline.enabled = false;
        _standOutline = null;

        if (_finishButtonGo != null)
        {
            Destroy(_finishButtonGo);
            _finishButtonGo = null;
        }
        _finishButtonCollider = null;
        _finishButtonOutline = null;
        _standColliders = null;
    }

    /// <summary>Hands the cursor over to this booth's pen, if one is assigned and usable.</summary>
    private void BeginPenCursor()
    {
        if (boothPen == null || !boothPen.isActiveAndEnabled || _camera == null)
            return;

        boothPen.Begin(_camera, transform, _placedBallot != null ? _placedBallot.transform : null, ballotLocalPosition);
        _penCursorActive = true;
    }

    /// <summary>Sends the pen back into its stand.</summary>
    private void EndPenCursor()
    {
        if (!_penCursorActive)
            return;
        _penCursorActive = false;
        if (boothPen != null)
            boothPen.End();
    }

    private void OnDisable()
    {
        HideFinishControls();
    }

    private void OnDestroy()
    {
        HideFinishControls();
        EndPenCursor();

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

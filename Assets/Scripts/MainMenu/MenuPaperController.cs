using System;
using UnityEngine;

/// <summary>
/// Focus and selection on the active menu sheet. A moving mouse takes the focus to the hovered row;
/// keyboard and gamepad step through the rows without fighting a resting cursor.
/// </summary>
[DisallowMultipleComponent]
public class MenuPaperController : MonoBehaviour
{
    private const float NavigateThreshold = 0.5f;
    private const float RepeatDelay = 0.35f;
    private const float RepeatInterval = 0.15f;

    [SerializeField] private Camera menuCamera;
    [SerializeField] private MenuAudioController menuAudio;

    private readonly RaycastHit[] _hits = new RaycastHit[16];
    private MenuPaperSheet _sheet;
    private int _focus = -1;
    private int _heldDirection;
    private float _repeatAt;
    private Vector2 _lastPoint;
    private bool _hasLastPoint;

    public event Action<MenuRowAction> Selected;

    public void SetSheet(MenuPaperSheet sheet)
    {
        SetFocus(-1);
        _sheet = sheet;
        _hasLastPoint = false;
    }

    public void Tick(MenuInput input)
    {
        if (_sheet == null || _sheet.Rows == null || _sheet.Rows.Length == 0)
            return;

        Vector2 point = input.Point;
        bool moved = _hasLastPoint && (point - _lastPoint).sqrMagnitude > 1f;
        _lastPoint = point;
        _hasLastPoint = true;

        bool clicked = input.ClickPressed;
        if (moved || clicked)
        {
            int hovered = RaycastRow(point);
            if (moved || hovered >= 0)
                SetFocus(hovered);

            if (clicked && hovered >= 0)
            {
                Activate(hovered);
                return;
            }
        }

        TickNavigation(input.Navigate);

        if (input.SubmitPressed)
        {
            if (_focus < 0)
                SetFocus(0);
            else
                Activate(_focus);
        }
    }

    private void TickNavigation(Vector2 navigate)
    {
        float axis = Mathf.Abs(navigate.y) >= Mathf.Abs(navigate.x) ? -navigate.y : navigate.x;
        int direction = axis > NavigateThreshold ? 1 : axis < -NavigateThreshold ? -1 : 0;

        if (direction == 0)
        {
            _heldDirection = 0;
            return;
        }

        if (direction != _heldDirection)
            _repeatAt = Time.unscaledTime + RepeatDelay;
        else if (Time.unscaledTime >= _repeatAt)
            _repeatAt = Time.unscaledTime + RepeatInterval;
        else
            return;

        _heldDirection = direction;

        int count = _sheet.Rows.Length;
        int next = _focus < 0
            ? (direction > 0 ? 0 : count - 1)
            : (_focus + direction + count) % count;
        SetFocus(next);
    }

    private void Activate(int index)
    {
        if (menuAudio != null)
            menuAudio.Play(MenuSound.Select);
        Selected?.Invoke(_sheet.Rows[index].Action);
    }

    private void SetFocus(int index)
    {
        if (index == _focus || _sheet == null)
            return;

        MenuPaperRow[] rows = _sheet.Rows;
        if (_focus >= 0 && _focus < rows.Length)
            rows[_focus].SetFocused(false);

        _focus = index;

        if (_focus < 0 || _focus >= rows.Length)
            return;

        rows[_focus].SetFocused(true);
        if (menuAudio != null)
        {
            menuAudio.Play(MenuSound.Hover);
            menuAudio.Play(MenuSound.CheckDraw);
        }
    }

    private int RaycastRow(Vector2 screenPoint)
    {
        if (menuCamera == null)
            return -1;

        Ray ray = menuCamera.ScreenPointToRay(screenPoint);
        int count = Physics.RaycastNonAlloc(ray, _hits, 10f, ~0, QueryTriggerInteraction.Collide);
        for (int i = 0; i < count; i++)
        {
            var row = _hits[i].collider.GetComponent<MenuPaperRow>();
            if (row == null)
                continue;

            int index = Array.IndexOf(_sheet.Rows, row);
            if (index >= 0)
                return index;
        }

        return -1;
    }
}

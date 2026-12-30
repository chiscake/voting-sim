using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menu navigation actions of the <c>UI</c> action map.
/// </summary>
public class MenuInput
{
    private readonly InputAction _navigate;
    private readonly InputAction _submit;
    private readonly InputAction _cancel;
    private readonly InputAction _point;
    private readonly InputAction _click;

    public MenuInput(InputActionAsset asset)
    {
        InputActionMap map = asset.FindActionMap("UI", true);
        _navigate = map.FindAction("Navigate", true);
        _submit = map.FindAction("Submit", true);
        _cancel = map.FindAction("Cancel", true);
        _point = map.FindAction("Point", true);
        _click = map.FindAction("Click", true);
    }

    public Vector2 Navigate => _navigate.ReadValue<Vector2>();
    public Vector2 Point => _point.ReadValue<Vector2>();
    public bool SubmitPressed => _submit.WasPressedThisFrame();
    public bool CancelPressed => _cancel.WasPressedThisFrame();
    public bool ClickPressed => _click.WasPressedThisFrame();

    public void Enable()
    {
        _navigate.Enable();
        _submit.Enable();
        _cancel.Enable();
        _point.Enable();
        _click.Enable();
    }

    public void Disable()
    {
        _navigate.Disable();
        _submit.Disable();
        _cancel.Disable();
        _point.Disable();
        _click.Disable();
    }
}

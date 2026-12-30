using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public enum MenuState
{
    MainSheet,
    SettingsPhone,
    CreditsSheet,
    ExitConfirm,
    CharacterCreation,
    TransitioningToGame
}

/// <summary>
/// State machine of the main menu: routes input and coordinates the camera, sheets, phone and character creation.
/// </summary>
[DisallowMultipleComponent]
public class MenuFlowController : MonoBehaviour
{
    [Header("Input")]
    [SerializeField] private InputActionAsset inputActions;

    [Header("Parts")]
    [SerializeField] private MenuCameraRig cameraRig;
    [SerializeField] private MenuPaperController paper;
    [SerializeField] private MenuAudioController menuAudio;
    [SerializeField] private PassportDeskCharacterCreation creation;

    [Header("Sheets")]
    [SerializeField] private MenuPaperSheet mainSheet;
    [SerializeField] private MenuPaperSheet creditsSheet;
    [SerializeField] private MenuPaperSheet exitSlip;

    [Header("Phone")]
    [SerializeField] private PhoneUIController phone;
    [SerializeField] private PhoneSettingsPageUI phoneSettings;

    [Header("Services")]
    [SerializeField] private SettingsManager settingsManagerPrefab;

    private MenuInput _input;

    public MenuState State { get; private set; } = MenuState.MainSheet;

    private void Awake()
    {
        _input = new MenuInput(inputActions);
    }

    private void OnEnable()
    {
        _input.Enable();
        paper.Selected += HandleRowSelected;
        creation.Confirmed += HandleCharacterConfirmed;
        phoneSettings.BackHandler = ReturnToMainSheet;
    }

    private void OnDisable()
    {
        _input.Disable();
        paper.Selected -= HandleRowSelected;
        creation.Confirmed -= HandleCharacterConfirmed;
        phoneSettings.BackHandler = null;
    }

    private void Start()
    {
        Time.timeScale = 1f;
        ShowCursor();

        if (SettingsManager.Instance == null && settingsManagerPrefab != null)
            Instantiate(settingsManagerPrefab);

        creation.SetFormActive(false);
        State = MenuState.MainSheet;
        paper.SetSheet(mainSheet);
        cameraRig.SnapTo(MenuView.MainSheet);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
            ShowCursor();
    }

    private void Update()
    {
        if (State == MenuState.TransitioningToGame)
            return;

        if (_input.CancelPressed)
        {
            HandleCancel();
            return;
        }

        if (!cameraRig.IsMoving)
            paper.Tick(_input);
    }

    public void ReturnToMainSheet()
    {
        ChangeState(MenuState.MainSheet);
    }

    private void HandleCancel()
    {
        switch (State)
        {
            case MenuState.CharacterCreation:
                if (!creation.TryBlurTextInput())
                    ReturnToMainSheet();
                break;
            case MenuState.SettingsPhone:
            case MenuState.CreditsSheet:
            case MenuState.ExitConfirm:
                ReturnToMainSheet();
                break;
        }
    }

    private void HandleRowSelected(MenuRowAction action)
    {
        switch (action)
        {
            case MenuRowAction.Play:
                ChangeState(MenuState.CharacterCreation);
                break;
            case MenuRowAction.Settings:
                ChangeState(MenuState.SettingsPhone);
                break;
            case MenuRowAction.Credits:
                ChangeState(MenuState.CreditsSheet);
                break;
            case MenuRowAction.Exit:
                ChangeState(MenuState.ExitConfirm);
                break;
            case MenuRowAction.Back:
                ReturnToMainSheet();
                break;
            case MenuRowAction.ConfirmExit:
                Quit();
                break;
        }
    }

    private void ChangeState(MenuState next)
    {
        if (next == State)
            return;

        MenuState previous = State;
        State = next;

        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(null);

        if (previous == MenuState.SettingsPhone)
            phone.Hide();
        if (previous == MenuState.CharacterCreation)
            creation.SetFormActive(false);

        paper.SetSheet(SheetFor(next));
        if (menuAudio != null)
            menuAudio.Play(MenuSound.CameraWhoosh);

        switch (next)
        {
            case MenuState.SettingsPhone:
                phone.Show(PhoneScreenId.Settings);
                cameraRig.MoveTo(MenuView.SettingsPhone, phoneSettings.SelectFirst);
                break;
            case MenuState.CharacterCreation:
                creation.Enter();
                cameraRig.MoveTo(MenuView.PhotoCorner, creation.SelectFirst);
                break;
            case MenuState.CreditsSheet:
                cameraRig.MoveTo(MenuView.CreditsSheet);
                break;
            case MenuState.ExitConfirm:
                cameraRig.MoveTo(MenuView.ExitSlip);
                break;
            default:
                cameraRig.MoveTo(MenuView.MainSheet, creation.ClearPreview);
                break;
        }
    }

    private MenuPaperSheet SheetFor(MenuState state)
    {
        switch (state)
        {
            case MenuState.MainSheet: return mainSheet;
            case MenuState.CreditsSheet: return creditsSheet;
            case MenuState.ExitConfirm: return exitSlip;
            default: return null;
        }
    }

    private void HandleCharacterConfirmed()
    {
        State = MenuState.TransitioningToGame;
        creation.SetFormActive(false);
    }

    private static void ShowCursor()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private static void Quit()
    {
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }
}

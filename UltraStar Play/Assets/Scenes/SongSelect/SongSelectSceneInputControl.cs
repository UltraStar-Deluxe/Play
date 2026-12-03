using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PrimeInputActions;
using UniInject;
using UniRx;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

#pragma warning disable CS0649

public class SongSelectSceneInputControl : MonoBehaviour, INeedInjection
{
    [Inject]
    private SongSelectSceneControl songSelectSceneControl;

    [Inject]
    private SongSelectMenuControl songSelectMenuControl;

    [Inject]
    private SongSelectSongQueueControl songSelectSongQueueControl;

    [Inject]
    private SongSelectModifiersControl songSelectModifiersControl;

    [Inject]
    private SongSearchControl songSearchControl;

    [Inject]
    private SongRouletteControl songRouletteControl;

    [Inject]
    private SceneNavigator sceneNavigator;

    [Inject]
    private FocusableNavigator focusableNavigator;

    [Inject(UxmlName = R.UxmlNames.songListView)]
    private VisualElement songListView;

    [Inject(UxmlName = R.UxmlNames.inputLegend, Optional = true)]
    private VisualElement inputLegendContainer;

    [Inject(UxmlName = R.UxmlNames.searchTextField)]
    private TextField searchTextField;

    [Inject]
    private UIDocument uiDocument;

    [Inject]
    private PanelHelper panelHelper;

    private readonly ReactiveProperty<string> fuzzySearchText = new("");
    public IObservable<string> FuzzySearchText => fuzzySearchText;
    private float fuzzySearchLastInputTimeInSeconds;
    private static readonly float fuzzySearchResetTimeInSeconds = 1.5f;

    // ReSharper disable Unity.PerformanceAnalysis
    void Start()
    {
        focusableNavigator.NoNavigationTargetFoundInListViewCallback = OnNoNavigationTargetFoundInListView;
        focusableNavigator.BeforeNavigationInListViewCallback = OnBeforeNavigationInListView;

        songListView.ReleaseMouse();

        // Toggle song entry in last edited playlist
        InputManager.GetInputAction(R.InputActions.usplay_toggleLastEditedPlaylistEntry).PerformedAsObservable()
            .Where(_ => InputManager.GetInputAction(R.InputActions.usplay_toggleLastEditedPlaylistActive).InputAction.ReadValue<float>() == 0)
            .Where(_ => InputManager.GetInputAction(R.InputActions.usplay_toggleLastEditedPlaylistEntry).InputAction.ReadValue<float>() >= 1)
            .Subscribe(_ => songSelectSceneControl.ToggleSelectedSongInLastEditedPlaylist());

        // Toggle last edited playlist is active
        InputManager.GetInputAction(R.InputActions.usplay_toggleLastEditedPlaylistActive).PerformedAsObservable()
            .Where(_ => InputManager.GetInputAction(R.InputActions.usplay_toggleLastEditedPlaylistActive).InputAction.ReadValue<float>() >= 1)
            .Subscribe(_ => songSelectSceneControl.ToggleLastEditedPlaylist());

        // Close search or leave scene with Back
        InputManager.GetInputAction(R.InputActions.usplay_back).PerformedAsObservable()
            .Subscribe(_ => OnBack());
        InputManager.GetInputAction(R.InputActions.usplay_search).PerformedAsObservable()
            .Subscribe(_ => songSearchControl.FocusSearchTextField());

        // Select random song
        InputManager.GetInputAction(R.InputActions.usplay_randomSong).PerformedAsObservable()
            .Subscribe(_ => songSelectSceneControl.SelectRandomSong());

        // Open the song editor
        InputManager.GetInputAction(R.InputActions.usplay_openSongEditor).PerformedAsObservable()
            .Subscribe(_ => songSelectSceneControl.StartSongEditorScene());

        // Toggle selected players
        InputManager.GetInputAction(R.InputActions.usplay_togglePlayers).PerformedAsObservable()
            .Subscribe(_ => songSelectSceneControl.ToggleSelectedPlayers());

        // Toggle song menu
        InputManager.GetInputAction(R.InputActions.usplay_toggleSongMenu).PerformedAsObservable()
            .Where(_ => !IsTextFieldFocused() && fuzzySearchText.Value.IsNullOrEmpty())
            .Subscribe(_ => songRouletteControl.OpenSelectedEntryContextMenu());

        // Open the sing scene
        InputManager.GetInputAction(R.InputActions.usplay_start).PerformedAsObservable()
            .Subscribe(_ => songSelectSceneControl.AttemptStartSelectedEntry());

        // Select controls
        InputManager.GetInputAction(R.InputActions.ui_scrollWheel).PerformedAsObservable()
            .Subscribe(OnScrollWheel);
        InputManager.GetInputAction(R.InputActions.usplay_nextSong).PerformedAsObservable()
            .Subscribe(_ => songRouletteControl.SelectNextEntry());
        InputManager.GetInputAction(R.InputActions.usplay_previousSong).PerformedAsObservable()
            .Subscribe(_ => songRouletteControl.SelectPreviousEntry());
        InputManager.GetInputAction(R.InputActions.usplay_nextSongByOrderProperty).PerformedAsObservable(1)
            .Subscribe(_ =>
            {
                InputManager.GetInputAction(R.InputActions.usplay_nextSong).CancelNotifyForThisFrame();
                songSearchControl.SelectNextEntryByOrderProperty();
            });
        InputManager.GetInputAction(R.InputActions.usplay_previousSongByOrderProperty).PerformedAsObservable(1)
            .Subscribe(_ =>
            {
                InputManager.GetInputAction(R.InputActions.usplay_previousSong).CancelNotifyForThisFrame();
                songSearchControl.SelectPreviousEntryByOrderProperty();
            });

        // Navigate to parent folder
        InputManager.GetInputAction(R.InputActions.usplay_navigateToParentFolder).PerformedAsObservable()
            .Where(_ => !IsTextFieldFocused() && fuzzySearchText.Value.IsNullOrEmpty())
            .Subscribe(ctx => songSelectSceneControl.TryNavigateToParentFolder());

        // Navigate to parent folder with right click on song list
        songListView.RegisterCallback<PointerUpEvent>(evt =>
        {
            VisualElement targetElement = evt.target as VisualElement;
            if (targetElement == null)
            {
                return;
            }
            List<VisualElement> ancestors = targetElement.GetAncestors();
            if (ancestors.AnyMatch(ancestor => ancestor.name == R.UxmlNames.songEntryUiRoot))
            {
                return;
            }

            if (evt.button == 1)
            {
                songSelectSceneControl.TryNavigateToParentFolder();
            }
        });
    }

    private bool IsTextFieldFocused()
    {
        return uiDocument.rootVisualElement.focusController.focusedElement is TextField;
    }

    private bool IsSearchTextFieldFocused()
    {
        return searchTextField.focusController.focusedElement == searchTextField
               || !searchTextField.value.IsNullOrEmpty();
    }

    private bool OnBeforeNavigationInListView(NavigationParameters navigationParameters)
    {
        if (navigationParameters.focusedVisualElement != songListView
            || songRouletteControl.Selection.Value.Entry == null)
        {
            return false;
        }

        if (navigationParameters.navigationDirection.x < 0
            && songRouletteControl.Selection.Value.Index == 0)
        {
            // Wrap around: select last song
            songRouletteControl.SelectVeryLastEntry();
            return true;
        }

        if (navigationParameters.navigationDirection.x > 0
            && songRouletteControl.Selection.Value.Index == songRouletteControl.Entries.Count - 1)
        {
            // Wrap around: select last song
            songRouletteControl.SelectVeryFirstEntry();
            return true;
        }

        return false;
    }

    private bool OnNoNavigationTargetFoundInListView(NoNavigationTargetFoundEvent evt)
    {
        if (evt.FocusedVisualElement == songListView
            && evt.NavigationDirection.x > 0
            && songRouletteControl.Entries.Count > 2)
        {
            // Wrap selection, i.e. select first song
            songRouletteControl.SelectEntryByIndex(0);
            return true;
        }
        else if (evt.FocusedVisualElement == songListView
            && evt.NavigationDirection.x < 0
            && songRouletteControl.Entries.Count > 2)
        {
            // Wrap selection, i.e. select first song
            songRouletteControl.SelectEntryByIndex(songRouletteControl.Entries.Count - 1);
            return true;
        }
        return false;
    }

    private void OnScrollWheel(InputAction.CallbackContext context)
    {
        if (!IsPointerOverSongList())
        {
            return;
        }

        if (context.ReadValue<Vector2>().y < 0)
        {
            songRouletteControl.SelectNextEntry();
        }
        if (context.ReadValue<Vector2>().y > 0)
        {
            songRouletteControl.SelectPreviousEntry();
        }
    }

    private bool IsPointerOverSongList()
    {
        VisualElement elementUnderPointer = VisualElementUtils.GetElementUnderPointer(uiDocument, panelHelper);
        if (elementUnderPointer == null)
        {
            return false;
        }
        return elementUnderPointer == songListView
               || elementUnderPointer.GetFirstAncestorOfType<ListView>() != null
               || elementUnderPointer.GetFirstAncestorOfType<ListViewH>() != null;
    }

    private void OnBack()
    {
        if (songSearchControl.IsSearchPropertyDropdownVisible)
        {
            songSearchControl.HideSearchPropertyDropdownOverlay();
        }
        else if (IsSearchTextFieldFocused())
        {
            songSelectSceneControl.OnCancelSearch();
        }
        else if (songSelectMenuControl.SceneMenuSlideInControl.Visible.Value)
        {
            songSelectMenuControl.SceneMenuSlideInControl.SlideOut();
        }
        else if (songSelectSongQueueControl.SongQueueSlideInControl.Visible.Value)
        {
            songSelectSongQueueControl.SongQueueSlideInControl.SlideOut();
        }
        else if (songSelectModifiersControl.ModifiersOverlaySlideInControl.Visible.Value)
        {
            songSelectModifiersControl.ModifiersOverlaySlideInControl.SlideOut();
        }
        else
        {
            songSelectSceneControl.QuitSongSelect();
        }
    }

    private void OnEnable()
    {
        InputSystem.devices
            .OfType<Keyboard>()
            .ForEach(keyboard => keyboard.onTextInput += OnKeyboardTextInput);
    }

    private void OnDisable()
    {
        InputSystem.devices
            .OfType<Keyboard>()
            .ForEach(keyboard => keyboard.onTextInput -= OnKeyboardTextInput);
    }

    private void OnKeyboardTextInput(char newChar)
    {
        if (IsNonTextCharacter(newChar)
            || (newChar == (int)KeyCode.Backspace && fuzzySearchText.Value.IsNullOrEmpty())
            || (newChar == (int)KeyCode.Space && fuzzySearchText.Value.IsNullOrEmpty()))
        {
            return;
        }

        if (IsFuzzySearchActive())
        {
            // When there was no keyboard input for a while, then reset the search term.
            CheckResetFuzzySearchText();

            fuzzySearchLastInputTimeInSeconds = Time.time;
            if (newChar == '\b' && fuzzySearchText.Value.Length > 0)
            {
                // Backspace. Remove last character.
                fuzzySearchText.Value = fuzzySearchText.Value.Substring(0, fuzzySearchText.Value.Length - 1);
            }
            else
            {
                fuzzySearchText.Value += newChar;
            }
            songSelectSceneControl.DoFuzzySearch(fuzzySearchText.Value);

            AwaitableUtils.ExecuteAfterDelayInSecondsAsync(gameObject, fuzzySearchResetTimeInSeconds, () => CheckResetFuzzySearchText());
        }
    }

    private static bool IsNonTextCharacter(char newChar)
    {
        // On macOS, function keys such as the arrow keys also produce text input
        // with characters from the Unicode private use area (e.g. U+F703 for the right arrow key).
        // These must not become part of the fuzzy search text.
        // Backspace is a control character as well, but it is used to edit the fuzzy search text.
        return char.GetUnicodeCategory(newChar) == UnicodeCategory.PrivateUse
               || (char.IsControl(newChar) && newChar != '\b');
    }

    private void CheckResetFuzzySearchText()
    {
        if (fuzzySearchLastInputTimeInSeconds + fuzzySearchResetTimeInSeconds < Time.time)
        {
            fuzzySearchText.Value = "";
        }
    }

    private bool IsFuzzySearchActive()
    {
        return !InputUtils.AnyKeyboardModifierPressed()
               && !IsSearchTextFieldFocused()
               && !IsTextFieldFocused();
    }

    private void OnDestroy()
    {
        focusableNavigator.NoNavigationTargetFoundInListViewCallback = null;
        focusableNavigator.BeforeNavigationInListViewCallback = null;
    }
}

using MacShortcuts.Interop;
using MacShortcuts.Settings;
using MacShortcuts.UI.Drawing;
using static MacShortcuts.Interop.User32;

namespace MacShortcuts.UI;

internal sealed unsafe partial class MainWindow
{
    const int CB_RESETCONTENT = 0x014B;

    enum KeyboardMode { Windows, Mac, Disabled, Custom }

    static readonly string[] KeyboardModes = ["Windows (both Alt keys)", "Mac (both Win keys)", "Disabled", "Custom"];

    IntPtr _automaticKeyboards;
    IntPtr _identifyKeyboard;
    IntPtr _keyboardSelection;
    IntPtr _keyboardName;
    IntPtr _keyboardMode;
    IntPtr _saveKeyboard;
    IntPtr _removeKeyboard;
    IntPtr[] _keyboardModifiers = [];
    KeyboardProfile[] _keyboardProfiles = [];
    string? _activeKeyboard;
    string? _identifiedKeyboard;
    string? _editedKeyboard;
    bool _identifyingKeyboard;

    void CreateKeyboardsPage()
    {
        _automaticKeyboards = Button("Switch profiles automatically", ButtonKind.CheckBox, Backdrop.Surface, Page.Keyboards);
        _identifyKeyboard = Button("Identify keyboard", ButtonKind.Normal, Backdrop.Surface, Page.Keyboards);
        _keyboardSelection = Child(Page.Keyboards, "COMBOBOX", null, CBS_DROPDOWNLIST | WS_VSCROLL | WS_TABSTOP);
        _keyboardName = Edit(Page.Keyboards, "e.g. Laptop keyboard");
        _keyboardMode = Child(Page.Keyboards, "COMBOBOX", null, CBS_DROPDOWNLIST | WS_VSCROLL | WS_TABSTOP);
        foreach (string mode in KeyboardModes) SendMessage(_keyboardMode, CB_ADDSTRING, IntPtr.Zero, mode);
        _keyboardModifiers =
        [
            Button("Left Alt", ButtonKind.CheckBox, Backdrop.Surface, Page.Keyboards),
            Button("Right Alt", ButtonKind.CheckBox, Backdrop.Surface, Page.Keyboards),
            Button("Left Win", ButtonKind.CheckBox, Backdrop.Surface, Page.Keyboards),
            Button("Right Win", ButtonKind.CheckBox, Backdrop.Surface, Page.Keyboards),
        ];
        _saveKeyboard = Button("Save profile", ButtonKind.Primary, Backdrop.Surface, Page.Keyboards);
        _removeKeyboard = Button("Remove profile", ButtonKind.Normal, Backdrop.Surface, Page.Keyboards);
        FillKeyboardSelection();
    }

    public void OnKeyboardActivity(string? deviceId, bool space)
    {
        if (deviceId == _activeKeyboard && !(space && _identifyingKeyboard)) return;
        _activeKeyboard = deviceId;
        if (_page != Page.Keyboards || !IsVisible) return;
        if (space && _identifyingKeyboard && deviceId != null)
        {
            StopIdentifyingKeyboard();
            _identifiedKeyboard = FindKeyboardProfile(deviceId) == null ? deviceId : null;
            _editedKeyboard = deviceId;
            FillKeyboardSelection();
            LoadKeyboardEditor();
            Layout();
        }
        else InvalidateRect(Handle, IntPtr.Zero, false);
    }

    void StopIdentifyingKeyboard()
    {
        if (!_identifyingKeyboard) return;
        _identifyingKeyboard = false;
        SetWindowText(_identifyKeyboard, "Identify keyboard");
        InvalidateRect(Handle, IntPtr.Zero, false);
    }

    KeyboardProfile? FindKeyboardProfile(string? deviceId) => Array.Find(_keyboardProfiles,
        profile => string.Equals(profile.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));

    void SyncKeyboardProfiles()
    {
        SetChecked(_automaticKeyboards, _settings.KeyboardProfilesEnabled);
        InvalidateRect(_automaticKeyboards, IntPtr.Zero, false);
        if (!_settings.KeyboardProfilesEnabled)
        {
            StopIdentifyingKeyboard();
            _activeKeyboard = null;
        }
        if (_settings.KeyboardProfiles.SequenceEqual(_keyboardProfiles)) return;
        _keyboardProfiles = [.. _settings.KeyboardProfiles];
        if (FindKeyboardProfile(_editedKeyboard) == null &&
            !string.Equals(_identifiedKeyboard, _editedKeyboard, StringComparison.OrdinalIgnoreCase))
            _editedKeyboard = null;
        FillKeyboardSelection();
        LoadKeyboardEditor();
    }

    void FillKeyboardSelection()
    {
        SendMessage(_keyboardSelection, CB_RESETCONTENT, IntPtr.Zero, IntPtr.Zero);
        string first = _identifiedKeyboard == null || FindKeyboardProfile(_identifiedKeyboard) != null
            ? "Select a saved keyboard"
            : "Last identified keyboard";
        SendMessage(_keyboardSelection, CB_ADDSTRING, IntPtr.Zero, first);
        foreach (var profile in _keyboardProfiles)
            SendMessage(_keyboardSelection, CB_ADDSTRING, IntPtr.Zero, profile.Name);

        int index = Array.IndexOf(_keyboardProfiles, FindKeyboardProfile(_editedKeyboard));
        SendMessage(_keyboardSelection, CB_SETCURSEL, index + 1, IntPtr.Zero);
    }

    void LoadKeyboardEditor()
    {
        var profile = FindKeyboardProfile(_editedKeyboard);
        SetWindowText(_keyboardName, profile?.Name ?? "");
        bool leftAlt = profile?.LeftAlt ?? _settings.UseLeftAlt;
        bool rightAlt = profile?.RightAlt ?? _settings.UseRightAlt;
        bool leftWin = profile?.LeftWin ?? _settings.UseLeftWin;
        bool rightWin = profile?.RightWin ?? _settings.UseRightWin;
        var mode = (profile?.Disabled, leftAlt, rightAlt, leftWin, rightWin) switch
        {
            (true, _, _, _, _) => KeyboardMode.Disabled,
            (_, true, true, false, false) => KeyboardMode.Windows,
            (_, false, false, true, true) => KeyboardMode.Mac,
            _ => KeyboardMode.Custom,
        };
        SendMessage(_keyboardMode, CB_SETCURSEL, (int)mode, IntPtr.Zero);
        SetChecked(_keyboardModifiers[0], leftAlt);
        SetChecked(_keyboardModifiers[1], rightAlt);
        SetChecked(_keyboardModifiers[2], leftWin);
        SetChecked(_keyboardModifiers[3], rightWin);
        foreach (var box in _keyboardModifiers) InvalidateRect(box, IntPtr.Zero, false);
    }

    KeyboardMode SelectedKeyboardMode => (KeyboardMode)SendMessage(_keyboardMode, CB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt32();

    bool OnKeyboardsCommand(IntPtr control, int code)
    {
        if (control == _keyboardSelection && code == CBN_SELCHANGE)
        {
            int index = SendMessage(_keyboardSelection, CB_GETCURSEL, IntPtr.Zero, IntPtr.Zero).ToInt32();
            _editedKeyboard = index > 0
                ? _keyboardProfiles[index - 1].DeviceId
                : FindKeyboardProfile(_identifiedKeyboard) == null ? _identifiedKeyboard : null;
            LoadKeyboardEditor();
            Layout();
            return true;
        }
        if (control == _keyboardMode && code == CBN_SELCHANGE)
        {
            Layout();
            return true;
        }
        if (code != BN_CLICKED) return false;
        if (control == _automaticKeyboards)
            _settings.SetKeyboardProfilesEnabled(IsChecked(_automaticKeyboards));
        else if (control == _identifyKeyboard)
        {
            if (_identifyingKeyboard) StopIdentifyingKeyboard();
            else
            {
                _identifyingKeyboard = true;
                SetWindowText(_identifyKeyboard, "Cancel");
                // Space identifies a keyboard without activating the button again.
                SetFocus(Handle);
                InvalidateRect(Handle, IntPtr.Zero, false);
            }
        }
        else if (control == _saveKeyboard && _editedKeyboard is { } deviceId)
        {
            string name = GetText(_keyboardName).Trim();
            if (name.Length == 0)
            {
                MessageBox(Handle, "Enter a name for this keyboard.", Title, MB_OK | MB_ICONWARNING);
                SetFocus(_keyboardName);
                return true;
            }
            var mode = SelectedKeyboardMode;
            bool custom = mode == KeyboardMode.Custom;
            _settings.SaveKeyboardProfile(new KeyboardProfile(deviceId, name,
                mode == KeyboardMode.Windows || (custom && IsChecked(_keyboardModifiers[0])),
                mode == KeyboardMode.Windows || (custom && IsChecked(_keyboardModifiers[1])),
                mode == KeyboardMode.Mac || (custom && IsChecked(_keyboardModifiers[2])),
                mode == KeyboardMode.Mac || (custom && IsChecked(_keyboardModifiers[3])),
                mode == KeyboardMode.Disabled));
            _identifiedKeyboard = null;
        }
        else if (control == _removeKeyboard && _editedKeyboard is { } removed)
        {
            _settings.RemoveKeyboardProfile(removed);
            SetFocus(_keyboardSelection);
        }
        else return false;
        return true;
    }

    string ActiveKeyboardStatus()
    {
        if (_identifyingKeyboard) return "Press Space on the keyboard you want to identify.";
        if (!_settings.KeyboardProfilesEnabled) return "Automatic profile switching is off.";
        if (_activeKeyboard == null) return "Press a key to see the active keyboard.";
        var profile = FindKeyboardProfile(_activeKeyboard);
        if (profile != null) return profile.Disabled ? $"Active keyboard: {profile.Name} (remapping disabled)" : $"Active keyboard: {profile.Name}";
        return string.Equals(_activeKeyboard, _identifiedKeyboard, StringComparison.OrdinalIgnoreCase)
            ? "Active keyboard: last identified keyboard (using Settings)"
            : "Active keyboard: unknown keyboard (using Settings)";
    }

    void LayoutKeyboardsPage(RECT client)
    {
        int width = Math.Min(Scale(680), client.right - RailWidth - 2 * Scale(28));
        int left = RailWidth + (client.right - RailWidth - width) / 2;
        var title = Paint.Rect(left, Scale(24), width, Scale(32));
        var subtitle = Paint.Rect(left, title.bottom + Scale(2), width, Scale(24));
        _art.Add(hdc =>
        {
            Paint.Text(hdc, "Keyboards", _fonts.Title, _palette.Text, title);
            Paint.Text(hdc, "Keyboards without a profile use the Command keys in Settings.",
                _fonts.Body, _palette.MutedText, subtitle);
        });

        var switchingPanel = Paint.Rect(left, subtitle.bottom + Scale(14), width, Scale(94));
        int innerLeft = left + Scale(16), innerWidth = width - Scale(32);
        var status = Paint.Rect(innerLeft, switchingPanel.top + Scale(48), innerWidth - Scale(172), Scale(32));
        _art.Add(hdc =>
        {
            Paint.Panel(hdc, switchingPanel, Scale(8), _palette.Surface, _palette.Border, _palette.Window);
            Paint.Text(hdc, ActiveKeyboardStatus(), _fonts.Body, _palette.MutedText, status, DT_SINGLELINE | DT_VCENTER | DT_END_ELLIPSIS);
        });
        Place(_automaticKeyboards, Paint.Rect(innerLeft, switchingPanel.top + Scale(14), innerWidth, Scale(24)));
        Place(_identifyKeyboard, Paint.Rect(switchingPanel.right - Scale(164), status.top, Scale(148), Scale(32)));
        ShowWindow(_identifyKeyboard, _settings.KeyboardProfilesEnabled ? SW_SHOW : SW_HIDE);

        bool editing = _editedKeyboard != null;
        bool custom = editing && SelectedKeyboardMode == KeyboardMode.Custom;
        bool saved = editing && FindKeyboardProfile(_editedKeyboard) != null;
        var profilePanel = Paint.Rect(left, switchingPanel.bottom + Scale(16), width,
            Scale(editing ? custom ? 276 : 220 : 98));
        var selectorLabel = Paint.Rect(innerLeft, profilePanel.top + Scale(14), innerWidth, Scale(22));
        var selectorField = Paint.Rect(innerLeft, selectorLabel.bottom + Scale(4), innerWidth, Scale(34));
        _art.Add(hdc =>
        {
            Paint.Panel(hdc, profilePanel, Scale(8), _palette.Surface, _palette.Border, _palette.Window);
            Paint.Text(hdc, "Keyboard profile", _fonts.Label, _palette.Text, selectorLabel);
        });
        Place(_keyboardSelection, selectorField with { bottom = selectorField.top + Scale(225) });

        foreach (var hwnd in (ReadOnlySpan<IntPtr>)[_keyboardName, _keyboardMode, _saveKeyboard])
            ShowWindow(hwnd, editing ? SW_SHOW : SW_HIDE);
        foreach (var box in _keyboardModifiers) ShowWindow(box, custom ? SW_SHOW : SW_HIDE);
        ShowWindow(_removeKeyboard, saved ? SW_SHOW : SW_HIDE);
        if (!editing) return;

        int gap = Scale(16), half = (innerWidth - gap) / 2;
        int fieldTop = selectorField.bottom + Scale(28);
        var nameLabel = Paint.Rect(innerLeft, fieldTop - Scale(26), half, Scale(22));
        var modeLabel = Paint.Rect(innerLeft + half + gap, nameLabel.top, half, Scale(22));
        _art.Add(hdc =>
        {
            Paint.Text(hdc, "Keyboard name", _fonts.Label, _palette.Text, nameLabel);
            Paint.Text(hdc, "Profile", _fonts.Label, _palette.Text, modeLabel);
        });
        PlaceTextBox(_keyboardName, Paint.Rect(innerLeft, fieldTop, half, Scale(32)), _palette.Surface);
        Place(_keyboardMode, Paint.Rect(modeLabel.left, fieldTop + Scale(3), half, Scale(140)));

        if (custom)
        {
            var modifiersLabel = Paint.Rect(innerLeft, fieldTop + Scale(44), innerWidth, Scale(22));
            _art.Add(hdc => Paint.Text(hdc, "Keys that act as Command", _fonts.Label, _palette.Text, modifiersLabel));
            for (int i = 0; i < _keyboardModifiers.Length; i++)
                Place(_keyboardModifiers[i], Paint.Rect(innerLeft + i * innerWidth / 4, modifiersLabel.bottom + Scale(3),
                    innerWidth / 4, Scale(26)));
        }

        int buttonTop = profilePanel.bottom - Scale(48);
        int saveWidth = ButtonWidth(_saveKeyboard);
        Place(_saveKeyboard, Paint.Rect(profilePanel.right - Scale(16) - saveWidth, buttonTop, saveWidth, Scale(32)));
        Place(_removeKeyboard, Paint.Rect(innerLeft, buttonTop, ButtonWidth(_removeKeyboard), Scale(32)));
    }
}

using MacShortcuts.Shortcuts;
using static MacShortcuts.Interop.User32;

namespace MacShortcuts.Remapping;

/// <summary>
/// Rewrites Alt+Key presses into their Windows equivalents: wires the low-level hooks to
/// <see cref="RemapEngine"/>, which injects its output through <see cref="WindowsInputSystem"/>.
/// </summary>
public sealed class KeyRemapper : IDisposable
{
    readonly WindowsInputSystem _system;
    readonly RemapEngine _engine;
    readonly LowLevelHooks _hooks;
    bool _profilesEnabled;
    volatile string? _activeKeyboard;

    internal string? ActiveKeyboard => _activeKeyboard;
    internal event Action<string?, bool>? KeyboardActivity;
    internal event Action? RegistrationFailed;

    public KeyRemapper()
    {
        _hooks = new LowLevelHooks(OnKey, OnMouse);
        _system = new WindowsInputSystem(_hooks.Defer);
        _engine = new RemapEngine(_system);
        _hooks.RawKey += OnRawKey;
        _hooks.DevicesChanged += ResetKeyState;
        _hooks.RegistrationFailed += () => RegistrationFailed?.Invoke();
    }

    public void Start() => _hooks.Start();

    public void Update(RemapConfig config)
    {
        _engine.Update(config);
        _system.ClearProcessNames();
        if (_profilesEnabled == config.KeyboardProfilesEnabled) return;
        _profilesEnabled = config.KeyboardProfilesEnabled;
        _hooks.EnableRawInput(_profilesEnabled);
        _activeKeyboard = null;
    }

    void OnRawKey(string device, int vk, bool up)
    {
        _engine.OnRawKey(device, vk, up);
        if (up) return;
        bool space = vk == (int)Keys.Space;
        if (!space && device == _activeKeyboard) return;
        _activeKeyboard = device;
        KeyboardActivity?.Invoke(device, space);
    }

    /// <inheritdoc cref="RemapEngine.SetCapture"/>
    public void SetCapture(Action<Chord>? onCaptured, bool trigger) => _engine.SetCapture(onCaptured, trigger);

    /// <inheritdoc cref="RemapEngine.ResetKeyState"/>
    public void ResetKeyState()
    {
        _activeKeyboard = null;
        KeyboardActivity?.Invoke(null, false);
        _engine.ResetKeyState();
        _system.ClearProcessNames();
    }

    public void Dispose() => _hooks.Dispose();

    bool OnKey(in KBDLLHOOKSTRUCT k) =>
        k.dwExtraInfo != WindowsInputSystem.Signature
        && _engine.OnKey(new KeyEvent((int)k.vkCode, Up: (k.flags & LLKHF_UP) != 0,
            k.scanCode, Extended: (k.flags & LLKHF_EXTENDED) != 0, Injected: (k.flags & LLKHF_INJECTED) != 0));

    bool OnMouse(IntPtr message, in MSLLHOOKSTRUCT m)
    {
        if (m.dwExtraInfo == WindowsInputSystem.Signature) return false;
        if (message == WM_LBUTTONDOWN || message == WM_LBUTTONUP)
            return _engine.OnLeftButton(down: message == WM_LBUTTONDOWN, m.pt);
        if (message == WM_MOUSEWHEEL)
            return _engine.OnWheel((short)(m.mouseData >> 16), m.pt); // The high word is the signed delta.
        return false;
    }
}

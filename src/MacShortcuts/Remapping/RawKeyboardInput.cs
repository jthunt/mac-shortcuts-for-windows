using static MacShortcuts.Interop.User32;

namespace MacShortcuts.Remapping;

/// <summary>Reads keyboard events and device identities on the owning window thread.</summary>
internal sealed unsafe class RawKeyboardInput : IDisposable
{
    const ushort GenericDesktopUsagePage = 0x01;
    const ushort KeyboardUsage = 0x06;
    const ushort RightShiftScanCode = 0x36;
    const ushort VK_SHIFT = 0x10;
    const ushort VK_CONTROL = 0x11;
    const ushort VK_MENU = 0x12;

    readonly Dictionary<IntPtr, string> _deviceIds = new();
    bool _registered;

    public event Action<string, int, bool>? Key;

    public bool Start(IntPtr hwnd)
    {
        if (_registered) return true;
        if (hwnd == IntPtr.Zero) return false;

        _registered = RegisterKeyboard(RIDEV_INPUTSINK | RIDEV_DEVNOTIFY, hwnd);
        return _registered;
    }

    public void Dispose()
    {
        if (!_registered) return;

        RegisterKeyboard(RIDEV_REMOVE, IntPtr.Zero);
        _registered = false;
        _deviceIds.Clear();
    }

    public void OnDeviceChange() => _deviceIds.Clear();

    public void OnInput(IntPtr lParam)
    {
        if (!_registered || Key is not { } onKey || lParam == IntPtr.Zero) return;

        uint size = (uint)sizeof(RAWINPUT);
        uint bytesRead = GetRawInputData(lParam, RID_INPUT, out var input, ref size, (uint)sizeof(RAWINPUTHEADER));
        var key = input.Data.Keyboard;
        if (bytesRead == uint.MaxValue || bytesRead < sizeof(RAWINPUTHEADER) + sizeof(RAWKEYBOARD)
            || input.Header.dwType != RIM_TYPEKEYBOARD || input.Header.hDevice == IntPtr.Zero
            || key.MakeCode == KEYBOARD_OVERRUN_MAKE_CODE || key.VKey is 0 or >= 0xFF)
            return;

        // Device-less input cannot be attributed to a keyboard. RAWKEYBOARD carries no injection flag.
        var deviceId = GetDeviceId(input.Header.hDevice);
        if (deviceId is null) return;

        onKey(deviceId, NormalizeKey(key.VKey, key.MakeCode, key.Flags), (key.Flags & RI_KEY_BREAK) != 0);
    }

    static bool RegisterKeyboard(uint flags, IntPtr hwnd)
    {
        var device = new RAWINPUTDEVICE
        {
            usUsagePage = GenericDesktopUsagePage,
            usUsage = KeyboardUsage,
            dwFlags = flags,
            hwndTarget = hwnd,
        };
        return RegisterRawInputDevices(in device, 1, (uint)sizeof(RAWINPUTDEVICE));
    }

    string? GetDeviceId(IntPtr handle)
    {
        if (_deviceIds.TryGetValue(handle, out var deviceId)) return deviceId;

        // RIDI_DEVICENAME measures the buffer in UTF-16 characters.
        uint length = 0;
        if (GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, null, ref length) == uint.MaxValue
            || length == 0 || length > int.MaxValue)
            return null;

        var name = new char[(int)length];
        fixed (char* buffer = name)
        {
            var copied = GetRawInputDeviceInfo(handle, RIDI_DEVICENAME, buffer, ref length);
            if (copied == 0 || copied > name.Length) return null;
        }

        var path = new string(name).TrimEnd('\0');
        if (path.Length == 0) return null;

        deviceId = NormalizeDevicePath(path);
        _deviceIds[handle] = deviceId;
        return deviceId;
    }

    static string NormalizeDevicePath(string path)
    {
        // Retain the full PnP instance portion, which distinguishes identical models when
        // Windows exposes distinct instances. Port-based instance names can change with the port.
        int suffix = path.LastIndexOf("#{", StringComparison.Ordinal);
        if (suffix > 0 && Guid.TryParseExact(path.AsSpan(suffix + 1), "B", out _))
            path = path[..suffix];

        return path.ToUpperInvariant();
    }

    static int NormalizeKey(ushort key, ushort scanCode, ushort flags)
    {
        bool extended = (flags & RI_KEY_E0) != 0;
        return key switch
        {
            VK_SHIFT => scanCode == RightShiftScanCode ? VK_RSHIFT : VK_LSHIFT,
            VK_CONTROL => extended ? VK_RCONTROL : VK_LCONTROL,
            VK_MENU => extended ? VK_RMENU : VK_LMENU,
            _ => key,
        };
    }
}

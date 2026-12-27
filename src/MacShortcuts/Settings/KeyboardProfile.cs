namespace MacShortcuts.Settings;

public sealed record KeyboardProfile(
    string DeviceId, string Name, bool LeftAlt, bool RightAlt, bool LeftWin, bool RightWin, bool Disabled = false);

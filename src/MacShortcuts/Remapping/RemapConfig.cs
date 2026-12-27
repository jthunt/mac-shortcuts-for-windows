using MacShortcuts.Settings;
using MacShortcuts.Shortcuts;

namespace MacShortcuts.Remapping;

public sealed record RemapConfig(
    bool Enabled,
    bool LeftAlt,
    bool RightAlt,
    bool LeftWin,
    bool RightWin,
    bool CtrlClick,
    bool CtrlScroll,
    IReadOnlyDictionary<Trigger, ShortcutAction> Map,
    IReadOnlySet<string> ExcludedApps,
    bool IgnoreInjectedKeys = false)
{
    Dictionary<string, RemapConfig>? KeyboardConfigs { get; init; }

    public bool KeyboardProfilesEnabled => KeyboardConfigs is not null;

    public RemapConfig ForKeyboard(string? deviceId) =>
        deviceId is not null && KeyboardConfigs is not null && KeyboardConfigs.TryGetValue(deviceId, out var config)
            ? config
            : this;

    internal RemapConfig WithKeyboardProfiles(IEnumerable<KeyboardProfile> profiles)
    {
        var configs = new Dictionary<string, RemapConfig>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles)
        {
            if (profile is null || string.IsNullOrWhiteSpace(profile.DeviceId)) continue;
            configs[profile.DeviceId] = this with
            {
                Enabled = Enabled && !profile.Disabled,
                LeftAlt = profile.LeftAlt,
                RightAlt = profile.RightAlt,
                LeftWin = profile.LeftWin,
                RightWin = profile.RightWin
            };
        }
        return this with { KeyboardConfigs = configs };
    }

    public static RemapConfig Disabled { get; } = new(false, false, false, false, false, false, false,
        new Dictionary<Trigger, ShortcutAction>(), new HashSet<string>());
}

using MacShortcuts.Settings;

namespace MacShortcuts.Tests;

public sealed class KeyboardProfileSettingsTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "MacShortcuts.Tests", Guid.NewGuid().ToString("N"));
    string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void Profiles_DefaultToOptInAndUseGlobalSettingsForUnknownDevices()
    {
        var settings = new AppSettings
        {
            KeyboardProfiles = [new("keyboard", "External", false, false, true, true)]
        };

        var global = settings.ToConfig();
        Assert.False(global.KeyboardProfilesEnabled);
        Assert.Same(global, global.ForKeyboard("keyboard"));

        settings.KeyboardProfilesEnabled = true;
        global = settings.ToConfig();
        Assert.True(global.KeyboardProfilesEnabled);
        Assert.Same(global, global.ForKeyboard(null));
        Assert.Same(global, global.ForKeyboard("other"));

        var external = global.ForKeyboard("keyboard");
        Assert.False(external.LeftAlt);
        Assert.False(external.RightAlt);
        Assert.True(external.LeftWin);
        Assert.True(external.RightWin);
        Assert.Same(global.Map, external.Map);
        Assert.Same(external, global.ForKeyboard("KEYBOARD"));
    }

    [Fact]
    public void Profiles_RespectGlobalAndPerDeviceDisable()
    {
        var settings = new AppSettings
        {
            KeyboardProfilesEnabled = true,
            KeyboardProfiles = [new("keyboard", "External", false, false, true, true, Disabled: true)]
        };

        var config = settings.ToConfig();
        Assert.True(config.Enabled);
        Assert.False(config.ForKeyboard("keyboard").Enabled);

        settings.Enabled = false;
        settings.KeyboardProfiles[0] = settings.KeyboardProfiles[0] with { Disabled = false };
        Assert.False(settings.ToConfig().ForKeyboard("keyboard").Enabled);
    }

    [Fact]
    public void SettingsController_PersistsProfileUpdatesAndRemoval()
    {
        var controller = new SettingsController(new AppSettings(), settings => settings.Save(SettingsPath));
        int changes = 0;
        controller.Changed += (_, _) => changes++;
        var original = new KeyboardProfile("keyboard", "External", false, false, true, true);
        var updated = original with { DeviceId = "KEYBOARD", Name = "Renamed", Disabled = true };

        controller.SetKeyboardProfilesEnabled(true);
        controller.SaveKeyboardProfile(original);
        controller.SaveKeyboardProfile(updated);

        Assert.True(controller.KeyboardProfilesEnabled);
        Assert.Equal(updated, Assert.Single(controller.KeyboardProfiles));
        var loaded = AppSettings.Load(SettingsPath);
        Assert.True(loaded.KeyboardProfilesEnabled);
        Assert.Equal(updated, Assert.Single(loaded.KeyboardProfiles));

        controller.RemoveKeyboardProfile("keyboard");
        Assert.Empty(AppSettings.Load(SettingsPath).KeyboardProfiles);
        Assert.Equal(4, changes);
    }
}

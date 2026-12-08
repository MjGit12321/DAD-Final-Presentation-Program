using System.Text.Json;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JossSteel.Desktop.Settings;

public sealed partial class AppearanceSettings : ObservableObject
{
    private sealed class Preferences
    {
        public Preferences() { }
        public bool DarkMode { get; set; }
    }
    private readonly string settingsPath;

    [ObservableProperty] private bool isDarkMode;
    [ObservableProperty] private string feedback = "";

    public AppearanceSettings(string? path = null)
    {
        settingsPath = path ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "JossSteel", "settings.json");
        try
        {
            if (File.Exists(settingsPath))
                isDarkMode = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(settingsPath))?.DarkMode ?? false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Feedback = "Could not read the appearance setting. Light mode is selected.";
        }
        ApplyTheme();
    }

    partial void OnIsDarkModeChanged(bool value)
    {
        ApplyTheme();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!);
            var temporaryPath = settingsPath + ".tmp";
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new Preferences { DarkMode = value }));
            File.Move(temporaryPath, settingsPath, overwrite: true);
            Feedback = "Appearance saved.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Feedback = "Theme applied, but the preference could not be saved. Check access to the settings folder.";
        }
    }

    private void ApplyTheme()
    {
        if (Avalonia.Application.Current is { } app)
            app.RequestedThemeVariant = IsDarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
    }
}

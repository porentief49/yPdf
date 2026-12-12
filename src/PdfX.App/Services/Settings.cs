using System.Text.Json;

namespace PdfX.App.Services;

/// <summary>What is remembered between sessions (doc/DESIGN.md §5, question 6).</summary>
public sealed class AppSettings {
    public double? WindowX { get; set; }

    public double? WindowY { get; set; }

    public double? WindowWidth { get; set; }

    public double? WindowHeight { get; set; }

    public bool WindowMaximized { get; set; }

    public double Zoom { get; set; } = 1.0;

    public string? LastAddFolder { get; set; }
}

/// <summary>Reads and writes <c>%APPDATA%\pdf-x\settings.json</c>. Errors are ignored: settings are a convenience.</summary>
public static class SettingsStore {
    private static readonly string _path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "pdf-x", "settings.json");

    private static readonly JsonSerializerOptions _options = new() { WriteIndented = true };

    public static AppSettings Load() {
        try {
            return File.Exists(_path) ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path), _options) ?? new AppSettings() : new AppSettings();
        } catch (Exception exception) when (exception is IOException or JsonException or UnauthorizedAccessException) {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings) {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(settings, _options));
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
        }
    }
}

using System.Text.Json;
using System.Text.Json.Serialization;
using Papyrus.Core.Layout;

namespace Papyrus.App.Services;

/// <summary>User settings persisted between sessions.</summary>
public sealed record AppSettings
{
    public decimal TargetValue { get; init; } = 1;
    public string Unit { get; init; } = "Mo";
    public PageFormat Format { get; init; } = PageFormat.A4;
    public decimal MarginMm { get; init; }
    public bool Grayscale { get; init; }
}

/// <summary>
/// Reads/writes settings.json in %AppData%\Papyrus (Windows) or ~/.config/Papyrus (Linux).
/// Never throws: a missing or corrupt file falls back to defaults.
/// </summary>
public static class SettingsStore
{
    private static readonly string Directory_ = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Papyrus");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string FilePath { get; } = Path.Combine(Directory_, "settings.json");

    // Before the rename to Papyrus, settings lived in %AppData%\PdfCompressor.
    private static readonly string LegacyFilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PdfCompressor", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                if (!File.Exists(LegacyFilePath))
                    return new AppSettings();

                // One-time migration: next Save() writes them to the new Papyrus folder.
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(LegacyFilePath), Options) ?? new AppSettings();
            }

            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Directory_);

            // Write to a temp file first so a crash mid-write can't corrupt the settings.
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
            File.Move(temp, FilePath, overwrite: true);
        }
        catch
        {
            // Settings are a convenience: never crash the app over them.
        }
    }
}

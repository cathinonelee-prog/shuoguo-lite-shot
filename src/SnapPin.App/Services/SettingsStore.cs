using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SnapPin.App.Models;

namespace SnapPin.App.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public SettingsStore()
    {
        DirectoryPath = AppStorage.SettingsDirectory;
    }

    public string DirectoryPath { get; }
    public string FilePath => Path.Combine(DirectoryPath, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), SerializerOptions)
                           ?? new AppSettings();
            settings.HotkeyId = HotkeyCatalog.Resolve(settings.HotkeyId).Id;
            settings.PinHotkeyId = HotkeyCatalog.ResolvePin(settings.PinHotkeyId).Id;
            return settings;
        }
        catch (Exception ex)
        {
            Log.Error("Failed to load settings; defaults will be used.", ex);
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var temporaryPath = FilePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, SerializerOptions), new UTF8Encoding(false));
        File.Move(temporaryPath, FilePath, overwrite: true);
    }
}

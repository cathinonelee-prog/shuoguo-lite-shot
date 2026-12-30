using System.Text.Json.Serialization;

namespace SnapPin.App.Models;

public sealed class AppSettings
{
    public HotkeyOption Hotkey { get; set; } = HotkeyCatalog.Default;
    public HotkeyOption PinHotkey { get; set; } = HotkeyCatalog.DefaultPin;
    public bool LaunchAtStartup { get; set; }
    public bool AutoCheckForUpdates { get; set; } = true;

    // Reading older settings files (<= 0.8.0) maps their fixed IDs to the
    // matching gestures. These fields are never written to new settings files.
    [JsonPropertyName("HotkeyId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyHotkeyId { get; set; }

    [JsonPropertyName("PinHotkeyId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyPinHotkeyId { get; set; }
}

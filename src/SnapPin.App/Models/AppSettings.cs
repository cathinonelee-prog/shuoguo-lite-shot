using System.Text.Json.Serialization;

namespace SnapPin.App.Models;

public sealed class AppSettings
{
    public string HotkeyId { get; set; } = HotkeyCatalog.Default.Id;
    public string PinHotkeyId { get; set; } = HotkeyCatalog.DefaultPin.Id;
    public bool LaunchAtStartup { get; set; }

    [JsonIgnore]
    public HotkeyOption Hotkey => HotkeyCatalog.Resolve(HotkeyId);

    [JsonIgnore]
    public HotkeyOption PinHotkey => HotkeyCatalog.ResolvePin(PinHotkeyId);
}

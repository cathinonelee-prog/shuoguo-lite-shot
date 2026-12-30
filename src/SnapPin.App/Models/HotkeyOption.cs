using System.Windows.Input;

namespace SnapPin.App.Models;

public sealed record HotkeyOption(string Id, string Display, ModifierKeys Modifiers, uint VirtualKey);

public static class HotkeyCatalog
{
    public static IReadOnlyList<HotkeyOption> Options { get; } =
    [
        new("ctrl_shift_a", "Ctrl + Shift + A", ModifierKeys.Control | ModifierKeys.Shift, 0x41),
        new("alt_a", "Alt + A", ModifierKeys.Alt, 0x41),
        new("ctrl_alt_a", "Ctrl + Alt + A", ModifierKeys.Control | ModifierKeys.Alt, 0x41),
        new("alt_shift_s", "Alt + Shift + S", ModifierKeys.Alt | ModifierKeys.Shift, 0x53),
    ];

    public static HotkeyOption Default => Options[0];

    public static HotkeyOption Resolve(string? id) =>
        Options.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase)) ?? Default;

    /// <summary>
    /// Hotkey choices for "pin the current clipboard image". Kept separate from
    /// the screenshot list so the two defaults never collide.
    /// </summary>
    public static IReadOnlyList<HotkeyOption> PinOptions { get; } =
    [
        new("alt_shift_v", "Alt + Shift + V", ModifierKeys.Alt | ModifierKeys.Shift, 0x56),
        new("alt_shift_p", "Alt + Shift + P", ModifierKeys.Alt | ModifierKeys.Shift, 0x50),
        new("ctrl_alt_p", "Ctrl + Alt + P", ModifierKeys.Control | ModifierKeys.Alt, 0x50),
        new("ctrl_shift_f3", "Ctrl + Shift + F3", ModifierKeys.Control | ModifierKeys.Shift, 0x72),
    ];

    public static HotkeyOption DefaultPin => PinOptions[0];

    public static HotkeyOption ResolvePin(string? id) =>
        PinOptions.FirstOrDefault(option => string.Equals(option.Id, id, StringComparison.OrdinalIgnoreCase)) ?? DefaultPin;
}

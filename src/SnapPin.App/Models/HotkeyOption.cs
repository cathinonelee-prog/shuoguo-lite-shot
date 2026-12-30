using System.Text.Json.Serialization;
using System.Windows.Input;

namespace SnapPin.App.Models;

/// <summary>
/// A user-recorded global hotkey. Modifiers and the main key are stored as a
/// plain serializable gesture (no dependency on a fixed options list).
/// </summary>
public sealed record HotkeyOption(ModifierKeys Modifiers, uint VirtualKey)
{
    [JsonIgnore]
    public string Display => HotkeyCatalog.Format(this);
}

public static class HotkeyCatalog
{
    private const ModifierKeys AllowedModifiers =
        ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift | ModifierKeys.Windows;

    // These IDs exist only to migrate settings written by versions <= 0.8.0.
    private static readonly IReadOnlyDictionary<string, HotkeyOption> LegacyScreenshotOptions =
        new Dictionary<string, HotkeyOption>(StringComparer.OrdinalIgnoreCase)
        {
            ["ctrl_shift_a"] = new(ModifierKeys.Control | ModifierKeys.Shift, 0x41),
            ["alt_a"] = new(ModifierKeys.Alt, 0x41),
            ["ctrl_alt_a"] = new(ModifierKeys.Control | ModifierKeys.Alt, 0x41),
            ["alt_shift_s"] = new(ModifierKeys.Alt | ModifierKeys.Shift, 0x53),
        };

    private static readonly IReadOnlyDictionary<string, HotkeyOption> LegacyPinOptions =
        new Dictionary<string, HotkeyOption>(StringComparer.OrdinalIgnoreCase)
        {
            ["alt_shift_v"] = new(ModifierKeys.Alt | ModifierKeys.Shift, 0x56),
            ["alt_shift_p"] = new(ModifierKeys.Alt | ModifierKeys.Shift, 0x50),
            ["ctrl_alt_p"] = new(ModifierKeys.Control | ModifierKeys.Alt, 0x50),
            ["ctrl_shift_f3"] = new(ModifierKeys.Control | ModifierKeys.Shift, 0x72),
        };

    public static HotkeyOption Default { get; } =
        new(ModifierKeys.Control | ModifierKeys.Shift, 0x41);

    public static HotkeyOption DefaultPin { get; } =
        new(ModifierKeys.Alt | ModifierKeys.Shift, 0x56);

    /// <summary>
    /// A global hotkey needs at least one modifier. Function keys (F1-F24) may
    /// be used alone. Modifier-only gestures and empty gestures are rejected.
    /// </summary>
    public static bool IsAcceptable(HotkeyOption? gesture)
    {
        if (gesture is null || gesture.VirtualKey == 0 || gesture.VirtualKey > 0xFE)
        {
            return false;
        }

        if (IsModifierVirtualKey(gesture.VirtualKey))
        {
            return false;
        }

        bool functionKey = gesture.VirtualKey >= 0x70 && gesture.VirtualKey <= 0x87;
        return (gesture.Modifiers & AllowedModifiers) != ModifierKeys.None || functionKey;
    }

    public static HotkeyOption Normalize(HotkeyOption? gesture, HotkeyOption fallback)
    {
        if (gesture is null)
        {
            return fallback;
        }

        var masked = gesture with { Modifiers = gesture.Modifiers & AllowedModifiers };
        return IsAcceptable(masked) ? masked : fallback;
    }

    public static HotkeyOption? FromLegacyScreenshotId(string? id) =>
        id is not null && LegacyScreenshotOptions.TryGetValue(id, out HotkeyOption? option) ? option : null;

    public static HotkeyOption? FromLegacyPinId(string? id) =>
        id is not null && LegacyPinOptions.TryGetValue(id, out HotkeyOption? option) ? option : null;

    public static bool IsModifierVirtualKey(uint virtualKey) =>
        virtualKey is 0x10 or 0x11 or 0x12 or 0x5B or 0x5C or
            0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    public static string FormatModifiers(ModifierKeys modifiers)
    {
        var parts = new List<string>(4);
        if ((modifiers & ModifierKeys.Control) != 0) parts.Add("Ctrl");
        if ((modifiers & ModifierKeys.Alt) != 0) parts.Add("Alt");
        if ((modifiers & ModifierKeys.Shift) != 0) parts.Add("Shift");
        if ((modifiers & ModifierKeys.Windows) != 0) parts.Add("Win");
        return string.Join(" + ", parts);
    }

    public static string Format(HotkeyOption gesture)
    {
        string modifiers = FormatModifiers(gesture.Modifiers);
        string key = GetKeyDisplayName(gesture.VirtualKey);
        return modifiers.Length == 0 ? key : modifiers + " + " + key;
    }

    public static string GetKeyDisplayName(uint virtualKey)
    {
        Key key = KeyInterop.KeyFromVirtualKey((int)virtualKey);
        if (key >= Key.A && key <= Key.Z)
        {
            return key.ToString();
        }

        if (key >= Key.D0 && key <= Key.D9)
        {
            return ((int)key - (int)Key.D0).ToString();
        }

        if (key >= Key.NumPad0 && key <= Key.NumPad9)
        {
            return "Num " + ((int)key - (int)Key.NumPad0);
        }

        if (key >= Key.F1 && key <= Key.F24)
        {
            return key.ToString();
        }

        string? named = key switch
        {
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Enter => "Enter",
            Key.Back => "Backspace",
            Key.Delete => "Delete",
            Key.Insert => "Insert",
            Key.Home => "Home",
            Key.End => "End",
            Key.PageUp => "Page Up",
            Key.PageDown => "Page Down",
            Key.Left => "←",
            Key.Right => "→",
            Key.Up => "↑",
            Key.Down => "↓",
            Key.PrintScreen => "Print Screen",
            Key.Pause => "Pause",
            Key.CapsLock => "Caps Lock",
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.OemComma => ",",
            Key.OemPeriod => ".",
            Key.Oem1 => ";",
            Key.Oem2 => "/",
            Key.Oem3 => "`",
            Key.Oem4 => "[",
            Key.Oem5 => "\\",
            Key.Oem6 => "]",
            Key.Oem7 => "'",
            Key.Add => "Num +",
            Key.Subtract => "Num -",
            Key.Multiply => "Num *",
            Key.Divide => "Num /",
            Key.Decimal => "Num .",
            _ => null,
        };
        if (named is not null)
        {
            return named;
        }

        string fallback = key.ToString();
        return string.IsNullOrEmpty(fallback) || fallback == "None"
            ? $"0x{virtualKey:X2}"
            : fallback;
    }
}

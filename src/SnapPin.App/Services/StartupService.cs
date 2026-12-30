using Microsoft.Win32;

namespace SnapPin.App.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = Brand.DisplayName;
    private const string LegacyValueName = "SnapPin";

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true);
            if (key is null)
            {
                return;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
                return;
            }

            var executable = ResolveExecutablePath();
            if (executable is null)
            {
                Log.Error("Unable to resolve the executable path for auto-start.");
                return;
            }

            key.SetValue(ValueName, $"\"{executable}\" --background", RegistryValueKind.String);
            key.DeleteValue(LegacyValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to update the auto-start registry entry.", ex);
        }
    }

    private static string? ResolveExecutablePath()
    {
        var processPath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(processPath))
        {
            return null;
        }

        if (!string.Equals(Path.GetFileNameWithoutExtension(processPath), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            return processPath;
        }

        var entryName = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        if (string.IsNullOrEmpty(entryName))
        {
            return processPath;
        }

        // AppContext.BaseDirectory (rather than Assembly.Location) also works
        // for single-file publishes, where Assembly.Location is empty.
        var appHost = Path.Combine(AppContext.BaseDirectory, entryName + ".exe");
        return File.Exists(appHost) ? appHost : processPath;
    }
}

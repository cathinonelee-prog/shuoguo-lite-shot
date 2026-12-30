namespace SnapPin.App.Services;

/// <summary>
/// Resolves writable directories for settings and logs. Normal installations
/// use %APPDATA% / %LOCALAPPDATA%. Some managed environments deny writes there;
/// in that case a portable data folder next to the executable is used instead
/// (and a temp folder as the final fallback).
/// </summary>
public static class AppStorage
{
    private static readonly Lazy<string> LazySettingsDirectory = new(ResolveSettingsDirectory);
    private static readonly Lazy<string> LazyLogsDirectory = new(ResolveLogsDirectory);

    public static string SettingsDirectory => LazySettingsDirectory.Value;
    public static string LogsDirectory => LazyLogsDirectory.Value;

    private static string ResolveSettingsDirectory()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable("SNAPPIN_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.GetFullPath(overrideDirectory);
        }

        foreach (var candidate in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapPin"),
                     Path.Combine(AppContext.BaseDirectory, "SnapPinData"),
                     Path.Combine(Path.GetTempPath(), "SnapPinData"),
                 })
        {
            if (TryEnsureWritable(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapPin");
    }

    private static string ResolveLogsDirectory()
    {
        var overrideDirectory = Environment.GetEnvironmentVariable("SNAPPIN_DATA_DIR");
        if (!string.IsNullOrWhiteSpace(overrideDirectory))
        {
            return Path.Combine(Path.GetFullPath(overrideDirectory), "logs");
        }

        foreach (var candidate in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapPin", "logs"),
                     Path.Combine(AppContext.BaseDirectory, "SnapPinData", "logs"),
                     Path.Combine(Path.GetTempPath(), "SnapPinData", "logs"),
                 })
        {
            if (TryEnsureWritable(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnapPin", "logs");
    }

    private static bool TryEnsureWritable(string directory)
    {
        string? probe = null;
        try
        {
            Directory.CreateDirectory(directory);
            probe = Path.Combine(directory, $".write-test-{Guid.NewGuid():N}");
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
                // Creating and closing the probe proves we can write here.
            }

            return true;
        }
        catch
        {
            if (probe is not null)
            {
                try
                {
                    File.Delete(probe);
                }
                catch
                {
                    // Nothing else we can do for the probe.
                }
            }

            return false;
        }
    }
}

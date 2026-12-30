using System.Text;

namespace SnapPin.App.Services;

public static class Log
{
    private static readonly object Gate = new();

    public static string DirectoryPath => AppStorage.LogsDirectory;

    public static void Info(string message) => Write("INFO", message, null);

    public static void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private static void Write(string level, string message, Exception? exception)
    {
        string text;
        var builder = new StringBuilder();
        builder.Append('[').Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append("] [")
            .Append(level).Append("] ").Append(message);
        if (exception is not null)
        {
            builder.AppendLine().Append(exception);
        }

        text = builder.AppendLine().ToString();

        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                File.AppendAllText(
                    Path.Combine(DirectoryPath, $"snappin-{DateTime.Now:yyyyMMdd}.log"),
                    text,
                    new UTF8Encoding(false));
            }
        }
        catch (Exception logError)
        {
            // Logging must never take the app down. Try a fallback location so
            // failures during early startup are still diagnosable.
            try
            {
                var fallbackDirectory = Path.Combine(Path.GetTempPath(), "SnapPin");
                Directory.CreateDirectory(fallbackDirectory);
                File.AppendAllText(
                    Path.Combine(fallbackDirectory, "snappin.log"),
                    text + "Primary log location failed: " + logError + Environment.NewLine,
                    new UTF8Encoding(false));
            }
            catch
            {
                // Nothing else we can do.
            }
        }
    }
}

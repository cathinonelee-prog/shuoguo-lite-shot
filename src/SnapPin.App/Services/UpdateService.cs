using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Win32;

namespace SnapPin.App.Services;

public sealed record UpdateAsset(string Name, string DownloadUrl, long Size, string? Digest);

public sealed record UpdateInfo(
    Version Version,
    string Tag,
    string Title,
    string Notes,
    string ReleaseUrl,
    UpdateAsset Archive);

internal readonly record struct UpdateDownloadProgress(long Received, long Total);

internal sealed record StagedUpdate(UpdateInfo Info, string WorkDirectory, string ExecutablePath);

internal sealed record UpdateApplyResult(int ExitCode, string? Error);

/// <summary>
/// Checks GitHub Releases for a newer version and downloads/stages the portable
/// archive. Network traffic uses the normal Windows network stack and the
/// system proxy (VPN in system-proxy mode or TUN mode both work without
/// extra configuration). A downloaded archive is applied after the app exits
/// by launching the staged new executable in helper mode.
/// </summary>
internal static class UpdateService
{
    public const string DefaultFeedUrl =
        "https://api.github.com/repos/cathinonelee-prog/shuoguo-lite-shot/releases/latest";
    public const string RepositoryUrl = "https://github.com/cathinonelee-prog/shuoguo-lite-shot";
    public const string ApplyArgument = "--apply-update";
    public const string InstallerAppId = "9C0D4A3F-58B3-4F6A-9E5E-7D2C8F10B6A4";

    private const string PreferredArchiveName = "ShuoGuoLiteShot-win-x64.zip";

    public static Version CurrentVersion => GetCurrentVersion();

    private static string FeedUrl
    {
        get
        {
            string? overrideUrl = Environment.GetEnvironmentVariable("SNAPPIN_UPDATE_FEED_URL");
            return string.IsNullOrWhiteSpace(overrideUrl) ? DefaultFeedUrl : overrideUrl.Trim();
        }
    }

    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        Version current = CurrentVersion;
        using var client = CreateHttpClient(TimeSpan.FromSeconds(25));
        using var request = new HttpRequestMessage(HttpMethod.Get, FeedUrl);
        request.Headers.UserAgent.ParseAdd($"ShuoGuoLiteShot/{current}");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

        using var response = await client.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"GitHub 返回 HTTP {(int)response.StatusCode}");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        JsonElement root = document.RootElement;
        string tag = GetString(root, "tag_name") ?? string.Empty;
        Version? latest = ParseVersionTag(tag);
        if (latest is null)
        {
            throw new InvalidDataException($"无法解析 GitHub 发布版本：{tag}");
        }

        if (latest <= current)
        {
            Log.Info($"Update check: current {current}, latest {latest}; already up to date.");
            return null;
        }

        if (GetBool(root, "draft") || GetBool(root, "prerelease"))
        {
            return null;
        }

        UpdateAsset? archive = null;
        if (root.TryGetProperty("assets", out JsonElement assets) &&
            assets.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement asset in assets.EnumerateArray())
            {
                string name = GetString(asset, "name") ?? string.Empty;
                string url = GetString(asset, "browser_download_url") ?? string.Empty;
                string? digest = GetString(asset, "digest");
                long size = asset.TryGetProperty("size", out JsonElement sizeElement) &&
                            sizeElement.TryGetInt64(out long parsedSize)
                    ? parsedSize
                    : 0;
                if (!name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
                    string.IsNullOrWhiteSpace(url))
                {
                    continue;
                }

                bool preferred = string.Equals(name, PreferredArchiveName, StringComparison.OrdinalIgnoreCase);
                if (archive is null ||
                    (preferred && !string.Equals(archive.Name, PreferredArchiveName, StringComparison.OrdinalIgnoreCase)))
                {
                    archive = new UpdateAsset(name, url, size, digest);
                }
            }
        }

        if (archive is null)
        {
            throw new InvalidDataException("新版本没有可用的 Windows x64 更新包。");
        }

        string notes = GetString(root, "body") ?? string.Empty;
        if (notes.Length > 8000)
        {
            notes = notes[..8000] + "\n…";
        }

        Log.Info($"Update available: {current} -> {latest} ({archive.Name}).");
        return new UpdateInfo(
            latest,
            tag,
            GetString(root, "name") ?? $"v{latest}",
            notes,
            GetString(root, "html_url") ?? $"{RepositoryUrl}/releases",
            archive);
    }

    public static async Task<StagedUpdate> DownloadAndStageAsync(
        UpdateInfo info,
        IProgress<UpdateDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        string workRoot = Path.Combine(Path.GetTempPath(), "SnapPinUpdate");
        string safeTag = string.Concat(info.Tag.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '-' or '_' ? ch : '_'));
        string workDirectory = Path.Combine(
            workRoot,
            $"{safeTag}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..Math.Min(90, safeTag.Length + 40)]);
        if (workDirectory.Length > 150)
        {
            workDirectory = workDirectory[..150];
        }

        Directory.CreateDirectory(workDirectory);
        string zipPath = Path.Combine(workDirectory, "package.zip");
        string extractDirectory = Path.Combine(workDirectory, "extract");
        try
        {
            using var client = CreateHttpClient(TimeSpan.FromMinutes(30));
            using var response = await client.GetAsync(
                info.Archive.DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? info.Archive.Size;

            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(zipPath))
            {
                byte[] buffer = new byte[128 * 1024];
                long received = 0;
                int read;
                while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                    received += read;
                    progress?.Report(new UpdateDownloadProgress(received, total));
                }
            }

            if (info.Archive.Size > 0)
            {
                long actualSize = new FileInfo(zipPath).Length;
                if (actualSize != info.Archive.Size)
                {
                    throw new InvalidDataException("更新包大小与发布信息不一致。");
                }
            }

            using var hashStream = File.OpenRead(zipPath);
            byte[] hash = await SHA256.HashDataAsync(hashStream, cancellationToken);
            string? expectedHex = null;
            if (!string.IsNullOrWhiteSpace(info.Archive.Digest) &&
                info.Archive.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                expectedHex = info.Archive.Digest["sha256:".Length..].Trim();
            }

            string actualHex = Convert.ToHexString(hash);
            if (expectedHex is not null &&
                !string.Equals(expectedHex, actualHex, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException("更新包 SHA-256 校验失败。");
            }

            ZipFile.ExtractToDirectory(zipPath, extractDirectory, overwriteFiles: true);
            string? executable = Directory
                .GetFiles(extractDirectory, "ShuoGuoLiteShot.exe", SearchOption.AllDirectories)
                .FirstOrDefault();
            if (executable is null)
            {
                throw new InvalidDataException("更新包里没有找到 ShuoGuoLiteShot.exe。");
            }

            Log.Info($"Update archive staged: {info.Tag}, {actualHex}.");
            return new StagedUpdate(info, workDirectory, executable);
        }
        catch
        {
            try
            {
                Directory.Delete(workDirectory, recursive: true);
            }
            catch
            {
                // Best effort cleanup; the temp folder can be removed later.
            }

            throw;
        }
    }

    public static void LaunchApplyHelper(StagedUpdate staged, string targetDirectory, int currentProcessId)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = staged.ExecutablePath,
            WorkingDirectory = Path.GetDirectoryName(staged.ExecutablePath) ?? AppContext.BaseDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add(ApplyArgument);
        startInfo.ArgumentList.Add(Path.GetFullPath(targetDirectory));
        startInfo.ArgumentList.Add(currentProcessId.ToString());
        startInfo.ArgumentList.Add(staged.Info.Version.ToString(3));
        _ = Process.Start(startInfo) ?? throw new InvalidOperationException("无法启动自动更新进程。");
    }

    public static bool CanWriteToInstallDirectory(out string? error)
    {
        error = null;
        string probe = Path.Combine(
            AppContext.BaseDirectory,
            $".update-write-test-{Guid.NewGuid():N}");
        try
        {
            using (File.Create(probe, 1, FileOptions.DeleteOnClose))
            {
            }

            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>
    /// Detects the helper mode used by the freshly staged executable. Returns
    /// null for normal application starts.
    /// </summary>
    public static UpdateApplyResult? TryApplyUpdateFromArgs(string[] args)
    {
        int index = Array.IndexOf(args, ApplyArgument);
        if (index < 0)
        {
            return null;
        }

        if (index + 3 >= args.Length ||
            !int.TryParse(args[index + 2], out int oldProcessId))
        {
            return new UpdateApplyResult(2, "更新参数不完整。");
        }

        return ApplyUpdate(args[index + 1], oldProcessId, args[index + 3]);
    }

    private static UpdateApplyResult ApplyUpdate(string targetDirectory, int oldProcessId, string version)
    {
        try
        {
            string source = Path.GetFullPath(AppContext.BaseDirectory).TrimEnd(Path.DirectorySeparatorChar);
            string target = Path.GetFullPath(targetDirectory).TrimEnd(Path.DirectorySeparatorChar);
            if (string.Equals(source, target, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("更新源目录和目标目录相同。");
            }

            WaitForProcessExit(oldProcessId, TimeSpan.FromSeconds(40));
            CopyApplicationFiles(source, target);
            string targetExe = Path.Combine(target, "ShuoGuoLiteShot.exe");
            if (!File.Exists(targetExe))
            {
                throw new FileNotFoundException("更新后的主程序不存在。", targetExe);
            }

            UpdateInstalledVersionMetadata(target, version);
            var restartInfo = new ProcessStartInfo
            {
                FileName = targetExe,
                WorkingDirectory = target,
                UseShellExecute = false,
            };
            restartInfo.Environment.Remove("SNAPPIN_UPDATE_CURRENT_VERSION");
            restartInfo.Environment.Remove("SNAPPIN_UPDATE_FEED_URL");
            Process.Start(restartInfo);
            Log.Info($"Auto-update applied to {target} (version {version}).");
            return new UpdateApplyResult(0, null);
        }
        catch (Exception ex)
        {
            Log.Error("Failed to apply the downloaded update.", ex);
            return new UpdateApplyResult(1, ex.Message);
        }
    }

    private static void WaitForProcessExit(int processId, TimeSpan timeout)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                throw new TimeoutException("当前程序没有在预期时间内退出。");
            }
        }
        catch (ArgumentException)
        {
            // The old process already exited.
        }
    }

    private static void CopyApplicationFiles(string sourceDirectory, string targetDirectory)
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                foreach (string sourceFile in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
                {
                    string relative = Path.GetRelativePath(sourceDirectory, sourceFile);
                    if (relative.StartsWith("SnapPinData" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                        relative.StartsWith("logs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string targetFile = Path.Combine(targetDirectory, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(targetFile)!);
                    File.Copy(sourceFile, targetFile, overwrite: true);
                }

                return;
            }
            catch (IOException) when (attempt < 11)
            {
                Thread.Sleep(250);
            }
        }
    }

    private static void UpdateInstalledVersionMetadata(string targetDirectory, string versionText)
    {
        try
        {
            if (!Version.TryParse(versionText, out Version? version))
            {
                return;
            }

            string keyPath = $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{{{InstallerAppId}}}_is1";
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
            if (key?.GetValue("InstallLocation") is not string location)
            {
                return;
            }

            string installed = Path.GetFullPath(location.Trim().Trim('"')).TrimEnd(Path.DirectorySeparatorChar);
            string target = Path.GetFullPath(targetDirectory).TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(installed, target, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            key.SetValue("DisplayVersion", version.ToString(3), RegistryValueKind.String);
            key.SetValue("VersionMajor", version.Major, RegistryValueKind.DWord);
            key.SetValue("VersionMinor", version.Minor, RegistryValueKind.DWord);
        }
        catch (Exception ex)
        {
            Log.Error("Could not update installed version metadata.", ex);
        }
    }

    private static HttpClient CreateHttpClient(TimeSpan timeout)
    {
        IWebProxy proxy;
        try
        {
            bool hasEnvironmentProxy =
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HTTPS_PROXY")) ||
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("HTTP_PROXY")) ||
                !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ALL_PROXY"));
            proxy = hasEnvironmentProxy ? HttpClient.DefaultProxy : WebRequest.GetSystemWebProxy();
        }
        catch (Exception ex)
        {
            Log.Error("Could not resolve the system proxy for updates.", ex);
            proxy = HttpClient.DefaultProxy;
        }

        var handler = new SocketsHttpHandler
        {
            UseProxy = true,
            Proxy = proxy,
            DefaultProxyCredentials = CredentialCache.DefaultCredentials,
            ConnectTimeout = TimeSpan.FromSeconds(15),
            AutomaticDecompression = DecompressionMethods.All,
        };
        return new HttpClient(handler) { Timeout = timeout };
    }

    private static Version GetCurrentVersion()
    {
        string? overrideVersion = Environment.GetEnvironmentVariable("SNAPPIN_UPDATE_CURRENT_VERSION");
        if (!string.IsNullOrWhiteSpace(overrideVersion) &&
            Version.TryParse(overrideVersion.Trim().TrimStart('v', 'V'), out Version? parsedOverride))
        {
            return NormalizeVersion(parsedOverride);
        }

        Assembly assembly = Assembly.GetExecutingAssembly();
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            string core = informational.Split('+', 2)[0].Split('-', 2)[0];
            if (Version.TryParse(core, out Version? parsed))
            {
                return NormalizeVersion(parsed);
            }
        }

        return NormalizeVersion(assembly.GetName().Version ?? new Version(0, 0, 0));
    }

    private static Version ParseVersionTag(string tag)
    {
        string text = tag.Trim().TrimStart('v', 'V');
        int cut = text.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0)
        {
            text = text[..cut];
        }

        return Version.TryParse(text, out Version? version)
            ? NormalizeVersion(version)
            : throw new InvalidDataException($"无法解析版本号：{tag}");
    }

    private static Version NormalizeVersion(Version version) =>
        new(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool GetBool(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out JsonElement value) &&
        value.ValueKind == JsonValueKind.True;
}

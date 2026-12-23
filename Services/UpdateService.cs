using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace ADNBackup.Services;

public class UpdateInfo
{
    public string TagName { get; set; } = string.Empty;
    public Version Version { get; set; } = new(0, 0, 0);
    public string ReleaseName { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
    public string HtmlUrl { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string AssetName { get; set; } = string.Empty;
    public long AssetSizeBytes { get; set; }
}

public class UpdateCheckResult
{
    public bool Success { get; set; }
    public bool UpdateAvailable { get; set; }
    public UpdateInfo? Update { get; set; }
    public string Message { get; set; } = string.Empty;
}

public static class UpdateService
{
    public const string RepoOwner = "LeonardoJRM";
    public const string RepoName = "adn-dump";
    private const string LatestReleaseApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"ADNBackupManager/{CurrentVersionText}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    public static Version CurrentVersion
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            if (v == null) return new Version(1, 0, 0);
            return new Version(Math.Max(0, v.Major), Math.Max(0, v.Minor), Math.Max(0, v.Build));
        }
    }

    public static string CurrentVersionText => $"{CurrentVersion.Major}.{CurrentVersion.Minor}.{CurrentVersion.Build}";

    public static async Task<UpdateCheckResult> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(LatestReleaseApiUrl, ct);

            if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                return new UpdateCheckResult
                {
                    Success = true,
                    UpdateAvailable = false,
                    Message = "Todavía no hay releases publicadas en GitHub."
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    Message = $"GitHub respondió con código {(int)response.StatusCode} ({response.ReasonPhrase})."
                };
            }

            string json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var tp) ? tp.GetString() ?? "" : "";
            string name = root.TryGetProperty("name", out var np) ? np.GetString() ?? tag : tag;
            string body = root.TryGetProperty("body", out var bp) ? bp.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out var hp) ? hp.GetString() ?? "" : "";

            if (!TryParseTagVersion(tag, out var remoteVersion))
            {
                return new UpdateCheckResult
                {
                    Success = false,
                    Message = $"No se pudo interpretar la versión publicada: '{tag}'."
                };
            }

            string downloadUrl = string.Empty;
            string assetName = string.Empty;
            long assetSize = 0;

            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    string aName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    string aUrl = asset.TryGetProperty("browser_download_url", out var au) ? au.GetString() ?? "" : "";
                    long aSize = asset.TryGetProperty("size", out var asz) ? asz.GetInt64() : 0;

                    if (aName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(aUrl))
                    {
                        if (string.Equals(aName, "ADNBackup.exe", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(downloadUrl))
                        {
                            assetName = aName;
                            downloadUrl = aUrl;
                            assetSize = aSize;
                            if (string.Equals(aName, "ADNBackup.exe", StringComparison.OrdinalIgnoreCase))
                                break;
                        }
                    }
                }
            }

            if (remoteVersion > CurrentVersion)
            {
                if (string.IsNullOrEmpty(downloadUrl))
                {
                    return new UpdateCheckResult
                    {
                        Success = false,
                        Message = $"Se encontró la versión {tag}, pero no incluye un archivo .exe adjunto en la release."
                    };
                }

                return new UpdateCheckResult
                {
                    Success = true,
                    UpdateAvailable = true,
                    Update = new UpdateInfo
                    {
                        TagName = tag,
                        Version = remoteVersion,
                        ReleaseName = string.IsNullOrWhiteSpace(name) ? tag : name,
                        ReleaseNotes = body,
                        HtmlUrl = htmlUrl,
                        DownloadUrl = downloadUrl,
                        AssetName = assetName,
                        AssetSizeBytes = assetSize
                    },
                    Message = $"Nueva versión disponible: {tag}"
                };
            }

            return new UpdateCheckResult
            {
                Success = true,
                UpdateAvailable = false,
                Message = $"Ya tienes la versión más reciente (v{CurrentVersionText})."
            };
        }
        catch (TaskCanceledException)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Message = "La consulta de actualizaciones excedió el tiempo de espera."
            };
        }
        catch (Exception ex)
        {
            return new UpdateCheckResult
            {
                Success = false,
                Message = $"No se pudo comprobar actualizaciones: {ex.Message}"
            };
        }
    }

    public static async Task<string> DownloadUpdateAsync(
        UpdateInfo update,
        IProgress<int>? percentProgress = null,
        CancellationToken ct = default)
    {
        string safeTag = string.Concat(update.TagName.Where(c => char.IsLetterOrDigit(c) || c == '.' || c == '-'));
        if (string.IsNullOrEmpty(safeTag)) safeTag = "latest";
        string tempExe = Path.Combine(Path.GetTempPath(), $"ADNBackup_update_{safeTag}.exe");

        using var downloadClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        downloadClient.DefaultRequestHeaders.UserAgent.ParseAdd($"ADNBackupManager/{CurrentVersionText}");

        using var response = await downloadClient.GetAsync(update.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long totalBytes = response.Content.Headers.ContentLength ?? update.AssetSizeBytes;

        await using (var remote = await response.Content.ReadAsStreamAsync(ct))
        await using (var local = new FileStream(tempExe, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
        {
            byte[] buffer = new byte[81920];
            long readTotal = 0;
            int lastPercent = -1;
            int bytesRead;

            while ((bytesRead = await remote.ReadAsync(buffer, ct)) > 0)
            {
                await local.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                readTotal += bytesRead;

                if (totalBytes > 0 && percentProgress != null)
                {
                    int pct = (int)Math.Clamp(readTotal * 100 / totalBytes, 0, 100);
                    if (pct != lastPercent)
                    {
                        lastPercent = pct;
                        percentProgress.Report(pct);
                    }
                }
            }
        }

        var info = new FileInfo(tempExe);
        if (!info.Exists || info.Length < 1024 * 1024)
            throw new InvalidOperationException("El archivo descargado parece estar incompleto o no es un ejecutable válido.");

        percentProgress?.Report(100);
        return tempExe;
    }

    public static void LaunchUpdaterAndRestart(string downloadedExePath)
    {
        string currentExe = Environment.ProcessPath ?? Application.ExecutablePath;
        int currentPid = Environment.ProcessId;
        string scriptPath = Path.Combine(Path.GetTempPath(), $"adn_apply_update_{Guid.NewGuid():N}.cmd");

        string script = $"""
            @echo off
            chcp 65001 >nul
            set "PID={currentPid}"
            set "SRC={downloadedExePath}"
            set "DST={currentExe}"

            :WAIT_LOOP
            tasklist /FI "PID eq %PID%" 2>NUL | find "%PID%" >NUL
            if "%ERRORLEVEL%"=="0" (
                timeout /t 1 /nobreak >nul
                goto WAIT_LOOP
            )

            set /a RETRIES=0
            :COPY_LOOP
            copy /Y "%SRC%" "%DST%" >nul 2>&1
            if errorlevel 1 (
                set /a RETRIES+=1
                if %RETRIES% LSS 15 (
                    timeout /t 1 /nobreak >nul
                    goto COPY_LOOP
                )
            )

            del /F /Q "%SRC%" >nul 2>&1
            start "" "%DST%"
            del /F /Q "%~f0" >nul 2>&1
            """;

        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"\"{scriptPath}\"\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden
        });
    }

    private static bool TryParseTagVersion(string tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag)) return false;

        string clean = tag.Trim().TrimStart('v', 'V');
        int dash = clean.IndexOf('-');
        if (dash > 0) clean = clean[..dash];

        if (Version.TryParse(clean, out var parsed) && parsed != null)
        {
            version = new Version(
                Math.Max(0, parsed.Major),
                Math.Max(0, parsed.Minor),
                Math.Max(0, parsed.Build));
            return true;
        }
        return false;
    }
}

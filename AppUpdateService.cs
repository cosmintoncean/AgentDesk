using System.IO;
using System.Net.Http;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace AgentDesk;

internal static class AppUpdateService
{
    private const string LatestReleaseApi = "https://api.github.com/repos/cosmintoncean/AgentDesk/releases/latest";
    private static readonly string InstallPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "AgentDesk", "AgentDesk.exe");
    private static readonly HttpClient Client = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AgentDesk", CurrentText));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    private static readonly SemaphoreSlim Checking = new(1, 1);

    public static Version Current => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
    public static string CurrentText => Current.ToString(3);

    public static async Task RunAsync()
    {
        if (!IsInstalledCopy()) return;
        while (true)
        {
            await CheckNowAsync();
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    /// <summary>Installs a newer release if there is one, which restarts the app. Returns a sentence for the user.</summary>
    public static async Task<string> CheckNowAsync()
    {
        if (!IsInstalledCopy()) return $"This copy (version {CurrentText}) was not installed, so it does not update itself.";
        await Checking.WaitAsync();
        try { return await CheckAndApplyAsync(); }
        catch { return "The update check did not work. Agent Desk tries again later."; /* Offline or rate limited. */ }
        finally { Checking.Release(); }
    }

    private static bool IsInstalledCopy()
    {
        var running = Environment.ProcessPath;
        return running is not null && string.Equals(Path.GetFullPath(running), Path.GetFullPath(InstallPath), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> CheckAndApplyAsync()
    {
        using var response = await Client.GetAsync(LatestReleaseApi, HttpCompletionOption.ResponseHeadersRead);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return $"No release has been published yet. This is version {CurrentText}.";
        if (!response.IsSuccessStatusCode) return $"GitHub answered {(int)response.StatusCode}. Agent Desk tries again later.";
        await using var releaseStream = await response.Content.ReadAsStreamAsync();
        using var release = await JsonDocument.ParseAsync(releaseStream);
        var root = release.RootElement;
        string? tag = root.TryGetProperty("tag_name", out var tagElement) ? tagElement.GetString() : null;
        if (!UpdateVersion.IsNewer(tag, Current)) return $"Version {CurrentText} is the newest.";
        var updateDir = Path.Combine(Path.GetTempPath(), "AgentDesk-update");
        Directory.CreateDirectory(updateDir);
        // A release whose program reports an older version than its tag would otherwise be installed over and over.
        var attempted = Path.Combine(updateDir, "attempted.txt");
        if (File.Exists(attempted) && await File.ReadAllTextAsync(attempted) == tag && DateTime.UtcNow - File.GetLastWriteTimeUtc(attempted) < TimeSpan.FromDays(1))
            return $"{tag} was tried in the last day and did not take effect.";
        if (!root.TryGetProperty("assets", out var assets)) return $"{tag} has no download.";

        string? downloadUrl = null;
        string? expectedDigest = null;
        foreach (var asset in assets.EnumerateArray())
        {
            if (asset.TryGetProperty("name", out var name) && name.GetString() == "AgentDesk.exe" &&
                asset.TryGetProperty("browser_download_url", out var url))
            {
                downloadUrl = url.GetString();
                if (asset.TryGetProperty("digest", out var digest) && digest.GetString() is { } value && value.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
                    expectedDigest = value[7..];
                break;
            }
        }
        // Without a checksum there is no way to tell a damaged download from a good one.
        if (string.IsNullOrWhiteSpace(downloadUrl) || expectedDigest is null) return $"{tag} has no download with a checksum.";

        var stagedExe = Path.Combine(updateDir, "AgentDesk.exe");
        using (var download = await Client.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            if (!download.IsSuccessStatusCode) return "The download did not work. Agent Desk tries again later.";
            await using var source = await download.Content.ReadAsStreamAsync();
            await using var target = File.Create(stagedExe);
            await source.CopyToAsync(target);
        }
        string actualDigest;
        await using (var staged = File.OpenRead(stagedExe)) actualDigest = Convert.ToHexString(await SHA256.HashDataAsync(staged));
        if (!actualDigest.Equals(expectedDigest, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(stagedExe);
            return "The download was damaged. Agent Desk tries again later.";
        }
        await File.WriteAllTextAsync(attempted, tag);

        var updaterScript = Path.Combine(updateDir, "apply-update.ps1");
        var processId = Environment.ProcessId;
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $running = Get-Process -Id {{processId}} -ErrorAction SilentlyContinue
            while ($null -ne $running) { Start-Sleep -Milliseconds 500; $running = Get-Process -Id {{processId}} -ErrorAction SilentlyContinue }
            Move-Item -LiteralPath {{Quote(stagedExe)}} -Destination {{Quote(InstallPath)}} -Force
            Start-Process -FilePath {{Quote(InstallPath)}} -WorkingDirectory {{Quote(Path.GetDirectoryName(InstallPath)!)}}
            Remove-Item -LiteralPath {{Quote(updaterScript)}} -Force -ErrorAction SilentlyContinue
            """;
        await File.WriteAllTextAsync(updaterScript, script);
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{updaterScript}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
        System.Windows.Application.Current.Dispatcher.Invoke(() => System.Windows.Application.Current.Shutdown());
        return $"Updating to {tag}.";
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}

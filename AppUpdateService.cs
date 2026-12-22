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
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("AgentDesk", "1.0"));
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return client;
    }

    public static async Task RunAsync()
    {
        if (!IsInstalledCopy()) return;
        while (true)
        {
            try { await CheckAndApplyAsync(); }
            catch { /* Offline, rate limited, or temporarily unavailable: retry later. */ }
            await Task.Delay(TimeSpan.FromHours(6));
        }
    }

    private static bool IsInstalledCopy()
    {
        var running = Environment.ProcessPath;
        return running is not null && string.Equals(Path.GetFullPath(running), Path.GetFullPath(InstallPath), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task CheckAndApplyAsync()
    {
        using var response = await Client.GetAsync(LatestReleaseApi, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode) return;
        await using var releaseStream = await response.Content.ReadAsStreamAsync();
        using var release = await JsonDocument.ParseAsync(releaseStream);
        var root = release.RootElement;
        if (!root.TryGetProperty("tag_name", out var tagElement) ||
            !Version.TryParse(tagElement.GetString()?.TrimStart('v', 'V'), out var latestVersion)) return;

        var currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);
        if (latestVersion <= currentVersion) return;
        if (!root.TryGetProperty("assets", out var assets)) return;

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
        if (string.IsNullOrWhiteSpace(downloadUrl)) return;

        var updateDir = Path.Combine(Path.GetTempPath(), "AgentDesk-update");
        Directory.CreateDirectory(updateDir);
        var stagedExe = Path.Combine(updateDir, "AgentDesk.exe");
        using (var download = await Client.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            if (!download.IsSuccessStatusCode) return;
            await using var source = await download.Content.ReadAsStreamAsync();
            await using var target = File.Create(stagedExe);
            await source.CopyToAsync(target);
        }
        if (expectedDigest is not null)
        {
            await using var staged = File.OpenRead(stagedExe);
            var actualDigest = Convert.ToHexString(await SHA256.HashDataAsync(staged));
            if (!actualDigest.Equals(expectedDigest, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(stagedExe);
                return;
            }
        }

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
    }

    private static string Quote(string value) => "'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
}

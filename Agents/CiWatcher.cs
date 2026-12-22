using System.Diagnostics;
using System.IO;
using System.Text.Json;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <summary>Watches GitHub Actions for the branches agents work on, through the user's own gh sign-in. Read-only.</summary>
public sealed class CiWatcher
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(60);
    private readonly Dictionary<string, (long Id, bool Finished)> last = [];
    private DateTime checkedAt = DateTime.MinValue;

    /// <summary>Reports a run once, when it is seen to finish. Runs that were over before the first look stay silent.</summary>
    public bool? Observe(string place, string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0) return null;
        var run = doc.RootElement[0];
        long id = run.GetProperty("databaseId").GetInt64();
        bool finished = run.GetProperty("status").GetString() == "completed";
        bool known = last.TryGetValue(place, out var before);
        last[place] = (id, finished);
        if (!finished || !known || before == (id, true)) return null;
        return run.GetProperty("conclusion").GetString() switch { "success" => true, "failure" or "timed_out" or "startup_failure" => false, _ => null };
    }

    public async Task<List<CheckResult>> Poll(IEnumerable<(AgentKind Agent, string Folder)> places)
    {
        var results = new List<CheckResult>();
        if (DateTime.UtcNow - checkedAt < Every) return results;
        checkedAt = DateTime.UtcNow;
        foreach (var (agent, folder) in places.DistinctBy(p => p.Folder))
        {
            if (GitInfo.Branch(folder) is not { } branch) continue;
            try
            {
                if (await Gh(folder, branch) is { } json && Observe(folder + "\n" + branch, json) is { } passed) results.Add(new(agent, passed, true));
            }
            catch (Exception e) when (e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or JsonException or KeyNotFoundException or OperationCanceledException) { /* No gh, no sign-in or no network. */ }
        }
        return results;
    }

    private static async Task<string?> Gh(string folder, string branch)
    {
        var start = new ProcessStartInfo("gh") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (string a in new[] { "run", "list", "--branch", branch, "--limit", "1", "--json", "databaseId,status,conclusion" }) start.ArgumentList.Add(a);
        using var process = Process.Start(start);
        if (process is null) return null;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            string output = await process.StandardOutput.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            await error;
            return process.ExitCode == 0 ? output : null;
        }
        catch (OperationCanceledException) { process.Kill(true); throw; }
    }
}

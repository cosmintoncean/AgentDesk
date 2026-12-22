using System.IO;
using System.Text.Json;
using AgentDesk.Agents;
using AgentDesk.Art;

namespace AgentDesk.Office;

public sealed record AgentDay
{
    public int Tasks { get; set; }
    public double WorkSeconds { get; set; }
    public int ChecksPassed { get; set; }
    public int ChecksFailed { get; set; }
    public int TimesNeeded { get; set; }
}

/// <summary>Counts for today's whiteboard. Holds numbers only, starts again at midnight and survives a restart.</summary>
public sealed class Recap(string file)
{
    private sealed record Day(DateOnly Date, Dictionary<AgentKind, AgentDay> Agents);

    private readonly Dictionary<AgentKind, AgentState> last = [];
    private Day day = Load(file);
    private DateTime? updated;
    private DateTime saved;

    public AgentDay this[AgentKind agent] => day.Agents.TryGetValue(agent, out var d) ? d : day.Agents[agent] = new();

    /// <param name="now">Local time: the board follows the user's day.</param>
    public void Update(IReadOnlyDictionary<AgentKind, AgentStatus> statuses, DateTime now)
    {
        var today = DateOnly.FromDateTime(now);
        if (day.Date != today) day = new(today, []);
        // A gap means the PC slept, which is not work.
        double seconds = updated is { } u ? (now - u).TotalSeconds : 0;
        if (seconds is < 0 or > 30) seconds = 0;
        updated = now;
        foreach (var (agent, status) in statuses)
        {
            var before = last.GetValueOrDefault(agent, status.State);
            last[agent] = status.State;
            if (status.State == AgentState.Busy) this[agent].WorkSeconds += seconds;
            if (status.State == AgentState.Done && before != AgentState.Done) this[agent].Tasks++;
            if (status.State == AgentState.Waiting && before != AgentState.Waiting) this[agent].TimesNeeded++;
        }
        if (now - saved > TimeSpan.FromMinutes(1)) Save(now);
    }

    public void Add(CheckResult check)
    {
        if (check.Passed) this[check.Agent].ChecksPassed++; else this[check.Agent].ChecksFailed++;
    }

    public void Save(DateTime now)
    {
        saved = now;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(day));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* The board is a nicety. */ }
    }

    private static Day Load(string file)
    {
        try
        {
            if (JsonSerializer.Deserialize<Day>(File.ReadAllText(file)) is { Agents: not null } d) return d;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { /* Start fresh. */ }
        return new(DateOnly.MinValue, []);
    }
}

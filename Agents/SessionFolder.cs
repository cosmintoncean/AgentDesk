using System.IO;
using System.Text;

namespace AgentDesk.Agents;

/// <summary>Finds recently written session logs under one folder and reads the end of each. Read-only.</summary>
public sealed class SessionFolder(string root, bool recursive, Func<IReadOnlyList<string>, DateTime, SessionReading?> parse)
{
    // An unfinished session stays longer, or a long wait for the user would vanish.
    private static readonly TimeSpan Recent = TimeSpan.FromMinutes(15), RecentUnfinished = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan RescanEvery = TimeSpan.FromSeconds(10);
    private const int TailBytes = 256 * 1024;

    private List<string> files = [];
    private DateTime scanned = DateTime.MinValue;
    private readonly Dictionary<string, string?> folders = [];

    public static SessionFolder Claude() => new(Path.Combine(
        Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") ?? Home(".claude"), "projects"), false, SessionLog.ReadClaude);

    public static SessionFolder Codex() => new(Path.Combine(
        Environment.GetEnvironmentVariable("CODEX_HOME") ?? Home(".codex"), "sessions"), true, SessionLog.ReadCodex);

    private static string Home(string name) => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name);

    public IReadOnlyList<SessionReading> Read(DateTime now)
    {
        if (now - scanned > RescanEvery)
        {
            scanned = now;
            files = Scan().Where(f => IsRecent(f, now)).ToList();
        }
        var readings = new List<SessionReading>();
        foreach (string file in files)
        {
            try
            {
                if (!IsRecent(file, now) || parse(Tail(file), now) is not { } reading) continue;
                // Codex names the folder in the first line, which can be out of reach of the tail.
                if (reading.Folder is null)
                {
                    if (!folders.TryGetValue(file, out var folder))
                        folders[file] = folder = parse([FirstLine(file), .. Tail(file)], now)?.Folder;
                    reading = reading with { Folder = folder };
                }
                bool finished = reading.Phase is SessionPhase.Finished or SessionPhase.Idle || reading.Limit?.Until < now;
                if (finished && now - File.GetLastWriteTimeUtc(file) > Recent) continue;
                // Both CLIs end the file name with the session id.
                string name = Path.GetFileNameWithoutExtension(file);
                readings.Add(reading with { Id = name.Length > 36 ? name[^36..] : name });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Try again on the next poll. */ }
        }
        return readings;
    }

    private IEnumerable<string> Scan()
    {
        if (!Directory.Exists(root)) return [];
        try
        {
            // Claude keeps sessions one level down. Deeper files belong to its subagents and are not sessions.
            return recursive
                ? Directory.EnumerateFiles(root, "*.jsonl", SearchOption.AllDirectories).ToList()
                : Directory.EnumerateDirectories(root).SelectMany(d => Directory.EnumerateFiles(d, "*.jsonl")).ToList();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return files; }
    }

    // Asks for each file by name: on NTFS the times in a folder listing lag while a log is open.
    private static bool IsRecent(string file, DateTime now) => now - File.GetLastWriteTimeUtc(file) < RecentUnfinished;

    private static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static List<string> Tail(string file)
    {
        using var stream = Open(file);
        long start = Math.Max(0, stream.Length - TailBytes);
        stream.Position = start;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        if (start > 0) reader.ReadLine();
        var lines = new List<string>();
        while (reader.ReadLine() is { } line) lines.Add(line);
        return lines;
    }

    private static string FirstLine(string file)
    {
        using var reader = new StreamReader(Open(file), Encoding.UTF8);
        return reader.ReadLine() ?? "";
    }
}

using System.IO;

namespace AgentDesk.Agents;

public static class GitInfo
{
    /// <summary>Current branch of the repository that holds a folder, or null. Reads .git directly; worktrees work too.</summary>
    public static string? Branch(string? folder)
    {
        try
        {
            for (var at = folder is null ? null : new DirectoryInfo(folder); at is not null; at = at.Parent)
            {
                string git = Path.Combine(at.FullName, ".git");
                if (File.Exists(git))
                {
                    string link = File.ReadAllText(git).Trim();
                    if (!link.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                    git = Path.GetFullPath(link[7..].Trim(), at.FullName);
                }
                else if (!Directory.Exists(git)) continue;
                string head = File.ReadAllText(Path.Combine(git, "HEAD")).Trim();
                const string prefix = "ref: refs/heads/";
                return head.StartsWith(prefix, StringComparison.Ordinal) ? head[prefix.Length..] : head[..Math.Min(7, head.Length)];
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { /* Not readable: no branch. */ }
        return null;
    }
}

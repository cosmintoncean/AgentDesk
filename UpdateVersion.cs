namespace AgentDesk;

/// <summary>Compares release tags with the version built into the program.</summary>
public static class UpdateVersion
{
    /// <summary>Accepts "v1.2" or "1.2.3". Missing parts count as zero, so 1.2.0 and 1.2.0.0 are equal.</summary>
    public static Version? Parse(string? tag)
    {
        if (!Version.TryParse(tag?.Trim().TrimStart('v', 'V'), out var v)) return null;
        return new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
    }

    public static bool IsNewer(string? tag, Version? current) =>
        Parse(tag) is { } latest && latest > (Parse(current?.ToString()) ?? new Version(1, 0, 0, 0));
}

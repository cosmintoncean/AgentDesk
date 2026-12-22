using System.Text.RegularExpressions;
using AgentDesk.Art;

namespace AgentDesk.Agents;

/// <param name="CallId">Identifies the tool call, so a hook and a log do not count it twice.</param>
public sealed record CheckResult(AgentKind Agent, bool Passed, bool Ci, string? CallId = null, DateTime Time = default);

/// <summary>Recognises test and CI commands and decides whether they passed.</summary>
public static partial class TestRun
{
    public static CheckResult? Judge(AgentKind agent, string? command, bool? passed, string? callId, DateTime time = default)
    {
        if (command is null || passed is not { } ok || TestCommand().Match(command) is not { Success: true } match) return null;
        // Behind a pipe or a fallback the exit code belongs to another command, so a pass proves nothing.
        if (ok && Masked().IsMatch(command[match.Index..])) return null;
        return new(agent, ok, match.Groups["ci"].Success, callId, time);
    }

    /// <summary>null when the output does not name an exit code.</summary>
    public static bool? ExitPassed(string output) => ExitCode().Match(output) is { Success: true } m ? m.Groups[1].Value == "0" : null;

    [GeneratedRegex(@"(?:^|[\s;&|(])(?:(?:npm|pnpm|yarn|bun)\s+(?:run\s+)?test\b|(?:npx\s+|bunx\s+)?(?:vitest|jest|playwright\s+test|mocha)\b|(?:python3?\s+-m\s+)?pytest\b|dotnet\s+test\b|cargo\s+(?:test|nextest)\b|go\s+test\b|(?:\./|\.\\)?(?:mvnw?|gradlew?)\b[^;&|]*\btest\b|flutter\s+test\b|ctest\b|phpunit\b|rspec\b|(?<ci>gh\s+(?:run\s+watch|pr\s+checks)\b))")]
    private static partial Regex TestCommand();

    [GeneratedRegex(@"exit(?:ed)?(?:\s+with)?[\s_]*code[""\\]*\s*[:=]?\s*(-?\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex ExitCode();

    [GeneratedRegex(@"\||;|\n")]
    private static partial Regex Masked();
}

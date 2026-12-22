using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentDesk.Agents;

/// <summary>Reads the reset time out of an agent's "limit reached" message. Only the time leaves this class.</summary>
public static partial class UsageLimit
{
    // Used when the message names no time: a plan limit lasts, a plain rate limit is over soon.
    private static readonly TimeSpan PlanLimit = TimeSpan.FromHours(1), RateLimit = TimeSpan.FromMinutes(5);

    /// <returns>When the agent can work again (UTC), and whether the message said so itself.</returns>
    public static (DateTime Until, bool Known) Read(string? message, DateTime utc)
    {
        message ??= "";
        if (Reset().Match(message) is { Success: true } m)
        {
            // Claude names the time zone, which differs from the PC's when the session runs in the cloud.
            if (!m.Groups["zone"].Success || !TimeZoneInfo.TryFindSystemTimeZoneById(m.Groups["zone"].Value, out var zone)) zone = TimeZoneInfo.Local;
            if (Time(m, TimeZoneInfo.ConvertTimeFromUtc(utc, zone)) is { } local)
                return (TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), zone), true);
        }
        return (utc + (Plan().IsMatch(message) ? PlanLimit : RateLimit), false);
    }

    private static DateTime? Time(Match m, DateTime now)
    {
        int hour = int.Parse(m.Groups["h"].Value) % 12 + (m.Groups["ap"].Value is "p" or "P" ? 12 : 0);
        int minute = m.Groups["m"].Success ? int.Parse(m.Groups["m"].Value) : 0;
        if (minute > 59) return null;
        if (!m.Groups["mon"].Success)
        {
            var today = now.Date.AddHours(hour).AddMinutes(minute);
            return today <= now ? today.AddDays(1) : today;
        }
        int year = m.Groups["y"].Success ? int.Parse(m.Groups["y"].Value) : now.Year;
        if (!DateTime.TryParseExact($"{m.Groups["mon"].Value} {m.Groups["d"].Value} {year}", "MMM d yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) return null;
        // "Jan 2" read in December is next year.
        if (!m.Groups["y"].Success && day < now.Date.AddDays(-1)) day = day.AddYears(1);
        return day.AddHours(hour).AddMinutes(minute);
    }

    [GeneratedRegex(@"(?:resets|try again)\s+(?:at\s+|on\s+)?(?:(?<mon>[A-Z][a-z]{2})[a-z]*\s+(?<d>\d{1,2})(?:st|nd|rd|th)?,?(?:\s+(?<y>\d{4}),?)?(?:\s+at)?\s+)?(?<h>\d{1,2})(?::(?<m>\d{2}))?\s*(?<ap>[ap])m(?:\s*\((?<zone>[\w/+-]+)\))?", RegexOptions.IgnoreCase)]
    private static partial Regex Reset();

    [GeneratedRegex(@"(?:hit|reached) your|usage limit|usage credits", RegexOptions.IgnoreCase)]
    private static partial Regex Plan();
}

using System.Net.Http;
using System.Security.Cryptography;

namespace AgentDesk.Office;

/// <summary>
/// Sends a short message to an ntfy topic the user chose. The text never holds a project, command or prompt, because
/// anyone who knows the topic can read it.
/// </summary>
internal static class PhoneAlerts
{
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static string NewAddress() => "https://ntfy.sh/agentdesk-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(10)).ToLowerInvariant();

    public static bool IsValid(string address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps && uri.AbsolutePath.Trim('/').Length > 0;

    /// <returns>null on success, otherwise a sentence for the user.</returns>
    public static async Task<string?> Send(string address, string message)
    {
        if (!IsValid(address)) return "The address must start with https:// and end with a topic name.";
        try
        {
            using var reply = await Client.PostAsync(address, new StringContent(message));
            return reply.IsSuccessStatusCode ? null : $"The server answered {(int)reply.StatusCode}.";
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { return "The server could not be reached."; }
    }
}

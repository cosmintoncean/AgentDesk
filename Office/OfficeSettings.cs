using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace AgentDesk.Office;

/// <summary>Everything Agent Desk remembers. One shared copy; call <see cref="Save"/> after a change.</summary>
internal sealed class OfficeSettings
{
    public static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDesk");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");

    public double? Left { get; set; }
    public double? Top { get; set; }
    /// <summary>Secret that hook reports must carry.</summary>
    public string HookToken { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
    public bool Approvals { get; set; } = true;
    public bool Reminders { get; set; } = true;
    public bool Decorations { get; set; } = true;
    /// <summary>The office animal, or null for none.</summary>
    public Art.AnimalKind? Pet { get; set; } = Art.AnimalKind.Cat;
    public bool WatchCi { get; set; }
    /// <summary>ntfy topic address for phone alerts. null is off.</summary>
    public string? PhoneAddress { get; set; }

    /// <summary>ntfy topic address that cloud sessions report to. null is off.</summary>
    public string? CloudAddress { get; set; }

    public static OfficeSettings Load()
    {
        OfficeSettings settings;
        try { settings = JsonSerializer.Deserialize<OfficeSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { settings = new(); }
        // Keeps a new secret, which connected agents rely on.
        settings.Save();
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, FilePath, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Not worth interrupting anyone. */ }
    }
}

using System.IO;
using System.Text.Json;

namespace AgentDesk.Office;

/// <summary>Remembers where the office was left.</summary>
internal sealed record OfficeSettings(double? Left = null, double? Top = null)
{
    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDesk", "settings.json");

    public static OfficeSettings Load()
    {
        try { return JsonSerializer.Deserialize<OfficeSettings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* Not worth interrupting anyone. */ }
    }
}

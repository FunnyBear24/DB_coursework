using System.Text.Json;

namespace ProductionApp.Common;

public sealed record InterfaceSettings(string FontName = "Segoe UI", float FontSize = 10, string Background = "#EDF4FA", bool Bold = false);

public static class InterfacePreferences
{
    private static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ProductionApp", "interface.json");
    public static InterfaceSettings Current { get; private set; } = Load();
    public static event Action<InterfaceSettings, InterfaceSettings>? Changed;
    private static InterfaceSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var result = JsonSerializer.Deserialize<InterfaceSettings>(File.ReadAllText(FilePath));
                if (result is not null && result.FontSize is >= 9 and <= 14 && !string.IsNullOrWhiteSpace(result.FontName)
                    && result.Background is not null && System.Text.RegularExpressions.Regex.IsMatch(result.Background, "^#[0-9A-Fa-f]{6}$")) return result;
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        return new InterfaceSettings();
    }
    public static void Save(InterfaceSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
        var old = Current; Current = settings; Changed?.Invoke(old, settings);
    }
}

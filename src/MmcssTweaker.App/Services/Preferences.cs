using System.Globalization;
using System.IO;
using System.Text.Json;

namespace MmcssTweaker.App;

public sealed record Preferences
{
    public bool Russian { get; init; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ru";
    public bool WelcomeShown { get; init; }
    public int Theme { get; init; }

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MmcssTweaker");
    private static string FileName => Path.Combine(Folder, "preferences.json");

    public static Preferences Load()
    {
        try
        {
            if (File.Exists(FileName) && JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName))
                is { Theme: >= 0 and <= 2 } settings) return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        string temp = FileName + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FileName, true);
    }
}

using System.IO;
using System.Text.Json;
using AutoClean.Desktop.Models;

namespace AutoClean.Desktop.Services;

public static class AiSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static string SettingsPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "AutoClean",
        "ai-settings.json");

    public static AiSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AiSettings();
            }

            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AiSettings>(json, JsonOptions) ?? new AiSettings();
        }
        catch
        {
            return new AiSettings();
        }
    }

    public static void Save(AiSettings settings)
    {
        var directory = Path.GetDirectoryName(SettingsPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = JsonSerializer.Serialize(settings, JsonOptions);
        File.WriteAllText(SettingsPath, json);
    }

    public static bool IsConfigured(AiSettings? settings = null)
    {
        settings ??= Load();
        return !string.IsNullOrWhiteSpace(settings.ApiBaseUrl)
            && !string.IsNullOrWhiteSpace(settings.ApiKey)
            && !string.IsNullOrWhiteSpace(settings.Model);
    }
}

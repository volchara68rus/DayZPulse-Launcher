using System.Text.Json;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Читает launcher.json: с URL (сайт админа) или с локального файла, и хранит
/// локальные настройки игрока (ник, согласия, путь Steam).
/// </summary>
public static class ConfigLoader
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true
    };

    /// <summary>Папка настроек лаунчера в профиле пользователя.</summary>
    public static string SettingsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DayZPulseLauncher");

    private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");
    private static string CachePath => Path.Combine(SettingsDir, "launcher.cache.json");

    /// <summary>Читает конфиг из источника (URL или локальный путь).</summary>
    public static async Task<(LauncherConfig? Config, string? Error)> LoadAsync(string source)
    {
        try
        {
            string json;

            if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                json = await Http.GetStringAsync(source);
                Directory.CreateDirectory(SettingsDir);
                await File.WriteAllTextAsync(CachePath, json);
            }
            else if (File.Exists(source))
            {
                json = await File.ReadAllTextAsync(source);
            }
            else
            {
                // Источник недоступен — пробуем кеш прошлой загрузки.
                var cached = TryReadCache();
                return cached is not null
                    ? (cached, "Показан сохранённый конфиг: сайт недоступен.")
                    : (null, "Конфиг не найден: " + source);
            }

            var config = JsonSerializer.Deserialize<LauncherConfig>(json, Options);
            return config is null
                ? (null, "Пустой конфиг.")
                : (config, null);
        }
        catch (Exception ex)
        {
            var cached = TryReadCache();
            return cached is not null
                ? (cached, "Показан сохранённый конфиг: " + ex.Message)
                : (null, "Не удалось прочитать конфиг: " + ex.Message);
        }
    }

    private static LauncherConfig? TryReadCache()
    {
        try
        {
            if (!File.Exists(CachePath))
            {
                return null;
            }

            return JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(CachePath), Options);
        }
        catch
        {
            return null;
        }
    }

    // ---------------------------------------------------------- локальные настройки

    public static LocalSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                return JsonSerializer.Deserialize<LocalSettings>(
                    File.ReadAllText(SettingsPath), Options) ?? new LocalSettings();
            }
        }
        catch
        {
            // Повреждённый файл — начнём заново.
        }

        return new LocalSettings();
    }

    public static void SaveSettings(LocalSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDir);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, Options));
        }
        catch
        {
            // Не критично.
        }
    }
}

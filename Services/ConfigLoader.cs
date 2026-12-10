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

    /// <summary>
    /// Маркер вшитого конфига: панель дописывает его (метку и JSON) в конец
    /// собранного exe, а лаунчер читает прямо из своего файла. Загрузчик и
    /// .NET-рантайм данные в конце образа игнорируют, поэтому exe продолжает
    /// запускаться, а игроку не нужно ничего вводить.
    /// </summary>
    private const string EmbeddedMarker = "\n<<<DZP_LAUNCHER_CONFIG_V1>>>\n";

    /// <summary>Папка настроек лаунчера в профиле пользователя.</summary>
    public static string SettingsDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DayZPulseLauncher");

    private static string SettingsPath => Path.Combine(SettingsDir, "settings.json");
    private static string CachePath => Path.Combine(SettingsDir, "launcher.cache.json");

    /// <summary>
    /// Пробует прочитать конфиг, вшитый в сам exe (сборка панели). Возвращает
    /// null, если запущен обычный exe без вшитого конфига.
    /// </summary>
    public static LauncherConfig? TryReadEmbedded()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            {
                return null;
            }

            var marker = System.Text.Encoding.UTF8.GetBytes(EmbeddedMarker);

            using var stream = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var length = stream.Length;

            // Конфиг невелик: смотрим только хвост файла.
            const int tailSize = 4 * 1024 * 1024;
            var start = Math.Max(0, length - tailSize);
            stream.Seek(start, SeekOrigin.Begin);

            var buffer = new byte[length - start];
            stream.ReadExactly(buffer);

            // Ищем последнее вхождение маркера: если exe пересобирали поверх
            // старого, актуален хвост.
            var at = LastIndexOf(buffer, marker);
            if (at < 0)
            {
                return null;
            }

            var jsonStart = at + marker.Length;
            var json = System.Text.Encoding.UTF8.GetString(buffer, jsonStart, buffer.Length - jsonStart).Trim();
            return json.Length == 0 ? null : JsonSerializer.Deserialize<LauncherConfig>(json, Options);
        }
        catch
        {
            // Без вшитого конфига — обычный сценарий ручного запуска.
            return null;
        }
    }

    private static int LastIndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = haystack.Length - needle.Length; i >= 0; i--)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }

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

    /// <summary>Текущая лента новостей, загруженная с панели онлайн.</summary>
    public static IReadOnlyList<NewsItem>? LiveNews { get; private set; }

    /// <summary>Текст новостей (устаревшее поле) с панели.</summary>
    public static string? LiveNewsText { get; private set; }

    /// <summary>Акцент, фон и лого с панели (если заданы онлайн).</summary>
    public static string? LiveAccent { get; private set; }
    public static string? LiveBackground { get; private set; }
    public static string? LiveLogo { get; private set; }
    public static string? LiveTitle { get; private set; }
    public static string? LiveDescription { get; private set; }
    public static bool? LiveShowSubtitle { get; private set; }

    /// <summary>
    /// Тянет ленту новостей и оформление с панели онлайн (эндпоинт
    /// <c>/launcher/news</c>). Возвращает true, если данные получены.
    /// Лаунчер вызывает это при старте: правки в панели видны игрокам сразу.
    /// </summary>
    public static async Task<bool> RefreshLiveAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var json = await http.GetStringAsync(url);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("title", out var title))
            {
                LiveTitle = title.GetString();
            }

            if (root.TryGetProperty("description", out var desc))
            {
                LiveDescription = desc.GetString();
            }

            if (root.TryGetProperty("showSubtitle", out var show) &&
                (show.ValueKind == JsonValueKind.True || show.ValueKind == JsonValueKind.False))
            {
                LiveShowSubtitle = show.GetBoolean();
            }

            if (root.TryGetProperty("accent", out var accent))
            {
                LiveAccent = accent.GetString();
            }

            if (root.TryGetProperty("background", out var bg))
            {
                LiveBackground = bg.GetString();
            }

            if (root.TryGetProperty("logo", out var logo))
            {
                LiveLogo = logo.GetString();
            }

            if (root.TryGetProperty("news", out var news) && news.ValueKind == JsonValueKind.Array)
            {
                var items = news.Deserialize<List<NewsItem>>(Options) ?? [];
                LiveNews = items;
            }

            return true;
        }
        catch
        {
            // Нет сети/панель недоступна — остаются вшитые новости.
            return false;
        }
    }

    private static LauncherConfig? TryReadCache()    {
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

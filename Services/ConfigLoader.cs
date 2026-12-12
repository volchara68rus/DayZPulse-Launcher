using System.Text.Json;
using DayZPulseLauncher.Models;
namespace DayZPulseLauncher.Services;

/// <summary>
/// Читает конфиг, вшитый в exe (сборка панели), и хранит локальные
/// настройки игрока (ник, согласия, путь Steam, свои аргументы).
/// Отдельного launcher.json игроку не нужно — всё внутри exe.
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

    /// <summary>Полный онлайн-конфиг с панели (серверы, новости, магазин, поддержка).</summary>
    public static LiveConfig? Live { get; private set; }

    /// <summary>
    /// Тянет онлайн-статус серверов (<c>/launcher/status</c>) и применяет его к
    /// переданному списку: ставит Online/Players/Known. Возвращает true, если
    /// данные получены. Опрос идёт, пока лаунчер открыт.
    /// </summary>
    public static async Task<bool> RefreshStatusAsync(string url, IReadOnlyList<ServerEntry> servers)
    {
        if (string.IsNullOrWhiteSpace(url) || servers.Count == 0)
        {
            return false;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            var json = await http.GetStringAsync(url);
            var response = JsonSerializer.Deserialize<ServerStatusResponse>(json, Options);
            if (response is null)
            {
                return false;
            }

            var byId = response.Servers.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var server in servers)
            {
                // Панель ответила — сервер ей известен.
                server.Known = true;

                if (byId.TryGetValue(server.Id, out var status))
                {
                    server.Online = status.Online;
                    server.Players = status.Players;
                }
                else
                {
                    server.Online = false;
                    server.Players = 0;
                }
            }

            return true;
        }
        catch
        {
            // Нет сети/панель недоступна — статус остаётся последним известным.
            return false;
        }
    }

    /// <summary>
    /// Тянет публичный конфиг с панели (<c>/launcher/config</c>): список
    /// серверов, новости, магазин, поддержка и оформление. Возвращает true,
    /// если данные получены. Используется при старте, чтобы правки в панели
    /// видели игроки без пересборки exe.
    /// </summary>
    public static async Task<bool> RefreshConfigAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var json = await http.GetStringAsync(url);
            var config = JsonSerializer.Deserialize<LiveConfig>(json, Options);
            if (config is null)
            {
                return false;
            }

            Live = config;
            return true;
        }
        catch
        {
            // Нет сети/панель недоступна — остаётся вшитый конфиг.
            return false;
        }
    }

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

using System.Net.Http;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Проверка связи с панелью перед запуском игры. Если владелец включил
/// «пускать только онлайн», лаунчер убеждается, что панель (а значит и
/// интернет) доступна: иначе игрок не попадёт на сервер, а его отчёты
/// потеряются. Проверяем именно панель — это тот узел, без которого
/// лаунчер бесполезен.
/// </summary>
public static class Connectivity
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(6) };

    /// <summary>
    /// Доступен ли указанный адрес. Пустой адрес считаем доступным
    /// (проверять нечего — значит и блокировать не за что).
    /// </summary>
    public static async Task<bool> IsReachableAsync(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return true;
        }

        // Бьём в манифест панели рядом с новостями: он лёгкий и всегда есть.
        var probe = url.TrimEnd('/');

        try
        {
            using var response = await Http.GetAsync(probe, HttpCompletionOption.ResponseHeadersRead);
            return response.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }
}

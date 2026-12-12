using System.Net.Http;
using System.Text;
using System.Text.Json;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Отправка обращений в поддержку на панель. Игрок пишет тему и сообщение —
/// они уходят на эндпоинт <c>/launcher/ticket</c> и появляются в панели в
/// разделе «Лаунчер → Обращения». Токен не нужен: писать можно до входа.
/// </summary>
public static class SupportService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>
    /// Отправляет обращение. Возвращает null при успехе или текст ошибки.
    /// </summary>
    public static async Task<string?> SubmitAsync(
        string url, string subject, string message, string playerName,
        ServerEntry? server, string launcherVersion)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return "Поддержка недоступна: не указан адрес панели.";
        }

        var payload = new Dictionary<string, object?>
        {
            ["subject"] = subject,
            ["message"] = message,
            ["playerName"] = playerName,
            ["serverId"] = server?.Id ?? "",
            ["serverName"] = server?.Name ?? "",
            ["launcherVersion"] = launcherVersion
        };

        try
        {
            var response = await Http.PostAsync(url,
                new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json"));

            if (response.IsSuccessStatusCode)
            {
                return null;
            }

            return "Панель ответила " + (int)response.StatusCode + ". Попробуйте позже.";
        }
        catch (Exception ex)
        {
            return "Не удалось отправить: " + ex.Message;
        }
    }
}

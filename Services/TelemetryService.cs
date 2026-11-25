using System.Diagnostics;
using System.Management;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Клиентские проверки и телеметрия.
///
/// ВАЖНО: это проверки ДО запуска (файлы, процессы, система), а не живой
/// античит. Защита от инжекта во время игры — уровень драйвера (BattlEye),
/// лаунчером не делается.
/// </summary>
public sealed class TelemetryService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    /// <summary>Собирает отчёт и, если включена телеметрия, отправляет в панель.</summary>
    public async Task<(bool Sent, string? Error)> ReportAsync(
        LauncherConfig config, string action, IReadOnlyList<string> installedMods, LocalSettings settings)
    {
        var telemetry = config.Telemetry;

        var payload = new Dictionary<string, object?>
        {
            ["action"] = action,
            ["launcherVersion"] = typeof(TelemetryService).Assembly.GetName().Version?.ToString() ?? "1.0.0",
            ["name"] = settings.PlayerName
        };

        if (telemetry.SendMods)
        {
            payload["mods"] = installedMods;
        }

        if (telemetry.SendSystemInfo)
        {
            payload["system"] = CollectSystem();
        }

        if (config.Check.Enabled)
        {
            payload["checks"] = RunChecks(config);
        }

        if (!telemetry.Enabled || string.IsNullOrWhiteSpace(telemetry.Url))
        {
            return (false, null);
        }

        try
        {
            var request = new HttpRequestMessage(HttpMethod.Post, telemetry.Url)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            if (!string.IsNullOrWhiteSpace(telemetry.Token))
            {
                request.Headers.TryAddWithoutValidation("X-Api-Token", telemetry.Token);
            }

            var response = await Http.SendAsync(request);
            return response.IsSuccessStatusCode
                ? (true, null)
                : (false, "Панель ответила " + (int)response.StatusCode);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>Сведения о системе: HWID, железо, ОС (для корреляции аккаунтов).</summary>
    public static Dictionary<string, object?> CollectSystem()
    {
        var info = new Dictionary<string, object?>
        {
            ["os"] = Environment.OSVersion.VersionString,
            ["machine"] = Environment.MachineName,
            ["user"] = Environment.UserName,
            ["cpu"] = Environment.ProcessorCount
        };

        try
        {
            info["hwid"] = HardwareId();
        }
        catch
        {
            // HWID может быть недоступен без прав.
        }

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT SerialNumber, Model FROM Win32_DiskDrive WHERE Index=0");
            foreach (var item in searcher.Get())
            {
                info["disk"] = item["SerialNumber"]?.ToString()?.Trim();
                info["diskModel"] = item["Model"]?.ToString()?.Trim();
            }
        }
        catch
        {
            // WMI может быть отключён.
        }

        return info;
    }

    /// <summary>Стабильный идентификатор машины (хеш серийного номера тома C).</summary>
    private static string HardwareId()
    {
        var seed = "";

        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT VolumeSerialNumber FROM Win32_LogicalDisk WHERE DeviceID='C:'");
            foreach (var item in searcher.Get())
            {
                seed = item["VolumeSerialNumber"]?.ToString() ?? "";
            }
        }
        catch
        {
            seed = Environment.MachineName;
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(seed + Environment.MachineName));
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }

    /// <summary>Проверки процессов на известные читы/инжекторы.</summary>
    public static Dictionary<string, object?> RunChecks(LauncherConfig config)
    {
        var result = new Dictionary<string, object?>();

        if (config.Check.Processes)
        {
            var blocked = config.Check.BlockedProcesses.Count > 0
                ? config.Check.BlockedProcesses.ToArray()
                : DefaultBlockedProcesses;

            var found = new List<string>();

            try
            {
                foreach (var process in Process.GetProcesses())
                {
                    try
                    {
                        var name = process.ProcessName;
                        if (blocked.Any(b => name.Contains(b, StringComparison.OrdinalIgnoreCase)))
                        {
                            found.Add(name);
                        }
                    }
                    catch
                    {
                        // К чужим процессам доступа нет.
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }
            }
            catch
            {
                // Не критично.
            }

            result["suspiciousProcesses"] = found;
            result["processesClean"] = found.Count == 0;
        }

        if (config.Check.GameFiles)
        {
            // Сверку хешей файлов добавим отдельно (нужен список эталонов).
            result["gameFilesChecked"] = false;
        }

        return result;
    }

    /// <summary>Известные процессы читов/инжекторов (частичные совпадения).</summary>
    private static readonly string[] DefaultBlockedProcesses =
    [
        "cheatengine", "x64dbg", "x32dbg", "ollydbg", "ida", "ida64",
        "processhacker", "scylla", "injector", "extremeinjector",
        "wemod", "artmoney", "frida", "hyperdbg"
    ];
}

using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Ищет установленный DayZ в Steam: саму игру (DayZ_x64.exe), папку Workshop
/// (куда складывать моды) и клиент Steam. SteamCMD не нужен — игра уже
/// установлена через Steam.
/// </summary>
public static partial class SteamLocator
{
    public sealed record Locations(string SteamRoot, string DayZDirectory, string WorkshopDayZ, string? Error);

    private const string DayZAppId = "221100";

    /// <summary>Определяет пути Steam и DayZ.</summary>
    public static Locations? Locate(string? overrideSteamPath = null)
    {
        var steam = !string.IsNullOrWhiteSpace(overrideSteamPath) && Directory.Exists(overrideSteamPath)
            ? overrideSteamPath!
            : FindSteamRoot();

        if (steam is null || !Directory.Exists(steam))
        {
            return new Locations("", "", "", "Не найден клиент Steam. Установите Steam и DayZ.");
        }

        // Папка игры: steamapps\common\DayZ (в основной библиотеке).
        var dayz = Path.Combine(steam, "steamapps", "common", "DayZ");
        var workshop = Path.Combine(steam, "steamapps", "workshop", "content", DayZAppId);

        if (!Directory.Exists(dayz))
        {
            // Библиотека могла быть на другом диске — ищем в libraryfolders.vdf.
            var alt = FindInLibraries(steam, "common", "DayZ");
            if (alt is not null)
            {
                dayz = alt;
            }
        }

        var workshopAlt = Directory.Exists(workshop)
            ? workshop
            : FindInLibraries(steam, "workshop", "content", DayZAppId) ?? workshop;

        if (!Directory.Exists(dayz))
        {
            return new Locations(steam, dayz, workshopAlt,
                "DayZ не найден. Установите игру DayZ через Steam.");
        }

        return new Locations(steam, dayz, workshopAlt, null);
    }

    /// <summary>
    /// Путь к исполняемому файлу игры. Приоритет — <c>DayZ_BE.exe</c>: это
    /// лаунчер BattlEye, именно его запускают Steam и сторонние лаунчеры. Прямой
    /// запуск <c>DayZ_x64.exe</c> оставляет BattlEye неподключённым, и сервер
    /// выкидывает игрока с кодом 0x000400F0 «Game restart required».
    /// </summary>
    public static string? FindGameExe(string dayzDirectory)
    {
        foreach (var name in new[] { "DayZ_BE.exe", "DayZ_x64.exe", "DayZ.exe" })
        {
            var path = Path.Combine(dayzDirectory, name);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    /// Путь к steam.exe. Нужен, чтобы запускать игру через Steam: только так
    /// подключается BattlEye (прямой запуск DayZ_x64.exe даёт кик 0x000400F0).
    /// </summary>
    public static string? FindSteamExe(string steamRoot)
    {
        if (string.IsNullOrWhiteSpace(steamRoot))
        {
            return null;
        }

        var path = Path.Combine(steamRoot, "steam.exe");
        return File.Exists(path) ? path : null;
    }

    /// <summary>Корень Steam из реестра (HKLM/HKCU).</summary>
    private static string? FindSteamRoot()
    {
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var key = baseKey.OpenSubKey(@"SOFTWARE\Valve\Steam");
                    var path = key?.GetValue("InstallPath") as string;

                    if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
                    {
                        return path;
                    }
                }
                catch
                {
                    // Продолжаем поиск.
                }
            }
        }

        // Запасной путь по умолчанию.
        var fallback = @"C:\Program Files (x86)\Steam";
        return Directory.Exists(fallback) ? fallback : null;
    }

    /// <summary>
    /// Ищет папку в дополнительных библиотеках Steam (libraryfolders.vdf).
    /// parts — путь внутри библиотеки (например "common", "DayZ").
    /// </summary>
    private static string? FindInLibraries(string steamRoot, params string[] parts)
    {
        try
        {
            var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf))
            {
                return null;
            }

            var roots = new List<string> { steamRoot };

            foreach (Match match in LibraryPathRegex().Matches(File.ReadAllText(vdf)))
            {
                var path = match.Groups[1].Value.Replace(@"\\", @"\");
                if (Directory.Exists(path))
                {
                    roots.Add(path);
                }
            }

            foreach (var root in roots)
            {
                var candidate = Path.Combine(root, "steamapps", Path.Combine(parts));
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }
        catch
        {
            // Не критично.
        }

        return null;
    }

    // "path"  "D:\\SteamLibrary"
    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPathRegex();
}

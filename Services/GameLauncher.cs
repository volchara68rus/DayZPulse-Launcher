using System.Diagnostics;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Запуск DayZ. Ключевой момент — BattlEye: чтобы он подключился, игру нужно
/// запускать через <c>DayZ_BE.exe</c> (лаунчер BattlEye) или через Steam. Прямой
/// запуск <c>DayZ_x64.exe</c> оставляет защиту неподключённой, и сервер выкидывает
/// игрока с кодом 0x000400F0 «Game restart required». Поэтому приоритет —
/// <c>DayZ_BE.exe</c>, затем Steam как запасной путь.
/// </summary>
public static class GameLauncher
{
    /// <summary>AppId DayZ в Steam.</summary>
    private const string DayZAppId = "221100";

    public sealed record LaunchResult(
        bool Started,
        int ProcessId,
        string CommandLine,
        string? Error,
        bool Indirect);

    /// <summary>
    /// Формирует и запускает команду для выбранного сервера. Если задан
    /// <paramref name="steamExe"/> — запускаем через Steam (правильно для
    /// BattlEye), иначе напрямую exe игры (с предупреждением).
    /// <paramref name="modArgument"/> — готовая строка <c>-mod=</c> (может быть пустой).
    /// </summary>
    public static LaunchResult Launch(
        ServerEntry server,
        string gameExe,
        string? steamExe,
        string? modArgument,
        string playerName,
        string? extraArguments = null)
    {
        var args = GameArguments(server, modArgument, playerName, extraArguments);

        // Приоритет — прямой запуск DayZ_BE.exe: это лаунчер BattlEye, и защита
        // подключается корректно. Так делают и Steam, и сторонние лаунчеры.
        var isBeStub = gameExe.EndsWith("DayZ_BE.exe", StringComparison.OrdinalIgnoreCase) &&
                       File.Exists(gameExe);

        var viaSteam = !isBeStub && !string.IsNullOrWhiteSpace(steamExe) && File.Exists(steamExe);

        ProcessStartInfo psi;
        string commandLine;

        if (isBeStub)
        {
            // Рабочий каталог обязательно папка игры — иначе BE-лаунчер её не найдёт.
            psi = new ProcessStartInfo
            {
                FileName = gameExe,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(gameExe) ?? "",
                UseShellExecute = false
            };
            commandLine = $"{gameExe} {args}";
        }
        else if (viaSteam)
        {
            // Запасной путь: Steam сам поднимет DayZ_BE.exe и подключит BattlEye.
            psi = new ProcessStartInfo
            {
                FileName = steamExe!,
                Arguments = $"-applaunch {DayZAppId} {args}",
                UseShellExecute = false
            };
            commandLine = $"{steamExe} -applaunch {DayZAppId} {args}";
        }
        else
        {
            // Последний случай: напрямую exe (BattlEye может не подключиться).
            psi = new ProcessStartInfo
            {
                FileName = gameExe,
                Arguments = args,
                WorkingDirectory = Path.GetDirectoryName(gameExe) ?? "",
                UseShellExecute = false
            };
            commandLine = $"{gameExe} {args}";
        }

        try
        {
            var process = Process.Start(psi);

            // DayZ_BE.exe — это лаунчер: он запускает саму игру и сразу выходит,
            // поэтому его PID для слежения не годится. Через Steam возвращается
            // процесс Steam, тоже не игра. Следим по имени процесса игры в обоих
            // случаях; «прямой» PID годится только для обычного exe.
            var indirect = isBeStub || viaSteam;

            return process is null
                ? new LaunchResult(false, 0, commandLine, "Не удалось запустить игру.", indirect)
                : new LaunchResult(true, process.Id, commandLine, null, indirect);
        }
        catch (Exception ex)
        {
            return new LaunchResult(false, 0, commandLine, ex.Message, isBeStub || viaSteam);
        }
    }

    /// <summary>Аргументы запуска DayZ (-connect/-port/-mod/-name и т.д.).</summary>
    private static string GameArguments(
        ServerEntry server, string? modArgument, string playerName, string? extraArguments)
    {
        var args = new List<string>();

        if (!string.IsNullOrWhiteSpace(server.Connect))
        {
            args.Add($"-connect={server.Connect}");
        }

        if (server.Port > 0)
        {
            args.Add($"-port={server.Port}");
        }

        if (!string.IsNullOrWhiteSpace(server.Password))
        {
            args.Add($"-password={server.Password}");
        }

        if (!string.IsNullOrWhiteSpace(modArgument))
        {
            args.Add($"-mod={modArgument}");
        }

        if (!string.IsNullOrWhiteSpace(playerName))
        {
            args.Add($"-name={playerName}");
        }

        if (!string.IsNullOrWhiteSpace(server.ExtraArguments))
        {
            args.Add(server.ExtraArguments.Trim());
        }

        // Свои аргументы игрока (локальные настройки) — добавляются последними.
        if (!string.IsNullOrWhiteSpace(extraArguments))
        {
            args.Add(extraArguments.Trim());
        }

        return string.Join(" ", args);
    }

    /// <summary>
    /// Ищет запущенный процесс игры DayZ. Нужен, когда игра стартует через Steam:
    /// возвращённый процесс — это Steam, а не сама игра, поэтому следим по имени.
    /// </summary>
    public static Process? FindGameProcess()
    {
        foreach (var name in new[] { "DayZ_x64", "DayZ", "DayZ_BE" })
        {
            try
            {
                var processes = Process.GetProcessesByName(name);
                if (processes.Length > 0)
                {
                    // Лишние описатели закрываем, оставляем первый.
                    for (var i = 1; i < processes.Length; i++)
                    {
                        processes[i].Dispose();
                    }

                    return processes[0];
                }
            }
            catch
            {
                // Нет доступа к списку процессов — просто пропускаем.
            }
        }

        return null;
    }
}

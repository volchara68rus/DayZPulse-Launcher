using System.Diagnostics;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Запуск установленной через Steam игры DayZ напрямую: exe с параметрами
/// -connect/-port/-mod/-name. SteamCMD не нужен — игра уже стоит.
/// </summary>
public static class GameLauncher
{
    public sealed record LaunchResult(bool Started, int ProcessId, string CommandLine, string? Error);

    /// <summary>
    /// Формирует и запускает команду. <paramref name="modArgument"/> — готовая
    /// строка <c>-mod=</c> (может быть пустой).
    /// </summary>
    public static LaunchResult Launch(
        LauncherConfig config,
        string gameExe,
        string? modArgument,
        string playerName)
    {
        var server = config.Server;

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

        var commandLine = string.Join(" ", args);
        var psi = new ProcessStartInfo
        {
            FileName = gameExe,
            Arguments = commandLine,
            WorkingDirectory = Path.GetDirectoryName(gameExe) ?? "",
            UseShellExecute = false
        };

        try
        {
            var process = Process.Start(psi);
            return process is null
                ? new LaunchResult(false, 0, commandLine, "Не удалось запустить игру.")
                : new LaunchResult(true, process.Id, commandLine, null);
        }
        catch (Exception ex)
        {
            return new LaunchResult(false, 0, commandLine, ex.Message);
        }
    }
}

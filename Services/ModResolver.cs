using System.Diagnostics;
using DayZPulseLauncher.Models;

namespace DayZPulseLauncher.Services;

/// <summary>
/// Работа с модами: проверяет, какие моды уже скачаны в Steam, собирает строку
/// <c>-mod=</c> и открывает отсутствующие в Steam для подписки.
///
/// Скачивание делает сам Steam: лаунчер MVP не реализует UGC-загрузку, а лишь
/// проверяет кеш Workshop и подсказывает игроку подписаться. Это надёжнее и не
/// требует своих ключей Steam.
/// </summary>
public static class ModResolver
{
    /// <summary>Состояние одного мода.</summary>
    public sealed record ModState(ModInfo Mod, bool Installed, string Path);

    /// <summary>Проверяет моды в кеше Workshop.</summary>
    public static IReadOnlyList<ModState> Resolve(IEnumerable<ModInfo> mods, string workshopRoot)
    {
        var result = new List<ModState>();

        foreach (var mod in mods)
        {
            var path = Path.Combine(workshopRoot, mod.Id);
            var installed = Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any();
            result.Add(new ModState(mod, installed, path));
        }

        return result;
    }

    /// <summary>
    /// Собирает строку -mod= для клиента. В клиентском запуске DayZ моды
    /// указываются через workshop-id и разделяются точкой с запятой.
    /// </summary>
    public static string BuildModArgument(IEnumerable<ModState> states, bool onlyInstalled = true)
    {
        var ids = states
            .Where(s => !onlyInstalled || s.Installed)
            .Select(s => s.Mod.Id)
            .Where(id => !string.IsNullOrWhiteSpace(id));

        return string.Join(";", ids);
    }

    /// <summary>Открывает страницу Workshop-мода в Steam для подписки.</summary>
    public static void OpenInSteam(string modId)
    {
        if (string.IsNullOrWhiteSpace(modId))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = $"steam://url/CommunityFilePage/{modId}",
                UseShellExecute = true
            });
        }
        catch
        {
            // Steam не установлен/не отвечает — молча пропускаем.
        }
    }

    /// <summary>Список модов, которых не хватает (для подсказки игроку).</summary>
    public static IReadOnlyList<ModState> Missing(IEnumerable<ModState> states) =>
        states.Where(s => !s.Installed && !s.Mod.Optional).ToArray();
}

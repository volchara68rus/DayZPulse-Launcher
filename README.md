# DayZ Pulse Launcher

Клиентский лаунчер для игроков: запускает **уже установленную через Steam игру
DayZ** с нужными модами и параметрами сервера. SteamCMD не требуется.

> Панель **DayZ Pulse** — редактор файла `launcher.json`, который этот лаунчер
> читает с сайта админа. Админ раздаёт `DayZPulseLauncher.exe` + `launcher.json`
> через свой сайт.

## Что делает

- читает `launcher.json` (с сайта или локального файла) — адрес сервера, моды,
  оформление, проверки;
- проверяет, какие моды уже скачаны в Steam Workshop;
- собирает запуск: `DayZ_x64.exe -connect=<адрес> -port=<порт> -mod=<id;id> -name=<ник>`;
- недостающие моды открывает в Steam для подписки (кнопка «Подписаться…»);
- клиентские проверки до запуска: процессы (известные читы/инжекторы),
  сведения о системе (HWID, железо);
- отправляет телеметрию в панель (отдельным токеном лаунчера).

## Чего НЕ делает

- **Не скачивает моды сам.** Моды ставит Steam: лаунчер проверяет наличие и
  открывает страницы для подписки. Своя UGC-загрузка (SteamKit2 + CDN) — отдельный
  крупный этап.
- **Не живой античит.** Защита от инжекта во время игры — уровень драйвера
  (BattlEye). Лаунчер проверяет только то, что можно до/во время запуска.

## Сборка

```powershell
dotnet build -c Release
```

Готовый exe: `bin\Release\net10.0-windows\DayZPulseLauncher.exe`.

## Формат launcher.json

Файл формирует панель (раздел «Лаунчер» → «Скачать launcher.json»).

```json
{
  "version": 1,
  "title": "Cherno PVP",
  "description": "Выживание без правил",
  "news": "Вайп 1 декабря",
  "server": { "connect": "play.example.com", "port": 2302, "defaultName": "Survivor" },
  "mods": [ { "id": "1559212036", "name": "Community Framework" } ],
  "modsRequired": false,
  "links": { "website": "https://example.com", "community": "" },
  "ui": { "logo": "", "background": "", "accent": "#3fb950" },
  "check": {
    "enabled": false, "required": false,
    "gameFiles": true, "processes": true, "systemInfo": true,
    "blockedProcesses": []
  },
  "telemetry": {
    "enabled": true,
    "url": "https://panel.example.com/launcher/ingest",
    "token": "<токен лаунчера>",
    "serverId": "cherno-pvp"
  }
}
```

## Настройки игрока

Хранятся в `%APPDATA%\DayZPulseLauncher\settings.json` (ник, источник конфига,
согласия). Кеш последнего конфига — рядом, в `launcher.cache.json`.

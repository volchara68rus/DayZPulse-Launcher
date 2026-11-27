# DayZ Pulse Launcher

Клиентский лаунчер для игроков: запускает **уже установленную через Steam игру
DayZ** с нужными модами и параметрами сервера. SteamCMD не требуется.

> Панель **DayZ Pulse** — редактор конфига лаунчера. Лаунчер один на всю панель
> и показывает игроку **список серверов**; в панели есть кнопка «Собрать
> лаунчер», которая вшивает готовый конфиг прямо в exe.

## Что делает

- читает конфиг: из самого exe (вшитый), с сайта или локального файла;
- показывает список серверов карточками с обложками; у каждого — адрес, карта, клиентские моды;
- оформлен целиком вручную (без системной рамки и «родных» контролов WinForms):
  своя полоса заголовка, кнопки и тонкий скроллбар, тёмная тема;
- проверяет, какие моды уже скачаны в Steam Workshop;
- собирает запуск: `DayZ_x64.exe -connect=<адрес> -port=<порт> -mod=<id;id> -name=<ник>`;
- недостающие моды открывает в Steam для подписки (кнопка «Подписаться…»);
- клиентские проверки до запуска: процессы (известные читы/инжекторы),
  сведения о системе (HWID, железо);
- отправляет телеметрию в панель (отдельным токеном лаунчера, у каждого сервера свой).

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

## Связка с панелью

Скрипт `build-launcher.ps1` публикует self-contained exe (один файл) и кладёт его
эталон рядом с панелью — в подкаталог `launcher`:

```powershell
powershell -ExecutionPolicy Bypass -File build-launcher.ps1
powershell -ExecutionPolicy Bypass -File build-launcher.ps1 -PanelDir "C:\путь\к\DayZPulse"
```

Оттуда панель (вкладка «Лаунчер» → «Собрать лаунчер») берёт эталон и дописывает
в **копию** готовый конфиг. Админ скачивает из панели один exe — конфиг уже внутри,
игроку нечего вводить.

### Как вшивается конфиг

В конец exe дописывается маркер `<<<DZP_LAUNCHER_CONFIG_V1>>>` и JSON конфига.
Загрузчик Windows и .NET-рантайм данные после образа не читают, поэтому exe
продолжает запускаться, а лаунчер при старте ищет маркер в своём файле
(`ConfigLoader.TryReadEmbedded`) и берёт конфиг оттуда. Вшитый конфиг имеет
приоритет над сайтом и локальным файлом.

## Формат конфига

Файл формирует панель (раздел «Лаунчер»). Версия 2 — список серверов.

```json
{
  "version": 2,
  "title": "DayZ Pulse Network",
  "description": "Черноруссия · Ливония",
  "news": "### Вайп\n\n- новые локации",
  "links": { "website": "https://example.com", "community": "https://discord.gg/..." },
  "ui": { "logo": "", "background": "", "accent": "#3fb950", "defaultName": "Survivor" },
  "check": {
    "enabled": false, "required": false,
    "gameFiles": true, "processes": true, "systemInfo": true,
    "blockedProcesses": []
  },
  "servers": [
    {
      "id": "cherno",
      "name": "Черноруссия PVP",
      "map": "chernarusplus",
      "description": "Высокий лут",
      "cover": "https://example.com/cover-cherno.jpg",
      "color": "#3fb950",
      "connect": "play.example.com",
      "port": 2302,
      "password": "",
      "extraArguments": "",
      "mods": [ { "id": "1559212036", "name": "Community Framework", "optional": false } ],
      "modsRequired": true,
      "telemetry": {
        "enabled": true,
        "url": "https://panel.example.com/launcher/ingest",
        "token": "<токен лаунчера этого сервера>",
        "serverId": "cherno",
        "sendMods": true,
        "sendSystemInfo": true
      }
    }
  ]
}
```

## Настройки игрока

Хранятся в `%APPDATA%\DayZPulseLauncher\settings.json` (ник, источник конфига,
согласия, последний выбранный сервер). Кеш последнего конфига — рядом, в
`launcher.cache.json`, кеш логотипа и фона — там же.

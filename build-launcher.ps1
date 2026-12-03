# ------------------------------------------------------------
#  Сборка клиентского лаунчера DayZ Pulse.
#
#  Публикует self-contained exe (win-x64, один файл) и кладёт его
#  рядом с панелью — в подкаталог launcher. Оттуда панель берёт
#  эталон и по кнопке «Собрать лаунчер» дописывает в его копию
#  готовый launcher.json (игрок получает exe с вшитым конфигом).
#
#  Запуск:
#    powershell -ExecutionPolicy Bypass -File build-launcher.ps1
#    powershell -ExecutionPolicy Bypass -File build-launcher.ps1 -PanelDir "C:\путь\к\панели"
#
#  По умолчанию ищет панель рядом (..\DayZPulse) или по переменной
#  окружения DAYZPULSE_HOME.
# ------------------------------------------------------------
param(
    [string]$PanelDir = "",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
[Console]::OutputEncoding = [Text.Encoding]::UTF8

# На этой машине IPv6 без рабочего маршрута — .NET иначе падает при
# докачке runtime-пакетов с nuget.org.
if (-not $env:DOTNET_SYSTEM_NET_DISABLEIPV6) { $env:DOTNET_SYSTEM_NET_DISABLEIPV6 = "1" }

$root = $PSScriptRoot
$project = Join-Path $root "DayZPulseLauncher.csproj"
if (-not (Test-Path $project)) { throw "Не найден проект: $project" }

# Куда положить эталонный exe (рядом с панелью, подкаталог launcher).
# Приоритет: явный -PanelDir → каталог данных панели (DAYZPULSE_HOME) →
# соседний репозиторий панели. Соседний репозиторий — источник для
# установщика; каталог данных — то место, откуда читает уже работающая панель.
$repos  = if ([string]::IsNullOrWhiteSpace($PanelDir)) { $env:DAYZPULSE_HOME } else { "" }
$repoDir = if ([string]::IsNullOrWhiteSpace($PanelDir)) {
    $near = Join-Path (Split-Path $root -Parent) "DayZPulse"
    if (Test-Path $near) { $near } else { "" }
} else {
    $PanelDir
}

$targets = @()
if ($repoDir) { $targets += (Join-Path $repoDir "launcher") }
if ($repos -and $repos -ne $repoDir) { $targets += (Join-Path $repos "launcher") }

if ($targets.Count -eq 0) {
    throw "Не найдена папка панели. Укажите её: -PanelDir `"C:\путь\к\DayZPulse`""
}

$stage = Join-Path $env:TEMP ("dzp-launcher-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $stage -Force | Out-Null

Write-Host "==> Публикация лаунчера (self-contained, win-x64, один файл)" -ForegroundColor Cyan

$publishArgs = @(
    $project,
    "-c", $Configuration,
    "-r", "win-x64",
    "--self-contained", "true",
    "-p:PublishSingleFile=true",
    "-p:DebugType=None",
    "-p:DebugSymbols=false",
    "-o", $stage
)

& dotnet publish @publishArgs
if ($LASTEXITCODE -ne 0) { throw "Публикация завершилась с кодом $LASTEXITCODE" }

$exe = Join-Path $stage "DayZPulseLauncher.exe"
if (-not (Test-Path $exe)) { throw "Не найден собранный exe: $exe" }

# Эталон: панель ищет его в <панель>\launcher\<имя>.exe.
$built = $false
foreach ($dest in $targets) {
    New-Item -ItemType Directory -Path $dest -Force | Out-Null
    Copy-Item $exe (Join-Path $dest "DayZPulseLauncher.exe") -Force
    Write-Host "  -> $(Join-Path $dest 'DayZPulseLauncher.exe')" -ForegroundColor DarkGray
    $built = $true
}

Remove-Item $stage -Recurse -Force

if (-not $built) { throw "Эталонный exe никуда не скопирован." }

$first = Join-Path $targets[0] "DayZPulseLauncher.exe"
$mb = [Math]::Round((Get-Item $first).Length / 1MB, 1)
Write-Host ""
Write-Host "Готово: $first ($mb МБ)" -ForegroundColor Green

# Манифест для сайта: панель по кнопке «Скачать лаунчер» тянет exe
# из /download/DayZPulseLauncher.exe и сверяется с launcher-version.json.
$siteDir = Join-Path $root "site"
New-Item -ItemType Directory -Path $siteDir -Force | Out-Null
Copy-Item $first (Join-Path $siteDir "DayZPulseLauncher.exe") -Force

$version = ([xml](Get-Content $project)).Project.PropertyGroup.Version | Select-Object -First 1
if ([string]::IsNullOrWhiteSpace($version)) { $version = "0.0.0" }

$sha = (Get-FileHash $first -Algorithm SHA256).Hash.ToLower()
$meta = [ordered]@{
    name    = "DayZ Pulse Launcher"
    version = $version
    updated = (Get-Date -Format "yyyy-MM-dd")
    size    = (Get-Item $first).Length
    sha256  = $sha
}
[System.IO.File]::WriteAllText((Join-Path $siteDir "launcher-version.json"),
    ($meta | ConvertTo-Json), (New-Object System.Text.UTF8Encoding($false)))

Write-Host "Для сайта: $siteDir\DayZPulseLauncher.exe ($mb МБ) и launcher-version.json (v$version)" -ForegroundColor Cyan
Write-Host "Теперь в панели на вкладке «Лаунчер» доступна кнопка «Собрать лаунчер»." -ForegroundColor Cyan

# Unity MCP Server Script
# Работает с Unity 6000.6.6f1 в batchmode

param(
    [Parameter(Mandatory=$false)]$Path = "C:\Игра\Election simulator"
)

Write-Host "🚀 Unity MCP Server starting..." -ForegroundColor Cyan
Write-Host "💾 Path: $Path" -ForegroundColor Yellow

# Проверка наличия Unity
if (!(Test-Path (Join-Path "$Path" "Assets") -PathType Leaf)) {
    Write-Error "Unity проект не найден в пути: $Path"
    exit 1
}

$UNITY_PATH = Get-ChildItem (Join-Path "$Path" "..") | Where-Object { $_.FullName -match "(Unity|Editor)" } | Select-Object -First 1

if ($null -eq $UNITY_PATH) {
    Write-Error "Unity не обнаружен"
    exit 1
}

$UNITY_BIN = (Join-Path $UNITY_PATH.FullName "Unity.exe")

Write-Host ""
Write-Host "📦 Unity исполняемый файл: $($UNITY_BIN | Resolve-Path)" -ForegroundColor Green

# Команда для работы с Unity через MCP
function Invoke-UnityCommand {
    param(
        [Parameter(Mandatory=$true)]$Command,
        [Parameter(Mandatory=$false)]$Args = @(),
        [Parameter(Mandatory=$false)]$BatchMode = $true
    )

    $args = @(
        if ($BatchMode) {"-batchmode"},
        "--no-autoreload",
        "--quit"
    ) + $Args

    Write-Host "🔧 Вызываю: $UNITY_BIN $($Command | Resolve-Path)" -ForegroundColor Cyan

    $process = Start-Process -FilePath $UNITY_BIN -ArgumentList ($Command | Resolve-Path) + $args -WindowStyle Hidden -PassThru

    if ($process.ExitCode -eq 0) {
        Write-Host "✅ Команда выполнена успешно: $($Command | Resolve-Path)" -ForegroundColor Green
        return $true
    } else {
        Write-Error "❌ Команда завершилась с кодом: $($process.ExitCode)" -ForegroundColor Red
        return $false
    }
}

# Примеры доступных команд
Write-Host ""
Write-Host "📝 Доступные команды:" -ForegroundColor Yellow
Write-Host "  list-scenes      - Список сцен" -ForegroundColor White
Write-Host "  open-scene <path> - Открыть сцену в редакторе" -ForegroundColor White
Write-Host "  build-win        - Собрать для Windows" -ForegroundColor White
Write-Host "  import-packages   - Импортировать пакеты" -ForegroundColor White

# Ожидание завершения...
Read-Host "💡 Введите 'quit' для выхода (Ctrl+C), или выберите команду через stdin"

# Заглушка: выводим help и ждём ввода
while ($true) {
    $input = Read-Host -Prompt "unity-mcp:"
    if ($input -eq "quit") { break }
}

Write-Host ""
Write-Host "👋 Unity MCP Server остановлен" -ForegroundColor Cyan

# Ollama MCP Server for Unity (using local qwen3.5:4b)
# Работает через Ollama API http://localhost:11434

Write-Host "🔌 MCPPS + Ollama + Unity" -ForegroundColor Cyan

$OLLAMA_API = "http://localhost:11434/api/generate"
$MODEL = "qwen3.5:4b"

# Функция запроса к Ollama через MCP client
function Invoke-OllamaCompletion {
    param(
        [Parameter(Mandatory=$true)]$Prompt,
        [Parameter(Mandatory=$false)]$SystemPrompt = ""
    )

    $body = @{
        model = $MODEL
        prompt = if ($null -ne $SystemPrompt) {"$SystemPrompt"$Env:OLLMATEST} else {$Prompt}
        format = "json"
    } | ConvertTo-Json

    try {
        $response = Invoke-RestMethod `
            -Uri $OLLAMA_API `
            -ContentType "application/json" `
            -Method Post `
            -Body $body

        Write-Host "" 
        Write-Host "🤖 Ollama ответ:" -ForegroundColor Yellow
        Write-Host $response.response.Value -ForegroundColor Green
        return $true
    } catch {
        Write-Error "❌ Ошибка Ollama: $_" -ForegroundColor Red
        return $false
    }
}

# Примеры доступных команд для Unity
Write-Host ""
Write-Host "💡 Команды MCP:" -ForegroundColor Yellow
Write-Host "  get-scenes      - Список сцен в проекте" -ForegroundColor White
Write-Host "  build-win       - Сборка для Windows Release" -ForegroundColor White
import "C:\Игра\Election simulator\.cursor\scripts\unity-mcp.ps1"

# Запуск Unity через MCP (batchmode)
$scenes = @(Get-ChildItem "Assets\Scenes" -Filter "*.unity")
Write-Host ""
Write-Host "📁 Найденные сцены:" -ForegroundColor Green
foreach ($scene in $scenes) { Write-Host "  $($scene.Name)" -ForegroundColor White }

# Команда сборки для Windows
Write-Host ""
Write-Host "🏗️ Подготовка сборки для Windows..." -ForegroundColor Cyan
$buildCmd = "C:\Игра\Election simulator\Builds" + " Win64TieredPipelineRelease"

if (Test-Path $buildCmd) {
    Write-Host "✅ Сборка уже создана: $($buildCmd | Resolve-Path)" -ForegroundColor Green
} else {
    Write-Error "❌ Сборка не найдена. Запустите сборку через Unity CLI." -ForegroundColor Red
}

Write-Host ""
Write-Host "👋 Ollama MCP Server готов! (qwen3.5:4b)" -ForegroundColor Cyan
Read-Host "💡 Введите команду для отправки запроса к Ollama или 'quit'"

while ($true) {
    $input = Read-Host -Prompt "ollama-mcp:"
    if ($input -eq "quit") { break }
}

Write-Host ""
Write-Host "👋 Ollama MCP Server остановлен" -ForegroundColor Cyan

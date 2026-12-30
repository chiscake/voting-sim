<#
.SYNOPSIS
  Перематывает (fast-forward) локальные ветки до базовой ветки (по умолчанию main).
.DESCRIPTION
  Ветки, на которых ты не стоишь, двигаются одной командой
  `git fetch --atomic . main:feat/...` без переключения: либо все, либо ни одна.
  Текущая ветка (если она подходит под префикс) двигается через `git merge --ff-only`.
  Если ветку нельзя перемотать (в ней есть свои коммиты), git откажет и ничего не изменит.
.EXAMPLE
  .\tools\ff-branches.ps1
.EXAMPLE
  .\tools\ff-branches.ps1 -Base main -Prefix feat/audio/
#>
param(
  [string]$Base = 'main',
  [string]$Prefix = 'feat/'
)
$ErrorActionPreference = 'Stop'
Set-Location (git rev-parse --show-toplevel)

$current  = git branch --show-current
$branches = @(git for-each-ref --format='%(refname:short)' "refs/heads/$Prefix") |
  Where-Object { $_ -and $_ -ne $Base }
$others   = @($branches | Where-Object { $_ -ne $current })

if ($others.Count -gt 0) {
  $specs = $others | ForEach-Object { "refs/heads/${Base}:refs/heads/$_" }
  git fetch --atomic . @specs
  if ($LASTEXITCODE -ne 0) { throw "Не удалось перемотать ветки до $Base (ничего не изменено)." }
}

if ($branches -contains $current) {
  git merge --ff-only $Base
  if ($LASTEXITCODE -ne 0) { throw "Текущая ветка $current не перематывается до $Base." }
}

foreach ($b in $branches) {
  $counts = (git rev-list --left-right --count "$Base...$b") -split '\s+'
  $behind, $ahead = [int]$counts[0], [int]$counts[1]
  $state = if ($behind -eq 0 -and $ahead -eq 0) { "= $Base" }
           elseif ($behind -eq 0) { "впереди на $ahead" }
           elseif ($ahead -eq 0)  { "отстаёт на $behind" }
           else { "разошлась: +$ahead / -$behind" }
  Write-Host ("{0,-28} {1}  {2}" -f $b, (git rev-parse --short $b), $state)
}

[CmdletBinding()]
param([string] $ProjectRoot = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')

$examples = @(Get-ChildItem -LiteralPath (Join-Path $ProjectRoot 'examples') -Filter 'dungeon-*.example.json' -File | Sort-Object Name)
if (-not $examples.Count) { throw '没有找到内置副本功能包。' }
$packages = [ordered]@{}
$tasks = @(foreach ($example in $examples) {
    $pack = Read-BjxMarketJson $example.FullName
    $task = ConvertTo-BjxMarketTask $pack
    if ($packages.Contains($task.name)) { throw "内置副本功能包 ID 重复：$($pack.id)" }
    $packages[$task.name] = [ordered]@{ author = $pack.author; version = $pack.version }
    $task
})
$catalog = [ordered]@{ task = $tasks; packages = $packages }
$path = Join-Path $ProjectRoot 'scripts/dungeon-catalog.json'
$catalog | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $path -Encoding utf8
Write-Output "已编译 $($tasks.Count) 个内置副本。"

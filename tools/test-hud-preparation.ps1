param([string]$LootRecord)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $project ('debug/hud-replay/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir -Force | Out-Null
$exe = Join-Path $dir 'replay.exe'
$sources = @(Get-ChildItem -LiteralPath $PSScriptRoot -Filter 'bjx-*.cs' -File | ForEach-Object FullName)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /codepage:65001 /platform:x64 /main:PreparationTests "/out:$exe" /r:System.Drawing.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll @sources (Join-Path $PSScriptRoot 'test-hud-preparation.cs')
if ($LASTEXITCODE) { throw '画面回放编译失败' }
$inputs = @((Join-Path $project 'tests/fixtures/hud-preparation'))
if ($LootRecord) { $inputs += (Resolve-Path -LiteralPath $LootRecord).Path }
& $exe @inputs
if ($LASTEXITCODE) { throw '画面回放失败' }

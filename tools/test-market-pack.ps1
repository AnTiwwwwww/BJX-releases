[CmdletBinding()]
param([Parameter(Mandatory, Position=0)][string] $Path)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')
$file = Get-Item -LiteralPath $Path
if ($file -isnot [IO.FileInfo] -or $file.Length -gt 256KB) { throw '请选择最多 256 KB 的功能包 JSON 文件。' }
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$json = $utf8.GetString([IO.File]::ReadAllBytes($file.FullName)).TrimStart([char]0xfeff)
# Match the strict JSON accepted by the settings panel before using its production compiler.
$document = [Text.Json.JsonDocument]::Parse($json)
try {
    $pack = ConvertFrom-Json $json -AsHashtable -Depth 40
    $task = ConvertTo-BjxMarketTask $pack
    [pscustomobject]@{ Id = $pack.id; Entry = $task.entry; Nodes = $task.pipeline_override.Count; SourceNodes = $pack.pipeline.Count }
} finally {
    $document.Dispose()
}

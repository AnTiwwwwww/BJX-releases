[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $Id,
    [Parameter(Mandatory)][string] $OutputFile,
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')
$pack = Get-BjxMarketPackSource (Split-Path $PSScriptRoot -Parent) $Id
$utf8 = [Text.UTF8Encoding]::new($false)
$bytes = $utf8.GetBytes((ConvertTo-Json $pack -Depth 40))
if ($bytes.Length -gt 256KB) {
    $bytes = $utf8.GetBytes((ConvertTo-Json $pack -Compress -Depth 40))
    if ($bytes.Length -gt 256KB) { throw '导出的定义超出功能市场 256 KB 的导入上限。' }
}
$path = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputFile)
$tmp = Join-Path ([IO.Path]::GetDirectoryName($path)) ([guid]::NewGuid().ToString('N') + '.tmp')
try {
    [IO.File]::WriteAllBytes($tmp, $bytes)
    [IO.File]::Move($tmp, $path, $Force.IsPresent)
} finally { [IO.File]::Delete($tmp) }
Get-Item -LiteralPath $path

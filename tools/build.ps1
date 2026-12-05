# 构建自有 C# 辅助程序。默认只写 build/tools，不替换正在运行的程序。
[CmdletBinding()]
param([string] $OutputDirectory = '', [switch] $TenSoloPilot)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitOperatingSystem) {
    throw 'BJX 辅助程序需要 Windows x64 和 PowerShell 7。'
}
$projectRoot = Split-Path $PSScriptRoot -Parent
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $projectRoot 'build/tools' }
$outputPath = [IO.Path]::GetFullPath($OutputDirectory)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw '.NET Framework 4.x C# 编译器不存在；请先安装或启用 .NET Framework 4.8。'
}
New-Item -ItemType Directory -Path $outputPath -Force | Out-Null
foreach ($name in @('bjx-run', 'bjx-royale-clock')) {
    $source = Join-Path $PSScriptRoot ($name + '.cs')
    $targetName = if ($TenSoloPilot -and $name -eq 'bjx-royale-clock') { 'bjx-royale-clock-ten-solo-pilot' } else { $name }
    $target = Join-Path $outputPath ($targetName + '.exe')
    $compilerArgs = @('/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001', ('/out:' + $target), $source, (Join-Path $PSScriptRoot 'bjx-powershell.cs'))
    if ($name -eq 'bjx-run') {
        $compilerArgs += @('/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll',
            (Join-Path $PSScriptRoot 'bjx-dungeon-loot-window.cs'))
    }
    if ($name -eq 'bjx-royale-clock') {
        if ($TenSoloPilot) { $compilerArgs += '/define:BJX_TEN_SOLO_PILOT' }
        $compilerArgs += '/reference:System.Web.Extensions.dll'
        $compilerArgs += '/reference:System.Drawing.dll'
        $compilerArgs += '/resource:' + (Join-Path $projectRoot 'resource/image/dungeon-mounted-hud.png') + ',BJX.MountedHud.png'
        foreach ($module in @('bjx-accounts.cs', 'bjx-game-process.cs', 'bjx-login-flow.cs', 'bjx-login-maa.cs', 'bjx-hud-preparation.cs', 'bjx-session-actions.cs', 'bjx-server-check.cs', 'bjx-signin-flow.cs', 'bjx-signin-vision.cs', 'bjx-signin-maa.cs', 'bjx-tea.cs', 'bjx-royale-shift.cs', 'bjx-ten-solo.cs', 'bjx-ten-solo-raid.cs', 'bjx-dungeon-card.cs', 'bjx-periodic.cs', 'bjx-dungeon-encounter.cs', 'bjx-dungeon-position.cs', 'bjx-dungeon-sushi.cs', 'bjx-dungeon-session.cs', 'bjx-dungeon-loot.cs', 'bjx-dungeon-delivery.cs', 'bjx-ten-solo-roster.cs', 'bjx-ten-solo-boss.cs', 'bjx-ten-solo-shortcuts.cs', 'bjx-ten-solo-maa.cs')) {
            $compilerArgs += Join-Path $PSScriptRoot $module
        }
    }
    & $compiler @compilerArgs
    $compilerExit = $LASTEXITCODE
    if ($compilerExit -ne 0) { throw "$name 编译失败（退出码 $compilerExit）；若目标正在运行，请先关闭 BJX 或换用输出目录。" }
    Write-Output ([pscustomobject]@{ Program = $name; Path = $target; SHA256 = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash })
}

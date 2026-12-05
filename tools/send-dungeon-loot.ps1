[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^(?:[0-9a-fA-F]{32}|[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})$')][string] $RunId,
    [Parameter(Mandatory)][ValidateSet('completed','stopped')][string] $Outcome,
    [switch] $NoDesktopTip
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'bjx-notifications.ps1')
. (Join-Path $PSScriptRoot 'bjx-log.ps1')
$project = Split-Path $PSScriptRoot -Parent
$directory = Join-Path $project 'debug/dungeon-loot'
$raw = [IO.File]::ReadAllText((Join-Path $directory "$RunId.json")) | ConvertFrom-Json -AsHashtable -Depth 24
if ($raw.schema_version -ne 1 -or $raw.run_id -ne $RunId) { throw '掉落记录与本轮脚本不匹配。' }

$time = [DateTimeOffset]::Now
$label = if ($Outcome -eq 'completed') { '脚本结束' } else { '脚本中止' }
$who = if ($raw.character) { $raw.character } else { '角色未核实' }
$raids = @($raw.bosses | ForEach-Object { $_.dungeon } | Where-Object { $_ } | Select-Object -Unique)
$where = if ($raids.Count -gt 1) { '十人单刷' } elseif ($raw.dungeon) { $raw.dungeon } else { '副本' }
$title = "$who · $where 掉落汇总"
$lines = [Collections.Generic.List[string]]::new()
$lines.Add("$label · $($time.ToString('yyyy-MM-dd HH:mm:ss'))")
$totals = [ordered]@{}
foreach ($boss in $raw.bosses) {
    $lines.Add('')
    $bossLabel = if ($raids.Count -gt 1) { "$($boss.dungeon) · $($boss.boss)" } else { [string]$boss.boss }
    $lines.Add($bossLabel)
    foreach ($item in $boss.items) {
        $count = if ($null -ne $item.quantity) { "$($item.quantity)$($item.unit)" } else { '数量未核实' }
        $state = if ($item.claimed -isnot [bool]) { '拾取状态未核实' } elseif ($item.claimed) { '已拾取' } else { '待拾取' }
        $lines.Add("  $($item.name) × $count（$state）")
        if ($item.claimed -eq $true -and $null -ne $item.quantity) {
            $key = [string]$item.name + [char]31 + [string]$item.unit
            if (-not $totals.Contains($key)) { $totals[$key] = @{ name = $item.name; unit = $item.unit; count = 0L } }
            $totals[$key].count += [long]$item.quantity
        }
    }
    if ($boss.status -ne 'verified') {
        $reason = if ($boss.reason) { [string]$boss.reason } else { '个人掉落列表未完整识别' }
        $lines.Add("  未完整核实：$reason")
    } elseif (-not $boss.items) { $lines.Add('  未识别到物品条目') }
}
if (-not $raw.bosses) {
    $lines.Add('本轮没有新确认击败的首领，没有计入掉落。')
    if ($raw.empty_reason -and $raw.empty_reason -match '额度') { $lines.Add([string]$raw.empty_reason) }
}
if ($totals.Count) {
    $lines.Add('')
    $lines.Add('已拾取合计')
    foreach ($item in $totals.Values) { $lines.Add("  $($item.name) × $($item.count)$($item.unit)") }
}
$body = $lines -join [Environment]::NewLine
$summary = [ordered]@{ run_id = $RunId; finished_at = $time.ToString('o'); outcome = $Outcome; title = $title; body = $body }
$target = Join-Path $directory "$RunId.summary.json"
$temporary = Join-Path $directory ([guid]::NewGuid().ToString('N') + '.tmp')
try {
    [IO.File]::WriteAllText($temporary, ($summary | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    try { [IO.File]::Move($temporary, $target) }
    catch [IO.IOException] { if ([IO.File]::Exists($target)) { return }; throw }
} finally { [IO.File]::Delete($temporary) }
Write-BjxLog "副本掉落汇总已保存 $RunId $Outcome"
$rules = (Get-BjxNotificationRules $project).dungeon_loot
if ($rules.email) {
    $result = Send-BjxMail $project "BJX $title" $body
    Write-BjxLog "掉落汇总邮件 $result $RunId"
}
if ($rules.wecom) {
    $parts = @(Split-BjxLootMessage $title $body)
    for ($i=0; $i -lt $parts.Count; $i++) {
        $result = Send-BjxWecom $project $parts[$i]
        Write-BjxLog "掉落汇总企业微信 $result $RunId 第 $($i+1)/$($parts.Count) 条"
        if ($result -ne 'notify errcode=0') { throw "第 $($i+1) 条掉落明细未送达。$RunId" }
    }
}
if (-not $rules.email -and -not $rules.wecom -and -not $NoDesktopTip -and [Environment]::UserInteractive) {
    $icon = $null
    try {
        Add-Type -AssemblyName System.Windows.Forms
        $icon = [Windows.Forms.NotifyIcon]::new()
        $icon.Icon = [Drawing.SystemIcons]::Information
        $icon.Text = 'BJX 副本掉落'
        $icon.Visible = $true
        $parts = @(foreach ($item in $totals.Values) { "$($item.name) × $($item.count)$($item.unit)" })
        $preview = if ($parts.Count) { '已拾取：' + ($parts -join '、') } elseif (-not $raw.bosses) { '本轮没有新确认击败的首领。' } else { '本轮没有核实到已领取的数量。' }
        if ($preview.Length -gt 150) { $preview = $preview.Substring(0, 150) + '…' }
        $icon.ShowBalloonTip(6000, $title, "$preview`n明细见 BJX 主窗口 → 掉落汇总。", [Windows.Forms.ToolTipIcon]::Info)
        Start-Sleep -Seconds 6
    } catch { Write-BjxLog "本机掉落通知无法显示，汇总已保存 $RunId" }
    finally { if ($null -ne $icon) { $icon.Dispose() } }
}

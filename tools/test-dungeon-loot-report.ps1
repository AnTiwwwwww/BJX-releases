$ErrorActionPreference = 'Stop'
$case = Join-Path ([IO.Path]::GetTempPath()) ('bjx-loot-report-' + [guid]::NewGuid().ToString('N'))
$scripts = Join-Path $case 'tools'
$directory = Join-Path $case 'debug/dungeon-loot'
$null = New-Item -Type Directory -Path $scripts, $directory
try {
    foreach ($name in 'send-dungeon-loot.ps1','bjx-log.ps1','bjx-notifications.ps1') {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $scripts
    }
    . (Join-Path $scripts 'bjx-notifications.ps1')
    $run = [guid]::NewGuid().ToString('N')
    $gold = @{ name='金钱'; unit='金'; quantity=10; claimed=$true }
    $raw = @{
        run_id=$run; schema_version=1; character='测试角色'; dungeon='测试秘境'; bosses=@(
            @{ boss='首领甲'; status='verified'; items=@($gold) }
            @{ boss='首领乙'; status='partial'; reason='物品名称未核实'; items=@($gold,
                @{name='测试陨铁';unit='';quantity=1;claimed=$false},
                @{name='测试宝箱';unit='';quantity=$null;claimed=$null}) }
        )
    }
    Write-BjxLocalJson (Join-Path $directory "$run.json") $raw
    $sender = Join-Path $scripts 'send-dungeon-loot.ps1'
    & $sender -RunId $run -Outcome completed -NoDesktopTip
    & $sender -RunId $run -Outcome stopped -NoDesktopTip
    $records = @(Get-BjxRecentLoot $case)
    if ($records.Count -ne 1 -or $records[0].body -notmatch '金钱 × 20金' -or
        $records[0].body -notmatch '测试陨铁 × 1（待拾取）' -or $records[0].body -notmatch '数量未核实' -or
        $records[0].body -notmatch '物品名称未核实' -or $records[0].body -match '脚本中止') {
        throw '汇总的合计、领取状态、识别缺失或任务幂等性不正确。'
    }
    $rules = (Get-BjxNotificationRules $case).dungeon_loot
    $mixed = (('六名首领明细' + [Environment]::NewLine) * 120) + ('箱🧰' * 700) + "`n通关宝箱最后一行"
    $parts = @(Split-BjxLootMessage '实机掉落' $mixed)
    if ($parts.Count -lt 2 -or @($parts | Where-Object { [Text.Encoding]::UTF8.GetByteCount($_) -gt 2048 }).Count -or
        (($parts | ForEach-Object { $_.Substring("实机掉落`n".Length) }) -join '') -cne $mixed) {
        throw '分条推送须保留全部明细和完整字符，每条不超过企业微信字节上限。'
    }
    $audit = [IO.File]::ReadAllText((Join-Path $case 'debug/bjx.log'))
    if ($rules.wecom -or $rules.email -or $audit -match '邮件|企业微信') { throw '新安装的掉落推送应默认关闭。' }
    $emptyRun = [guid]::NewGuid().ToString('N')
    $raw.run_id = $emptyRun
    $raw.bosses = @()
    Write-BjxLocalJson (Join-Path $directory "$emptyRun.json") $raw
    & $sender -RunId $emptyRun -Outcome completed -NoDesktopTip
    $empty = [IO.File]::ReadAllText((Join-Path $directory "$emptyRun.summary.json"))
    if ($empty -notmatch '没有新确认击败' -or $empty -match '已拾取合计') { throw '无击杀的任务混入了已有掉落。' }
    'PASS: 本轮文件、按首领与已拾取数量汇总、未领与未知、重复结束、本机掉落历史及默认发送渠道。'
} finally {
    if ((Split-Path $case -Parent) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and (Split-Path $case -Leaf) -like 'bjx-loot-report-*') {
        Remove-Item -LiteralPath $case -Recurse -Force
    }
}

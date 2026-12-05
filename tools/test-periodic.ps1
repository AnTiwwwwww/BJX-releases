param([Parameter(Mandatory)][string] $Agent)
$ErrorActionPreference = 'Stop'
$asm = [Reflection.Assembly]::LoadFile((Resolve-Path -LiteralPath $Agent).Path)
$flags = [Reflection.BindingFlags]'NonPublic, Instance, Static'
$receipt = $asm.GetType('BjxPeriodicReceipt', $true)
$tasks = $asm.GetType('BjxPeriodicTasks', $true)
$period = $receipt.GetMethod('PeriodAt', $flags)
$confirm = $receipt.GetMethod('Confirm', $flags)
$requireDaily = $tasks.GetMethod('RequireDailyComplete', $flags)
$directory = Join-Path ([IO.Path]::GetTempPath()) ('bjx-period-test-' + [guid]::NewGuid().ToString('n'))
[IO.Directory]::CreateDirectory($directory) | Out-Null

function New-Receipt([string]$Kind, [string]$Role, [DateTimeOffset]$When, [string]$Server = '测试服') {
    $receipt.GetConstructors($flags)[0].Invoke(@($directory.PSObject.BaseObject, $Kind, $Server, $Role, $When, [long]42, [IntPtr]1))
}
function Assert-Equal($Actual, $Expected) {
    if ($Actual -cne $Expected) { throw "实际 <$Actual>，期望 <$Expected>" }
}
function Assert-Deferred($Roster, $When, $ExpectedMessage) {
    try { $requireDaily.Invoke($null,@($directory.PSObject.BaseObject,$Roster,$When)) }
    catch {
        Assert-Equal ($_.Exception.GetBaseException().Message) $ExpectedMessage
        return
    }
    throw '缺少日常回执时，周常必须明确报出暂缓'
}
try {
    $nativeStages = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot '../scripts/weekly-points/order.json') -Raw -Encoding utf8 |
        ConvertFrom-Json | Where-Object native)
    $tenSolo = $asm.GetType('BjxTenSoloTask', $true)
    foreach ($listName in 'VerifiedRaids','PilotRaids') {
        $nativeTitles = foreach ($raid in $tenSolo.GetField($listName,$flags).GetValue($null)) {
            $raidName = $raid.GetType().GetField('Name',$flags).GetValue($raid)
            $targets = $raid.GetType().GetField('Targets',$flags).GetValue($raid)
            $bosses = foreach ($target in $targets) { $target.GetType().GetField('Name',$flags).GetValue($target) }
            "$raidName · $($bosses -join ' → ')"
        }
        Assert-Equal ($nativeStages.title -join '、') ($nativeTitles -join '、')
    }
    $friday = [DateTimeOffset]'2026-11-27T07:00:00+08:00'
    $monday = [DateTimeOffset]'2026-11-30T07:00:00+08:00'
    foreach ($kind in 'daily','coin','cave','chivalry') {
        $beforeFriday = if ($kind -eq 'daily') { '2026-11-26' } else { '2026-11-23' }
        $afterFriday = if ($kind -eq 'coin') { '2026-11-23' } else { '2026-11-27' }
        Assert-Equal ($period.Invoke($null,@($friday.AddSeconds(-1),$kind))) $beforeFriday
        Assert-Equal ($period.Invoke($null,@($friday,$kind))) $afterFriday
        Assert-Equal ($period.Invoke($null,@($monday.ToUniversalTime(),$kind))) '2026-11-30'
        $last = New-Receipt $kind 测试角色 $monday.AddSeconds(-1)
        Assert-Equal ($confirm.Invoke($last,@($monday))) $false
    }
    $roster = [Collections.Generic.List[object]]::new()
    foreach ($i in 1..5) {
        $actor = [Collections.Generic.Dictionary[string,object]]::new()
        $actor.Add('role',"角色$i")
        $actor.Add('server','测试服')
        $roster.Add($actor)
    }
    foreach ($i in 1..5) {
        Assert-Deferred $roster $friday "今日签到与茶饼尚未全部完成，本轮暂缓周常：角色$i"
        $run = New-Receipt daily "角色$i" $friday
        Assert-Equal ($confirm.Invoke($run,@($friday))) $true
        Assert-Equal ($confirm.Invoke($run,@($friday))) $true
    }
    $requireDaily.Invoke($null,@($directory.PSObject.BaseObject,$roster,$friday))
    Assert-Deferred $roster $friday.AddDays(1) '今日签到与茶饼尚未全部完成，本轮暂缓周常：角色1'
    $run = New-Receipt chivalry 角色5 $friday
    Assert-Equal ($confirm.Invoke($run,@($friday))) $true
    $done = $receipt.GetProperty('Done',$flags)
    Assert-Equal ($done.GetValue((New-Receipt chivalry 角色5 $friday.AddDays(1)))) $true
    Assert-Equal ($done.GetValue((New-Receipt coin 角色5 $friday))) $false
    Assert-Equal ($done.GetValue((New-Receipt chivalry 角色5 $friday 其他服))) $false
    Assert-Equal ($done.GetValue((New-Receipt chivalry 角色5 $monday))) $false
    Assert-Equal ($tasks.GetMethod('Confirm',$flags).Invoke($null,@([long]55,[IntPtr]1,'daily',$null))) $false
    '通过：北京时间 07:00 换期、跨期保留、五人日常准入、暂缓报错、同日重试、双目标与同名跨服隔离。'
} finally {
    # This directory is created exclusively by this test. Only remove its files.
    $target = (Resolve-Path -LiteralPath $directory).Path
    if ([IO.Path]::GetDirectoryName($target) -eq [IO.Path]::GetTempPath().TrimEnd('\') -and
        [IO.Path]::GetFileName($target) -match '^bjx-period-test-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $target -Recurse -Force
    }
}

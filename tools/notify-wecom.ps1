# Existing result nodes call this entry for completion, skip and stop.
param(
    [Parameter(Position = 0)]
    [string] $Task = '任务',
    [Parameter(Position = 1)]
    [ValidateSet('ok', 'skip', 'stop')]
    [string] $Result = 'ok'
)

. (Join-Path $PSScriptRoot 'bjx-log.ps1')
. (Join-Path $PSScriptRoot 'bjx-notifications.ps1')
$project = Split-Path $PSScriptRoot -Parent
$label = @{ ok = '完成'; skip = '跳过'; stop = '停止' }[$Result]
$name = ($Task -replace '[\r\n]', ' ').Trim()
if (-not $name) { $name = '任务' }
$name = $name.Substring(0, [Math]::Min(64, $name.Length))
$subject = "BJX $name $label"
$message = "$subject $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
$rules = (Get-BjxNotificationRules $project).task_result
Write-BjxLog "任务结果 $name $Result"
if ($rules.wecom) {
    $status = Send-BjxWecom $project $message
    Write-BjxLog "任务结果企业微信 $status"
    Write-Output $status
}
if ($rules.email) {
    $status = Send-BjxMail $project $subject $message
    Write-BjxLog "任务结果邮件 $status"
    Write-Output $status
}
exit 0

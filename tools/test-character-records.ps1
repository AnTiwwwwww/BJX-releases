# Verify per-character data, conflicting writes and local persistence through the real HTTP helper.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$sandbox = Join-Path $tempRoot ('BJX 角色记录测试 [' + [guid]::NewGuid().ToString('N') + ']')
$caseTools = Join-Path $sandbox 'tools'
$sessionFile = Join-Path $sandbox 'config/character-records-session.local.txt'
$dataFile = Join-Path $sandbox 'config/character-records.json'
New-Item -ItemType Directory -Path $caseTools -Force | Out-Null
$helpers = [Collections.Generic.List[Diagnostics.Process]]::new()

function Assert-Record([bool] $condition, [string] $message) {
    if (-not $condition) { throw "FAIL: $message" }
}

function Start-Helper {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = (Get-Command pwsh).Source
    $start.WorkingDirectory = $tempRoot
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($entry in @('-NoLogo', '-NoProfile', '-NonInteractive', '-File', (Join-Path $caseTools 'character-records.ps1'), '-NoBrowser')) {
        $start.ArgumentList.Add($entry)
    }
    $process = [Diagnostics.Process]::Start($start)
    $helpers.Add($process)
    for ($attempt = 0; $attempt -lt 50 -and -not [IO.File]::Exists($sessionFile); $attempt++) {
        if ($process.HasExited) { throw $process.StandardError.ReadToEnd() }
        Start-Sleep -Milliseconds 100
    }
    return $process
}

function Save-Records($payload, $sourceOrigin = $url.TrimEnd('/')) {
    $request = @{
        Uri = $url + 'api/records'
        Method = 'Put'
        Headers = @{ Origin = $sourceOrigin; 'X-BJX-Records' = '1' }
        ContentType = 'application/json; charset=utf-8'
        Body = [Text.Encoding]::UTF8.GetBytes(($payload | ConvertTo-Json -Depth 12 -Compress))
        SkipHttpErrorCheck = $true
        TimeoutSec = 4
    }
    return Invoke-WebRequest @request
}

function Invoke-Panel([string] $route, [string] $method = 'Get', $value = $null, [string] $sourceOrigin = $url.TrimEnd('/')) {
    $request = @{
        Uri = $url + $route; Method = $method; SkipHttpErrorCheck = $true; TimeoutSec = 8
        Headers = @{ Origin = $sourceOrigin; 'X-BJX-Records' = '1' }
    }
    if ($null -ne $value) {
        $request.ContentType = 'application/json; charset=utf-8'
        $request.Body = [Text.Encoding]::UTF8.GetBytes(($value | ConvertTo-Json -Depth 18 -Compress))
    }
    return Invoke-WebRequest @request
}

try {
    foreach ($helperFile in @('bjx-notifications.ps1', 'bjx-feature-market.ps1')) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $helperFile) -Destination $caseTools
    }
    $helperSource = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'character-records.ps1') -Raw
    $calendarUrl = 'https://www.jx3api.com/active/calendar?num=0'
    Assert-Record ($helperSource.Contains($calendarUrl)) 'the test copy replaces the public calendar to simulate an outage'
    $helperSource.Replace($calendarUrl, 'http://127.0.0.1:0/') |
        Set-Content -LiteralPath (Join-Path $caseTools 'character-records.ps1') -Encoding utf8
    Copy-Item -LiteralPath (Join-Path $project 'records') -Destination $sandbox -Recurse
    Copy-Item -LiteralPath (Join-Path $project 'interface.json') -Destination $sandbox
    $helper = Start-Helper
    $url = [IO.File]::ReadAllText($sessionFile)
    $initial = Invoke-RestMethod -Uri ($url + 'api/records') -TimeoutSec 4
    Assert-Record ($initial.revision -eq 0 -and $initial.characters.Count -eq 0) 'a new install starts empty'
    Assert-Record (-not (Test-Path -LiteralPath $dataFile)) 'viewing the empty page does not create records'
    $unauthorized = Invoke-WebRequest -Uri ($url + 'api/raid-rotation') -SkipHttpErrorCheck -TimeoutSec 4
    Assert-Record ($unauthorized.StatusCode -eq 403) 'only the records page requests the public calendar'

    $duplicate = & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $caseTools 'character-records.ps1') -NoBrowser
    Assert-Record ($LASTEXITCODE -eq 0 -and $duplicate -eq $url) 'a second launcher reuses the same project listener'
    $readyFile = Join-Path $sandbox 'desktop ready.json'
    $desktopUrl = & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $caseTools 'character-records.ps1') -NoBrowser -DesktopReadyFile $readyFile
    Assert-Record ($LASTEXITCODE -eq 0 -and $desktopUrl -eq $url) 'desktop launch reuses the same listener'
    $ready = [IO.File]::ReadAllText($readyFile) | ConvertFrom-Json
    $session = Invoke-RestMethod -Uri ($url + 'api/session') -TimeoutSec 4
    Assert-Record ($ready.url -ceq $url -and $ready.instance -ceq $session.instance) 'desktop launch reports the matching local service identity'
    $bridge = Invoke-Panel 'bridge.mjs'
    Assert-Record ($bridge.StatusCode -eq 200 -and $bridge.Content.Contains('panelFetch')) 'browser fallback also serves the shared bridge module'
    $roleA = @{
        id = [guid]::NewGuid().ToString()
        name = '测试甲'
        server = '测试区服'
        tasks = @{
            daily = @(@{ id = [guid]::NewGuid().ToString(); name = '签到'; done = @('2026-11-23'); retired = $null })
            weekly = @(@{ id = [guid]::NewGuid().ToString(); name = '周常宝箱'; done = @('2026-11-23'); retired = $null })
        }
        tokens = @(@{ id = [guid]::NewGuid().ToString(); name = '飞沙令'; owned = 0; remaining = @{ '2026-11-23' = 18 } })
    }
    $roleB = @{
        id = [guid]::NewGuid().ToString()
        name = '测试乙'
        server = ''
        tasks = @{ daily = @(); weekly = @() }
        tokens = @(@{ id = [guid]::NewGuid().ToString(); name = '飞沙令'; owned = $null; remaining = @{} })
    }
    $state = @{ schema_version = 1; revision = 0; characters = @($roleA, $roleB) }
    Assert-Record ((Save-Records $state 'https://example.invalid').StatusCode -eq 403) 'a foreign origin cannot save'
    Assert-Record ((Save-Records $state).StatusCode -eq 200) 'a same-origin edit is accepted'
    Assert-Record ((Save-Records $state).StatusCode -eq 409) 'a stale page cannot overwrite a more recent file'
    $state.revision = 1
    $roleB.tokens[0].owned = -1
    Assert-Record ((Save-Records $state).StatusCode -eq 400) 'invalid balances are rejected'
    $roleB.tokens[0].owned = $null
    $private = Invoke-WebRequest -Uri ($url + 'config/character-records.json') -SkipHttpErrorCheck -TimeoutSec 4
    Assert-Record ($private.StatusCode -eq 404) 'the configuration directory is outside static file routes'

    $day = [datetime]::UtcNow.AddHours(1).Date
    $monday = $day.AddDays(-((([int] $day.DayOfWeek) + 6) % 7))
    $mondayKey = $monday.ToString('yyyy-MM-dd')
    $tuesdayKey = $monday.AddDays(1).ToString('yyyy-MM-dd')
    $fridayKey = $monday.AddDays(4).ToString('yyyy-MM-dd')
    $oldWeek = $monday.AddDays(-7).ToString('yyyy-MM-dd')
    $state.raid_weeks = @{ $oldWeek = @('旧周副本一', '旧周副本二') }
    Assert-Record ((Save-Records $state).StatusCode -eq 200) 'the earlier rotation can be saved by itself'
    $offline = Invoke-WebRequest -Uri ($url + 'api/raid-rotation') -Headers @{ 'X-BJX-Records' = '1' } -SkipHttpErrorCheck -TimeoutSec 8
    Assert-Record ($offline.StatusCode -eq 503) 'a calendar outage does not promote old names to the current week'
    $retained = Invoke-RestMethod -Uri ($url + 'api/records') -TimeoutSec 4
    Assert-Record ($retained.raid_weeks.$oldWeek[0] -ceq '旧周副本一' -and
        $null -eq $retained.raid_weeks.$mondayKey) 'the outage preserves history without saving a guessed rotation'

    $state.revision = 2
    $state.raid_weeks[$mondayKey] = @('冰火岛·荒血路', '阆风悬城')
    $roleA.raid_done = @{ $tuesdayKey = @('冰火岛·荒血路') }
    Assert-Record ((Save-Records $state).StatusCode -eq 400) 'raid completion requires a Monday or Friday period'
    $roleA.raid_done = @{ $mondayKey = @('未知副本') }
    Assert-Record ((Save-Records $state).StatusCode -eq 400) 'raid completion must match the names saved for that week'
    $roleA.raid_done = @{ $mondayKey = @('冰火岛·荒血路'); $fridayKey = @('阆风悬城'); $oldWeek = @('旧周副本一') }
    $roleB.raid_done = @{ $mondayKey = @('阆风悬城') }
    Assert-Record ((Save-Records $state).StatusCode -eq 200) 'weekly names and both periods save with each role'

    $helper.Kill()
    $helper.WaitForExit()
    [IO.File]::Delete($sessionFile)
    $helper = Start-Helper
    $url = [IO.File]::ReadAllText($sessionFile)
    $stored = Invoke-RestMethod -Uri ($url + 'api/records') -TimeoutSec 4
    Assert-Record ($stored.revision -eq 3 -and $stored.characters.Count -eq 2) 'records survive a restart'
    Assert-Record ($stored.characters[0].tasks.daily[0].done[0] -eq '2026-11-23' -and
        $stored.characters[0].tasks.weekly[0].done[0] -eq '2026-11-23') 'daily and weekly history is retained'
    Assert-Record ($stored.characters[0].tokens[0].owned -eq 0 -and
        $stored.characters[0].tokens[0].remaining.'2026-11-23' -eq 18 -and
        $null -eq $stored.characters[1].tokens[0].owned) 'zero, blank and an independent weekly allowance persist'
    Assert-Record ($stored.characters[0].raid_done.$mondayKey[0] -ceq '冰火岛·荒血路' -and
        $stored.characters[0].raid_done.$fridayKey[0] -ceq '阆风悬城' -and
        $stored.characters[1].raid_done.$mondayKey[0] -ceq '阆风悬城' -and
        $stored.raid_weeks.$oldWeek[0] -ceq '旧周副本一' -and
        $stored.characters[0].raid_done.$oldWeek[0] -ceq '旧周副本一') 'raid names and per-role history survive restart'
    $savedRotation = Invoke-RestMethod -Uri ($url + 'api/raid-rotation') -Headers @{ 'X-BJX-Records' = '1' } -TimeoutSec 4
    Assert-Record ($savedRotation.week -ceq $mondayKey -and ($savedRotation.names -join ',') -ceq '冰火岛·荒血路,阆风悬城') 'the saved week is available without the public calendar'

    $notify = (Invoke-Panel 'api/notifications').Content | ConvertFrom-Json
    Assert-Record (-not $notify.email.configured -and $notify.rules.royale_balance.email -and
        $notify.rules.task_result.wecom) 'no configuration and existing channel defaults are reported'
    $smtpSentinel = 'BJX_SYNTHETIC_SMTP_CREDENTIAL'
    $smtp = @{
        section = 'email'; host = '127.0.0.1'; port = 1; user = 'sender@example.test'
        to = 'receiver@example.test'; from = ''; password = $smtpSentinel
    }
    Assert-Record ((Invoke-Panel 'api/notifications' 'Put' $smtp 'https://example.invalid').StatusCode -eq 403) 'foreign pages cannot edit channels'
    $savedMail = Invoke-Panel 'api/notifications' 'Put' $smtp
    Assert-Record ($savedMail.StatusCode -eq 200 -and $savedMail.Content -notlike "*$smtpSentinel*" -and
        ($savedMail.Content | ConvertFrom-Json).email.has_password) 'email settings save without exposing the credential'
    $smtp.password = ''
    $smtp.to = 'second@example.test'
    Assert-Record ((Invoke-Panel 'api/notifications' 'Put' $smtp).StatusCode -eq 200) 'empty secret input preserves the saved authorization code'
    $mailPath = Join-Path $sandbox 'config/royale-mail.local.json'
    Assert-Record ((Get-Content -LiteralPath $mailPath -Raw | ConvertFrom-Json).password -ceq $smtpSentinel) 'the runtime reads the same SMTP settings'
    Assert-Record ((Invoke-Panel 'api/notifications/test' 'Post' @{ channel = 'email' }).StatusCode -eq 502) 'failed SMTP delivery is reported honestly'
    $rules = @{ task_result = @{ email = $true; wecom = $false }; royale_balance = @{ email = $false; wecom = $true } }
    Assert-Record ((Invoke-Panel 'api/notifications' 'Put' @{ section = 'rules'; rules = $rules }).StatusCode -eq 200) 'each event can choose its channels'

    $emptyMarket = (Invoke-Panel 'api/market').Content | ConvertFrom-Json
    Assert-Record ($emptyMarket.profiles.Count -eq 0 -and $emptyMarket.catalog.Count -gt 0) 'the market works before the first client profile is created'
    $profileId = 'test-profile'
    @{
        lastActiveInstanceId = $profileId
        instances = @(
            @{ id = $profileId; name = '测试配置'; controllerName = '无界电脑端'; tasks = @(
                @{ id = 'existing'; taskName = '签到'; enabled = $true; optionValues = @{ '示例选项' = 3 } }) },
            @{ id = 'other-profile'; name = '独立配置'; controllerName = '无界电脑端'; tasks = @() }
        )
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $sandbox 'config/mxu-BJX.json') -Encoding utf8
    $pack = Get-Content -LiteralPath (Join-Path $project 'examples/market-feature.example.json') -Raw | ConvertFrom-Json -AsHashtable
    $pack.pipeline.Start.action = 'Command'
    Assert-Record ((Invoke-Panel 'api/market/import' 'Post' $pack).StatusCode -eq 400) 'a bundle cannot issue native commands'
    $pack.pipeline.Start.action = 'DoNothing'
    $pack.pipeline.Start.next = @('ForeignNode')
    Assert-Record ((Invoke-Panel 'api/market/import' 'Post' $pack).StatusCode -eq 400) 'a bundle cannot jump into another task'
    $null = $pack.pipeline.Start.Remove('next')
    $installed = Invoke-Panel 'api/market/import' 'Post' $pack
    $packId = 'BJXMarket.' + $pack.id
    Assert-Record ($installed.StatusCode -eq 200 -and $packId -cin ($installed.Content | ConvertFrom-Json).catalog.id) 'the imported pack is immediately discoverable'
    $choice = @{ profile = $profileId; task = $packId; enabled = $true }
    $selected = Invoke-Panel 'api/market/selection' 'Put' $choice
    Assert-Record ($selected.StatusCode -eq 200 -and $packId -cin ($selected.Content | ConvertFrom-Json).profiles[0].selected) 'market selection changes the real MXU task configuration'
    $choice.enabled = $false
    Assert-Record ((Invoke-Panel 'api/market/selection' 'Put' $choice).StatusCode -eq 200) 'the imported pack can be disabled'
    $queues = Get-Content -LiteralPath (Join-Path $sandbox 'config/mxu-BJX.json') -Raw | ConvertFrom-Json
    Assert-Record ($queues.instances[0].tasks[0].optionValues.'示例选项' -eq 3 -and
        $queues.instances[0].tasks[1].enabled -eq $false -and $queues.instances[1].tasks.Count -eq 0) 'changes preserve other task options and profiles'

    Write-Output 'PASS: local records, raid history, private notification settings, plugin validation and MXU selection.'
} finally {
    foreach ($process in $helpers) {
        if (-not $process.HasExited) { $process.Kill(); $process.WaitForExit() }
        $process.Dispose()
    }
    $resolved = [IO.Path]::GetFullPath($sandbox)
    if (-not $resolved.StartsWith($tempRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolved -Leaf) -notlike 'BJX 角色记录测试 *') { throw '临时测试目录边界检查失败。' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}

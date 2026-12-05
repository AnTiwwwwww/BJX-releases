#Requires -Version 7.0
[CmdletBinding()]
param(
    [switch] $NoBrowser,
    [ValidateSet('records', 'settings')]
    [string] $Page = 'records',
    [string] $DesktopReadyFile = ''
)

$ErrorActionPreference = 'Stop'
if ($DesktopReadyFile -and -not $NoBrowser) { throw 'DesktopReadyFile requires NoBrowser.' }
$projectDir = Split-Path $PSScriptRoot -Parent
$assetDir = Join-Path $projectDir 'records'
$configDir = Join-Path $projectDir 'config'
$dataFile = Join-Path $configDir 'character-records.json'
$sessionFile = Join-Path $configDir 'character-records-session.local.txt'
$raidCalendarUrl = 'https://www.jx3api.com/active/calendar?num=0'
$pagePath = if ($Page -eq 'settings') { 'settings.html' } else { '' }
. (Join-Path $PSScriptRoot 'bjx-notifications.ps1')
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')
$utf8 = [Text.UTF8Encoding]::new($false, $true)
$sha256 = [Security.Cryptography.SHA256]::Create()
try {
    $digest = $sha256.ComputeHash($utf8.GetBytes([IO.Path]::GetFullPath($dataFile).ToUpperInvariant()))
    $instanceId = [BitConverter]::ToString($digest).Replace('-', '').ToLowerInvariant()
} finally { $sha256.Dispose() }

$assets = @{
    '/' = @('index.html', 'text/html')
    '/style.css' = @('style.css', 'text/css')
    '/app.mjs' = @('app.mjs', 'text/javascript')
    '/model.mjs' = @('model.mjs', 'text/javascript')
    '/settings.html' = @('settings.html', 'text/html')
    '/settings.css' = @('settings.css', 'text/css')
    '/settings.mjs' = @('settings.mjs', 'text/javascript')
    '/bridge.mjs' = @('bridge.mjs', 'text/javascript')
    '/market-example.json' = @('../examples/market-feature.example.json', 'application/json')
}

function Test-Text($value, [bool] $optional) {
    return $value -is [string] -and $value.Length -le 64 -and $value -notmatch '[\p{Cc}]' -and
        ($optional -or -not [string]::IsNullOrWhiteSpace($value))
}

function Test-CountValue($value, [long] $maximum) {
    return ($value -is [int] -or $value -is [long]) -and $value -ge 0 -and $value -le $maximum
}

function Test-DateKey($value) {
    if ($value -isnot [string]) { return $false }
    $date = [datetime]::MinValue
    return [datetime]::TryParseExact($value, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture,
        [Globalization.DateTimeStyles]::None, [ref]$date)
}

function Test-Row($row, [Collections.Generic.HashSet[string]] $ids) {
    return $row -is [Collections.IDictionary] -and $row.id -is [string] -and
        $row.id -cmatch '^[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}$' -and
        (Test-Text $row.name $false) -and $ids.Add($row.id)
}

function Get-WeekStart([datetime] $day) {
    return $day.AddDays(-((([int] $day.DayOfWeek) + 6) % 7))
}

function Get-DateKey([datetime] $day) {
    return $day.ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
}

function Read-DateKey([string] $key) {
    return [datetime]::ParseExact($key, 'yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)
}

function Test-RaidNames($names) {
    if ($names -isnot [array]) { return $false }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in $names) {
        if (-not (Test-Text $name $false) -or $name -cne $name.Trim() -or -not $seen.Add($name)) { return $false }
    }
    return $true
}

function Test-RaidWeeks($weeks) {
    if ($weeks -isnot [Collections.IDictionary]) { return $false }
    foreach ($week in $weeks.Keys) {
        if (-not (Test-DateKey $week) -or (Read-DateKey $week).DayOfWeek -ne 'Monday' -or
            -not (Test-RaidNames $weeks[$week]) -or $weeks[$week].Count -ne 2) { return $false }
    }
    return $true
}

function Test-RaidHistory($history, $weeks) {
    if ($history -isnot [Collections.IDictionary]) { return $false }
    foreach ($period in $history.Keys) {
        if (-not (Test-DateKey $period) -or -not (Test-RaidNames $history[$period])) { return $false }
        $day = Read-DateKey $period
        $week = Get-DateKey (Get-WeekStart $day)
        if ($day.DayOfWeek -notin @('Monday', 'Friday') -or $null -eq $weeks -or -not $weeks.Contains($week)) {
            return $false
        }
        foreach ($name in $history[$period]) {
            if ($weeks[$week] -cnotcontains $name) { return $false }
        }
    }
    return $true
}

function Test-Storage($state) {
    if ($state -isnot [Collections.IDictionary] -or $state.schema_version -cne 1 -or
        -not (Test-CountValue $state.revision 9007199254740990) -or $state.characters -isnot [array] -or
        ($state.Contains('raid_weeks') -and -not (Test-RaidWeeks $state.raid_weeks))) {
        return $false
    }
    $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($role in $state.characters) {
        if (-not (Test-Row $role $ids) -or -not (Test-Text $role.server $true) -or
            $role.tasks -isnot [Collections.IDictionary] -or $role.tokens -isnot [array] -or
            ($role.Contains('raid_done') -and -not (Test-RaidHistory $role.raid_done $state.raid_weeks))) { return $false }
        foreach ($period in @('daily', 'weekly')) {
            if ($role.tasks[$period] -isnot [array]) { return $false }
            foreach ($task in $role.tasks[$period]) {
                if (-not (Test-Row $task $ids) -or $task.done -isnot [array] -or
                    ($null -ne $task.retired -and -not (Test-DateKey $task.retired))) { return $false }
                foreach ($date in $task.done) { if (-not (Test-DateKey $date)) { return $false } }
            }
        }
        foreach ($currency in $role.tokens) {
            if (-not (Test-Row $currency $ids) -or $currency.remaining -isnot [Collections.IDictionary] -or
                ($null -ne $currency.owned -and -not (Test-CountValue $currency.owned 9007199254740991))) { return $false }
            foreach ($week in $currency.remaining.Keys) {
                if (-not (Test-DateKey $week) -or -not (Test-CountValue $currency.remaining[$week] 9007199254740991)) {
                    return $false
                }
            }
        }
    }
    return $true
}

function Read-Records {
    if (-not [IO.File]::Exists($dataFile)) {
        return @{ schema_version = 1; revision = 0; characters = @() }
    }
    try {
        $state = [IO.File]::ReadAllText($dataFile, $utf8) | ConvertFrom-Json -AsHashtable -Depth 18
        if (Test-Storage $state) { return $state }
    } catch {
        # The caller reports a local read error and leaves the original file intact.
    }
    throw [IO.InvalidDataException]::new('无法读取本机角色记录。原文件仍可备份和检查。')
}

function Write-Records($state) {
    $temporary = Join-Path $configDir ('character-records-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::WriteAllText($temporary, ($state | ConvertTo-Json -Depth 18), $utf8)
        [IO.File]::Move($temporary, $dataFile, $true)
    } finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

function Send-Body($response, [int] $status, [string] $media, [byte[]] $bytes) {
    $response.StatusCode = $status
    $response.ContentType = $media + '; charset=utf-8'
    $response.Headers['Cache-Control'] = 'no-store'
    $response.Headers['X-Content-Type-Options'] = 'nosniff'
    $response.Headers['Referrer-Policy'] = 'no-referrer'
    $response.Headers['Content-Security-Policy'] = "default-src 'none'; script-src 'self'; style-src 'self'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'"
    $response.ContentLength64 = $bytes.Length
    $response.OutputStream.Write($bytes, 0, $bytes.Length)
}

function Send-Json($response, [int] $status, $value) {
    Send-Body $response $status 'application/json' ($utf8.GetBytes(($value | ConvertTo-Json -Depth 18 -Compress)))
}

function Send-RaidRotation($request, $response) {
    if ($request.Headers['X-BJX-Records'] -cne '1') {
        Send-Json $response 403 @{ error = '请从角色记录页面查询副本。' }
        return
    }
    # Beijing is UTC+8. Subtract the seven hours before the game's daily reset.
    $day = [datetime]::UtcNow.AddHours(1).Date
    $monday = Get-WeekStart $day
    $week = Get-DateKey $monday
    $saved = Read-Records
    if ($saved.raid_weeks -and $saved.raid_weeks.Contains($week)) {
        Send-Json $response 200 @{ week = $week; names = $saved.raid_weeks[$week] }
        return
    }
    try {
        $calendar = Invoke-RestMethod -Uri $raidCalendarUrl -TimeoutSec 5 -MaximumRedirection 0
        $detail = $calendar.detail ?? $calendar.data
        if (($calendar.status ?? $calendar.code) -ne 200 -or -not (Test-DateKey $detail.date)) {
            throw [IO.InvalidDataException]::new()
        }
        $calendarDay = Read-DateKey $detail.date
        if ($calendarDay -lt $monday -or $calendarDay -gt $day -or -not (Test-RaidNames $detail.weekly.raid)) {
            throw [IO.InvalidDataException]::new()
        }
        $names = @($detail.weekly.raid | Where-Object { $_ -cne '洛阳之战' })
        if ($names.Count -ne 2) { throw [IO.InvalidDataException]::new() }
    } catch {
        Send-Json $response 503 @{ error = '暂时无法核对本周武林通鉴名单。' }
        return
    }
    Send-Json $response 200 @{ week = $week; names = $names }
}

function Update-Records($request, $response, [string] $origin) {
    if ($request.Headers['Origin'] -cne $origin -or $request.Headers['X-BJX-Records'] -cne '1' -or
        $request.ContentType -notmatch '^application/json(?:;|$)') {
        Send-Json $response 403 @{ error = '请从角色记录页面保存。' }
        return
    }
    if ($request.ContentLength64 -lt 1 -or $request.ContentLength64 -gt 8MB) {
        Send-Json $response 413 @{ error = '记录内容大小超出范围。' }
        return
    }
    $reader = [IO.StreamReader]::new($request.InputStream, $utf8)
    try {
        $updated = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable -Depth 18
        if (-not (Test-Storage $updated)) { throw [IO.InvalidDataException]::new() }
    } catch {
        Send-Json $response 400 @{ error = '记录格式不正确。' }
        return
    } finally {
        $reader.Dispose()
    }
    $saved = Read-Records
    if ($saved.revision -ne $updated.revision) {
        Send-Json $response 409 $saved
        return
    }
    $updated.revision = $saved.revision + 1
    Write-Records $updated
    Send-Json $response 200 $updated
}

function Invoke-SettingsRequest($request, $response, [string] $origin, [string] $route) {
    if ($request.Headers['X-BJX-Records'] -cne '1' -or
        ($request.HttpMethod -cne 'GET' -and $request.Headers['Origin'] -cne $origin)) {
        Send-Json $response 403 @{ error = '请从 BJX 本机设置页操作。' }
        return
    }
    if ($request.HttpMethod -ceq 'GET') {
        switch -CaseSensitive ($route) {
            '/api/notifications' { Send-Json $response 200 (Get-BjxNotificationPanel $projectDir); return }
            '/api/market' { Send-Json $response 200 (Get-BjxMarketPanel $projectDir); return }
        }
    }
    if ($request.ContentType -notmatch '^application/json(?:;|$)' -or
        $request.ContentLength64 -lt 1 -or $request.ContentLength64 -gt 256KB) {
        Send-Json $response 400 @{ error = '设置或功能包需要使用小于 256 KB 的 JSON。' }
        return
    }
    $reader = [IO.StreamReader]::new($request.InputStream, $utf8)
    try {
        $inputData = $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable -Depth 30
        if ($inputData -isnot [Collections.IDictionary]) { throw [IO.InvalidDataException]::new() }
    } catch {
        Send-Json $response 400 @{ error = 'JSON 格式不正确。' }
        return
    } finally { $reader.Dispose() }
    try {
        switch -CaseSensitive ($request.HttpMethod + ' ' + $route) {
            'PUT /api/notifications' {
                Save-BjxNotificationPanel $projectDir $inputData
                Send-Json $response 200 (Get-BjxNotificationPanel $projectDir)
            }
            'POST /api/notifications/test' {
                if ($inputData.channel -ceq 'email') {
                    $sent = (Send-BjxMail $projectDir 'BJX 测试通知' '这是一条 BJX 测试邮件。') -ceq 'mail sent'
                } elseif ($inputData.channel -ceq 'wecom') {
                    $sent = (Send-BjxWecom $projectDir '这是一条 BJX 企业微信测试通知。') -ceq 'notify errcode=0'
                } else { throw [ArgumentException]::new('请选择邮箱或企业微信。') }
                if ($sent) { Send-Json $response 200 @{ sent = $true } }
                else { Send-Json $response 502 @{ error = '发送未确认，请检查已保存的渠道配置。' } }
            }
            'POST /api/market/import' {
                Install-BjxMarketPack $projectDir $inputData
                Send-Json $response 200 (Get-BjxMarketPanel $projectDir)
            }
            'PUT /api/market/selection' {
                Set-BjxMarketSelection $projectDir $inputData
                Send-Json $response 200 (Get-BjxMarketPanel $projectDir)
            }
            default { Send-Json $response 404 @{ error = '设置入口不存在。' } }
        }
    } catch [ArgumentException] {
        Send-Json $response 400 @{ error = $_.Exception.Message }
    } catch [InvalidOperationException] {
        Send-Json $response 409 @{ error = $_.Exception.Message }
    }
}

function Start-LocalListener {
    for ($attempt = 0; $attempt -lt 5; $attempt++) {
        $probe = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
        try {
            $probe.Start()
            $port = ([Net.IPEndPoint]$probe.LocalEndpoint).Port
        } finally { $probe.Stop() }
        $local = [Net.HttpListener]::new()
        $local.Prefixes.Add("http://127.0.0.1:$port/")
        try {
            $local.Start()
            return $local
        } catch [Net.HttpListenerException] {
            $local.Close()
            if ($attempt -eq 4) { throw }
        }
    }
}

function Publish-ServiceAddress([string] $url) {
    if ($DesktopReadyFile) {
        $ready = @{ url = $url; instance = $instanceId } | ConvertTo-Json -Compress
        [IO.File]::WriteAllText($DesktopReadyFile, $ready, $utf8)
    }
    if (-not $NoBrowser) { Start-Process ($url + $pagePath) }
    Write-Output $url
}

function Open-ExistingPage {
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        if ([IO.File]::Exists($sessionFile)) {
            try {
                $url = [IO.File]::ReadAllText($sessionFile, $utf8)
                if ($url -cmatch '^http://127\.0\.0\.1:[0-9]{1,5}/$') {
                    $info = Invoke-RestMethod -Uri ($url + 'api/session') -TimeoutSec 1
                    if ($info.instance -ceq $instanceId) {
                        Publish-ServiceAddress $url
                        return
                    }
                }
            } catch { }
        }
        Start-Sleep -Milliseconds 100
    }
    throw '角色记录正在启动，请稍后重新打开。'
}

New-Item -ItemType Directory -Path $configDir -Force | Out-Null
$lease = [Threading.Mutex]::new($false, ('Local\BJX.CharacterRecords.' + $instanceId))
$ownsLease = $false
$listener = $null
try {
    try { $ownsLease = $lease.WaitOne(0) } catch [Threading.AbandonedMutexException] { $ownsLease = $true }
    if (-not $ownsLease) {
        Open-ExistingPage
        return
    }
    $listener = Start-LocalListener
    $url = @($listener.Prefixes)[0]
    $origin = $url.TrimEnd('/')
    [IO.File]::WriteAllText($sessionFile, $url, $utf8)
    Publish-ServiceAddress $url

    while ($listener.IsListening) {
        $next = $listener.GetContextAsync()
        # An open page renews the idle time. Closing all tabs lets the helper exit.
        if (-not $next.Wait([TimeSpan]::FromMinutes(10))) { break }
        $context = $next.GetAwaiter().GetResult()
        $request = $context.Request
        $response = $context.Response
        try {
            $route = $request.Url.AbsolutePath
            if ($request.HttpMethod -ceq 'GET' -and $assets.ContainsKey($route)) {
                $asset = $assets[$route]
                Send-Body $response 200 $asset[1] ([IO.File]::ReadAllBytes((Join-Path $assetDir $asset[0])))
            } elseif ($request.HttpMethod -ceq 'GET' -and $route -ceq '/favicon.ico') {
                $response.StatusCode = 204
            } elseif ($request.HttpMethod -ceq 'GET' -and $route -ceq '/api/session') {
                Send-Json $response 200 @{ instance = $instanceId }
            } elseif ($request.HttpMethod -ceq 'GET' -and $route -ceq '/api/records') {
                Send-Json $response 200 (Read-Records)
            } elseif ($request.HttpMethod -ceq 'GET' -and $route -ceq '/api/raid-rotation') {
                Send-RaidRotation $request $response
            } elseif ($request.HttpMethod -ceq 'PUT' -and $route -ceq '/api/records') {
                Update-Records $request $response $origin
            } elseif ($route -in @('/api/notifications','/api/notifications/test','/api/market','/api/market/import','/api/market/selection')) {
                Invoke-SettingsRequest $request $response $origin $route
            } else {
                Send-Json $response 404 @{ error = '页面不存在。' }
            }
        } catch [IO.InvalidDataException] {
            Send-Json $response 500 @{ error = $_.Exception.Message }
        } catch {
            try { Send-Json $response 500 @{ error = '本机记录读取或保存失败。' } } catch { }
        } finally { $response.Close() }
    }
} finally {
    if ($null -ne $listener) { $listener.Close() }
    if ($ownsLease) {
        if ([IO.File]::Exists($sessionFile)) { [IO.File]::Delete($sessionFile) }
        $lease.ReleaseMutex()
    }
    $lease.Dispose()
}

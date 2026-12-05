function Read-BjxNotificationConfig([string] $project, [string] $file) {
    $path = Join-Path $project ('config/' + $file)
    if (-not [IO.File]::Exists($path)) { return @{} }
    try {
        $value = [IO.File]::ReadAllText($path) | ConvertFrom-Json -AsHashtable -Depth 12
        if ($value -is [Collections.IDictionary]) { return $value }
    } catch { }
    return @{}
}

function Write-BjxLocalJson([string] $path, $value) {
    $directory = Split-Path $path -Parent
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $temporary = Join-Path $directory ('.bjx-' + [guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::WriteAllText($temporary, ($value | ConvertTo-Json -Depth 48), [Text.UTF8Encoding]::new($false))
        [IO.File]::Move($temporary, $path, $true)
    } finally {
        if ([IO.File]::Exists($temporary)) { [IO.File]::Delete($temporary) }
    }
}

function Get-BjxNotificationRules([string] $project) {
    $settings = Read-BjxNotificationConfig $project 'bjx-notifications.local.json'
    $routes = [ordered]@{
        task_result = [ordered]@{ wecom = $true; email = $false }
        royale_balance = [ordered]@{ wecom = $false; email = $true }
        dungeon_loot = [ordered]@{ wecom = $false; email = $false }
    }
    foreach ($kind in $routes.Keys) {
        if ($settings[$kind] -isnot [Collections.IDictionary]) { continue }
        foreach ($channel in @('wecom', 'email')) {
            $flag = $settings[$kind][$channel]
            if ($flag -is [bool]) { $routes[$kind][$channel] = $flag }
        }
    }
    return $routes
}

function Test-BjxMailConfig($config) {
    return [bool]($config.host -and $config.user -and $config.password -and $config.to)
}

function Send-BjxMail([string] $project, [string] $subject, [string] $body, [switch] $Html) {
    $config = Read-BjxNotificationConfig $project 'royale-mail.local.json'
    if (-not $config.Count) { return 'mail skipped: no config' }
    if (-not (Test-BjxMailConfig $config)) { return 'mail skipped: no auth' }
    $mail = $smtp = $null
    try {
        $port = [int]($config.port ?? 587)
        $from = $config.from
        if (-not $from) { $from = $config.user }
        $mail = [Net.Mail.MailMessage]::new()
        $mail.From = [Net.Mail.MailAddress]::new($from)
        $mail.To.Add([string]$config.to)
        $mail.SubjectEncoding = [Text.Encoding]::UTF8
        $mail.BodyEncoding = [Text.Encoding]::UTF8
        $mail.Subject = $subject
        $mail.Body = $body
        $mail.IsBodyHtml = [bool]$Html

        $smtp = [Net.Mail.SmtpClient]::new($config.host, $port)
        $smtp.EnableSsl = $true
        $smtp.Timeout = 5000
        $smtp.UseDefaultCredentials = $false
        $smtp.Credentials = [Net.NetworkCredential]::new($config.user, $config.password)
        $smtp.Send($mail)
        return 'mail sent'
    } catch {
        return 'mail failed'
    } finally {
        if ($null -ne $mail) { $mail.Dispose() }
        if ($null -ne $smtp) { $smtp.Dispose() }
    }
}

function Send-BjxWecom([string] $project, [string] $text) {
    $config = Read-BjxNotificationConfig $project 'wecom-webhook.local.json'
    if (-not $config.url) { return 'notify skipped: no config' }
    $body = @{ msgtype = 'text'; text = @{ content = $text } } | ConvertTo-Json -Depth 4 -Compress
    try {
        $response = Invoke-RestMethod -Uri $config.url -Method Post -TimeoutSec 5 -MaximumRedirection 0 `
            -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -ErrorAction Stop
        if ($response.errcode -is [ValueType] -and $response.errcode -eq 0) { return 'notify errcode=0' }
    } catch { }
    return 'notify failed'
}

function Split-BjxLootMessage([string] $title, [string] $body) {
    $encoding = [Text.Encoding]::UTF8
    $header = "$title`n"
    $limit = 2048 - $encoding.GetByteCount($header)
    if ($limit -lt 4) { throw '掉落标题过长。' }
    while ($encoding.GetByteCount($body) -gt $limit) {
        $count = [Math]::Min($limit, $body.Length)
        while ($encoding.GetByteCount($body.Substring(0, $count)) -gt $limit) { $count-- }
        if ([char]::IsHighSurrogate($body[$count-1])) { $count-- }
        $newline = $body.LastIndexOf("`n", $count-1, $count)
        if ($newline -ge 0) { $count = $newline + 1 }
        $header + $body.Substring(0, $count)
        $body = $body.Substring($count)
    }
    $header + $body
}

function Get-BjxRecentLoot([string] $project) {
    $directory = Join-Path $project 'debug/dungeon-loot'
    if (-not [IO.Directory]::Exists($directory)) { return }
    $recent = Get-ChildItem -LiteralPath $directory -File -Filter '*.summary.json' |
        Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 12
    foreach ($file in $recent) {
        try {
            $record = [IO.File]::ReadAllText($file.FullName) | ConvertFrom-Json -AsHashtable
            if ($record.title -and $record.body) {
                [ordered]@{ title = $record.title; body = $record.body; finished_at = $record.finished_at }
            }
        } catch { continue }
    }
}

function Get-BjxNotificationPanel([string] $project) {
    $email = Read-BjxNotificationConfig $project 'royale-mail.local.json'
    $wecom = Read-BjxNotificationConfig $project 'wecom-webhook.local.json'
    return @{
        rules = Get-BjxNotificationRules $project
        loot = @(Get-BjxRecentLoot $project)
        email = @{
            host = [string]$email.host; port = ($email.port ?? 587); user = [string]$email.user
            from = [string]$email.from; to = [string]$email.to; has_password = [bool]$email.password
            configured = Test-BjxMailConfig $email
        }
        wecom = @{ configured = [bool]$wecom.url }
    }
}

function Save-BjxNotificationPanel([string] $project, $inputData) {
    switch -CaseSensitive ($inputData.section) {
        'rules' {
            $rules = Get-BjxNotificationRules $project
            foreach ($kind in $rules.Keys) {
                # Older settings panels only submit the first two events.
                if ($kind -eq 'dungeon_loot' -and -not $inputData.rules.Contains($kind)) { continue }
                foreach ($channel in @('wecom','email')) {
                    $flag = $inputData.rules[$kind][$channel]
                    if ($flag -isnot [bool]) { throw [ArgumentException]::new('请确认每项通知的发送渠道。') }
                    $rules[$kind][$channel] = $flag
                }
            }
            Write-BjxLocalJson (Join-Path $project 'config/bjx-notifications.local.json') $rules
        }
        'email' {
            $email = Read-BjxNotificationConfig $project 'royale-mail.local.json'
            $hostName = ([string]$inputData.host).Trim()
            $user = ([string]$inputData.user).Trim()
            $from = ([string]$inputData.from).Trim()
            $to = ([string]$inputData.to).Trim()
            $port = 0
            if ($hostName -notmatch '^[a-zA-Z0-9.-]{1,253}$' -or $user -notmatch '^\S{1,256}$' -or
                -not [int]::TryParse([string]$inputData.port, [ref]$port) -or $port -lt 1 -or $port -gt 65535) {
                throw [ArgumentException]::new('请填写有效的 SMTP 地址、端口和账号。')
            }
            try {
                [void][Net.Mail.MailAddress]::new($to)
                [void][Net.Mail.MailAddress]::new($(if ($from) { $from } else { $user }))
            } catch { throw [ArgumentException]::new('请填写有效的收件邮箱和发件邮箱。') }
            $secret = [string]$inputData.password
            if (-not $secret) { $secret = [string]$email.password }
            if (-not $secret -or $secret.Length -gt 512) { throw [ArgumentException]::new('请输入邮箱 SMTP 授权码。') }
            Write-BjxLocalJson (Join-Path $project 'config/royale-mail.local.json') @{
                host = $hostName; port = $port; user = $user; from = $from; to = $to; password = $secret
            }
        }
        'wecom' {
            $url = ([string]$inputData.url).Trim()
            if ($url -notmatch '^https://qyapi\.weixin\.qq\.com/cgi-bin/webhook/send\?key=[a-zA-Z0-9_-]+$') {
                throw [ArgumentException]::new('请填写企业微信群机器人的完整 Webhook 地址。')
            }
            Write-BjxLocalJson (Join-Path $project 'config/wecom-webhook.local.json') @{ url = $url }
        }
        default { throw [ArgumentException]::new('请选择要保存的通知设置。') }
    }
}

# 为朋友内测生成整包；从允许清单源码和校验通过的上游依赖组装，不复制本机运行目录。
[CmdletBinding()]
param(
    [string] $OutputFile = '',
    [string] $DependencyDirectory = '',
    [string] $PatchedRuntimeDirectory = ''
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows -or -not [Environment]::Is64BitOperatingSystem) {
    throw '请使用 Windows x64 和 PowerShell 7 打包。'
}
$projectRoot = Split-Path $PSScriptRoot -Parent
$interface = Get-Content -LiteralPath (Join-Path $projectRoot 'interface.json') -Raw | ConvertFrom-Json
$dependencies = Get-Content -LiteralPath (Join-Path $projectRoot 'docs/dependencies.json') -Raw | ConvertFrom-Json
if (-not $DependencyDirectory) { $DependencyDirectory = Join-Path $projectRoot 'deps' }
$dependencyRoot = [IO.Path]::GetFullPath($DependencyDirectory)
if (-not $PatchedRuntimeDirectory) { $PatchedRuntimeDirectory = Join-Path $projectRoot 'build/mxu-patched' }
$runtimeRoot = [IO.Path]::GetFullPath($PatchedRuntimeDirectory)
$runtimeRecipe = Get-Content -LiteralPath (Join-Path $projectRoot 'integrations/mxu/build.json') -Raw | ConvertFrom-Json
$runtimeReceipt = Get-Content -LiteralPath (Join-Path $runtimeRoot 'build-receipt.json') -Raw | ConvertFrom-Json
if ($runtimeReceipt.patch_sha256 -ne $runtimeRecipe.patch_sha256 -or
    (Get-FileHash -LiteralPath (Join-Path $projectRoot 'integrations/mxu/github-update.patch') -Algorithm SHA256).Hash -ne $runtimeRecipe.patch_sha256 -or
    $runtimeReceipt.revision -ne $runtimeRecipe.revision -or
    $runtimeReceipt.runtime_version -ne $runtimeRecipe.runtime_version -or
    (Get-FileHash -LiteralPath (Join-Path $runtimeRoot 'mxu.exe') -Algorithm SHA256).Hash -ne $runtimeReceipt.exe_sha256) {
    throw '定制 MXU 构建回执不匹配，请先运行 tools/build-mxu.ps1。'
}

$assets = @{}
foreach ($asset in $dependencies.assets) {
    if ([IO.Path]::GetFileName($asset.file) -ne $asset.file) { throw '依赖清单只能使用文件名。' }
    $path = Join-Path $dependencyRoot $asset.file
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少依赖 $($asset.file)，请按 docs/installation.md 下载。" }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $asset.sha256) {
        throw "依赖校验失败：$($asset.file)，未生成内测包。"
    }
    $assets[$asset.name] = $path
}
foreach ($required in @('MaaFramework', 'MXU', 'OCR-det', 'OCR-rec', 'OCR-keys')) {
    if (-not $assets.ContainsKey($required)) { throw "依赖清单缺少 $required。" }
}

if (-not $OutputFile) {
    $OutputFile = Join-Path $projectRoot ('export/BJX-win-x86_64-v' + $interface.version + '.zip')
}
$outputPath = [IO.Path]::GetFullPath($OutputFile)
if ((Test-Path -LiteralPath $outputPath) -or (Test-Path -LiteralPath ($outputPath + '.sha256'))) {
    throw '输出文件或校验文件已存在，请换用新文件名。'
}
$outputParent = Split-Path $outputPath -Parent
New-Item -ItemType Directory -Path $outputParent -Force | Out-Null
$stage = Join-Path $outputParent ('.beta-' + [guid]::NewGuid().ToString('n'))
$packageRoot = Join-Path $stage 'BJX'
New-Item -ItemType Directory -Path $stage | Out-Null

try {
    $sourceZip = Join-Path $stage 'BJX-source.zip'
    & (Join-Path $PSScriptRoot 'export-source.ps1') -OutputFile $sourceZip | Out-Null
    [IO.Compression.ZipFile]::ExtractToDirectory($sourceZip, $packageRoot)
    # 新清单将覆盖源码、编译产物和依赖，不保留只描述源码的旧清单。
    Remove-Item -LiteralPath (Join-Path $packageRoot 'PUBLICATION_MANIFEST.json')

    $maaExtract = Join-Path $stage 'maa-upstream'
    $mxuExtract = Join-Path $stage 'mxu-upstream'
    [IO.Compression.ZipFile]::ExtractToDirectory($assets.MaaFramework, $maaExtract)
    [IO.Compression.ZipFile]::ExtractToDirectory($assets.MXU, $mxuExtract)
    Copy-Item -LiteralPath (Join-Path $maaExtract 'bin') -Destination (Join-Path $packageRoot 'maafw') -Recurse
    Copy-Item -LiteralPath (Join-Path $runtimeRoot 'mxu.exe') -Destination (Join-Path $packageRoot 'mxu.exe')
    $ocrDirectory = Join-Path $packageRoot 'resource/model/ocr'
    New-Item -ItemType Directory -Path $ocrDirectory -Force | Out-Null
    foreach ($name in @('OCR-det', 'OCR-rec', 'OCR-keys')) {
        Copy-Item -LiteralPath $assets[$name] -Destination $ocrDirectory
    }

    foreach ($upstream in @(
        @{ Name='MaaFramework'; Root=$maaExtract },
        @{ Name='MXU'; Root=$mxuExtract }
    )) {
        $noticeRoot = Join-Path $packageRoot ('third-party/' + $upstream.Name)
        foreach ($file in (Get-ChildItem -LiteralPath $upstream.Root -Recurse -File)) {
            if ($file.Name -notmatch '^(LICENSE|NOTICE|COPYING|COPYRIGHT)(\..*)?$' -and
                -not ($file.DirectoryName -eq $upstream.Root -and $file.Name -like 'README*')) { continue }
            $relative = [IO.Path]::GetRelativePath($upstream.Root, $file.FullName)
            $target = Join-Path $noticeRoot $relative
            New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
            Copy-Item -LiteralPath $file.FullName -Destination $target
        }
    }
    Copy-Item -LiteralPath (Join-Path $projectRoot 'docs/upstream-sources.md') -Destination (Join-Path $packageRoot 'third-party/UPSTREAM_SOURCES.md')
    Copy-Item -LiteralPath (Join-Path $runtimeRoot 'build-receipt.json') -Destination (Join-Path $packageRoot 'third-party/MXU/BJX-build-receipt.json')
    & (Join-Path $packageRoot 'tools/build.ps1') -OutputDirectory (Join-Path $packageRoot 'tools') | Out-Null

    foreach ($required in @(
        'maafw/MaaAgentServer.dll', 'maafw/MaaAgentClient.dll',
        'tools/bjx-accounts.cs', 'tools/bjx-game-process.cs', 'tools/bjx-login-flow.cs', 'tools/bjx-royale-shift.cs',
        'tools/bjx-login-maa.cs', 'tools/bjx-hud-preparation.cs', 'tools/mas-instance-reports.json', 'tools/bjx-session-actions.cs', 'tools/after-run.ps1',
        'tools/bjx-signin-flow.cs', 'tools/bjx-signin-vision.cs', 'tools/bjx-signin-maa.cs',
        'tools/test-signin-flow.ps1', 'tools/test-signin-vision.py', 'resource/pipeline/sign_in.json',
        'docs/sign-in.md', 'docs/multi-account-plan.md', 'docs/validation/sign-in-20261113.md',
        'tools/test-accounts.ps1', 'tools/test-game-process.ps1', 'tools/test-login-flow.ps1',
        'tools/test-window-dpi.ps1', 'tools/test-window-check.ps1',
        'tools/test-royale-main.py', 'tools/test-royale-replay.py', 'docs/validation/window-start-stop-20261116.md',
        'tools/test-after-run.ps1', 'tools/test-account-session-runtime.py',
        'tools/bjx-server-check.cs', 'tools/test-server-check.ps1', 'tools/test-server-check-runtime.py',
        'resource/pipeline/server_check.json', 'docs/server-check.md', 'docs/validation/server-check-20261112.md',
        'resource/pipeline/account_session.json', 'resource/pipeline/after_run.json',
        'accounts.example.csv', 'examples/game.example.json', 'docs/account-session.md',
        'docs/validation/account-session-20261112.md'
    )) {
        if (-not (Test-Path -LiteralPath (Join-Path $packageRoot $required) -PathType Leaf)) {
            throw "内测包缺少账号会话功能或隔离验证文件：$required"
        }
    }

    $startHere = @'
BJX {VERSION} 内测

完整解压后，先阅读 docs/beta-testing.md，再打开 mxu.exe。
需要 Windows x64、PowerShell 7（加入 PATH）及 Microsoft Edge WebView2 Runtime。

十人普通秘境单刷已内置。在 BJX 主窗口选择运行配置，点「添加任务」，搜索副本或首领名并勾选。个人修改过的同 ID 脚本优先使用。
每份示例的起点、已验证的首领和需手动接续的步骤见 scripts/README.md。同页说明如何修改、校验、导出并分享副本 JSON。
十人单刷使用无界输出心法、左上角人物头像布局。按所选示例的说明核对侠客阵容与快捷按钮。

常规内测项目：「单人吃鸡刷币」和按需使用的「定时开始」。
新增「启动无界」「登录账号」「切换账号」「关闭无界」已通过本机验证，可参加内测。
花萼楼「签到」支持每日抽签和已采集的免费活动按钮；使用前阅读 docs/sign-in.md 与其中的验收范围。
已实际完成不同账号登录→换号→正常关闭；记录见 docs/validation/account-session-20261112.md。
请先阅读 docs/account-session.md；首次使用观察全过程，两账号一轮不代表全部环境或长期无人值守已验证。
启动无界可以单独勾选，在连接窗口之前执行，也先于普通定时开始。
登录与换号从自己本机 accounts.csv 指定行读取；验证码、扫码或首次协议确认须手动完成。
独立关闭默认正常关闭并等待15秒，明确识别退出弹窗后最多确认一次。
超时强制结束和运行结束后操作入口仅有隔离测试，仍待真实场景验证。
其余标注「未完成」的任务及副本模板不作为内测可用功能。
请将窗口客户区设为 1920×1080，界面缩放设为 100%。BJX 在提交个人匹配前会切换并核实旗舰输出心法。
吃鸡截止时间默认为任务启动日期的次日凌晨 01:30。

第三方许可见 THIRD_PARTY_NOTICES.md、licenses/ 和 third-party/。
此包不含打包者的账号、通知配置、日志或游戏截图。
'@
    $startHere = $startHere.Replace('{VERSION}', $interface.version)
    Set-Content -LiteralPath (Join-Path $packageRoot '内测先读.txt') -Value $startHere -Encoding utf8BOM

    $files = @()
    foreach ($file in (Get-ChildItem -LiteralPath $packageRoot -Recurse -File -Force | Sort-Object FullName)) {
        $relative = [IO.Path]::GetRelativePath($packageRoot, $file.FullName).Replace('\', '/')
        if ($relative -match '(?i)(^|/)(\.git|config|debug|cache|export|deps|source-snapshot)(/|$)|(^|/)accounts\.csv($|\.)|\.local\.' -or
            $relative -match '^tests/fixtures/royale/.+\.png$') {
            throw "内测包出现本机资料路径：$relative"
        }
        $files += [ordered]@{ path=$relative; bytes=$file.Length; sha256=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
    }
    [ordered]@{
        schema_version=1
        kind='BJX-beta-windows-x64'
        version=$interface.version
        created_at_utc=[DateTime]::UtcNow.ToString('o')
        beta_tasks=@('单人吃鸡刷币', '定时开始', '启动无界', '登录账号', '切换账号', '关闭无界', '签到')
        bundled_dungeon_catalog='scripts/dungeon-catalog.json'
        bundled_dungeon_tasks=(Get-Content -LiteralPath (Join-Path $packageRoot 'scripts/dungeon-catalog.json') -Raw | ConvertFrom-Json -Depth 40).task.Count
        sign_in_acceptance='local-beta-verified'
        sign_in_validation_document='docs/validation/sign-in-20261113.md'
        sign_in_acceptance_note='本机原生每日抽签及延迟奖励弹窗、其他活动领取、通知扫描和重复运行已分别验证。感恩回馈和月度充消按要求只查看不领取；新人一键签到真实点击、其他分辨率、新增活动和长期无人值守仍需分别验收。'
        account_session_tasks=@('启动无界', '登录账号', '切换账号', '关闭无界')
        account_session_acceptance='local-beta-verified'
        account_session_verified_at='2026-11-12T12:26:34+08:00'
        account_session_validation_document='docs/validation/account-session-20261112.md'
        account_session_acceptance_note='本机启动、不同账号登录/换号及正常关闭已验证，可内测；真实测试使用 BJX Agent 与 Maa，未进行 MXU GUI 点击验收。两账号一轮不代表其他分辨率、实际验证码或长期无人值守已验证。'
        account_session_isolated_only=@('超时强制关闭', '运行结束后操作入口')
        server_check='automatic representative-server guard before startup and each game task; no account-server input'
        server_check_validation_document='docs/validation/server-check-20261112.md'
        server_check_mail_validation='mock SMTP only; real maintenance delivery not observed'
        prerequisites=@('Windows x64', 'PowerShell 7 on PATH', 'Microsoft Edge WebView2 Runtime')
        dependency_assets=$dependencies.assets
        patched_runtime=$runtimeReceipt
        files=$files
    } | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $packageRoot 'BETA_MANIFEST.json') -Encoding utf8

    [IO.Compression.ZipFile]::CreateFromDirectory($packageRoot, $outputPath)
    $hash = (Get-FileHash -LiteralPath $outputPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content -LiteralPath ($outputPath + '.sha256') -Value ($hash + '  ' + [IO.Path]::GetFileName($outputPath)) -Encoding ascii
    [pscustomobject]@{ Path=$outputPath; SHA256=$hash; Files=$files.Count; Bytes=(Get-Item -LiteralPath $outputPath).Length }
} finally {
    $resolved = [IO.Path]::GetFullPath($stage)
    $expectedParent = [IO.Path]::GetFullPath($outputParent).TrimEnd('\') + '\'
    if (-not $resolved.StartsWith($expectedParent, [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolved -Leaf) -notlike '.beta-*') { throw '临时打包目录边界检查失败，未清理。' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}

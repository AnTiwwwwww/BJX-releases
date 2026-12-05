# 验证可发布整包，所有运行和升级模拟均在独立临时目录内完成。
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string] $PackagePath,
    [string] $ReportPath = '',
    [string] $DungeonFixtureDirectory
)
$ErrorActionPreference = 'Stop'
$package = (Get-Item -LiteralPath $PackagePath).FullName
if (-not $ReportPath) { $ReportPath = Join-Path (Split-Path $package -Parent) 'release-validation.json' }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$sandbox = Join-Path $tempRoot ('BJX 整包测试 [隔离] ' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox | Out-Null
function Assert-True([bool] $Value, [string] $Message) { if (-not $Value) { throw "FAIL: $Message" } }
function Assert-Contained([string] $Path) {
    $absolute = [IO.Path]::GetFullPath($Path)
    if (-not $absolute.StartsWith($sandbox.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw '测试目录边界检查失败。'
    }
    return $absolute
}
try {
    $extracted = Assert-Contained (Join-Path $sandbox '新版 解压')
    $zip = [IO.Compression.ZipFile]::OpenRead($package)
    try {
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $zip.Entries) {
            $name = $entry.FullName.Replace('\', '/')
            Assert-True ($name -notmatch '^docs/validation/weekly-quota-node-timings-2026120[45]\.md$') 'Windows 整包不得携带两份私人周刷复盘'
            Assert-True ($name -notmatch '(^/|(^|/)\.\.(/|$)|:)' -and $names.Add($name)) 'ZIP 路径必须唯一且不能逃出解压目录'
            Assert-True ($name -notmatch '(?i)(^|/)(\.git|config|debug|cache|export|deps|source-snapshot)(/|$)|(^|/)accounts\.csv($|\.)|\.local\.|^tests/fixtures/.+\.(png|jpe?g)$') '整包不得包含本机资料'
        }
    } finally { $zip.Dispose() }
    [IO.Compression.ZipFile]::ExtractToDirectory($package, $extracted)
    $manifest = Get-Content -LiteralPath (Join-Path $extracted 'BETA_MANIFEST.json') -Raw | ConvertFrom-Json
    # 隔离用例会在解压目录中生成 debug/（含用于验证跳过目录链接的循环 junction）。
    # 升级模拟只复制原发布清单中的顶层项，不将测试产物当成安装内容。
    $payloadTopLevelNames = @(@($manifest.files | ForEach-Object { $_.path.Split('/')[0] }) + @('BETA_MANIFEST.json') | Sort-Object -Unique)
    $actualFiles = @(Get-ChildItem -LiteralPath $extracted -Recurse -File -Force)
    Assert-True ($actualFiles.Count -eq $manifest.files.Count + 1) '整包清单应覆盖所有文件'
    $manifestNames = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $manifest.files) {
        Assert-True ($manifestNames.Add($entry.path)) '清单不能重复文件'
        $path = [IO.Path]::GetFullPath((Join-Path $extracted $entry.path))
        Assert-True ($path.StartsWith($extracted + '\', [StringComparison]::OrdinalIgnoreCase)) '清单路径必须位于解压目录内'
        $file = Get-Item -LiteralPath $path
        Assert-True ($file.Length -eq $entry.bytes -and (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -eq $entry.sha256) '整包文件大小与哈希应匹配'
    }
    foreach ($required in @('mxu.exe', 'maafw/MaaFramework.dll', 'maafw/MaaAgentServer.dll', 'maafw/MaaAgentClient.dll',
        'tools/bjx-run.exe', 'tools/bjx-royale-clock.exe',
        'tools/bjx-accounts.cs', 'tools/bjx-game-process.cs', 'tools/bjx-login-flow.cs', 'tools/bjx-royale-shift.cs',
        'tools/bjx-login-maa.cs', 'tools/bjx-hud-preparation.cs', 'tools/mas-instance-reports.json', 'tools/bjx-session-actions.cs', 'tools/after-run.ps1',
        'tools/bjx-signin-flow.cs', 'tools/bjx-signin-vision.cs', 'tools/bjx-signin-maa.cs',
        'tools/test-signin-flow.ps1', 'tools/test-signin-vision.py', 'resource/pipeline/sign_in.json',
        'docs/sign-in.md', 'docs/multi-account-plan.md', 'docs/validation/sign-in-20261113.md',
        'tools/test-accounts.ps1', 'tools/test-game-process.ps1', 'tools/test-login-flow.ps1',
        'tools/test-after-run.ps1', 'tools/test-account-session-runtime.py',
        'tools/bjx-server-check.cs', 'tools/test-server-check.ps1', 'tools/test-server-check-runtime.py',
        'resource/pipeline/server_check.json', 'docs/server-check.md', 'docs/validation/server-check-20261112.md',
        'resource/pipeline/account_session.json', 'resource/pipeline/after_run.json',
        'examples/game.example.json', 'docs/account-session.md', 'docs/validation/account-session-20261112.md',
        'resource/model/ocr/det.onnx', 'resource/model/ocr/rec.onnx', 'resource/model/ocr/keys.txt',
        'licenses/MXU-AGPL-3.0.txt', 'third-party/UPSTREAM_SOURCES.md', 'accounts.example.csv')) {
        Assert-True (Test-Path -LiteralPath (Join-Path $extracted $required) -PathType Leaf) "缺少运行或许可文件：$required"
    }
    $interface = Get-Content -LiteralPath (Join-Path $extracted 'interface.json') -Raw | ConvertFrom-Json
    Assert-True ($interface.version -eq $manifest.version) '界面与清单版本必须一致'
    $dungeonCatalog = $manifest.bundled_dungeon_catalog
    Assert-True ($dungeonCatalog -ceq 'scripts/dungeon-catalog.json' -and $interface.import[-1] -ceq $dungeonCatalog) '原生窗口应在本机导入后再补内置副本'
    $bundled = Get-Content -LiteralPath (Join-Path $extracted $dungeonCatalog) -Raw | ConvertFrom-Json -Depth 40
    Assert-True ($bundled.task.Count -eq $manifest.bundled_dungeon_tasks -and
        $bundled.task.Count -eq @(Get-ChildItem -LiteralPath (Join-Path $extracted 'examples') -File -Filter 'dungeon-*.example.json').Count -and
        $bundled.task.Count -gt 0) '随包原生副本目录须包含每份公开副本'
    $encounterArgs = @()
    $lootArgs = @()
    $fieldCrops = 'not run: private fixtures were not supplied'
    if (-not $DungeonFixtureDirectory) { $DungeonFixtureDirectory = Join-Path (Split-Path $PSScriptRoot -Parent) 'tests/fixtures/dungeon' }
    if ($PSBoundParameters.ContainsKey('DungeonFixtureDirectory') -or (Test-Path -LiteralPath $DungeonFixtureDirectory -PathType Container)) {
        $fixturePath = (Get-Item -LiteralPath $DungeonFixtureDirectory).FullName
        $encounterArgs = @('-FixtureDirectory', $fixturePath)
        $lootArgs = @('--fixture-dir', $fixturePath)
        $fieldCrops = 'passed: private combat and minimap crops loaded from the verification checkout'
    }
    & pwsh -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-dungeon-encounter.ps1') @encounterArgs
    Assert-True ($LASTEXITCODE -eq 0) '随包副本应通过新装、同 ID 禁用队列升级及战斗回放'
    & python -X utf8 (Join-Path $extracted 'tools/test-dungeon-loot.py') @lootArgs
    Assert-True ($LASTEXITCODE -eq 0) '随包掉落应通过具名实物补领、清单匹配及接续回放'
    & pwsh -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-dungeon-loot-report.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '随包汇总应正确合计已领数量、保留未核实项及原终局回执'


    Assert-True ($manifest.beta_tasks -contains '签到' -and $manifest.sign_in_acceptance -eq 'local-beta-verified' -and
        $manifest.sign_in_validation_document -eq 'docs/validation/sign-in-20261113.md') '清单必须包含签到及其真实验收范围'
    $signInTasks = @($interface.task | Where-Object name -EQ '签到')
    Assert-True ($signInTasks.Count -eq 1 -and $signInTasks[0].entry -eq '签到') '签到任务入口必须完整且唯一'
    foreach ($feature in @('启动无界', '登录账号', '切换账号', '关闭无界')) {
        Assert-True ($manifest.beta_tasks -contains $feature -and $manifest.account_session_tasks -contains $feature) '清单必须包含四项账号会话功能'
    }
    Assert-True ($manifest.account_session_acceptance -eq 'local-beta-verified' -and
        $manifest.account_session_verified_at -eq '2026-11-12T12:26:34+08:00' -and
        $manifest.account_session_validation_document -eq 'docs/validation/account-session-20261112.md') '清单必须准确引用已另行完成的本机账号会话验收记录'
    Assert-True ($manifest.account_session_isolated_only -contains '超时强制关闭' -and
        $manifest.account_session_isolated_only -contains '运行结束后操作入口') '清单必须保留只经过隔离测试的功能限制'
    $launchTasks = @($interface.pretask | Where-Object name -EQ '启动无界')
    Assert-True ($launchTasks.Count -eq 1 -and $launchTasks[0].args -contains '--start-game') '启动无界必须位于连接前预任务入口'
    foreach ($feature in @('登录账号', '切换账号', '关闭无界')) {
        Assert-True (@($interface.task | Where-Object name -EQ $feature).Count -eq 1) '账号会话普通任务入口必须完整且唯一'
    }
    $recipe = Get-Content -LiteralPath (Join-Path $extracted 'integrations/mxu/build.json') -Raw | ConvertFrom-Json
    $runtimeReceipt = Get-Content -LiteralPath (Join-Path $extracted 'third-party/MXU/BJX-build-receipt.json') -Raw | ConvertFrom-Json
    Assert-True ($runtimeReceipt.runtime_version -eq $recipe.runtime_version -and
        $runtimeReceipt.patch_sha256 -eq $recipe.patch_sha256 -and
        $runtimeReceipt.revision -eq $recipe.revision) 'MXU 必须来自匹配的 BJX 补丁构建'
    Assert-True ((Get-FileHash -LiteralPath (Join-Path $extracted 'mxu.exe') -Algorithm SHA256).Hash -eq $runtimeReceipt.exe_sha256) 'MXU 程序应与构建回执一致'
    $hash = (Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant()
    $sidecar = (Get-Content -LiteralPath ($package + '.sha256') -Raw).Trim()
    Assert-True ($sidecar -eq ($hash + '  ' + [IO.Path]::GetFileName($package))) 'ZIP 校验文件必须匹配'

    $psi = [Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = Join-Path $extracted 'mxu.exe'
    $psi.WorkingDirectory = $extracted
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.ArgumentList.Add('--help')
    $process = [Diagnostics.Process]::Start($psi)
    try {
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(20000)) { $process.Kill($true); throw '隔离 MXU --help 超时。' }
        Assert-True ($process.ExitCode -eq 0 -and $stdout.GetAwaiter().GetResult() -match 'Usage|用法') '整包 MXU 应能启动帮助命令'
    } finally { $process.Dispose() }
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-royale-deadline.ps1') -AssemblyPath (Join-Path $extracted 'tools/bjx-royale-clock.exe')
    Assert-True ($LASTEXITCODE -eq 0) '整包计时器应通过日期边界检查'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-powershell-runtime.ps1') -AssemblyPath (Join-Path $extracted 'tools/bjx-run.exe')
    Assert-True ($LASTEXITCODE -eq 0) '整包应能正确识别 PowerShell 环境并提供安装指引'
    # 所有用例只使用解压目录下的虚构 CSV、模拟窗口或拒绝输入的 Controller。
    # 进程测试只启动自己的无窗口 dummy，不连接或输入真实游戏。
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-accounts.ps1') -AssemblyPath (Join-Path $extracted 'tools/bjx-royale-clock.exe')
    Assert-True ($LASTEXITCODE -eq 0) '整包账号模块应通过 CSV 格式、编码及脱敏检查'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-game-process.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '整包应通过虚构安装目录、进程身份、启动与关闭隔离检查'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-login-flow.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '整包应通过虚构登录页面的认证、区服角色和取消回归'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-signin-flow.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '整包签到应通过抽签、通知遍历、领取确认、资讯页和取消回归'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-after-run.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '整包结束后操作应先验证队列状态，隔离测试不得实际退出、关闭游戏或关机'
    & python -X utf8 (Join-Path $extracted 'tools/test-account-session-runtime.py')
    Assert-True ($LASTEXITCODE -eq 0) '整包账号 Agent 失败必须停止后续队列，且不通过 Controller 输入账号密码'
    & pwsh -NoLogo -NoProfile -NonInteractive -File (Join-Path $extracted 'tools/test-server-check.ps1')
    Assert-True ($LASTEXITCODE -eq 0) '整包维护检查必须区分代表服开放、维护、未知并正确发送模拟邮件'
    & python -X utf8 (Join-Path $extracted 'tools/test-server-check-runtime.py')
    Assert-True ($LASTEXITCODE -eq 0) '整包维护 Agent 必须在拦截后停止真实 Maa 队列，纯关闭可离线执行'

    # MXU 2.8.0 apply_full_update：只替换新包拥有的顶层条目。
    # 用虚构资料验证这一文件操作规则；不冒充实际 GUI 安装验收。
    $installed = Assert-Contained (Join-Path $sandbox '旧版 用户目录')
    $backup = Assert-Contained (Join-Path $sandbox '模拟备份')
    New-Item -ItemType Directory -Path $installed, $backup | Out-Null
    $fixtures = @{
        'config/mxu-BJX.json' = '{"test_setting":"keep","instances":[{"tasks":[{"id":"keep-task-id","taskName":"BJXMarket.luoyang-first-two","enabled":false}]}]}'
        'config/bjx-market.local.json' = '{"task":[{"name":"BJXMarket.luoyang-first-two","label":"测试用户脚本"}]}'
        'config/wecom.local.json' = '{"enabled":false}'
        'config/mail.local.json' = '{"enabled":false}'
        'config/game.local.json' = '{"game_path":"X:/BJX-fixture-only/bin/vk_mb/bin64_m/JX3ClientX3DX64.exe"}'
        'accounts.csv' = "账号,密码,区服,角色名称,备注`n测试账号,,测试区服,测试角色,仅测试"
    }
    $before = @{}
    foreach ($relative in $fixtures.Keys) {
        $target = Assert-Contained (Join-Path $installed $relative)
        New-Item -ItemType Directory -Path (Split-Path $target -Parent) -Force | Out-Null
        Set-Content -LiteralPath $target -Value $fixtures[$relative] -Encoding utf8BOM
        $before[$relative] = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    }
    $obsolete = Assert-Contained (Join-Path $installed 'resource/pipeline/obsolete.json')
    New-Item -ItemType Directory -Path (Split-Path $obsolete -Parent) -Force | Out-Null
    Set-Content -LiteralPath $obsolete -Value '{}' -Encoding utf8
    foreach ($topLevelName in $payloadTopLevelNames) {
        $item = Get-Item -LiteralPath (Join-Path $extracted $topLevelName) -Force
        $destination = Assert-Contained (Join-Path $installed $item.Name)
        if (Test-Path -LiteralPath $destination) {
            $backupPath = Assert-Contained (Join-Path $backup $item.Name)
            Move-Item -LiteralPath $destination -Destination $backupPath
        }
        Copy-Item -LiteralPath $item.FullName -Destination $destination -Recurse -Force
    }
    foreach ($relative in $fixtures.Keys) {
        Assert-True ((Get-FileHash -LiteralPath (Join-Path $installed $relative) -Algorithm SHA256).Hash -eq $before[$relative]) '升级模拟必须逐字节保留账号和配置'
    }
    Assert-True (-not (Test-Path -LiteralPath $obsolete)) '升级模拟必须清除旧任务目录中的过期文件'
    Assert-True ((Get-Content -LiteralPath (Join-Path $installed 'interface.json') -Raw | ConvertFrom-Json).version -eq $manifest.version) '升级模拟必须安装新版本'
    & python -X utf8 (Join-Path $extracted 'tools/test-release-runtime.py')
    Assert-True ($LASTEXITCODE -eq 0) '整包流水线与 OCR 应能加载，辅助 Agent 应能连接'
    [ordered]@{
        schema_version=1; package=[IO.Path]::GetFileName($package); version=$manifest.version
        sha256=$hash; payload_files=$manifest.files.Count; checked_at_utc=[DateTime]::UtcNow.ToString('o')
        integrity='passed'; private_files_excluded='passed'; mxu_help='passed'; deadline_cases=10; powershell_environment_cases=7
        accounts='passed: fabricated CSV and packaged Agent assembly'
        game_process='passed: fake backend and isolated input-free dummy process'
        login_flow='passed: fabricated OCR frames with fast-forwarded time'
        after_run='passed: mocked queue and exit/shutdown effects'
        account_session_runtime='passed: native Agent with input-free custom controller'
        server_check='passed: fabricated status data, local HTTP fixture and mock SMTP'
        server_check_runtime='passed: native Agent queue continuation and stop; no game or real email'
        account_session_real_client=[ordered]@{
            status=$manifest.account_session_acceptance
            verified_at=$manifest.account_session_verified_at
            evidence=$manifest.account_session_validation_document
            rerun_by_package_test=$false
            isolated_only=$manifest.account_session_isolated_only
        }
        bundled_dungeon_tasks=$bundled.task.Count; bundled_dungeon_catalog=$dungeonCatalog
        dungeon_field_crop_replays=$fieldCrops
        loot_reader_and_report='passed: personal chest, verified pickup, ledger resume, totals and idempotent finish'
        bundled_dungeon_upgrade='passed: local override, existing task ID and disabled profile preserved'
        preserved_fixture_files=$fixtures.Count
        config_and_accounts_preserved='passed: isolated simulation of MXU 2.8.0 full-update file rule'
        obsolete_resource_removed='passed'; pipeline_and_agent='passed'; gui_update='not run'; game_input='not performed'
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $ReportPath -Encoding utf8
    Write-Output "PASS: 整包完整性、隐私排除、隔离 MXU 启动、计时器与五组账号会话检查；升级模拟保留 $($fixtures.Count) 份虚构资料并删除旧任务文件。本脚本未操作真实游戏，包内已收录另行完成的本机两账号与正常关闭验收记录。"
} finally {
    $resolved = [IO.Path]::GetFullPath($sandbox)
    if (-not $resolved.StartsWith($tempRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
        (Split-Path $resolved -Leaf) -notlike 'BJX 整包测试 *') { throw '临时测试目录边界检查失败，未清理。' }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}

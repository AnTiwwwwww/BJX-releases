[CmdletBinding()]
param([string]$FightFrames,[string]$SwordFrames,[string]$FixtureDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root ('build/encounter-test-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory (Join-Path $work 'config') -Force
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')
function Write-BjxLocalJson($path, $data) { $data | ConvertTo-Json -Depth 40 | Set-Content -LiteralPath $path -Encoding utf8 }

$dungeonExamples = @(Get-ChildItem -LiteralPath (Join-Path $root 'examples') -File -Filter 'dungeon-*.example.json' | Select-Object -ExpandProperty Name)
if (-not $dungeonExamples.Count) { throw '缺少市场副本例包' }
$scriptDir = New-Item -ItemType Directory -Path (Join-Path $work 'scripts')
Copy-Item -LiteralPath (Join-Path $root 'scripts/dungeon-catalog.json') -Destination $scriptDir
$catalog = @(Get-BjxMarketCatalog $work)
if ($catalog.Count -ne $dungeonExamples.Count -or @($catalog | Where-Object source -CNE '内置').Count) {
    throw '全新安装应列出随包附带的所有副本。'
}
$published = Read-BjxMarketJson (Join-Path $scriptDir 'dungeon-catalog.json')
foreach ($task in $published.task) {
    foreach ($node in $task.pipeline_override.Values) {
        $param = $node.custom_action_param
        if ($param.encounter_op -ceq 'DungeonEnter' -and $task.name -ceq 'BJXMarket.yizhiku-complete' -and
            $param.requires_auto_walk -ne $true) { throw '整本入口必须由可达的旋转首领推导出行走预检。' }
    }
}
$quickOrbit = @(foreach ($task in $published.task) {
    foreach ($node in $task.pipeline_override.Values) {
        $spec = $node.custom_action_param.encounter
        if ($spec -and $spec.Contains('orbit_start')) {
            if ($node.custom_action_param.encounter_op -cne 'DungeonBoss' -or $spec.mode -cne 'orbit' -or
                $spec.boss -cnotin @('韦柔丝','宋泉') -or $spec.orbit_start -cne 'on_engage') { throw '指定首领的旋转顺序不符。' }
            "$($task.name)/$($spec.boss)"
        }
    }
})
$requiredOrbit = foreach ($packName in 'BJXMarket.yizhiku-complete','BJXMarket.yizhiku-solo') {
    foreach ($bossName in '韦柔丝','宋泉') { "$packName/$bossName" }
}
if (Compare-Object $requiredOrbit $quickOrbit) { throw '前三和完整包的韦柔丝、宋泉都须先旋转再开战。' }
foreach ($id in 'yizhiku-complete','yizhiku-solo') {
    $exportedOrbit = (Get-BjxMarketPackSource $work $id).pipeline
    if ($exportedOrbit.Weirousi.encounter.orbit_start -cne 'on_engage' -or $exportedOrbit.Songquan.encounter.orbit_start -cne 'on_engage') { throw '导出应保留两位首领先旋转再开战的顺序。' }
}
$orbitCase = @{boss='测试';areas=@('本内');cleared=0;total=1;mode='orbit'}
if (!(Test-BjxDungeonEncounter $orbitCase 'DungeonBoss')) { throw '旧旋转功能包须支持缺省值。' }
foreach ($value in 'after_damage','on_engage') {
    $orbitCase.orbit_start = $value
    if (!(Test-BjxDungeonEncounter $orbitCase 'DungeonBoss')) { throw '合法行走时机未通过。' }
}
foreach ($value in 'ON_ENGAGE','other','',$true,2,@('after_damage'),$null) {
    $orbitCase.orbit_start=$value
    if (Test-BjxDungeonEncounter $orbitCase 'DungeonBoss') { throw '不接受无效的行走时机。' }
}
$orbitCase.orbit_start='after_damage'
$orbitCase.mode='stationary'
if (Test-BjxDungeonEncounter $orbitCase 'DungeonBoss') { throw '站桩禁止设置旋转时机。' }
Write-Output 'PASS 两个一之窟包的韦柔丝与宋泉都先旋转再开战，兼容旧包及本地导出。'
foreach ($file in $dungeonExamples) {
    $pack = Read-BjxMarketJson (Join-Path $root "examples/$file")
    $built = ConvertTo-BjxMarketTask $pack
    $stored = @($published.task | Where-Object name -CEQ $built.name)
    if ($stored.Count -ne 1 -or $stored[0].default_check -ne $false -or
        ($built | ConvertTo-Json -Depth 40 -Compress) -cne ($stored[0] | ConvertTo-Json -Depth 40 -Compress)) {
        throw "内置目录没有与当前源功能包一致，请运行 tools/build-dungeon-catalog.ps1 更新：$file"
    }
}
$complete = (Get-BjxMarketPackSource $work 'yizhiku-complete').pipeline
foreach ($id in 'yizhiku-complete','yizhiku-solo','yizhiku-sushi-bade') {
    $route = (Get-BjxMarketPackSource $work $id).pipeline
    foreach ($name in 'FirstPath','GoToGate','GoToVault','Weirousi','Songquan','Sushi','Bade') {
        if ($route.Contains($name) -and $route[$name].encounter.ride_path -ne $true) { throw "$id/$name 转场未启用骑乘寻路" }
    }
    if ($route.Contains('FirstPath') -and ($route.FirstPath.encounter.near_next -cne 'Luoyaoyang' -or
        $route.WaitAtLift.post_delay -gt 0 -or $route.FirstPath.encounter.travel_seconds -ne 240)) {
        throw "$id 老一必须到场即走，240 秒仅作寻路上限"
    }
    if ($route.Contains('FirstPath')) {
        foreach ($side in '', 'Right') {
            $marker=$route['CheckLuoyaoyang'+$side]
            $startRoute='RouteToLuoyaoyang'+$side
            $keepRoute='ContinueLuoyaoyangRoute'+$side
            $keep=$route[$keepRoute]
            if ('1-骆耀阳' -cnotmatch $marker.expected -or ($marker.next -join ',') -cne "$startRoute,$keepRoute" -or
                $keep.expected -cne '^取消寻路$' -or $keep.action -cne 'Click' -or ($keep.target -join ',') -ne '1843,38,7,7' -or
                ($keep.roi -join ',') -ne ($route[$startRoute].roi -join ',') -or ($keep.next -join ',') -cne 'Luoyaoyang') {
                throw "$id 骆耀阳已在寻路时须保留行程并关图"
            }
        }
    }
}
$wu = $complete.Wujingyuan.encounter
$designed = @($published.task | Where-Object name -CEQ 'BJXMarket.yizhiku-complete')[0]
$entryParams = $designed.pipeline_override[$designed.entry].custom_action_param
$firstPath = $designed.pipeline_override['BJXMarket.yizhiku-complete.FirstPath'].custom_action_param
if ($complete.FirstPath.encounter.near_next -cne 'Luoyaoyang' -or $firstPath.encounter.Contains('near_next') -or
    $firstPath.near_boss_node -cne 'BJXMarket.yizhiku-complete.Luoyaoyang' -or $firstPath.near_boss_name -cne '骆耀阳' -or
    @($firstPath.near_boss_areas).Count -ne 1 -or $firstPath.near_boss_areas[0] -cne '行苦窟' -or
    ($firstPath.near_default_next -join '|') -cne 'BJXMarket.yizhiku-complete.WaitAtLift') {
    throw '开场近身分支须保留原路线，并由实际目标节点生成限定名和区域。'
}
$nearPack = Read-BjxMarketJson (Join-Path $root 'examples/dungeon-yizhiku-complete.example.json')
foreach ($invalid in 'Unknown','WaitAtLift','Weirousi','luoyaoyang','BJXMarket.other.Run','',17) {
    $nearPack.pipeline.FirstPath.encounter.near_next = $invalid
    try { $null=ConvertTo-BjxMarketTask $nearPack; throw '接纳了无效的本包近身目标。' }
    catch [ArgumentException] {}
}
$nearPack.pipeline.FirstPath.encounter.near_next = 'Luoyaoyang'
$nearPack.pipeline.Luoyaoyang.encounter.total=8
try { $null=ConvertTo-BjxMarketTask $nearPack; throw '接纳了总数不同的近身目标。' }
catch [ArgumentException] {}
$nearPack.pipeline.Luoyaoyang.encounter.total=9
$nearPack.pipeline.FirstPath.Remove('next')
$nearPack.pipeline.Enter.encounter.Remove('route_origin')
$nearPack.pipeline.Enter.encounter.Remove('death_retries')
$nearOnly = (ConvertTo-BjxMarketTask $nearPack).pipeline_override
if ($nearOnly['BJXMarket.yizhiku-complete.FirstPath'].custom_action_param.near_default_next[0] -cne
    'BJXMarket.yizhiku-complete.__LootFinish' -or
    $nearOnly['BJXMarket.yizhiku-complete.Enter'].custom_action_param.resume_chests['1'] -cne '骆耀阳') {
    throw '未启用重伤重试的自定义路线也须保留正常终点和近身分支的实名宝箱。'
}
Write-Output 'PASS 近身节点的本包引用、原后继、宝箱、失配拒绝与导出回读。'
if ($entryParams.encounter.death_retries -ne 2 -or $entryParams.death_reentry_node -cne $designed.entry) {
    throw '完整挑战应在同进度允许两次免费回营，并使用本包带前缀入口。'
}
foreach ($step in $designed.pipeline_override.Values) {
    if ($step.custom_action_param.encounter_op -cin @('DungeonPath','DungeonVictory','DungeonBoss')) {
        if (!$step.next -or $step.custom_action_param.death_success_next -isnot [array] -or
            ($step.custom_action_param.death_success_next -join '|') -cne ($step.next -join '|')) {
            throw '重伤复跑成功后需恢复此节点原有的全部后续分支。'
        }
    }
}
foreach ($n in @(0,1,2,3,[long]3)) {
    $e = $complete.Enter.encounter.Clone()
    $e.Remove('route_origin')
    $e.death_retries = $n
    if (!(Test-BjxDungeonEncounter $e 'DungeonEnter')) { throw "进本重伤次数应接受整数 $n。" }
}
foreach ($n in @(-1,4,0.5,2.0,'2',$true,$null)) {
    $e = $complete.Enter.encounter.Clone()
    $e.death_retries = $n
    if (Test-BjxDungeonEncounter $e 'DungeonEnter') { throw '重伤次数只接受 0 到 3 之间的整数。' }
}
foreach ($other in @($published.task | Where-Object name -CNE $designed.name)) {
    foreach ($step in $other.pipeline_override.Values) {
        if ($step.custom_action_param.death_reentry_node -or $step.custom_action_param.death_success_next -or $step.custom_action_param.encounter.death_retries) {
            throw '现有分段包应保留重伤后的原有处理。'
        }
    }
}
$pathPack = Read-BjxMarketJson (Join-Path $root 'examples/dungeon-yizhiku-complete.example.json')
$pathPack.pipeline = [ordered]@{
    Enter = $pathPack.pipeline.Enter
    Path = $pathPack.pipeline.GoToGate
}
$pathPack.pipeline.Enter.next = @('Path')
$pathPack.pipeline.Path.Remove('next')
$singlePath = ConvertTo-BjxMarketTask $pathPack
$terminal = $singlePath.pipeline_override['BJXMarket.yizhiku-complete.Path'].custom_action_param
if ($terminal.death_success_next -isnot [array] -or $terminal.death_success_next.Count -ne 0) {
    throw '路径包的终点没有后续节点，复跑之后也应当终止。'
}
$pathPack.pipeline.Enter.encounter.death_retries = 0
$pathPack.pipeline.Enter.encounter.Remove('route_origin')
$disabled = ConvertTo-BjxMarketTask $pathPack
if ($disabled.pipeline_override[$disabled.entry].custom_action_param.Contains('death_reentry_node') -or
    $disabled.pipeline_override['BJXMarket.yizhiku-complete.Path'].custom_action_param.Contains('death_success_next')) {
    throw '显式配置为零应关闭回营重试。'
}
foreach ($op in 'DungeonPath','DungeonVictory','DungeonBoss','DungeonExitQuota') {
    $template = @($complete.Values | Where-Object action -CEQ $op)[0]
    if ($null -eq $template) { continue }
    $e = $template.encounter.Clone()
    $e.death_retries = 1
    if (Test-BjxDungeonEncounter $e $op) { throw '重伤重试只能在进本节点声明。' }
}
Write-Output 'PASS 完整包同进度两次复活，原始后续和重新入场节点已编译，其他包保持默认。'
$camp = $entryParams.encounter.route_origin
$orbitStops=$entryParams.resume_orbit_stops
if ($orbitStops.Count -ne 2 -or $orbitStops['4'] -cne 'W' -or $orbitStops['6'] -cne 'W' -or
    @($published.task | Where-Object { $_.name -cne 'BJXMarket.yizhiku-complete' -and $_.pipeline_override[$_.entry].custom_action_param.resume_orbit_stops }).Count) {
    throw '完整包只在前一首领采用自动旋转的 4/9 和 6/9 恢复停步；其他任务保持原有入口。'
}
if ($camp -cne '梭梭林营地' -or $entryParams.encounter.areas -cnotcontains $camp -or
    @($complete.Values | Where-Object { $_.action -ceq 'DungeonBoss' -and $_.encounter.areas -ccontains $camp }).Count -or
    @('Weirousi','Songquan','Wujingyuan','Sushi','Bade' | Where-Object { $complete[$_].encounter.travel_seconds -ne 480 }).Count) {
    throw '营地只作同进度寻路起点，各首领使用原有目的区，跨区域寻路最多八分钟。'
}
foreach ($origin in @('异本营地','',77)) {
    $e = $complete.Enter.encounter.Clone()
    $e.route_origin = $origin
    if (Test-BjxDungeonEncounter $e 'DungeonEnter') { throw '营地必须是本副本的完整允许地名。' }
}
$e = $complete.Enter.encounter.Clone()
$e.death_retries = 0
if (Test-BjxDungeonEncounter $e 'DungeonEnter') { throw '复活关闭时不可启用复活营地寻路。' }
Write-Output 'PASS 梭梭林营地只允许同本复活出发，所有六名首领的目的区均排除营地。'
$chests = $designed.pipeline_override[$designed.entry].custom_action_param.resume_chests
if (!$complete.Enter.encounter.allow_zero_weekly -or $complete.Resume.next.Count -ne 11 -or
    $complete.AfterSongquan.next[0] -cne 'Wujingyuan' -or $wu.approach -cne 'mounted_next' -or
    $wu.ride_from -cne '真如洞' -or $wu.areas -cnotcontains '涅槃窟' -or !$wu.prepare_party -or
    $wu.cleared -ne 6 -or $wu.total -ne 9 -or $complete.Wujingyuan.next[0] -cne 'BeforeSushi' -or
    $complete.Sushi.next[0] -cne 'BeforeBade' -or $complete.Bade.next[0] -cne 'AllCleared' -or
    $complete.AllCleared.next[0] -cne 'Exit' -or $complete.AlreadyCleared.next[0] -cne 'Exit' -or
    $chests.Count -ne 6 -or ($chests['1'],$chests['4'],$chests['6'],$chests['7'],$chests['8'],$chests['9'] -join ',') -cne '骆耀阳,韦柔丝,宋泉,伍靖远,苏什,芭德') {
    throw '一之窟完整挑战需支持进度接续、伍靖远骑乘、六个实名宝箱和最终退本。'
}
foreach ($other in @($published.task | Where-Object name -CIn @('BJXMarket.yizhiku-solo','BJXMarket.yizhiku-wujingyuan','BJXMarket.yizhiku-sushi-bade'))) {
    foreach ($node in $other.pipeline_override.Values) {
        if ($node.custom_action_param.encounter.allow_zero_weekly -or $node.custom_action_param.encounter.approach -ceq 'mounted_next') {
            throw '一之窟原有三个分段包应保留各自的进本和接近方式。'
        }
    }
}
Write-Output 'PASS 完整挑战单独注册，六首领宝箱映射、6/9骑乘与7/9同本接续，9/9退本'
$endingChecks = 'AllCleared,AlreadyCleared'
if (($complete.Resume.next[-2..-1] -join ',') -cne $endingChecks -or ($complete.Bade.next -join ',') -cne $endingChecks -or
    ($complete.AllCleared.roi -join ',') -cne '75,156,260,63' -or ($complete.AlreadyCleared.roi -join ',') -cne '91,170,185,39') {
    throw '击败芭德和中断接续都应先识别完整进度栏，再检查同一栏内的紧框。'
}
foreach ($endingCheck in $complete.AllCleared,$complete.AlreadyCleared) {
    if ('&通关进度9/9' -cnotmatch $endingCheck.expected -or '通关进度919' -cmatch $endingCheck.expected -or
        '通关进度8/9' -cmatch $endingCheck.expected -or '9/9' -cmatch $endingCheck.expected -or
        $endingCheck.action -cne 'DoNothing' -or ($endingCheck.next -join ',') -cne 'Exit') {
        throw '终场进度须含通关进度和带斜杠的 9/9，再进入原退本核验。'
    }
}
Write-Output 'PASS 一之窟终场的进度宽框和紧框都要求完整的通关进度 9/9。'
$luoyang = @($published.task | Where-Object name -CEQ 'BJXMarket.luoyang-first-two')[0]
$luoyangChests = $luoyang.pipeline_override[$luoyang.entry].custom_action_param.resume_chests
if ($luoyangChests.Count -ne 2 -or $luoyangChests['1'] -cne '突利和顺' -or $luoyangChests['2'] -cne '田承嗣') {
    throw '既有进度的宝箱须能对应到同一秘境最后已过的实名首领。'
}
# Two different bosses at the same stage, a repeated boss, and a second dungeon with the same total.
function New-ResumeTestNode($operation, $next, $cleared, $boss) {
    @{custom_action_param=@{encounter_op=$operation; encounter=@{total=6; cleared=$cleared; boss=$boss}}; next=$next}
}
$routes = [ordered]@{
    Start=New-ResumeTestNode 'DungeonEnter' @('A','B','C','D','Other') 0 ''
    A=New-ResumeTestNode 'DungeonBoss' @() 0 '甲'
    B=New-ResumeTestNode 'DungeonBoss' @() 0 '乙'
    C=New-ResumeTestNode 'DungeonBoss' @() 1 '丙'
    D=New-ResumeTestNode 'DungeonVictory' @() 1 '丙'
    Other=New-ResumeTestNode 'DungeonEnter' @('E') 0 ''
    E=New-ResumeTestNode 'DungeonBoss' @() 0 '丁'
}
Set-BjxDungeonResumeChests $routes
$mapped = $routes.Start.custom_action_param.resume_chests
if ($mapped.Count -ne 1 -or $mapped['2'] -cne '丙' -or $routes.Other.custom_action_param.resume_chests['1'] -cne '丁') {
    throw '宝箱映射须合并同名、略过歧义，不得越过同进度上限的下一副本。'
}
$routes.Start.next = @('Other')
Set-BjxDungeonResumeChests $routes
if ($routes.Start.custom_action_param.Contains('resume_chests')) { throw '此次没有可达战斗时应移除旧映射' }
Write-Output 'PASS 同本实物宝箱映射按唯一路线生成，跳过分歧、跨本与不可达节点'
$tian = (Get-BjxMarketPackSource $work 'luoyang-first-two').pipeline
if (($tian.BeforeTian.next -join ',') -cne 'TianAtGate,PathToTian' -or
    $tian.TianAtGate.expected -cne '^承圣门$' -or $tian.TianAtGate.next[0] -cne 'Tian' -or
    $tian.PathToTian.next[0] -cne 'WaitForGate' -or $tian.WaitForGate.next[0] -cne 'TianAtGate' -or
    $tian.Tian.encounter.approach -cne 'follow_in_place' -or !$tian.Tian.encounter.prepare_party -or
    $tian.Tian.encounter.cleared -ne 1 -or $tian.Tian.encounter.total -ne 5 -or
    $tian.Tian.encounter.areas -cnotcontains '承圣门') { throw '田承嗣应先辨承圣门，核实进度和实名十人，再使用原生跟随开战。' }
$conditionalExit = $tian.ExitRecovered.encounter
if ($tian.AlreadyFinished.next[0] -cne 'ExitRecovered' -or !$conditionalExit.only_after_recovery -or
    $tian.TwoCleared.next[0] -cne 'Exit' -or $tian.Exit.encounter.Contains('only_after_recovery') -or
    !(Test-BjxDungeonEncounter $conditionalExit 'DungeonExitQuota') -or (Test-BjxDungeonEncounter $conditionalExit 'DungeonEnter')) {
    throw '2/5 续打只有本次真实补领才退本，同一趟战斗完成总是退本，此选项只允许在退本动作。'
}
$invalidExit = $conditionalExit.Clone()
$invalidExit.only_after_recovery = 'true'
if (Test-BjxDungeonEncounter $invalidExit 'DungeonExitQuota') { throw '补领后才退本应为布尔值' }
$edit = Get-BjxMarketPackSource $work 'luoyang-first-two'
$edit.name = '洛阳之战 · 本机改版'
Install-BjxMarketPack $work $edit
$profilePath = Join-Path $work 'config/mxu-BJX.json'
$disabled = @{ taskName='BJXMarket.luoyang-first-two'; id='keep-task-id'; enabled=$false; optionValues=@{} }
Write-BjxLocalJson $profilePath @{ instances=@(@{ id='keep-profile'; name='既有队列'; tasks=@($disabled) }) }
$before = (Get-FileHash -LiteralPath $profilePath).Hash
$upgrade = Get-BjxMarketPanel $work
$visible = @($upgrade.catalog | Where-Object id -CEQ $disabled.taskName)
if ($visible.Count -ne 1 -or $visible[0].title -cne $edit.name -or
    (Get-BjxMarketPackSource $work $edit.id).name -cne $edit.name -or
    $upgrade.profiles[0].selected -contains $disabled.taskName -or
    (Get-FileHash -LiteralPath $profilePath).Hash -ne $before) {
    throw '本机同 ID 优先且不得改变既有队列与禁用状态'
}
Write-Output 'PASS 内置副本目录、全新安装、同 ID 用户定义优先和禁用队列保持'
foreach ($id in 'jiulao-solo', 'jiulao-zhong-cen') {
    $nodes = (Get-BjxMarketPackSource $work $id).pipeline
    if ($nodes.BeforeWei.next[0] -cne 'WeiArea' -or
        $nodes.WeiArea.next[-1] -cne 'Wei' -or $nodes.Wei.action -cne 'DungeonBoss' -or
        $nodes.Wei.encounter.approach -cne 'in_place' -or !$nodes.Wei.encounter.prepare_party -or
        $nodes.Wei.encounter.mode -cne 'stationary' -or $nodes.Wei.encounter.mode_without_mu -cne 'rear' -or
        $nodes.WeiArea.next -cnotcontains 'WeiSplitName' -or
        '魏华' -cnotmatch $nodes.WeiSplitName.expected -or '5尺' -cnotmatch $nodes.WeiSplitDistance.expected -or
        $nodes.WeiSplitDistance.next[0] -cne 'WeiMenu') {
        throw "暗道续跑须能在没有目标时重复选择，分开的同名血条仍须核准距离与菜单：$id"
    }
}
Write-Output 'PASS 两个魏华包都可从暗道密室直接处理未选中的首领或分开的实名距离'
$conditional = @{ boss='魏华'; areas=@('暗道密室'); cleared=0; total=6; mode='stationary'; mode_without_mu='rear' }
if (!(Test-BjxDungeonEncounter $conditional 'DungeonBoss')) { throw '站桩应可选择无沐时改站背' }
foreach ($case in @(@('rear','rear','DungeonBoss'), @('stationary','ranged_15','DungeonBoss'), @('stationary','rear','DungeonVictory'))) {
    $conditional.mode, $conditional.mode_without_mu, $operation = $case
    if (Test-BjxDungeonEncounter $conditional $operation) { throw '无沐站位只允许完整首领战的站桩切换背位' }
}


foreach ($name in $dungeonExamples + @('market-feature.example.json')) {
    $pack = Read-BjxMarketJson (Join-Path $root "examples/$name")
    Install-BjxMarketPack $work $pack
    $source = Get-BjxMarketPackSource $work $pack.id
    $task = ConvertTo-BjxMarketTask $source
    $registry = Read-BjxMarketJson (Join-Path $work 'config/bjx-market.local.json')
    $original = $registry.task | Where-Object name -CEQ $task.name
    if ($original.entry -cne $task.entry -or
        ($original.pipeline_override | ConvertTo-Json -Depth 40 -Compress) -cne ($task.pipeline_override | ConvertTo-Json -Depth 40 -Compress)) {
        throw "导入导出后节点发生变化：$name"
    }
}
$authorTools = New-Item -Type Directory (Join-Path $work 'tools')
foreach ($name in @('bjx-feature-market.ps1','export-market-pack.ps1','test-market-pack.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $authorTools.FullName
}
$recipient = Join-Path $work 'reader'
$null = New-Item -Type Directory (Join-Path $recipient 'config') -Force
$transfer = Join-Path $work 'shared.json'
& (Join-Path $authorTools.FullName 'export-market-pack.ps1') -Id 'gongyue-first-two' -OutputFile $transfer | Out-Null
$checked = & (Join-Path $authorTools.FullName 'test-market-pack.ps1') -Path $transfer
if ($checked.Id -cne 'gongyue-first-two' -or $checked.SourceNodes -ne 8 -or $checked.Nodes -ne 9) { throw '会战弓月城应保留八个原始节点并编译一个掉落汇总终点' }
Install-BjxMarketPack $recipient (Read-BjxMarketJson $transfer)
$author = Get-BjxMarketPackSource $work $checked.Id
$copy = Get-BjxMarketPackSource $recipient $checked.Id
if (($author | ConvertTo-Json -Depth 40 -Compress) -cne ($copy | ConvertTo-Json -Depth 40 -Compress)) {
    throw '独立安装从作者导出的文件导入后发生变化'
}
$invalid = Join-Path $work 'invalid.json'
[IO.File]::WriteAllText($invalid, '{"schema_version":1,}')
$badAccepted = $true
try { & (Join-Path $authorTools.FullName 'test-market-pack.ps1') -Path $invalid | Out-Null } catch { $badAccepted = $false }
if ($badAccepted) { throw '接受了浏览器拒绝的 JSON 语法' }
Write-Output 'PASS 作者导出、独立校验及另一安装导入同一份文件'
$handoff = Read-BjxMarketJson (Join-Path $root 'examples/dungeon-langfeng.example.json')
$handoff.pipeline.Stay.focus['Node.Action.Succeeded'] = @{ bad = 1 }
$rejected = $false
try { $null = ConvertTo-BjxMarketTask $handoff } catch [ArgumentException] { $rejected = $true }
if (-not $rejected) { throw '交接提示接受了非文本内容' }
$pack = Read-BjxMarketJson (Join-Path $root 'examples/dungeon-aolong.example.json')
$node = $pack.pipeline.Tieli
foreach ($change in @(@('stop_key','F'),@('mode','arbitrary'),@('total',0),@('cleared',6),@('unknown','value'))) {
    $prior = $node.encounter.Clone()
    $node.encounter[$change[0]] = $change[1]
    $rejected = $false
    try { $null = ConvertTo-BjxMarketTask $pack } catch [ArgumentException] { $rejected = $true }
    if (-not $rejected) { throw "未拒绝无效字段 $($change[0])" }
    $node.encounter = $prior
}
Write-Output 'PASS 社区包导入导出、旧包兼容与非法参数'
$pack.entry = 'Go'
$pack.pipeline = [ordered]@{
    Go = @{ recognition = 'DirectHit'; action = 'DungeonPath'; encounter = @{ areas = @('沉沙滩'); cleared = 0; total = 9 }; next = @('Watch') }
    Watch = @{ recognition = 'DirectHit'; action = 'DungeonVictory'; encounter = @{ boss = '铁黎'; areas = @('沉沙滩'); cleared = 0; total = 9 } }
}
Install-BjxMarketPack $work $pack
$restored = Get-BjxMarketPackSource $work $pack.id
$split = ConvertTo-BjxMarketTask $restored
if ($restored.pipeline.Go.action -cne 'DungeonPath' -or $restored.pipeline.Watch.action -cne 'DungeonVictory' -or
    @($split.pipeline_override.Values | Where-Object custom_action -CNE 'BJX_DUNGEON_ENCOUNTER').Count) { throw '独立动作往返失败' }
$terminal = $split.name + '.__LootFinish'
if ($split.pipeline_override[$split.name + '.Watch'].next[0] -cne $terminal -or
    $split.pipeline_override[$terminal].custom_action_param.encounter_op -cne 'DungeonLootFinish' -or
    $restored.pipeline.Count -ne 2) { throw '留本脚本也应进入汇总终点，导出的作者节点数保持不变' }
$pack.pipeline.Go.encounter.mode = 'orbit'
$rejected = $false
try { $null = ConvertTo-BjxMarketTask $pack } catch [ArgumentException] { $rejected = $true }
if (-not $rejected) { throw '独立寻路接受了不支持的参数' }
Write-Output 'PASS 分步副本动作导入导出及旧 Agent 隔离'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$binary = Join-Path $work 'EncounterCases.exe'
if (-not $FixtureDirectory) { $FixtureDirectory = Join-Path $root 'tests/fixtures/dungeon' }
if ($PSBoundParameters.ContainsKey('FixtureDirectory') -or (Test-Path -LiteralPath $FixtureDirectory -PathType Container)) {
    foreach ($sample in 'portrait-combat.png','companion-shortcut-marks.png','lower-battle-controls.png','songquan-assistant-controls.png','wujingyuan-mount-status.png','wujingyuan-assistant-controls.png','shenjianxin-roster-copies.png','songquan-orbit-stopped.png','five-ride-skill.png') {
        Copy-Item -LiteralPath (Join-Path $FixtureDirectory $sample) -Destination $work
    }
    $upperSkill = Join-Path $root 'tests/fixtures/dungeon/wujingyuan-upper-skill.png'
    if (Test-Path -LiteralPath $upperSkill -PathType Leaf) { Copy-Item -LiteralPath $upperSkill -Destination $work }
} else {
    Write-Output 'SKIP 副本实机裁图回放：未提供私有样本。继续执行模拟画面和战斗流程用例。'
}
$sources = @('bjx-accounts','bjx-login-flow','bjx-ten-solo','bjx-ten-solo-raid','bjx-ten-solo-roster','bjx-ten-solo-shortcuts','bjx-ten-solo-boss','bjx-dungeon-card','bjx-dungeon-encounter', 'bjx-dungeon-position','bjx-dungeon-sushi','bjx-dungeon-session') |
    ForEach-Object { Join-Path $PSScriptRoot "$_.cs" }
$mountResource='/resource:' + (Join-Path $root 'resource/image/dungeon-mounted-hud.png') + ',BJX.MountedHud.png'
& $csc /nologo /nowarn:0649 /target:exe /platform:x64 /codepage:65001 /reference:System.Drawing.dll /reference:System.Web.Extensions.dll $mountResource "/out:$binary" @sources (Join-Path $PSScriptRoot 'test-dungeon-encounter.cs')
if ($LASTEXITCODE) { throw '副本动作回放编译失败' }
if ($SwordFrames) { if (!$FightFrames) { $FightFrames = '-' }; & $binary $FightFrames $SwordFrames }
elseif ($FightFrames) { & $binary $FightFrames } else { & $binary }
if ($LASTEXITCODE) { throw '副本动作回放失败' }

# Rebuild one Maa task from the tested boss packages. The original single-dungeon tasks remain independent.
[CmdletBinding()]
param([string]$PackRoot = '', [string]$Output = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (!$PackRoot) { $PackRoot = Join-Path $root 'examples' }
if (!$Output) { $Output = Join-Path $root 'resource/pipeline/weekly_points.json' }
. (Join-Path $PSScriptRoot 'bjx-feature-market.ps1')
$order = Get-Content (Join-Path $root 'scripts/weekly-points/order.json') -Raw -Encoding utf8 | ConvertFrom-Json -AsHashtable
$graph = [ordered]@{}
$finish = 'Weekly.Finish'
$advance = 'Weekly.Advance'
function Read-Pack($id) {
    $pack = Read-BjxMarketJson (Join-Path $PackRoot "dungeon-$id.example.json")
    return $pack
}
function New-Action($op, $spec, $label) {
    return [ordered]@{recognition='DirectHit'; action='Custom'; custom_action='BJX_DUNGEON_ENCOUNTER'
        custom_action_param=[ordered]@{encounter_op=$op; encounter=$spec; pack_label=$label; weekly_route=$true; has_loot_summary=$true}}
}
for ($index=0; $index -lt $order.Count; $index++) {
    $stage = $order[$index]
    $prefix = "Weekly.$($stage.id)."
    $enter = $prefix + 'Enter'
    $exitNode = $prefix + 'Exit'
    if ($stage.native) {
        $graph[$enter] = [ordered]@{recognition='DirectHit'; action='Custom'; custom_action='BJX_TEN_SOLO'
            custom_action_param=@{weekly_route=$true;retry_limit=2;weekly_stage=$enter}; next=@($advance)}
        continue
    }
    $pack = Read-Pack $stage.id
    $compiled = (ConvertTo-BjxMarketTask $pack).pipeline_override
    $old = "BJXMarket.$($pack.id)."
    $bounds = @($pack.pipeline.Values | Where-Object { $_.action -in 'DungeonEnter','DungeonExitQuota' })
    if ($stage.base) {
        $basePack = Read-Pack $stage.base
        $bounds += @($basePack.pipeline.Values | Where-Object { $_.action -eq 'DungeonEnter' })
    }
    $dungeon = $bounds[0].encounter.dungeon
    $total = $bounds[0].encounter.total
    if (!$dungeon -or !$total -or @($bounds | Where-Object { $_.encounter.dungeon -cne $dungeon -or $_.encounter.total -ne $total }).Count) {
        throw "没有一致的秘境边界：$($stage.id)"
    }
    $areas = @($bounds | ForEach-Object { $_.encounter.areas } | Select-Object -Unique)
    $boundary = [ordered]@{dungeon=$dungeon; areas=$areas; total=$total}
    foreach ($key in $pack.pipeline.Keys) {
        $node = $compiled[$old+$key]
        if ($key -in 'Exit','Enter') { continue }
        foreach ($field in 'next','on_error') {
            if (!$node.Contains($field)) { continue }
            $node[$field] = @(foreach ($edge in $node[$field]) {
                $dest = $edge.Substring($old.Length)
                if ($dest -ceq '__LootFinish' -or $dest -ceq $stage.exitBefore -or
                    $pack.pipeline[$dest].encounter.only_after_recovery -eq $true) { $exitNode } else { $prefix+$dest }
            })
        }
        # The route's own enter has already validated the identity, area and progress.
        if ($node.custom_action_param.encounter_op -eq 'DungeonEnter') {
            $node = [ordered]@{recognition='DirectHit'; action='DoNothing'; next=$node.next}
        }
        if ($key -ceq $stage.promptAt) {
            $node.focus = @{'Node.Action.Starting'=$stage.prompt}
            $node.timeout = 300000
            if ($stage.target) {
                $graph[$prefix+'AwaitTarget'] = [ordered]@{recognition='OCR'; action='DoNothing'; roi=@(675,2,415,49)
                    expected=("^$($stage.target)\s*(?:$($stage.range))\s*尺$"); timeout=300000; next=$node.next}
                $node.next = @($prefix+'AwaitTarget')
            }
        }
        if ($node.custom_action_param.encounter_op -cin @('DungeonBoss','DungeonVictory')) {
            $node.custom_action_param.weekly_route = $true
            if ($stage.to -gt ($node.custom_action_param.encounter.cleared + 1)) {
                $node.custom_action_param.weekly_quota_exit = $exitNode
            }
        }
        $graph[$prefix+$key] = $node
    }
    if ($stage.promptAt -and !$pack.pipeline.Contains($stage.promptAt)) { throw "补点操作入口已变动：$($stage.id)" }
    $start = if ($pack.entry -ceq 'Enter') { @($pack.pipeline.Enter.next) } else { @($pack.entry) }
    $graph[$enter] = New-Action DungeonEnter $boundary $stage.title
    $graph[$enter].next = @($prefix+'AlreadyCleared') + @($start | ForEach-Object { $prefix+$_ })
    $cleared = ($stage.to..$total) -join '|'
    $graph[$prefix+'AlreadyCleared'] = [ordered]@{recognition='OCR';action='DoNothing';roi=@(75,156,260,63)
        expected=("通关进度\s*(?:$cleared)\s*/\s*$total(?!\d)"); next=@($exitNode)}
    $graph[$exitNode] = New-Action DungeonExitQuota $boundary $stage.title
    $graph[$exitNode].custom_action_param.weekly_stage = $enter
    $graph[$exitNode].next = @($advance)
}
$stages = @(foreach ($stage in $order) {
    $candidate = [ordered]@{node="Weekly.$($stage.id).Enter"}
    if ($stage.tail) {
        if ($stage.promptAt -or $stage.tail.seconds -le 0 -or $stage.tail.points -le 0 -or $stage.tail.cooldown -lt 0) {
            throw "尾段候选须有自动单首领路线、实测收益和耗时：$($stage.id)"
        }
        $candidate.tail = $stage.tail
    }
    $candidate
})
$graph[$advance] = [ordered]@{recognition='DirectHit';action='Custom';custom_action='BJX_DUNGEON_ENCOUNTER'
    custom_action_param=@{encounter_op='DungeonWeeklyAdvance';stages=$stages;weekly_route=$true}
    next=@($stages.node) + @($finish)}
$graph[$finish] = [ordered]@{recognition='DirectHit';action='Custom';custom_action='BJX_DUNGEON_ENCOUNTER'
    custom_action_param=@{encounter_op='DungeonLootFinish';pack_label='每周刷侠行点'}}
# Only ship reachable steps, and reject missing targets rather than leaving a broken branch.
$todo = [Collections.Generic.Stack[string]]::new()
$todo.Push("Weekly.$($order[0].id).Enter")
$reachable = [ordered]@{}
while ($todo.Count) {
    $key = $todo.Pop()
    if ($reachable.Contains($key)) { continue }
    if (!$graph.Contains($key)) { throw "周刷路线缺少节点 $key" }
    $reachable[$key] = $graph[$key]
    foreach ($edge in @($graph[$key].next) + @($graph[$key].on_error)) { if ($edge) { $todo.Push($edge) } }
}
Set-BjxDungeonResumeChests $reachable
[IO.File]::WriteAllText($Output, (($reachable | ConvertTo-Json -Depth 30) + [Environment]::NewLine), [Text.UTF8Encoding]::new($false))
Write-Output "每周刷侠行点：$($order.Count) 段，$($reachable.Count) 个节点。"

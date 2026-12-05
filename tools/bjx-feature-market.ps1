function Read-BjxMarketJson([string] $path) {
    if (-not [IO.File]::Exists($path)) { return @{} }
    $value = [IO.File]::ReadAllText($path) | ConvertFrom-Json -AsHashtable -Depth 40
    if ($value -isnot [Collections.IDictionary]) {
        throw [IO.InvalidDataException]::new('BJX 的任务配置格式不正确。')
    }
    return $value
}

function Test-BjxClientOpen([string] $project) {
    $executable = Join-Path $project 'mxu.exe'
    foreach ($process in Get-Process -Name 'mxu' -ErrorAction SilentlyContinue) {
        if ($process.Path -ieq $executable) { return $true }
    }
    return $false
}

function Get-BjxTaskEnabled($task, [string] $controller) {
    if ($controller -and $task.enabledByController -is [Collections.IDictionary] -and
        $task.enabledByController.Contains($controller)) { return $task.enabledByController[$controller] -eq $true }
    return $task.enabled -eq $true
}

function Get-BjxMarketCatalog([string] $project) {
    $builtIn = Read-BjxMarketJson (Join-Path $project 'interface.json')
    $scripts = Read-BjxMarketJson (Join-Path $project 'scripts/imported.json')
    $market = Read-BjxMarketJson (Join-Path $project 'config/bjx-market.local.json')
    $bundled = Read-BjxMarketJson (Join-Path $project 'scripts/dungeon-catalog.json')
    $groups = @{
        '登录账号' = '账号与窗口'; '切换账号' = '账号与窗口'; '切换角色' = '账号与窗口'
        '探测游戏窗口' = '账号与窗口'; '关闭无界' = '账号与窗口'
        '领取邮件' = '日常'; '大侠之路' = '日常'; '喝茶饼' = '日常'; '签到' = '日常'
        '单人吃鸡刷币' = '战场与竞技'; 'JJC 2对2匹配' = '战场与竞技'; '十人单刷' = '副本'
    }
    foreach ($task in $builtIn.task) {
        @{
            id = $task.name; title = ($task.label ?? $task.name); description = ($task.description ?? '')
            source = '内置'; category = ($groups[$task.name] ?? '工具'); author = ''; version = ''
        }
    }
    foreach ($task in $scripts.task) {
        @{ id = $task.name; title = ($task.label ?? $task.name); description = ($task.description ?? ''); source = '本机脚本'; category = '副本'; author = ''; version = '' }
    }
    foreach ($task in $market.task) {
        $metadata = $market.packages[$task.name]
        $category = if ($task.pipeline_override.Values.custom_action -ccontains 'BJX_DUNGEON_ENCOUNTER') { '副本' } else { '社区功能' }
        @{
            id = $task.name; title = $task.label; description = $task.description
            source = '社区'; category = $category; author = $metadata.author; version = $metadata.version
        }
    }
    $defined = @($builtIn.task.name) + @($scripts.task.name) + @($market.task.name)
    foreach ($task in $bundled.task) {
        if ($task.name -cin $defined) { continue }
        $metadata = $bundled.packages[$task.name]
        @{
            id = $task.name; title = $task.label; description = $task.description
            source = '内置'; category = '副本'; author = $metadata.author; version = $metadata.version
        }
    }
}

function Get-BjxMarketPanel([string] $project) {
    $config = Read-BjxMarketJson (Join-Path $project 'config/mxu-BJX.json')
    $profiles = @(foreach ($instance in $config.instances) {
        $selected = @($instance.tasks | Where-Object { Get-BjxTaskEnabled $_ $instance.controllerName } |
            ForEach-Object { $_.taskName } | Select-Object -Unique)
        @{ id = $instance.id; name = $instance.name; selected = $selected }
    })
    return @{
        catalog = @(Get-BjxMarketCatalog $project); profiles = $profiles
        current_profile = $config.lastActiveInstanceId; client_open = Test-BjxClientOpen $project
    }
}

function Set-BjxMarketSelection([string] $project, $selection) {
    if (Test-BjxClientOpen $project) { throw [InvalidOperationException]::new('关闭 BJX 客户端后可以修改任务列表。') }
    $taskName = [string]$selection.task
    $isEnabled = $selection.enabled
    if ($isEnabled -isnot [bool] -or $taskName -cnotin @(Get-BjxMarketCatalog $project | ForEach-Object { $_.id })) {
        throw [ArgumentException]::new('该功能已变化，请刷新功能市场。')
    }
    $configPath = Join-Path $project 'config/mxu-BJX.json'
    $config = Read-BjxMarketJson $configPath
    $instance = $config.instances | Where-Object id -CEQ $selection.profile | Select-Object -First 1
    if ($null -eq $instance) { throw [ArgumentException]::new('请先在 BJX 客户端创建运行配置，再刷新功能市场。') }

    $tasks = @($instance.tasks | Where-Object taskName -CEQ $taskName)
    if ($isEnabled -and ($tasks | Where-Object { Get-BjxTaskEnabled $_ $instance.controllerName })) { return }
    if ($isEnabled -and -not $tasks.Count) {
        $task = @{ id = [guid]::NewGuid().ToString(); taskName = $taskName; enabled = $false; optionValues = @{}; expanded = $false }
        $instance.tasks = @($instance.tasks | Where-Object { $null -ne $_ }) + @($task)
        $tasks = @($task)
    }
    if ($isEnabled) { $tasks = @($tasks[0]) }
    foreach ($task in $tasks) {
        $task.enabled = $isEnabled
        if ($instance.controllerName) {
            if ($task.enabledByController -isnot [Collections.IDictionary]) { $task.enabledByController = @{} }
            $task.enabledByController[$instance.controllerName] = $isEnabled
        }
    }
    if (Test-BjxClientOpen $project) { throw [InvalidOperationException]::new('关闭 BJX 客户端后可以修改任务列表。') }
    Write-BjxLocalJson $configPath $config
}

function Test-BjxPackText($value, [int] $max, [bool] $optional = $false) {
    return $value -is [string] -and $value.Length -le $max -and $value -notmatch '[\p{Cc}]' -and
        ($optional -or -not [string]::IsNullOrWhiteSpace($value))
}

function Test-BjxDungeonEncounter($value, [string] $operation) {
    if ($value -isnot [Collections.IDictionary]) { return $false }
    $fields = switch ($operation) {
        'DungeonPath' { @('areas','cleared','total','prepare_party','near_next','ride_path','travel_seconds') }
        'DungeonVictory' { @('boss','areas','cleared','total','combat_seconds','approach') }
        'DungeonEnter' { @('dungeon','areas','total','allow_zero_weekly','death_retries','route_origin') }
        'DungeonExitQuota' { @('dungeon','areas','total','only_after_recovery') }
        'DungeonBoss' { @('boss','chest_owner','areas','cleared','total','mode','mode_without_mu','approach','ride_from','ride_path','retry_travel_death','orbit_start','stop_key','prepare_party','travel_seconds','combat_seconds') }
        default { return $false }
    }
    $boundary = $operation -cin @('DungeonEnter','DungeonExitQuota')
    if (@($value.Keys | Where-Object { $_ -cnotin $fields }).Count -or
        ($boundary -and ($value.dungeon -isnot [string] -or $value.dungeon -cnotmatch '\A[\u3400-\u9fff·]{1,24}\z')) -or
        (-not $boundary -and $operation -cne 'DungeonPath' -and ($value.boss -isnot [string] -or $value.boss -cnotmatch '\A[\u3400-\u9fff·]{1,24}\z')) -or
        $value.areas -isnot [array] -or $value.areas.Length -notin (1..24) -or
        @($value.areas | Where-Object { $_ -isnot [string] -or $_ -cnotmatch '\A[\u3400-\u9fff·]{1,24}\z' }).Count -or
        ($operation -ceq 'DungeonBoss' -and $value.mode -cnotin @('stationary','orbit','rear','ranged_15','ranged_22'))) { return $false }
    foreach ($spec in @(@('total',1,99),@('cleared',0,98),@('travel_seconds',5,600),@('combat_seconds',10,3600),@('death_retries',0,3))) {
        $field = $spec[0]
        if ($boundary -and $field -eq 'cleared') { continue }
        if ($field -in @('travel_seconds','combat_seconds','death_retries') -and -not $value.Contains($field)) { continue }
        $n = $value[$field]
        if (($n -isnot [int] -and $n -isnot [long]) -or $n -lt $spec[1] -or $n -gt $spec[2]) { return $false }
    }
    return ($boundary -or $value.cleared -lt $value.total) -and
        (-not $value.Contains('chest_owner') -or ($value.chest_owner -is [string] -and $value.chest_owner -cmatch '\A[\u3400-\u9fff·]{1,24}\z')) -and
        (-not $value.Contains('near_next') -or ($value.near_next -is [string] -and
            $value.near_next -cmatch '\A[A-Za-z][A-Za-z0-9_]{0,63}\z')) -and
        (-not $value.Contains('allow_zero_weekly') -or $value.allow_zero_weekly -is [bool]) -and
        (-not $value.Contains('route_origin') -or ($value.death_retries -gt 0 -and
            $value.route_origin -is [string] -and $value.route_origin -cin $value.areas)) -and
        (-not $value.Contains('only_after_recovery') -or $value.only_after_recovery -is [bool]) -and
        (-not $value.Contains('orbit_start') -or ($value.mode -ceq 'orbit' -and $value.orbit_start -is [string] -and
            $value.orbit_start -cin @('after_damage','on_engage'))) -and
        (-not $value.Contains('mode_without_mu') -or ($value.mode -ceq 'stationary' -and
            $value.mode_without_mu -is [string] -and $value.mode_without_mu -ceq 'rear')) -and
        (-not $value.Contains('approach') -or ($operation -ceq 'DungeonBoss' -and $value.approach -cin @('next','in_place','follow_in_place','follow_next','mounted_next')) -or
            ($operation -ceq 'DungeonVictory' -and $value.approach -ceq 'liang_dialogue' -and $value.boss -ceq '侯青' -and
             $value.cleared -eq 2 -and $value.total -eq 6 -and '甘露殿前' -cin $value.areas)) -and
        (-not $value.Contains('ride_path') -or ($value.ride_path -is [bool] -and
            (!$value.ride_path -or !$value.Contains('approach') -or $value.approach -cin @('next','follow_next')))) -and
        ($operation -cne 'DungeonPath' -or !$value.Contains('travel_seconds') -or ($value.ride_path -eq $true -and $value.Contains('near_next'))) -and
        ($value.Contains('ride_from') -eq ($value.approach -ceq 'mounted_next')) -and
        (-not $value.Contains('ride_from') -or ($value.ride_from -is [string] -and $value.ride_from -cmatch '\A[\u3400-\u9fff·]{1,24}\z' -and $value.ride_from -cnotin $value.areas)) -and
        (-not $value.Contains('retry_travel_death') -or ($value.retry_travel_death -is [bool] -and
            (!$value.retry_travel_death -or $value.approach -ceq 'follow_next'))) -and
        (-not $value.Contains('prepare_party') -or $value.prepare_party -is [bool]) -and
        (-not $value.Contains('stop_key') -or $value.stop_key -cin @('W','A','S','D'))
}

function Set-BjxDungeonResumeChests($pipeline) {
    foreach ($entry in $pipeline.Values) {
        if ($entry.custom_action_param.encounter_op -cne 'DungeonEnter') { continue }
        $total = $entry.custom_action_param.encounter.total
        $pending = [Collections.Generic.Stack[string]]::new()
        foreach ($to in @($entry.next)) { if ($to) { $pending.Push($to) } }
        $visited = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $bosses = [ordered]@{}
        $stopKeys = [ordered]@{}
        $requiresWalk = $false
        while ($pending.Count) {
            $name = $pending.Pop()
            if (!$visited.Add($name)) { continue }
            $node = $pipeline[$name]
            $operation = $node.custom_action_param.encounter_op
            if ($operation -cin @('DungeonEnter','DungeonExitQuota','DungeonLootFinish')) { continue }
            $encounter = $node.custom_action_param.encounter
            if ($entry.custom_action_param.death_reentry_node -and $operation -cin @('DungeonPath','DungeonVictory','DungeonBoss')) {
                $node.custom_action_param.death_success_next = @($node.next | Where-Object { $_ })
            }
            if ($operation -cin @('DungeonBoss','DungeonVictory') -and $encounter.total -eq $total) {
                if ($operation -ceq 'DungeonBoss' -and $encounter.mode -ceq 'orbit') { $requiresWalk = $true }
                $stage = [string]($encounter.cleared + 1)
                $owner = if ($encounter.chest_owner) { $encounter.chest_owner } else { $encounter.boss }
                if (!$bosses.Contains($stage)) { $bosses[$stage] = $owner }
                elseif ($bosses[$stage] -cne $owner) { $bosses[$stage] = $null }
                if ($entry.custom_action_param.death_reentry_node -and $operation -ceq 'DungeonBoss') {
                    $key = if ($encounter.mode -ceq 'orbit') { if ($encounter.stop_key) { $encounter.stop_key } else { 'W' } }
                    if (!$stopKeys.Contains($stage)) { $stopKeys[$stage] = $key }
                    elseif ($stopKeys[$stage] -cne $key) { $stopKeys[$stage] = $null }
                }
            }
            foreach ($to in @($node.next) + @($node.on_error) + @($node.custom_action_param.near_boss_node)) {
                if ($to) { $pending.Push($to) }
            }
        }
        $unique = [ordered]@{}
        foreach ($stage in $bosses.Keys) {
            if ($bosses[$stage]) { $unique[$stage] = $bosses[$stage] }
        }
        $entry.custom_action_param.Remove('resume_chests')
        $entry.custom_action_param.Remove('requires_auto_walk')
        if ($requiresWalk) { $entry.custom_action_param.requires_auto_walk = $true }
        if ($unique.Count) { $entry.custom_action_param.resume_chests = $unique }
        $entry.custom_action_param.Remove('resume_orbit_stops')
        $uniqueStops = [ordered]@{}
        foreach ($stage in $stopKeys.Keys) {
            if ($unique.Contains($stage) -and $stopKeys[$stage]) { $uniqueStops[$stage] = $stopKeys[$stage] }
        }
        if ($uniqueStops.Count) { $entry.custom_action_param.resume_orbit_stops = $uniqueStops }
    }
}

function ConvertTo-BjxMarketTask($pack) {
    if ($pack.schema_version -ne 1 -or $pack.id -isnot [string] -or $pack.id -cnotmatch '^[a-z][a-z0-9-]{2,47}$' -or
        -not (Test-BjxPackText $pack.name 64) -or -not (Test-BjxPackText $pack.version 32) -or
        -not (Test-BjxPackText $pack.author 64) -or -not (Test-BjxPackText $pack.description 480 $true) -or
        $pack.pipeline -isnot [Collections.IDictionary] -or $pack.pipeline.Count -notin (1..64) -or
        $pack.entry -isnot [string] -or $pack.entry -cnotin $pack.pipeline.Keys) {
        throw [ArgumentException]::new('功能包需要有效的版本、作者、唯一 ID 和入口节点。')
    }
    $prefix = 'BJXMarket.' + $pack.id + '.'
    $pipeline = [ordered]@{}
    $hasCombat = [bool]($pack.pipeline.Values.action -cmatch '^Dungeon(Boss|Victory)$')
    $nodeFields = @('recognition','action','expected','roi','target','begin','end','key','duration','pre_delay','post_delay','timeout','next','on_error','focus')
    foreach ($name in $pack.pipeline.Keys) {
        $node = $pack.pipeline[$name]
        $actions = @('DungeonPath','DungeonVictory','DungeonBoss','DungeonEnter','DungeonExitQuota')
        $encounter = $node -is [Collections.IDictionary] -and $node.action -cin $actions
        $fields = if ($encounter) { @('recognition','action','encounter','next','on_error') } else { $nodeFields }
        if ($name -cnotmatch '^[A-Za-z][A-Za-z0-9_]{0,63}$' -or $node -isnot [Collections.IDictionary] -or
            @($node.Keys | Where-Object { $_ -cnotin $fields }).Count -or
            $node.recognition -cnotin @('DirectHit','OCR') -or ($node.action -cnotin @('DoNothing','Click','ClickKey','Swipe') -and -not $encounter)) {
            throw [ArgumentException]::new('功能包包含不支持的节点或操作。')
        }
        if ($encounter -and ($node.recognition -cne 'DirectHit' -or -not (Test-BjxDungeonEncounter $node.encounter $node.action))) {
            throw [ArgumentException]::new('副本动作需要 DirectHit 和有效的 encounter 配置。')
        }
        $compiled = [ordered]@{}
        foreach ($field in $node.Keys) {
            $value = $node[$field]
            switch ($field) {
                'focus' {
                    if ($node.action -cne 'DoNothing' -or $value -isnot [Collections.IDictionary] -or $value.Count -ne 1 -or
                        $value.Keys -cnotcontains 'Node.Action.Succeeded' -or -not (Test-BjxPackText $value['Node.Action.Succeeded'] 200)) {
                        throw [ArgumentException]::new('提示节点需要 DoNothing 和 Node.Action.Succeeded 的简短文字。')
                    }
                }
                { $_ -in @('next','on_error') } {
                    if ($value -isnot [array] -or @($value | Where-Object { $_ -isnot [string] -or $_ -cnotin $pack.pipeline.Keys }).Count) {
                        throw [ArgumentException]::new('功能包只能跳转到本包的节点。')
                    }
                    $value = @($value | ForEach-Object { $prefix + $_ })
                }
                'expected' {
                    if (-not @($value).Count -or @($value | Where-Object { -not (Test-BjxPackText $_ 128) }).Count) {
                        throw [ArgumentException]::new('OCR 识别文字须为非空文本或文本数组。')
                    }
                }
                { $_ -in @('roi','target','begin','end') } {
                    if ($value -isnot [array] -or $value.Count -ne 4 -or
                        @($value | Where-Object { $_ -isnot [int] -and $_ -isnot [long] -or $_ -lt 0 -or $_ -gt 16384 }).Count) {
                        throw [ArgumentException]::new('识别或点击区域须为四个非负整数。')
                    }
                }
                { $_ -in @('key','duration','pre_delay','post_delay','timeout') } {
                    $maximum = if ($field -eq 'key') { 255 } else { 300000 }
                    if (($value -isnot [int] -and $value -isnot [long]) -or $value -lt 0 -or $value -gt $maximum) {
                        throw [ArgumentException]::new('按键码或等待时间超出允许范围。')
                    }
                }
            }
            $compiled[$field] = $value
        }
        if ($encounter) {
            $compiled.Remove('encounter')
            $compiled.action = 'Custom'
            $compiled.custom_action = 'BJX_DUNGEON_ENCOUNTER'
            $compiled.custom_action_param = [ordered]@{ encounter_op = $node.action; encounter = $node.encounter; pack_label = $pack.name }
            if ($node.action -ceq 'DungeonPath' -and $node.encounter.Contains('near_next')) {
                $near = $node.encounter.near_next
                $boss = $pack.pipeline[$near]
                if ($near -cnotin $pack.pipeline.Keys -or $boss.action -cne 'DungeonBoss' -or
                    $boss.encounter.cleared -ne $node.encounter.cleared -or $boss.encounter.total -ne $node.encounter.total) {
                    throw [ArgumentException]::new('near_next 需要指向本包内同一进度和总数的 DungeonBoss 节点。')
                }
                $params = $compiled.custom_action_param
                $params.encounter = [ordered]@{}
                foreach ($key in $node.encounter.Keys) {
                    if ($key -cne 'near_next') { $params.encounter[$key] = $node.encounter[$key] }
                }
                $params.near_boss_node = $prefix + $near
                $params.near_boss_name = $boss.encounter.boss
                $params.near_boss_areas = @($boss.encounter.areas)
            }
            if ($hasCombat -and $node.action -ceq 'DungeonEnter') { $compiled.custom_action_param.has_loot_summary = $true }
            if ($node.action -ceq 'DungeonEnter' -and $node.encounter.death_retries -gt 0) {
                $compiled.custom_action_param.death_reentry_node = $prefix + $name
            }
        }
        if ($compiled.recognition -ceq 'OCR' -and -not $compiled.expected) {
            throw [ArgumentException]::new('OCR 节点需要填写识别文字。')
        }
        $pipeline[$prefix + $name] = $compiled
    }
    # A script may end in a handoff inside the instance as well as at the exit.
    if ($hasCombat) {
        $finish = $prefix + '__LootFinish'
        foreach ($step in $pipeline.Values) {
            if (-not $step.next) { $step.next = @($finish) }
            if ($step.custom_action_param.near_boss_node) { $step.custom_action_param.near_default_next = @($step.next) }
        }
        $pipeline[$finish] = [ordered]@{
            recognition = 'DirectHit'; action = 'Custom'; custom_action = 'BJX_DUNGEON_ENCOUNTER'
            custom_action_param = [ordered]@{ encounter_op = 'DungeonLootFinish'; pack_label = $pack.name }
        }
    }
    Set-BjxDungeonResumeChests $pipeline
    return [ordered]@{
        name = 'BJXMarket.' + $pack.id; label = $pack.name; description = $pack.description
        entry = $prefix + $pack.entry; default_check = $false; pipeline_override = $pipeline
    }
}

function Install-BjxMarketPack([string] $project, $pack) {
    $task = ConvertTo-BjxMarketTask $pack
    $path = Join-Path $project 'config/bjx-market.local.json'
    $registry = Read-BjxMarketJson $path
    $registry.task = @($registry.task | Where-Object { $_ -and $_.name -cne $task.name }) + @($task)
    if (-not $registry.packages) { $registry.packages = @{} }
    $registry.packages[$task.name] = @{ author = $pack.author; version = $pack.version }
    Write-BjxLocalJson $path $registry
}

function Get-BjxMarketPackSource([string] $project, [string] $id) {
    if ($id -cnotmatch '^[a-z][a-z0-9-]{2,47}$') { throw '功能包 ID 无效。' }
    $registry = Read-BjxMarketJson (Join-Path $project 'config/bjx-market.local.json')
    $name = 'BJXMarket.' + $id
    $prefix = $name + '.'
    $tasks = @($registry.task | Where-Object name -CEQ $name)
    if ($tasks.Count -eq 0) {
        $registry = Read-BjxMarketJson (Join-Path $project 'scripts/dungeon-catalog.json')
        $tasks = @($registry.task | Where-Object name -CEQ $name)
    }
    if ($tasks.Count -ne 1 -or -not $registry.packages.Contains($name)) { throw "找不到已导入的功能包 $id。" }
    $task = $tasks[0]
    $meta = $registry.packages[$name]
    $nodes = [ordered]@{}
    $finish = $prefix + '__LootFinish'
    foreach ($pair in $task.pipeline_override.GetEnumerator()) {
        if ($pair.Key -ceq $finish -and $pair.Value.custom_action_param.encounter_op -ceq 'DungeonLootFinish') { continue }
        if (-not $pair.Key.StartsWith($prefix, [StringComparison]::Ordinal)) { throw '功能包的节点前缀不一致。' }
        $node = [ordered]@{}
        foreach ($entry in $pair.Value.GetEnumerator()) {
            if ($entry.Key -cin @('next','on_error')) {
                if ($entry.Key -ceq 'next' -and @($entry.Value).Count -eq 1 -and $entry.Value[0] -ceq $finish) { continue }
                $node[$entry.Key] = @(foreach ($to in $entry.Value) {
                    if (-not $to.StartsWith($prefix, [StringComparison]::Ordinal)) { throw '功能包有外部节点引用。' }
                    $to.Substring($prefix.Length)
                })
            } else { $node[$entry.Key] = $entry.Value }
        }
        if ($node.action -ceq 'Custom' -and $node.custom_action -ceq 'BJX_DUNGEON_ENCOUNTER' -and $node.custom_action_param.encounter) {
            $node.action = $node.custom_action_param.encounter_op
            $node.encounter = $node.custom_action_param.encounter
            if ($node.custom_action_param.near_boss_node) {
                $near = $node.custom_action_param.near_boss_node
                if ($near -isnot [string] -or !$near.StartsWith($prefix, [StringComparison]::Ordinal)) { throw 'near_next 节点前缀不一致。' }
                $node.encounter.near_next = $near.Substring($prefix.Length)
            }
            $node.Remove('custom_action')
            $node.Remove('custom_action_param')
        }
        $nodes[$pair.Key.Substring($prefix.Length)] = $node
    }
    if (-not $task.entry.StartsWith($prefix, [StringComparison]::Ordinal)) { throw '功能包入口前缀不一致。' }
    $pack = [ordered]@{ schema_version = 1; id = $id; name = $task.label; version = $meta.version; author = $meta.author
        description = $task.description; entry = $task.entry.Substring($prefix.Length); pipeline = $nodes }
    $null = ConvertTo-BjxMarketTask $pack
    return $pack
}

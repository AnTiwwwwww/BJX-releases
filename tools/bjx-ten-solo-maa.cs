using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

internal static partial class BjxTenSoloTask
{
    private static readonly DungeonTrips ScriptTrips = new DungeonTrips();
    private static string LootDirectory { get { return Path.Combine(BjxSessionActions.Project, "debug", "dungeon-loot"); } }
    private const string NoVerifiedKills = "本轮没有已核实的首领击杀";
    private const string NoWeeklyQuota = "入本前本周侠行点额度为零，本轮没有已核实的首领击杀";

    internal static byte Run(IntPtr context, IntPtr parameter, bool scripted = false, long taskId = 0, IntPtr node = default(IntPtr))
    {
        DungeonTrip trip = null;
        try
        {
            IntPtr tasker = BjxMaaLoginUi.MaaContextGetTasker(context);
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            trip = ScriptTrips.Get(taskId, window);
            trip.Portrait.Expected=BjxPeriodicTasks.ExpectedDungeonRole(taskId,window);
            if (trip.Card == null) trip.Card = new DungeonCardFeed(taskId, Console.WriteLine, () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            if (BjxMaaLoginUi.MaaTaskerStopping(tasker) != 0) throw new OperationCanceledException();
            var options = BjxSessionActions.Parse(BjxMaaLoginUi.ReadUtf8(parameter));
            object routeFlag;
            bool weeklyRoute = options.TryGetValue("weekly_route", out routeFlag) && Object.Equals(routeFlag, true);
            object configuredLimit;
            int retryLimit = DefaultRetryLimit;
            if (options.TryGetValue("retry_limit", out configuredLimit))
            {
                if (!(configuredLimit is int) || (int)configuredLimit < 0 || (int)configuredLimit > 3)
                    throw new InvalidOperationException("十人单刷重跑上限应为 0 至 3 次");
                retryLimit = (int)configuredLimit;
            }
            object script, operation, packageLabel;
            options.TryGetValue("pack_label", out packageLabel);
            string label = packageLabel as string;
            DungeonEncounter encounter = null;
            if (scripted)
            {
                if (options.TryGetValue("encounter_op",out operation) && Object.Equals(operation,"DungeonWeeklyAdvance"))
                {
                    if (!weeklyRoute || !trip.Outside || !trip.ExitQuota.HasValue || trip.Character==null || trip.WeeklyVisited.Count==0)
                        throw new InvalidOperationException("周刷选本前缺少原角色的退本额度回执");
                    int? cooldown=trip.WeeklyTravelUntil.HasValue ?
                        (int?)Math.Max(0,Math.Ceiling((trip.WeeklyTravelUntil.Value-DateTime.UtcNow).TotalSeconds)) : null;
                    string next=trip.NextWeeklyStage((object[])options["stages"],trip.ExitQuota.Value,cooldown);
                    Console.WriteLine("BJX 周剩 "+trip.ExitQuota.Value+"，下一段 "+next);
                    return RoyaleClock.SetDungeonNext(context,node,new[]{next});
                }
                if (options.TryGetValue("encounter_op", out operation) && Object.Equals(operation, "DungeonLootFinish"))
                {
                    trip.EnsureEmptyLoot(LootDirectory, taskId, window.ToInt64(), trip.Character ?? trip.Portrait.Bound,
                        trip.Dungeon ?? label ?? "副本脚本", NoVerifiedKills);
                    trip.ClearPendingChest(LootDirectory, window.ToInt64());
                    trip.FinishInstanceReport(true);
                    DungeonLootDelivery.Finish(trip.LootReportPath, true);
                    if (trip.Dungeon == "一之窟" && trip.BadeEndingReady && trip.Outside)
                        BjxPeriodicTasks.Confirm(taskId, window, "cave", trip.Character);
                    return 1;
                }
                if (!options.TryGetValue("encounter", out script) || !options.TryGetValue("encounter_op", out operation))
                    throw new InvalidOperationException("副本动作缺少定义");
                encounter = DungeonEncounter.Parse(script, operation as string);
                if (encounter.Operation=="DungeonEnter")
                {
                    object required, stops;
                    encounter.RequiresAutoWalk = options.TryGetValue("requires_auto_walk",out required) ? Object.Equals(required,true) :
                        options.TryGetValue("resume_orbit_stops",out stops) && stops is System.Collections.IDictionary &&
                        ((System.Collections.IDictionary)stops).Count>0;
                }
                encounter.SetNearBranch(options);
                if (encounter.NearBossName!=null) trip.NearBossPath=encounter;
                else if (encounter.Operation=="DungeonBoss" && encounter.InPlace && trip.NearBossPath!=null)
                    encounter.CheckArrivalMount=encounter.Boss==trip.NearBossPath.NearBossName &&
                        encounter.Cleared==trip.NearBossPath.Cleared && encounter.Total==trip.NearBossPath.Total;
            }
            string[] successNext = null;
            if (encounter != null && encounter.Operation == "DungeonEnter" && encounter.DeathRetries > 0 && !weeklyRoute)
            {
                object entry;
                if (!options.TryGetValue("death_reentry_node",out entry) || String.IsNullOrWhiteSpace(entry as string))
                    throw new InvalidOperationException("重伤重试缺少原任务的进度入口");
                trip.DeathReentryNode = (string)entry;
                trip.FinalChestBoss=ResumeBoss(options,encounter.Total,encounter.Total);
            }
            if (encounter != null && encounter.Dungeon == null && trip.DeathRetryLimit > 0)
            {
                object next;
                var nodes = options.TryGetValue("death_success_next",out next) ? next as object[] : null;
                if (nodes == null || nodes.Any(n => String.IsNullOrWhiteSpace(n as string)))
                    throw new InvalidOperationException("重伤重试缺少正常后继节点");
                successNext = nodes.Cast<string>().ToArray();
            }
            using (var lease = new BjxSessionActions.WindowLease(window))
            using (var ui = new BjxMaaTenSoloUi(context, window, encounter == null ? "巨型尖吻凤" : encounter.NearBossName ?? encounter.Boss, encounter == null ? 6 : encounter.Total,
                encounter != null, encounter == null ? null : encounter.Dungeon, encounter == null ? null :
                    encounter.MountedNext ? encounter.Areas.Concat(new[] { encounter.RideFrom }).ToArray() : encounter.Areas, trip,
                encounter != null && (encounter.Rear || encounter.RearWithoutMu), encounter != null && encounter.Ranged,
                encounter != null && (encounter.MountedNext || encounter.RidePath || encounter.NearBossName!=null || encounter.CheckArrivalMount)))
            {
                ui.TrackWeeklyTravel=weeklyRoute;
                if (encounter != null)
                {
                    ui.ReadFirstRouteTerrain=encounter.TaijiFirst || encounter.Operation=="DungeonPath" && encounter.NearBossName=="骆耀阳" && encounter.Cleared==0 && encounter.Total==9;
                    if (encounter.Dungeon != null)
                    {
                        ui.CardStep(DungeonActivity.Check, dungeon: encounter.Dungeon);
                        bool freshTask = trip.Character == null;
                        bool proceed = RunDungeonBoundary(ui, encounter, trip, weeklyRoute, (who, cleared, allowDiscovery) => {
                            string boss = allowDiscovery ? ResumeBoss(options, cleared, encounter.Total) : null;
                            Action<string> resumeChest = role => ui.ResumeChest(trip, taskId, role, encounter.Dungeon, label, cleared, encounter.Total,boss);
                            object stops, key;
                            if (freshTask && boss != null && encounter.DeathRetries > 0 && options.TryGetValue("resume_orbit_stops",out stops) &&
                                stops is Dictionary<string,object> && ((Dictionary<string,object>)stops).TryGetValue(cleared.ToString(
                                    System.Globalization.CultureInfo.InvariantCulture),out key) && key is string && ((string)key).Length==1 &&
                                    "WASD".IndexOf(((string)key)[0]) >= 0)
                                CompleteOrbitStop(ui,encounter,who,cleared,((string)key)[0],resumeChest,p=>trip.UnverifiedRouteAt=p);
                            else resumeChest(who);
                        },(raid,boss)=>{
                            var receipt=trip.RecordedLoot(raid,boss);
                            return receipt!=null && receipt.AllPersonalItemsClaimed();
                        },(who,stage)=>ui.SweepPersonal(trip,taskId,who,encounter.Dungeon,stage),trip.BeginInstanceReport);
                        if (encounter.Operation == "DungeonExitQuota")
                        {
                            trip.ClearPendingChest(LootDirectory, window.ToInt64());
                            if (trip.Outside) trip.FinishInstanceReport(true);
                            if (weeklyRoute && trip.Outside && options.ContainsKey("weekly_stage")) trip.WeeklyVisited.Add((string)options["weekly_stage"]);
                        }
                        if (proceed) return 1;
                        object hasLoot;
                        if (options.TryGetValue("has_loot_summary", out hasLoot) && Object.Equals(hasLoot, true))
                            trip.EnsureEmptyLoot(LootDirectory, taskId, window.ToInt64(), trip.Character, trip.Dungeon, NoWeeklyQuota);
                        DungeonLootDelivery.Finish(trip.LootReportPath, true);
                        if (weeklyRoute && (trip.BeforeQuota == 0 || trip.ExitQuota == 0))
                            BjxPeriodicTasks.Confirm(taskId, window, "chivalry", trip.Character);
                        return RoyaleClock.FinishDungeonPack(context, node);
                    }
                    string source = trip.Dungeon ?? label ?? String.Join("、", encounter.Areas);
                    bool finished = RunRecoverableEncounter(ui, encounter, trip, character =>{
                        if (source=="一之窟" && encounter.Boss=="芭德" && encounter.Cleared==8 && encounter.Total==9)
                            WaitForBadeEnding(ui,trip,character,true);
                        ui.CollectChest(trip, taskId, character, source, encounter.ChestOwner, label, encounter.Cleared + 1, encounter.Total);
                    });
                    if (finished && encounter.NearBossName!=null)
                        return RoyaleClock.SetDungeonNext(context,node,encounter.NearBossReached ? new[]{encounter.NearBossNode} : encounter.NearDefaultNext);
                    object quotaExit;
                    if (finished && weeklyRoute && trip.BeforeQuota>0 && trip.BeforeQuota<=780 &&
                        options.TryGetValue("weekly_quota_exit",out quotaExit) && trip.ClaimedStage!=null &&
                        trip.ClaimedStage.character==trip.Character && trip.ClaimedStage.dungeon==source &&
                        trip.ClaimedStage.cleared==encounter.Cleared+1 && trip.ClaimedStage.boss==encounter.ChestOwner &&
                        ReadInstanceTailQuota(ui,trip.Character,encounter)==0)
                        return RoyaleClock.SetDungeonNext(context,node,new[]{(string)quotaExit});
                    if (successNext == null) return finished ? (byte)1 : (byte)0;
                    return RoyaleClock.SetDungeonNext(context,node,finished ? successNext : new[] { trip.DeathReentryNode });
                }
                Action<string, string, string> collect = (character, dungeon, boss) => ui.RecordLoot(trip, taskId, character, dungeon, boss);
                int lastQuota = -1;
                Action<string, int> saveStart = (character, quota) => {
                    if (weeklyRoute && trip.Character != null && trip.Character != character)
                        throw new InvalidOperationException("周刷路线中途切换了角色");
                    trip.Character = character;
                    trip.BeforeQuota = lastQuota = quota;
                };
#if BJX_TEN_SOLO_PILOT
                bool completed = Run(ui, pilot: true, retryLimit: retryLimit, onVictory: collect, onQuotaRead: saveStart, onExitQuota: q => lastQuota = q, onEnter:trip.BeginInstanceReport, onEnd:trip.FinishInstanceReport);
#else
                bool completed = Run(ui, retryLimit: retryLimit, onVictory: collect, onQuotaRead: saveStart, onExitQuota: q => lastQuota = q, onEnter:trip.BeginInstanceReport, onEnd:trip.FinishInstanceReport);
#endif
                if (weeklyRoute && completed && !ui.Cancelled && lastQuota > 0)
                {
                    if (options.ContainsKey("weekly_stage")) trip.WeeklyVisited.Add((string)options["weekly_stage"]);
                    trip.Outside = true;
                    trip.ExitHeld = null;
                    trip.ExitQuota = lastQuota;
                    return 1;
                }
                if (completed && !ui.Cancelled)
                    trip.EnsureEmptyLoot(LootDirectory, taskId, window.ToInt64(), trip.Character, "十人单刷",
                        trip.BeforeQuota == 0 ? NoWeeklyQuota : NoVerifiedKills);
                trip.FinishInstanceReport(completed);
                DungeonLootDelivery.Finish(trip.LootReportPath, completed);
                if (weeklyRoute && completed && lastQuota == 0)
                {
                    BjxPeriodicTasks.Confirm(taskId, window, "chivalry", trip.Character);
                    return RoyaleClock.FinishDungeonPack(context, node);
                }
                return completed ? (byte)1 : (byte)0;
            }
        }
        catch (OperationCanceledException)
        {
            if (trip != null) { trip.FinishInstanceReport(false); DungeonLootDelivery.Finish(trip.LootReportPath, false); }
            Console.WriteLine("BJX 十人单刷已停止");
            return 0;
        }
        catch (Exception error)
        {
            if (trip != null) { trip.FinishInstanceReport(false); DungeonLootDelivery.Finish(trip.LootReportPath, false); }
            return BjxSessionActions.Fail(context, "十人单刷", error);
        }
    }
    private static string ResumeBoss(Dictionary<string, object> options, int cleared, int total)
    {
        if (cleared <= 0 || cleared > total) return null;
        object map, value;
        if (!options.TryGetValue("resume_chests", out map)) return null;
        var byProgress = map as Dictionary<string, object>;
        if (byProgress == null || !byProgress.TryGetValue(cleared.ToString(System.Globalization.CultureInfo.InvariantCulture), out value)) return null;
        var name = value as string;
        return name != null && System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[\u3400-\u9fff·]{1,24}\z") ? name : null;
    }
}

internal sealed partial class DungeonTrip { internal DungeonCardFeed Card; }

internal sealed class BjxMaaTenSoloUi : IBjxDungeonCardUi, IBjxDungeonEncounterUi, IBjxDungeonLootUi, IBjxDungeonMapCheck, IBjxDungeonFightCapture, IDungeonSushiProbe, IBjxShortcutScroll, IBjxPartyNameEvidence, IDisposable
{
    private readonly BjxMaaLoginUi ui;
    private readonly long window;
    private readonly string expectedBoss;
    private readonly int total;
    private readonly string dungeon;
    private readonly bool readFacing;
    internal bool ReadFirstRouteTerrain;
    internal bool TrackWeeklyTravel { set { ui.TrackWeeklyTravel=value; } }
    public DungeonCardFeed Card { get { return mapTrip == null ? null : mapTrip.Card; } }
    private BjxTenSoloFrame lastHud;
    private string lootBoss;
    private DungeonLootPage lootPage;
    private readonly DungeonTrip mapTrip;
    private string pickupItem;
    private DungeonLootPage pickupBefore;
    private DateTime pickupAt;

    public void ExpectPickup(string name)
    {
        pickupBefore=name==null ? null : lootPage;
        pickupItem=name;
        pickupAt=Now;
    }

    internal BjxMaaTenSoloUi(IntPtr context, IntPtr window, string expectedBoss = "巨型尖吻凤", int total = 6, bool scripted = false, string dungeon = null, string[] areas = null, DungeonTrip trip = null,
        bool rear = false, bool ranged = false, bool mountedNext = false)
    {
        ui = new BjxMaaLoginUi(context);
        this.window = window.ToInt64();
        this.expectedBoss = expectedBoss;
        mapTrip = trip;
        this.total = total;
        this.dungeon = dungeon;
        readFacing = rear;
        ui.ReadMountHud = mountedNext;
        ui.ReadAssistantDuringCombat = ranged || expectedBoss=="侯青";
        ui.TenSoloExpectedBoss = expectedBoss;
        ui.TenSoloDirectoryQuery = BjxTenSoloVision.DirectoryQuery(dungeon ?? "雷域大泽");
        ui.TenSoloAreas = trip != null && trip.DeathRecoveryArea != null && areas != null
            ? areas.Concat(trip.DeathRecoveryArea.Areas).Distinct().ToArray() : areas;
        ui.TenSoloScripted = scripted;
        if (trip != null) ui.TenSoloPortrait = trip.Portrait;
        if (trip!=null && trip.SelectedCompanions!=null) ExpectParty(trip.Character,trip.SelectedCompanions);
    }

    public void ExpectParty(string role,string[] companions)
    {
        ui.ExpectedPartyNames=new HashSet<string>(companions) { role };
    }

    public DateTime Now { get { return ui.Now; } }
    public bool Cancelled { get { return ui.Cancelled; } }
    public void Click(BjxLoginText target)
    {
        ui.Click(target);
        var f = lastHud;
        if (f == null || target == null) return;
        if (target == f.PathToNext) this.CardStep(f.Mounted == true ? DungeonActivity.Ride : DungeonActivity.Navigate);
        else if (target == f.BossFollow) this.CardStep(DungeonActivity.Follow);
        else if (target == f.Engage || target == f.PanelEngage) this.CardStep(DungeonActivity.Fight);
        else if (target == f.RestAtCamp) this.CardStep(DungeonActivity.Revive);
        else if (target == f.DungeonExit || target == f.ExitConfirm) this.CardStep(DungeonActivity.Exit);
        else if (target == f.SoloEntry || target == f.EnterConfirm) this.CardStep(DungeonActivity.Enter);
    }
    public void Fill(BjxLoginText target, string value) { ui.Fill(target, value); }
    public void ScrollRoster(bool down) { ui.ScrollTenSoloRoster(down); }
    public void ScrollShortcutSettings(bool down) { ui.ScrollPersonalLoot(down); }
    public void TapGameKey(char key)
    {
        ui.PressGameKey(key,"无法发送游戏按键 "+key);
        if (key=='T') ui.ReadMountCastUntil=DateTime.UtcNow.AddSeconds(4);
    }
    private string nextWalkingToast;
    public void ExpectWalkingToast(bool enabled) { nextWalkingToast = enabled ? "已开启自动前进" : "已关闭自动前进"; }
    public void Jump() { ui.PressGameKey(32, "无法按空格起跳"); }

    public BjxTenSoloFrame VerifyDungeonMap(string role, int progress, DungeonEncounter spec)
    {
        if (mapTrip == null || spec.Operation != "DungeonEnter" || spec.Dungeon != "一之窟" || spec.Total != 9) return null;
        var start=Capture();
        if (!BjxTenSoloTask.AtlasHud(start,role,progress,spec.Total)) return null;
        Log("BJX 正从原角色秘境界面打开大地图核对一之窟");
        Click(new BjxLoginText { Window=window, X=1768, Y=90, Width=24, Height=24, Text="小地图" });
        DateTime deadline=Now.AddSeconds(8);
        BjxTenSoloFrame map=null;
        bool panel=false,matched=false;
        do
        {
            if (Cancelled) throw new OperationCanceledException();
            Delay(350);
            map=Capture();
            panel|=map.AtlasPanelOpen;
            if (map.AtlasPanelOpen && map.AtlasDungeon==spec.Dungeon) { matched=true; break; }
        } while (Now<deadline);
        if (!panel) return null;
        return BjxTenSoloTask.RestoreAtlasHud(this,mapTrip,spec,map,role,progress,matched);
    }
    public DungeonSushiCast ReadSushiProbe(string role) { return ui.ReadSushiProbe(role); }
    public void HoldMovementKey(char key, int milliseconds) { ui.HoldDungeonMovementKey(key, milliseconds); }
    public void Delay(int milliseconds) { ui.Delay(milliseconds); }
    public void Log(string message) { ui.Log(message); }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);

    internal static long GameProcessStarted(long window)
    {
        uint pid;
        GetWindowThreadProcessId(new IntPtr(window), out pid);
        using (var process = System.Diagnostics.Process.GetProcessById((int)pid))
            return process.StartTime.ToUniversalTime().Ticks;
    }

    private DungeonTrip.PendingChest ChestContext(string role, string dungeon, string label, int cleared, int total)
    {
        return new DungeonTrip.PendingChest { character = role, dungeon = dungeon, package = label, window = window,
            process_started = GameProcessStarted(window), cleared = cleared, total = total };
    }

    internal void ResumeChest(DungeonTrip trip, long taskId, string role, string raid, string label, int cleared, int total, string expectedBoss)
    {
        var dir = Path.Combine(BjxSessionActions.Project, "debug", "dungeon-loot");
        var path = DungeonTrip.PendingPath(dir, window);
        var pending = File.Exists(path) ? trip.RestorePendingChest(dir, ChestContext(role, raid, label, cleared, total), expectedBoss) : null;
        if (pending!=null) trip.PendingFinalExitRunId=pending.FinalExitSource;
        if (raid=="一之窟" && cleared==9 && total==9) BjxTenSoloTask.WaitForBadeEnding(this,trip,role,false);
        if (pending == null)
        {
            if (expectedBoss != null && trip.RecordedLoot(raid, expectedBoss) == null)
            {
                Log("BJX 本内接续，核查个人掉落列表中" + expectedBoss + "宝箱的可领物品");
                trip.RecoveredChestThisEntry = CollectChest(trip, taskId, role, raid, expectedBoss, label, cleared, total, true);
            }
            return;
        }
        Log("BJX 接续同一角色和副本进度，复查" + pending.boss + "的个人宝箱");
        trip.RecoveredChestThisEntry = CollectChest(trip, taskId, role, raid, pending.boss, label, cleared, total);
    }

    internal bool CollectChest(DungeonTrip trip, long taskId, string role, string raid, string boss, string label, int cleared, int total, bool discover = false)
    {
        var directory = Path.Combine(BjxSessionActions.Project, "debug", "dungeon-loot");
        var context = ChestContext(role, raid, label, cleared, total);
        context.boss = boss;
        var previous = trip.RecordedLoot(raid,boss);
        var previousItems = previous == null || previous.items == null ? null : previous.items.Select(i=>i.Snapshot()).ToArray();
        bool picked = false;
        try { RecordLoot(trip, taskId, role, raid, boss, discover, () => picked = true); }
        finally
        {
            var record = trip.RecordedLoot(raid, boss);
            if (record != null && trip.LootReportPath != null && record.AdvancesPending(previousItems))
                trip.SavePendingChest(directory, context);
        }
        var latest = trip.RecordedLoot(raid, boss);
        if (latest != null && !latest.AllPersonalItemsClaimed())
            throw new InvalidOperationException(boss + "的个人宝箱尚有未核实拾取的物品，保留当前副本供接续");
        if (latest!=null) trip.ClaimedStage=context;
        if (latest != null && latest.status == "partial") Log("BJX 已核实" + boss + "个人宝箱全部领完，部分数量仍未核实");
        return picked && latest != null && latest.AllPersonalItemsClaimed();
    }

    internal bool SweepPersonal(DungeonTrip trip,long taskId,string role,string raid,int? cleared=null)
    {
        this.CardStep(DungeonActivity.Loot, dungeon: raid);
        Card.PersonalLoot("checking");
        Action<bool> scroll=ui.ScrollPersonalLoot;
        bool checkedList = false;
        try
        {
            bool pickedAny = DungeonLootReader.SweepPersonal(this,role,scroll,(boss,picked,clean)=>
                RecordLoot(trip,taskId,role,raid,boss,true,picked,scroll,clean),Log,()=>raid=="一之窟" ?
                    trip.BadeEndingReady && trip.FinalCaveLootClaimed(raid) : trip.CanConfirmEmptyList(role,raid,cleared));
            checkedList = true;
            return pickedAny;
        }
        finally { Card.PersonalLoot(checkedList ? "clear" : "pending"); }
    }

    internal void RecordLoot(DungeonTrip trip, long taskId, string character, string raid, string boss, bool discover = false, Action onPickup = null,
        Action<bool> scroll=null, Action onClean=null)
    {
        this.CardStep(DungeonActivity.Loot, dungeon: raid);
        if (scroll == null) Card.PersonalLoot("checking");
        var previous = trip.RecordedLoot(raid, boss);
        if (scroll==null && previous != null && previous.AllPersonalItemsClaimed())
        {
            if (trip.LootReportPath == null)
                trip.SaveLoot(Path.Combine(BjxSessionActions.Project, "debug", "dungeon-loot"), taskId, window, character, previous);
            Card.PersonalLoot("chest");
            Log("BJX 已承接" + boss + "的已拾取回执");
            Log("BJX_DUNGEON_LOOT_FILE " + trip.LootReportPath);
            return;
        }
        bool more=false, collected=false;
        try
        {
            DungeonLootReader.Collect(this, character, raid, boss, result =>
                trip.SaveLoot(Path.Combine(BjxSessionActions.Project, "debug", "dungeon-loot"), taskId, window, character, result), previous, discover, onPickup,
                scroll,onClean,scroll==null?(Action)(()=>more=true):null);
            collected=true;
        }
        finally
        {
            if (scroll == null)
            {
                var record = trip.RecordedLoot(raid,boss);
                Card.PersonalLoot(collected && record != null && record.AllPersonalItemsClaimed() ? "chest" : "pending");
            }
        }
        if (trip.RecordedLoot(raid, boss) != null) Log("BJX_DUNGEON_LOOT_FILE " + trip.LootReportPath);
        else if (discover) Log("BJX 本内接续未核实" + boss + "个人宝箱的可领物品，本轮没有新增掉落记录");
        if (more) SweepPersonal(trip,taskId,character,raid);
    }

    public DungeonLootPage ReadLoot(string character, string boss)
    {
        lootBoss = boss;
        lootPage = null;
        ui.ReadingDungeonLoot = true;
        try
        {
            var frame = Capture();
            if (frame.PlayerDead || frame.PlayerHealth <= 1)
                throw new InvalidOperationException("掉落读取时角色已重伤，停止操作");
            if (frame.Character != null && frame.Character != character)
                throw new InvalidOperationException("掉落读取时角色已改变，停止操作");
            if (frame.Character == null || !frame.PlayerHealth.HasValue) return null;
            if (lootPage == null) throw new InvalidOperationException("未识别掉落页面或秘境界面");
            lootPage.Character=character;
            lootPage.ApplySystemPickup(pickupBefore,pickupItem,pickupAt);
            if (frame.DungeonExit == null && lootPage.Close == null) return null;
            return lootPage;
        }
        finally { lootBoss = null; ui.ReadingDungeonLoot = false; }
    }

    public BjxTenSoloFrame Capture()
    {
        return ReadRaidFrame(null);
    }

    public BjxTenSoloFrame CaptureFightFrame(string character)
    {
        return ReadRaidFrame(dungeon=="一之窟" || mapTrip!=null && mapTrip.Dungeon=="一之窟" ? character : null);
    }

    private BjxTenSoloFrame ReadRaidFrame(string fightCharacter)
    {
        byte[] png;
        string toast = nextWalkingToast;
        nextWalkingToast = null;
        BjxLoginFrame frame = ui.CaptureForTenSolo(out png,toast,fightCharacter);
        if (frame.Window != window || frame.PasswordDialog || png == null || png.Length == 0)
            throw new InvalidOperationException("十人单刷需要已登录的无界主界面，当前窗口或画面无法确认");
        if (ui.TenSoloScripted && BjxTenSoloVision.AtlasPanel(frame))
        {
            using (var input=new MemoryStream(png,false))
            using (var pixels=new Bitmap(input))
            {
                var map=new BjxTenSoloFrame { AtlasPanelOpen=true, AtlasClose=BjxTenSoloVision.AtlasClose(frame),
                    AtlasDungeon=BjxTenSoloVision.YizhiAtlasFromImage(frame,pixels) ? "一之窟" : null };
                if (ReadFirstRouteTerrain && expectedBoss=="马英俊") BjxTenSoloVision.ReadTaijiMap(pixels,frame,map);
                return map;
            }
        }
        if (ui.TenSoloPortraitConflict)
        {
            if (mapTrip != null) mapTrip.MapProofRole = null;
            return new BjxTenSoloFrame();
        }
        using (var stream = new MemoryStream(png, false))
        using (var bitmap = new Bitmap(stream))
        {
            var result = BjxTenSoloVision.Analyze(bitmap, frame, expectedBoss, total, ui.TenSoloScripted, dungeon);
            if (ui.TrackWeeklyTravel && mapTrip!=null && mapTrip.Character!=null && result.Character==mapTrip.Character &&
                result.PlayerHealth>1 && !result.PlayerDead)
            {
                var seconds=BjxTenSoloVision.WeeklyTravelSeconds(frame);
                if (seconds.HasValue) mapTrip.WeeklyTravelUntil=Now.AddSeconds(seconds.Value);
            }
            if (ui.TenSoloScripted && total==9 && (dungeon=="一之窟" || mapTrip!=null && mapTrip.Dungeon=="一之窟") &&
                result.Character!=null && result.PlayerHealth>1 && !result.PlayerDead && result.DungeonExit!=null &&
                (result.PartyTab!=null || result.QuestTab!=null) && !result.BossMenuVisible && !result.BattleRecommendationVisible &&
                !result.ShortcutPanelVisible && !result.ShortcutEditorVisible && !DungeonLootPage.HasTitle(frame))
                result.PortraitInCombat=BjxTenSoloVision.ReadPortraitCombat(bitmap);
            if (ReadFirstRouteTerrain && result.Character!=null && result.DungeonExit!=null && result.BossesDefeated==0 &&
                result.PartyTab!=null && (result.TaijiMapOpen!=null || result.MinimapLabels!=null && result.MinimapLabels.Contains("一之窟")))
                result.FirstRouteTerrain=BjxTenSoloVision.ReadFirstRouteTerrain(bitmap);
            if (mapTrip != null) mapTrip.ApplyMapProof(result, Now);
            if ((ui.ReadMountHud || result.BossesDefeated==9 && total==9 && (dungeon=="一之窟" || mapTrip!=null && mapTrip.Dungeon=="一之窟")) &&
                result.Character!=null && result.DungeonExit!=null && result.PartyTab!=null)
            {
                bool wujingyuan=expectedBoss=="伍靖远" && total==9 && result.BossesDefeated==6;
                result.Mounted = BjxTenSoloVision.ReadMountHud(bitmap,frame,wujingyuan);
                if (wujingyuan && !result.Mounted.HasValue &&
                    !BjxTenSoloVision.OnFootSkillVisible(frame) && !BjxTenSoloVision.DismountSkillVisible(frame))
                    result.CombatSkillBar=BjxTenSoloVision.CombatSkillBarVisible(frame) ||
                        BjxTenSoloVision.PrimarySkillEnabled(bitmap,frame)==true;
            }
            if (frame.CapturedAt<=ui.ReadMountCastUntil && result.Character!=null && result.DungeonExit!=null)
                result.MountCast=BjxTenSoloVision.ReadMountCast(bitmap,frame);
            if (ui.TenSoloScripted && expectedBoss=="苏什" && total==9 && result.BossBar!=null)
            {
                double progress;
                result.SushiBossCasting=DungeonSushiCast.ReadBar(bitmap,out progress);
            }
            if (ui.TenSoloScripted && expectedBoss == "苏什" && total == 9 && result.BossesDefeated == 7 &&
                result.BossBar != null && result.DungeonExit != null && result.PlayerHealth > 0 && !result.PlayerDead &&
                !result.BattleRecommendationVisible)
            {
                result.SushiCast = DungeonSushiCast.Read(bitmap, frame, result.Character, result.BossDistance);
                if (result.SushiCast != null) result.SushiCast.ObservedAt = frame.CapturedAt;
                result.SushiLowerMarker = DungeonSushiCast.LowerMarkerNearBoss(frame,expectedBoss);
            }
            if ((ui.ReadAssistantDuringCombat || expectedBoss=="韦柔丝" && total==9) && result.BossBar != null)
                result.ArenaBoundaryWarning = DungeonCombatPosition.AtArenaBoundary(frame);
            if (readFacing && result.Character != null && result.BossBar != null && result.BossDistance <= 8 &&
                result.DungeonExit != null && result.PlayerHealth > 0 && !result.PlayerDead && !result.BossMenuVisible)
                result.Facing = DungeonGroundFacing.Read(bitmap);
            if (lootBoss != null) lootPage = DungeonLootPage.Read(bitmap, frame, lootBoss);
            if (ui.TenSoloScripted && result.Character != null)
            {
                string expectedRole=ui.TenSoloPortrait.Bound ?? ui.TenSoloPortrait.Expected;
                if (expectedRole!=null && result.Character!=expectedRole)
                    throw new InvalidOperationException("副本脚本运行期间角色已改变");
                if (result.PlayerHealth > 0 && !result.PlayerDead) ui.TenSoloPortrait.Bound = result.Character;
            }
            lastHud = result;
            if (Card != null && result.Character != null && result.PlayerHealth > 0 && !result.PlayerDead)
                Card.Observe(result.Character, result.DungeonExit == null ? null : result.BossesDefeated, total);
            return result;
        }
    }

    public void Dispose() { ui.Dispose(); }
}

internal sealed partial class BjxMaaLoginUi
{
    internal string TenSoloExpectedBoss = "巨型尖吻凤";
    internal string TenSoloDirectoryQuery = "雷域大泽";
    internal bool TenSoloScripted;
    internal ISet<string> ExpectedPartyNames;
    internal string[] TenSoloAreas;
    internal DungeonPortrait TenSoloPortrait = new DungeonPortrait();
    internal bool TenSoloPortraitConflict;
    internal bool ReadingDungeonLoot;
    internal bool ReadAssistantDuringCombat;
    internal bool ReadMountHud;
    internal bool ReadCaveGateInjury;
    internal DateTime ReadMountCastUntil;
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostKeyDown(IntPtr controller, int key);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostKeyUp(IntPtr controller, int key);
    internal void HoldDungeonMovementKey(char key, int milliseconds)
    {
        if ("WASD".IndexOf(key) < 0 || milliseconds < 60 || milliseconds > 1250) throw new ArgumentOutOfRangeException("milliseconds");
        Guard(true);
        if (inputWindow != window) throw new InvalidOperationException("位移前无法确认无界主窗口");
        if (Cancelled) throw new OperationCanceledException();
        try
        {
            if (MaaControllerWait(controller, MaaControllerPostKeyDown(controller, key)) != 3000) throw new InvalidOperationException("移动键按下失败");
            Delay(milliseconds);
        }
        finally
        {
            if (MaaControllerWait(controller, MaaControllerPostKeyUp(controller, key)) != 3000) throw new InvalidOperationException("移动键释放失败");
        }
    }
    internal BjxLoginFrame CaptureForTenSolo(out byte[] png, string walkingToast = null, string fightCharacter = null)
    {
        return CaptureCore(true, out png, tenSolo:true,walkingToast:walkingToast,fightCharacter:fightCharacter);
    }

    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaImageBufferGetRawData(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int MaaImageBufferChannels(IntPtr image);
    private DateTime nextSushiProbeMessage;

    private BjxLoginFrame ReadInjuredPortrait(IntPtr image,IntPtr detail,string role)
    {
        int channels=MaaImageBufferChannels(image);
        IntPtr raw=MaaImageBufferGetRawData(image);
        if ((channels!=3 && channels!=4) || raw==IntPtr.Zero ||
            !BjxTenSoloVision.HasInjuryBanner((x,y)=>{
                int i=(y*1920+x)*channels;
                return Color.FromArgb(Marshal.ReadByte(raw,i+2),Marshal.ReadByte(raw,i+1),Marshal.ReadByte(raw,i));
            })) return null;
        var f=new BjxLoginFrame{Window=window.ToInt64()};
        f.Texts.AddRange(ReadRegion(f,image,detail,165,10,208,73));
        f.Texts.AddRange(ReadRegion(f,image,detail,1620,51,78,48));
        f.Texts.AddRange(ReadRegion(f,image,detail,1521,822,398,56));
        f.Texts.AddRange(ReadRegion(f,image,detail,1535,1009,365,60));
        return BjxTenSoloVision.AtInjuredDungeonPortrait(f,role) ? f : null;
    }

    private void CheckFightInjury(IntPtr image,IntPtr detail,string role)
    {
        if (ReadInjuredPortrait(image,detail,role)==null) return;
        Log("BJX 右下重伤图案、本人头像气血及疗伤界面已核实，停止本次战斗");
        throw new DungeonInjuryException();
    }

    internal DungeonSushiCast ReadSushiProbe(string role)
    {
        if (!TenSoloScripted || TenSoloExpectedBoss!="苏什" || inputWindow!=window) return null;
        CheckInputTarget();
        IntPtr image=MaaImageBufferCreate(), detail=MaaStringBufferCreate();
        try
        {
            CaptureBoundGame(image);
            var words=new BjxLoginFrame { Window=window.ToInt64(), CapturedAt=DateTime.UtcNow };
            int channels=MaaImageBufferChannels(image);
            if (MaaImageBufferWidth(image)!=1920 || MaaImageBufferHeight(image)!=1080 || (channels!=3 && channels!=4)) return null;
            CheckFightInjury(image,detail,role);
            IntPtr raw=MaaImageBufferGetRawData(image);
            if (raw==IntPtr.Zero) return null;
            var line=new byte[144*channels];
            Marshal.Copy(IntPtr.Add(raw,(108*1920+926)*channels),line,0,line.Length);
            double fraction;
            if (!DungeonSushiCast.ReadBar(x=>Color.FromArgb(line[x*channels+2],line[x*channels+1],line[x*channels]),out fraction)) return null;
            IntPtr encoded=MaaImageBufferGetEncoded(image);
            byte[] png=new byte[checked((int)MaaImageBufferGetEncodedSize(image))];
            Marshal.Copy(encoded,png,0,png.Length);
            AddTenSoloEnlargedEvidence(words,png,detail,898,72,195,37);
            var label=DungeonSushiCast.ActiveLabel(words);
            if (label==null) return null;
            if (Environment.GetEnvironmentVariable("BJX_SESSION_CAPTURE")=="1") SaveDiagnosticFrame(image);
            AddTenSoloEnlargedEvidence(words,png,detail,120,0,290,85);
            if (!words.Texts.Any(t=>t.X>=120 && t.Y>=40 && t.Y+t.Height<=85 && t.Text.Contains("/")))
                AddTenSoloEnlargedEvidence(words,png,detail,153,43,194,32,keepRecognized:true);
            RecheckDungeonHudHealth(words,image,detail,png);
            AddTenSoloEnlargedEvidence(words,png,detail,680,2,410,49);
            words.Texts.AddRange(ReadRegion(words,image,detail,755,39,300,39));
            if (!BjxTenSoloVision.HasBossHealth(words))
                AddTenSoloEnlargedEvidence(words,png,detail,766,42,300,25,keepRecognized:true);
            words.Texts.AddRange(ReadRegion(words,image,detail,705,130,334,75));
            words.Texts.AddRange(ReadRegion(words,image,detail,728,487,462,92));
            if (label.Text==DungeonSushiCast.Broad)
            {
                AddTenSoloEnlargedEvidence(words,png,detail,1435,956,160,65);
                AddTenSoloEnlargedEvidence(words,png,detail,1630,1008,165,57);
            }
            using (var stream=new MemoryStream(png,false))
            using (var bitmap=new Bitmap(stream))
            {
                var hud=BjxTenSoloVision.Analyze(bitmap,words,"苏什",9,true,"一之窟");
                // Full HUD verification opens the three-second probe. An active named cast may extend it to six seconds.
                // Keep actor, HP, selected living boss, menu checks, cast bar and ground geometry on this SAME fresh frame.
                if (hud.Character!=role || hud.BossBar==null ||
                    !(hud.PlayerHealth>1) || !(hud.BossHealth>0) || hud.PlayerDead || hud.BossMenuVisible || hud.BattleRecommendationVisible)
                {
                    if (DateTime.UtcNow>=nextSushiProbeMessage)
                    {
                        bool named=words.Texts.Any(t=>t.Window==words.Window && t.Text==role && t.X>=120 && t.X+t.Width<=397 && t.Y>=2 && t.Y+t.Height<=55);
                        string missing=hud.Character!=role && (!named || hud.Character!=null) ? "本人姓名" : !(hud.PlayerHealth>1) || hud.PlayerDead ? "本人存活气血" :
                            hud.Character!=role ? "本人头像" :
                            hud.BossBar==null || !(hud.BossHealth>0) ? "苏什实名气血" : "战斗界面";
                        Log("BJX 苏什" + label.Text + "快帧未核实" + missing + "，等下一帧");
                        nextSushiProbeMessage=DateTime.UtcNow.AddSeconds(3);
                    }
                    return null;
                }
                var cast=DungeonSushiCast.Read(bitmap,words,role,hud.BossDistance);
                if (cast!=null) cast.ObservedAt=words.CapturedAt;
                return cast;
            }
        }
        finally { MaaStringBufferDestroy(detail); MaaImageBufferDestroy(image); }
    }

    private BjxLoginText CaptureWalkingToast(IntPtr image, IntPtr detail, string expected, ref DateTime capturedAt)
    {
        var probe = new BjxLoginFrame { Window = window.ToInt64() };
        DateTime deadline = capturedAt.AddMilliseconds(2400);
        while (true)
        {
            probe.Texts.Clear();
            probe.Texts.AddRange(ReadRegion(probe,image,detail,843,245,234,118));
            var found = BjxTenSoloVision.WalkingToast(probe,expected);
            if (found==null)
            {
                probe.Texts.Clear();
                probe.Texts.AddRange(ReadRegion(probe,image,detail,851,252,218,108).Where(t=>
                    t.Text==expected || expected=="已开启自动前进" && t.Text=="开启自动前进"));
                found=BjxTenSoloVision.WalkingToast(probe,expected);
            }
            if (found==null)
            {
                var region=new Rectangle(846,252,230,106);
                var tile=BjxLoginHudPixels.PrepareHudLabel(EncodedFrame(image),region,true);
                var masked=tile==null?null:ReadTenSoloImage(probe,tile,detail,region.Width*3+36,region.Height*3+36);
                if (masked!=null)
                {
                    probe.AddEnlargedHudEvidence(expected,region.X,region.Y,region.Width,region.Height,masked);
                    if (expected=="已开启自动前进")
                        probe.AddEnlargedHudEvidence("开启自动前进",region.X,region.Y,region.Width,region.Height,masked);
                }
                found=BjxTenSoloVision.WalkingToast(probe,expected);
            }
            if (found != null || DateTime.UtcNow >= deadline) return found;
            Delay(100);
            CheckInputTarget();
            CaptureBoundGame(image);
            capturedAt = DateTime.UtcNow;
            if (MaaImageBufferWidth(image) != 1920 || MaaImageBufferHeight(image) != 1080)
                throw new InvalidOperationException("自动行走提示采样期间游戏窗口尺寸已变化");
        }
    }

    internal bool TrackWeeklyTravel;
    private DateTime nextWeeklyTravelRead;

    private bool AddExactRegionText(BjxLoginFrame frame, IntPtr image, IntPtr detail, string label,
        int x, int y, int width, int height)
    {
        if (frame.Texts.Any(t => t.Text == label && t.X >= x && t.X < x + width && t.Y >= y && t.Y < y + height)) return true;
        var matches = ReadRegion(frame, image, detail, x, y, width, height).Where(t => t.Text == label).ToArray();
        frame.Texts.AddRange(matches);
        return matches.Length > 0;
    }
    private void AddTenSoloEvidence(BjxLoginFrame frame, IntPtr image, byte[] png, IntPtr detail, bool stoppingWalk)
    {
        if (TrackWeeklyTravel && Now>=nextWeeklyTravelRead && frame.TopLeftHudCandidate)
        {
            nextWeeklyTravelRead=Now.AddSeconds(30);
            AddTenSoloEnlargedEvidence(frame,png,detail,1565,795,91,91,keepRecognized:true);
        }
        TenSoloPortraitConflict = false;
        BjxTenSoloVision.RecheckShortcutCards(frame,(x,y,w,h) => ReadRegion(frame,image,detail,x,y,w,h));
        if (BjxTenSoloVision.IsDungeonDirectory(frame))
            using (var stream = new MemoryStream(png, false))
            using (var directory = new Bitmap(stream))
                BjxTenSoloVision.RecheckDirectoryQuery(frame, TenSoloDirectoryQuery, BjxTenSoloVision.DirectorySearchLeft(directory),
                    left => ReadRegion(frame,image,detail,left,15,283,63));
        if (ReadingDungeonLoot && !DungeonLootPage.HasTitle(frame))
            AddExactRegionText(frame,image,detail,"掉落列表",1216,10,174,49);
        if (ReadingDungeonLoot && DungeonLootPage.HasTitle(frame))
            DungeonLootPage.AddPanelEvidence(frame, ReadRegion(frame, image, detail, 1210, 0, 710, 1030));
        bool readingBoundLoot = ReadingDungeonLoot && TenSoloScripted && TenSoloPortrait != null &&
            DungeonLootPage.ConfirmedForRole(frame, TenSoloPortrait.Bound);
        BjxTenSoloVision.RecheckRosterName(frame, (x, y, w) => ReadRegion(frame, image, detail, x, y, w, 47),
            (x,y,w) => ReadTenSoloEnlargedRegion(frame,png,detail,x,y,w,47) ?? new List<BjxLoginText>());
        if (BjxTenSoloVision.IsRosterPage(frame))
            using (var stream = new MemoryStream(png,false))
            using (var roster = new Bitmap(stream))
                BjxTenSoloVision.RecheckRosterStamina(frame, (x,y,w,h) => ReadRegion(frame,image,detail,x,y,w,h),
                    (x,y) => BjxTenSoloVision.HasOwnedStaminaIcon(roster,x,y), (x,y) => BjxTenSoloVision.GreenSelection(roster,x,y));
        if (TenSoloScripted && frame.Texts.Any(t => t.Text.StartsWith("当前正在以单人模式进入", StringComparison.Ordinal) &&
            t.X >= 500 && t.Y >= 476 && t.Y + t.Height <= 542))
            AddExactRegionText(frame, image, detail, "确认", 1063, 758, 90, 55);
        bool party = frame.Texts.Any(t => t.Text == "全部" && t.X >= 286 && t.X < 367 && t.Y >= 158 && t.Y < 208);
        var progressIcon = TenSoloScripted ? BjxTenSoloVision.FindScriptProgressIcon(frame) : null;
        bool trackingHud=TenSoloScripted && BjxTenSoloVision.HasTrackingHud(frame);
        bool instance = party || progressIcon != null || trackingHud || frame.Texts.Any(t => (t.Text.StartsWith("通关进度", StringComparison.Ordinal) ||
            TenSoloScripted && t.Text.TrimStart('￥', '¥').TrimStart().StartsWith("通关进度", StringComparison.Ordinal)) &&
            t.X >= 73 && t.X < 300 && t.Y >= 157 && t.Y < 213);
        if (instance && !readingBoundLoot)
        {
            if (TenSoloScripted && frame.Texts.Any(t=>t.Text=="武学" && t.X>=1360 && t.X<1470 && t.Y>=310 && t.Y<386) &&
                frame.Texts.Any(t=>t.Text=="秘境" && t.X>=1640 && t.X<1760 && t.Y>=600 && t.Y<698))
            {
                AddExactRegionText(frame,image,detail,"背包",1800,174,110,79);
                AddExactRegionText(frame,image,detail,"X",1815,8,100,77);
            }
            if (TenSoloScripted)
                BjxTenSoloVision.RecheckDungeonExit(frame,()=>ReadRegion(frame,image,detail,1623,58,68,37),
                    ()=>AddWhiteHudLabel(frame,png,detail,"退出",new Rectangle(1624,62,65,34)));
            else AddExactRegionText(frame,image,detail,"退出",1620,50,77,58);
            bool finalCave=TenSoloScripted && TenSoloPortrait!=null && TenSoloPortrait.Bound!=null &&
                (TenSoloDirectoryQuery=="一之窟" || TenSoloExpectedBoss=="芭德") && BjxTenSoloVision.HasCaveEndingHud(frame);
            if (TenSoloPortrait!=null && (ReadMountHud && (party || BjxTenSoloVision.HasTrackingHud(frame)) || finalCave))
                RecheckDungeonHudHealth(frame,image,detail,png);
            if (TenSoloAreas != null)
            {
                if ((TenSoloAreas.Contains("一之窟") || TenSoloAreas.Contains("行苦窟")) && !BjxTenSoloVision.HasCompleteScriptArea(frame,TenSoloAreas))
                {
                    var local=ReadRegion(frame,image,detail,1733,158,100,26).Where(t=>
                        (t.Text=="一之窟" || t.Text=="行苦窟") && TenSoloAreas.Contains(t.Text)).ToArray();
                    if (local.Length==1 && ReadRegion(frame,image,detail,1742,158,84,26).Count(t=>t.Text==local[0].Text)==1)
                        frame.Texts.Add(local[0]);
                }
                if (!BjxTenSoloVision.HasCompleteScriptArea(frame, TenSoloAreas))
                    AddTenSoloEnlargedEvidence(frame, png, detail, 1700, 154, 168, 32, keepRecognized: true);
                if (!BjxTenSoloVision.HasCompleteScriptArea(frame, TenSoloAreas))
                    AddTenSoloEnlargedEvidence(frame, png, detail, 1705, 156, 145, 27, keepRecognized: true);
                if (!BjxTenSoloVision.HasCompleteScriptArea(frame, TenSoloAreas))
                    AddTenSoloEnlargedEvidence(frame, png, detail, 1715, 147, 126, 38, keepRecognized: true);
                Func<int,int,IEnumerable<BjxLoginText>> readMap=(scale,radius) => ReadSharpenedMap(frame,png,detail,scale,radius);
                BjxTenSoloVision.RecheckPaleMap(frame,TenSoloAreas,readMap);
                BjxTenSoloVision.RecheckNirvanaMap(frame,TenSoloAreas,readMap);
            }
            else if (!BjxTenSoloVision.HasLeiyuArea(frame))
                AddTenSoloEnlargedEvidence(frame, png, detail, 1715, 147, 126, 38, keepRecognized: TenSoloScripted);
            AddTenSoloShortcutEvidence(frame, image, detail, png);
            if (TenSoloScripted)
            {
                if (TenSoloExpectedBoss=="侯青")
                {
                    if (TenSoloAreas!=null && !BjxTenSoloVision.HasCompleteScriptArea(frame,TenSoloAreas))
                        frame.Texts.AddRange(ReadRegion(frame,image,detail,1680,148,190,39).Where(t=>t.Text=="甘露殿前" &&
                            t.X>=1705 && t.X+t.Width<=1850 && t.Y+t.Height<=185));
                    AddExactRegionText(frame,image,detail,"[F]",1240,370,85,66);
                    AddExactRegionText(frame,image,detail,"梁天火",1344,370,162,66);
                    AddExactRegionText(frame,image,detail,"侯青",665,285,630,265);
                    if (!frame.Texts.Any(t=>t.Text.StartsWith("梁天火") && t.Text.EndsWith("尺") && t.X>=700 && t.X<1040 && t.Y<61))
                        frame.Texts.AddRange(ReadRegion(frame,image,detail,700,2,340,59).Where(t=>t.Text.StartsWith("梁天火") && t.Text.EndsWith("尺")));
                }
                if (frame.Texts.Any(t => t.Text == "你可以原地疗伤或回营地休息" && t.X>=1510 && t.Y>=808 && t.Y+t.Height<=884))
                    AddExactRegionText(frame,image,detail,"回营地休息",1700,1010,188,50);
                if (!frame.Texts.Any(t => (t.Text == "已开启自动前进" || t.Text == "已关闭自动前进") && t.X >= 800 && t.Y >= 268 && t.Y < 345))
                    AddTenSoloEnlargedEvidence(frame, png, detail, 827, 283, 255, 45);
                BjxTenSoloVision.RecheckBossTitle(frame,TenSoloExpectedBoss,
                    () => AddTenSoloEnlargedEvidence(frame,png,detail,680,2,410,49));
                if (ReadMountHud && !BjxTenSoloVision.OnFootSkillVisible(frame) && !BjxTenSoloVision.DismountSkillVisible(frame))
                    AddExactRegionText(frame,image,detail,"下马[T]",1650,749,105,49);
                if (ReadMountHud && !BjxTenSoloVision.OnFootSkillVisible(frame) && !BjxTenSoloVision.DismountSkillVisible(frame))
                    AddTenSoloEnlargedEvidence(frame,png,detail,1610,625,195,65,keepRecognized:true);
                if (ReadMountHud && !BjxTenSoloVision.OnFootSkillVisible(frame) && !BjxTenSoloVision.DismountSkillVisible(frame))
                {
                    AddTenSoloEnlargedEvidence(frame,png,detail,1636,792,95,37,keepRecognized:true);
                    if (!BjxTenSoloVision.DismountSkillVisible(frame))
                        AddExactRegionText(frame,image,detail,"轻功[Shift]",1721,759,100,37);
                }
                if (ReadMountHud && !BjxTenSoloVision.OnFootSkillVisible(frame) && !BjxTenSoloVision.DismountSkillVisible(frame) &&
                    AddExactRegionText(frame,image,detail,"穹隆化生[1]",1680,923,144,44))
                    AddExactRegionText(frame,image,detail,"后撤[C]",1668,1001,130,48);
                if (frame.CapturedAt<=ReadMountCastUntil && !BjxTenSoloVision.HasMountCastTitle(frame))
                    frame.Texts.AddRange(ReadRegion(frame,image,detail,809,776,300,52).Where(t=>t.Text.StartsWith("骑乘")));
                if (!frame.TopLeftHudCandidate)
                    AddTenSoloEnlargedEvidence(frame, png, detail, 120, 0, 290, 85, keepRecognized: true);
                if (!party)
                {
                    if (trackingHud)
                        BjxTenSoloVision.RecheckFixedTracking(frame,progressIcon,()=>ReadRegion(frame,image,detail,113,165,161,46),
                            ()=>ReadRegion(frame,image,detail,215,172,55,35));
                    BjxTenSoloVision.ReadScriptTracking(frame, () => AddTenSoloEnlargedEvidence(frame, png, detail, 77, 158, 284, 106),
                        () => ReadRegion(frame, image, detail, 75, 156, 260, 63));
                    BjxTenSoloVision.AddScriptProgressSuffix(frame, () => ReadRegion(frame, image, detail, 175, 169, 102, 39));
                    Func<IEnumerable<BjxLoginText>> stopRow=null;
                    if (stoppingWalk && trackingHud)
                        stopRow=()=>ReadRegion(frame,image,detail,113,165,161,46);
                    BjxTenSoloVision.RecheckScriptProgressIcon(frame,progressIcon,
                        ()=>ReadRegion(frame,image,detail,75,156,260,63),stopRow);
                    if (TenSoloAreas!=null && TenSoloAreas.Contains("梭梭林营地"))
                        BjxTenSoloVision.RecheckCampProgress(frame, () => ReadRegion(frame,image,detail,75,156,260,63),
                            () => ReadRegion(frame,image,detail,175,169,102,39));
                }
            }
            bool swordEncounter = TenSoloScripted && TenSoloExpectedBoss == "钟不归";
            bool badeEncounter = TenSoloScripted && TenSoloExpectedBoss == "芭德";
            bool boss = !String.IsNullOrEmpty(TenSoloExpectedBoss) && frame.Texts.Any(t => (t.Text.StartsWith(TenSoloExpectedBoss, StringComparison.Ordinal) ||
                swordEncounter && t.Text.StartsWith("寒山剑", StringComparison.Ordinal)) &&
                t.X >= 660 && t.X < 805 && t.Y < 48);
            if (boss)
            {
                if (TenSoloScripted)
                    BjxTenSoloVision.RecheckBossHealth(frame, () => ReadRegion(frame,image,detail,755,39,300,39));
                if (!TenSoloScripted || !BjxTenSoloVision.HasBossHealth(frame))
                    AddTenSoloEnlargedEvidence(frame, png, detail, 766, 42, 300, 25);
                if (TenSoloScripted && TenSoloExpectedBoss == "苏什" && DungeonSushiCast.ActiveLabel(frame) == null)
                {
                    double fraction;
                    using (var stream = new MemoryStream(png, false))
                    using (var bitmap = new Bitmap(stream))
                        if (DungeonSushiCast.ReadBar(bitmap, out fraction))
                            AddTenSoloEnlargedEvidence(frame, png, detail, 898, 72, 195, 37, keepRecognized: true);
                }
                var cast = TenSoloExpectedBoss == "苏什" ? DungeonSushiCast.ActiveLabel(frame) : null;
                if (cast != null && cast.Text == DungeonSushiCast.Broad)
                {
                    if (!DungeonSushiCast.HasSpaceBinding(frame))
                        AddTenSoloEnlargedEvidence(frame,png,detail,1435,956,160,65,keepRecognized:true);
                    if (DungeonSushiCast.LeapLabel(frame)==null)
                        AddTenSoloEnlargedEvidence(frame,png,detail,1630,1008,165,57,keepRecognized:true);
                    if (!frame.Texts.Any(t=>t.Text==TenSoloPortrait.Bound && t.X>=945 && t.X+t.Width<=1100 && t.Y>=0 && t.Y+t.Height<=47))
                        AddTenSoloEnlargedEvidence(frame,png,detail,945,0,155,47,keepRecognized:true);
                }
                if (badeEncounter)
                    AddTenSoloEnlargedEvidence(frame,png,detail,960,0,143,47,keepRecognized:true);
                if (party || ReadAssistantDuringCombat || badeEncounter)
                {
                    AddTenSoloEnlargedEvidence(frame, png, detail, 1648, 529, 108, 38);
                }
            }
            else if (badeEncounter)
                AddTenSoloEnlargedEvidence(frame,png,detail,1648,529,108,38);
            if (badeEncounter)
                BjxTenSoloVision.RecheckBadeAssistantLabel(frame,() => ReadTenSoloEnlargedRegion(frame,png,detail,1663,533,78,31));
            if (!boss || swordEncounter)
                BjxTenSoloVision.RecheckTargetButton(frame,() => ReadRegion(frame,image,detail,1781,530,98,36),
                    () => ReadTenSoloEnlargedRegion(frame,png,detail,1792,537,64,26),
                    () => ReadRegion(frame,image,detail,1792,537,64,26));
            if (TenSoloScripted && !BjxTenSoloVision.UpperBattleControls(frame))
            {
                if (!BjxTenSoloVision.LowerTargetButton(frame) &&
                    !AddExactRegionText(frame,image,detail,"[Tab]",1834,585,64,33))
                    AddTenSoloEnlargedEvidence(frame,png,detail,1834,585,64,33,keepRecognized:true);
                if (BjxTenSoloVision.LowerTargetButton(frame) && !BjxTenSoloVision.LowerAssistantButton(frame))
                    AddTenSoloEnlargedEvidence(frame,png,detail,1738,586,84,33,keepRecognized:true);
            }
        }
        if (TenSoloScripted)
            TenSoloPortraitConflict = !BjxTenSoloVision.CheckScriptPortraitName(frame, TenSoloPortrait,
                () => ReadRegion(frame, image, detail, 122, 2, 270, 51),
                () => ReadRegion(frame, image, detail, 155, 18, 182, 37), first => {
                    int width = Math.Min(264, Math.Max(140, first.Width + 50));
                    return ReadRegion(frame, image, detail, 245 - width / 2, 20, width, 30);
                });
        bool lootList=TenSoloScripted && DungeonLootPage.HasTitle(frame);
        if (TenSoloScripted && (!instance || lootList))
        {
            string role=TenSoloPortrait.Bound ?? TenSoloPortrait.Expected;
            Func<BjxLoginText> whiteName=null;
            if (!instance && !lootList && TenSoloPortrait.Bound!=null)
                whiteName=()=>{
                    var names=new BjxLoginFrame{Window=frame.Window};
                    AddWhiteHudLabel(names,png,detail,role,new Rectangle(124,12,262,41),requireUnique:true);
                    return names.Texts.SingleOrDefault();
                };
            if (role!=null && (TenSoloPortraitConflict || !frame.Texts.Any(t=>t.Text==role && t.X>=120 && t.X+t.Width<=397 && t.Y>=2 && t.Y+t.Height<=55)) &&
                BjxTenSoloVision.RecheckCrowdedPortrait(frame,role,(x,y,w,h)=>ReadRegion(frame,image,detail,x,y,w,h),lootList,whiteName))
                TenSoloPortraitConflict=false;
            if (lootList && !TenSoloPortraitConflict) RecheckDungeonHudHealth(frame,image,detail,png);
            if (!readingBoundLoot && !instance && role!=null && frame.TopLeftHudCandidate) ReadShortcutSwitch(frame,image,detail,true);
        }
        if (readingBoundLoot) return;
        if (!instance && BjxTenSoloVision.NeedsTenSoloWorldHudCrop(frame))
        {
            AddTenSoloEnlargedEvidence(frame, png, detail, 1388, 54, 305, 49, keepRecognized: true);
            BjxTenSoloVision.RecheckWorldHudSlots(frame, (label, region) => {
                var direct = ReadRegion(frame,image,detail,region.X,region.Y,region.Width,region.Height)
                    .Where(t => t.Text == label && t.Window == frame.Window && region.Contains(new Rectangle(t.X,t.Y,t.Width,t.Height))).Take(2).ToList();
                if (direct.Count > 0) {
                    if (direct.Count == 1) frame.Texts.Add(direct[0]);
                    return;
                }
                AddWhiteHudLabel(frame,png,detail,label,region);
            });
        }
        if (party && TenSoloScripted)
        {
            AddTenSoloEnlargedEvidence(frame, png, detail, 80, 208, 290, 272);
            AddTenSoloEnlargedEvidence(frame, png, detail, 20, 321, 62, 42);
            using (var stream = new MemoryStream(png,false))
            using (var bitmap = new Bitmap(stream))
            {
                var broad=new Lazy<List<BjxLoginText>>(()=>ReadWhitePartyNames(frame,png,detail,new Rectangle(89,225,188,239)));
                var tight=new Lazy<List<BjxLoginText>>(()=>ReadWhitePartyNames(frame,png,detail,new Rectangle(92,230,183,228)));
                BjxTenSoloVision.RecheckPartyNames(bitmap,frame,(x,y,w,h) => ReadRegion(frame,image,detail,x,y,w,h),
                    (x,y,w,h) => ReadTenSoloEnlargedRegion(frame,png,detail,x,y,w,h) ?? new List<BjxLoginText>(),
                    ExpectedPartyNames,tighter=>tighter?tight.Value:broad.Value);
            }
        }
        else if (party) AddTenSoloEnlargedEvidence(frame, png, detail, 23, 157, 345, 312);
        if (instance && BjxTenSoloVision.NeedsLeiyuNpcCrop(frame))
            AddTenSoloEnlargedEvidence(frame, png, detail, 1260, 364, 272, 73);
        if (frame.Texts.Any(t => t.Text.Contains("巨型尖吻凤") && t.X >= 1250 && t.Y >= 650 && t.Y < 724))
            AddTenSoloEnlargedEvidence(frame, png, detail, 1290, 657, 420, 82);
    }
    private void RecheckDungeonHudHealth(BjxLoginFrame frame,IntPtr image,IntPtr detail,byte[] png)
    {
        string role=TenSoloPortrait.Bound ?? TenSoloPortrait.Expected;
        BjxTenSoloVision.RecheckWalkingHealth(frame,role,()=>ReadRegion(frame,image,detail,160,44,177,30));
        BjxTenSoloVision.RecheckWalkingHealth(frame,role,()=>{
            var region=new Rectangle(171,44,153,33);
            var result=new BjxLoginFrame{Window=frame.Window};
            byte[] tile=BjxLoginHudPixels.PrepareHudLabel(png,region,true);
            if (tile==null) return result.Texts;
            var words=ReadTenSoloImage(frame,tile,detail,region.Width*3+36,region.Height*3+36);
            if (words!=null && words.Count==1)
                result.AddEnlargedHudEvidence(words[0].Text,region.X,region.Y,region.Width,region.Height,words);
            return result.Texts;
        });
    }

    private List<BjxLoginText> ReadWhitePartyNames(BjxLoginFrame frame,byte[] png,IntPtr detail,Rectangle region)
    {
        var result=new BjxLoginFrame{Window=frame.Window};
        byte[] tile=BjxLoginHudPixels.PrepareHudLabel(png,region,true);
        if (tile==null || ExpectedPartyNames==null) return result.Texts;
        var observed=ReadTenSoloImage(frame,tile,detail,region.Width*3+36,region.Height*3+36);
        if (observed!=null)
            foreach (string name in ExpectedPartyNames)
                result.AddEnlargedHudEvidence(name,region.X,region.Y,region.Width,region.Height,observed);
        return result.Texts;
    }

    private void AddWhiteHudLabel(BjxLoginFrame frame, byte[] png, IntPtr detail, string label, Rectangle region, bool requireUnique=false)
    {
        byte[] tile = BjxLoginHudPixels.PrepareHudLabel(png, region, true);
        if (tile == null) return;
        var words = ReadTenSoloImage(frame, tile, detail, region.Width * 3 + 36, region.Height * 3 + 36);
        if (words != null && (!requireUnique || words.Count==1))
            frame.AddEnlargedHudEvidence(label, region.X, region.Y, region.Width, region.Height, words);
    }
    private void ReadShortcutSwitch(BjxLoginFrame frame,IntPtr image,IntPtr detail,bool preflight=false)
    {
        if (BjxTenSoloVision.ShortcutSwitchButton(frame)!=null ||
            AddExactRegionText(frame,image,detail,"切换",10,876,62,36) ||
            AddExactRegionText(frame,image,detail,"切换",8,864,72,48) || !preflight) return;
        if (!AddExactRegionText(frame,image,detail,"切换",8,913,72,167))
            for (int slot=1;slot<=3;slot++)
                if (AddExactRegionText(frame,image,detail,"切换",12,876+56*slot,56,30)) break;
    }

    private void AddTenSoloShortcutEvidence(BjxLoginFrame frame, IntPtr image, IntPtr detail, byte[] png)
    {
        ReadShortcutSwitch(frame,image,detail);
        BjxTenSoloVision.RecheckHudSlots(frame,(x,y,w,h) => ReadRegion(frame,image,detail,x,y,w,h),
            TenSoloScripted ? (Action<int>)(y => AddTenSoloEnlargedEvidence(frame,png,detail,8,y,70,37)) : null);
    }
    private void AddTenSoloEnlargedEvidence(BjxLoginFrame frame, byte[] png, IntPtr detail,
        int left, int top, int width, int height, bool keepRecognized = false)
    {
        var words = ReadTenSoloEnlargedRegion(frame,png,detail,left,top,width,height);
        if (words == null) return;
        if (!keepRecognized)
            frame.Texts.RemoveAll(t => t.X >= left && t.X + t.Width <= left + width &&
                t.Y >= top && t.Y + t.Height <= top + height);
        foreach (var word in words)
        {
            if (keepRecognized) BjxTenSoloVision.ReplaceNearbyReading(frame, word);
            else frame.Texts.Add(word);
        }
    }

    private List<BjxLoginText> ReadTenSoloEnlargedRegion(BjxLoginFrame frame, byte[] png, IntPtr detail,
        int left, int top, int width, int height)
    {
        // Read tiny party, NPC, minimap and world HUD glyphs at 2× from the exact screenshot.
        byte[] enlarged;
        using (var input = new MemoryStream(png, false))
        using (var source = new System.Drawing.Bitmap(input))
        using (var output = new MemoryStream())
        using (var crop = new System.Drawing.Bitmap(width * 2, height * 2))
        using (var graphics = System.Drawing.Graphics.FromImage(crop))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(source, new System.Drawing.Rectangle(0, 0, crop.Width, crop.Height),
                left, top, width, height, System.Drawing.GraphicsUnit.Pixel);
            crop.Save(output, System.Drawing.Imaging.ImageFormat.Png);
            enlarged = output.ToArray();
        }
        var words = ReadTenSoloImage(frame,enlarged,detail,width*2,height*2);
        if (words != null)
        {
            foreach (BjxLoginText word in words)
            {
                word.X = left + word.X / 2;
                word.Y = top + word.Y / 2;
                word.Width = (word.Width + 1) / 2;
                word.Height = (word.Height + 1) / 2;
            }
        }
        return words;
    }

    private List<BjxLoginText> ReadTenSoloImage(BjxLoginFrame frame,byte[] encoded,IntPtr detail,int w,int h)
    {
        IntPtr localImage = MaaImageBufferCreate();
        GCHandle pinned = GCHandle.Alloc(encoded, GCHandleType.Pinned);
        try
        {
            if (MaaImageBufferSetEncoded(localImage,pinned.AddrOfPinnedObject(),(ulong)encoded.Length)==0) return null;
            return ReadRegion(frame,localImage,detail,0,0,w,h);
        }
        finally { pinned.Free(); MaaImageBufferDestroy(localImage); }
    }

    private IEnumerable<BjxLoginText> ReadSharpenedMap(BjxLoginFrame frame,byte[] png,IntPtr detail,int scale,int radius)
    {
        using (var input = new MemoryStream(png,false))
        using (var source = new Bitmap(input))
        using (var label = BjxTenSoloVision.SharpenMapLabel(source,scale,radius))
        using (var output = new MemoryStream())
        {
            label.Save(output,System.Drawing.Imaging.ImageFormat.Png);
            var words = ReadTenSoloImage(frame,output.ToArray(),detail,label.Width,label.Height);
            if (words == null) return new BjxLoginText[0];
            foreach (var word in words)
            {
                word.X=1700+(word.X-12)/scale;
                word.Y=153+(word.Y-12)/scale;
                word.Width=(word.Width+scale-1)/scale;
                word.Height=(word.Height+scale-1)/scale;
            }
            return words;
        }
    }

    internal void ScrollTenSoloRoster(bool down)
    {
        Guard(true);
        if (inputWindow != window) throw new InvalidOperationException("登录弹窗中不滚动秘境召请列表");
        int start = down ? 688 : 516;
        int end = down ? 516 : 688;
        if (MaaControllerWait(controller, MaaControllerPostSwipe(controller, 982, start, 982, end, 800)) != 3000)
            throw new InvalidOperationException("秘境召请列表滚动失败");
    }

    internal void ScrollPersonalLoot(bool down)
    {
        Guard(true);
        if (inputWindow!=window) throw new InvalidOperationException("当前窗口无法滚动个人拾取列表");
        int start=down?775:505, end=down?505:775;
        if (MaaControllerWait(controller,MaaControllerPostSwipe(controller,1500,start,1500,end,520))!=3000)
            throw new InvalidOperationException("个人拾取列表滚动失败");
    }
}

using System;
using System.Collections.Generic;

internal sealed class DungeonTrips
{
    // The Agent creates a new remote tasker pointer for each callback. The task
    // ID and bound window stay the same from the first node to the last.
    private readonly Dictionary<long, DungeonTrip> byTask = new Dictionary<long, DungeonTrip>();
    private readonly Dictionary<IntPtr, long> byWindow = new Dictionary<IntPtr, long>();

    internal DungeonTrip Get(long taskId, IntPtr window)
    {
        if (taskId <= 0 || window == IntPtr.Zero) throw new InvalidOperationException("无法确认副本任务编号和绑定窗口");
        lock (byTask)
        {
            DungeonTrip trip;
            long previous;
            if (byTask.TryGetValue(taskId, out trip))
            {
                if (!byWindow.TryGetValue(window, out previous) || previous != taskId)
                    throw new InvalidOperationException("副本脚本的绑定窗口已改变");
                return trip;
            }
            if (byWindow.TryGetValue(window, out previous)) byTask.Remove(previous);
            byWindow[window] = taskId;
            return byTask[taskId] = new DungeonTrip();
        }
    }
}

internal sealed partial class DungeonTrip
{
    internal readonly HashSet<string> WeeklyVisited=new HashSet<string>(StringComparer.Ordinal);
    internal DateTime? WeeklyTravelUntil;

    internal string NextWeeklyStage(object[] stages,int remaining,int? travelSeconds=null)
    {
        if (remaining<=0) return "Weekly.Finish";
        string first=null,best=null;
        decimal bestRate=0;
        foreach (Dictionary<string,object> stage in stages)
        {
            string node=(string)stage["node"];
            if (WeeklyVisited.Contains(node)) continue;
            if (first==null) first=node;
            object raw;
            if (remaining>260 || !stage.TryGetValue("tail",out raw)) continue;
            var estimate=(Dictionary<string,object>)raw;
            int seconds=(int)estimate["seconds"]+(travelSeconds ?? (int)estimate["cooldown"]);
            decimal rate=Math.Min(remaining,(int)estimate["points"])/(decimal)seconds;
            if (rate>bestRate) { bestRate=rate; best=node; }
        }
        return best ?? first ?? "Weekly.Finish";
    }
    internal string Character, Dungeon;
    internal string[] SelectedCompanions;
    internal readonly DungeonPortrait Portrait = new DungeonPortrait();
    internal int? BeforeQuota, BeforeHeld;
    internal int? ExitQuota, ExitHeld;
    internal bool Outside, RecoveredChestThisEntry;
    internal string PendingFinalExitRunId, FinalChestBoss;
    internal int DeathRetryLimit;
    internal int? NextPathProgress;
    internal int? ResumedProgress;
    internal int? UnverifiedRouteAt;
    internal string DeathReentryNode;
    internal DungeonEncounter DeathRecoveryArea;
    internal DungeonEncounter EnteredRaid;
    internal bool BadeEndingReady;
    internal DungeonEncounter NearBossPath;
    internal readonly Dictionary<int,int> DeathsAtProgress = new Dictionary<int,int>();
}

internal static partial class BjxTenSoloTask
{
    internal static bool AtlasHud(BjxTenSoloFrame frame,string role,int? progress,int total)
    {
        return frame.Character!=null && (role==null || frame.Character==role) && !frame.PlayerDead && frame.PlayerHealth>1 &&
            frame.DungeonExit!=null && frame.BossesDefeated.HasValue && frame.BossesDefeated>=0 && frame.BossesDefeated<=total &&
            (!progress.HasValue || frame.BossesDefeated==progress) && (frame.PathToNext!=null ||
            frame.BossesDefeated==total && (frame.PartyTab!=null || frame.RaidProgressVisible)) &&
            !frame.BossMenuVisible && !frame.BattleRecommendationVisible && frame.CloseRoster==null && frame.ExitConfirm==null;
    }

    internal static BjxTenSoloFrame RestoreAtlasHud(IBjxDungeonEncounterUi ui,DungeonTrip trip,DungeonEncounter entry,
        BjxTenSoloFrame map,string role,int? progress,bool matched)
    {
        DateTime until=ui.Now.AddSeconds(12),nextClose=ui.Now;
        int attempts=0;
        do
        {
            if (ui.Cancelled) throw new OperationCanceledException();
            if (map.AtlasPanelOpen && attempts<3 && ui.Now>=nextClose)
            {
                if (map.AtlasClose!=null) ui.Click(map.AtlasClose);
                else ui.TapGameKey((char)27);
                attempts++;
                nextClose=ui.Now.AddSeconds(2);
            }
            ui.Delay(300);
            map=Capture(ui);
            if (map.AtlasPanelOpen) continue;
            if (role!=null && map.Character!=null && map.Character!=role || map.PlayerDead || IsMain(map)) return null;
            if (!AtlasHud(map,role,progress,entry.Total)) continue;
            if (!matched) { ui.Log("BJX 已关闭不匹配的大地图，已回到原角色的秘境界面"); return null; }
            trip.MapProofRole=map.Character;
            trip.MapProofProgress=map.BossesDefeated.Value;
            trip.MapProofUntil=ui.Now.AddMinutes(5);
            map.MapVerifiedDungeon=entry.Dungeon;
            ui.Log("BJX 已由地图题字与地标核实"+entry.Dungeon+"，已返回"+map.Character+"的 "+map.BossesDefeated+"/"+entry.Total+" 秘境界面");
            return map;
        } while (ui.Now<until);
        ui.Log("BJX 关闭大地图后未核实角色和秘境进度");
        return null;
    }

    internal static int? ReadInstanceTailQuota(IBjxDungeonEncounterUi ui,string role,DungeonEncounter spec)
    {
        Func<BjxTenSoloFrame,bool> hud=f=>AtlasHud(f,role,spec.Cleared+1,spec.Total) && AtEncounter(f,spec);
        var stage=WaitFor(ui,f=>hud(f) && f.TrackingMenu!=null,3);
        if (stage==null) return null;
        ui.Click(stage.TrackingMenu);
        var menu=WaitFor(ui,f=>f.Character==role && f.PlayerHealth>1 && f.MenuProgress==spec.Cleared+1 &&
            f.MenuBag!=null && f.CombatMenuClose!=null,6);
        if (menu==null)
        {
            if (hud(Capture(ui))) return null;
            throw new InvalidOperationException("本内查币未能核实菜单或原角色进度，保留已领进度");
        }
        ui.Click(menu.MenuBag);
        var bag=ReadOpenBag(ui) ?? WaitFor(ui,f=>f.BagClose!=null,3);
        if (bag==null || bag.BagClose==null) throw new InvalidOperationException("无法核实本内背包，保留已领进度");
        ui.Click(bag.BagClose);
        var back=EncounterWait(ui,role,f=>hud(f) || f.CombatMenuClose!=null && f.MenuProgress==spec.Cleared+1,8,"本内查币后的原角色");
        if (!hud(back)) { ui.Click(back.CombatMenuClose); EncounterWait(ui,role,hud,8,"查币后返回原本进度"); }
        if (bag.WeeklyRemaining.HasValue) ui.Log("BJX 本内领箱后周余 "+bag.WeeklyRemaining.Value+
            (bag.WeeklyRemaining==0 ? "，转退本复核" : "，继续同本下一关"));
        return bag.WeeklyRemaining;
    }

    internal static bool RunRecoverableEncounter(IBjxDungeonEncounterUi ui, DungeonEncounter spec, DungeonTrip trip, Action<string> victory)
    {
        if (spec.RidePath && !trip.Outside && trip.EnteredRaid!=null && trip.EnteredRaid.Dungeon==trip.Dungeon &&
            trip.EnteredRaid.Total==spec.Total)
            spec.RouteEntry=trip.EnteredRaid;
        if (trip.DeathRecoveryArea != null && !spec.InPlace && (spec.Operation == "DungeonPath" || spec.Operation == "DungeonBoss"))
        {
            spec.RouteOrigin = trip.DeathRecoveryArea.RouteOrigin;
            if (trip.Dungeon==trip.DeathRecoveryArea.Dungeon && spec.Total==trip.DeathRecoveryArea.Total)
                spec.RouteEntry=trip.DeathRecoveryArea;
        }
        bool arrivingFromPath = spec.Operation == "DungeonBoss" && !spec.InPlace && trip.Character != null &&
            trip.NextPathProgress == spec.Cleared;
        spec.ResumeOrbitAtTarget=spec.Orbit && trip.ResumedProgress==spec.Cleared && trip.Character!=null;
        if (trip.ResumedProgress.HasValue && spec.Cleared>=trip.ResumedProgress) trip.ResumedProgress=null;
        trip.NextPathProgress = null;
        try
        {
            int? before = trip.UnverifiedRouteAt;
            spec.VerifyRouteAfterStop = before == spec.Cleared;
            Action<int> requireRoute = trip.DeathRetryLimit > 0 ? (Action<int>)(p=>trip.UnverifiedRouteAt=p) : null;
            bool finished = RunEncounter(ui,spec,trip.Character,victory,trip.DeathRetryLimit > 0,arrivingFromPath,requireRoute,trip);
            if (finished && spec.Operation == "DungeonPath" && !spec.NearBossReached) trip.NextPathProgress = spec.Cleared + 1;
            if (finished && before.HasValue && trip.UnverifiedRouteAt==before && spec.Cleared>=before &&
                (spec.Operation=="DungeonBoss" || spec.Operation=="DungeonVictory" || spec.Operation=="DungeonPath" && spec.VerifyRouteAfterStop))
                trip.UnverifiedRouteAt=null;
            return finished;
        }
        catch (InvalidOperationException)
        {
            if (trip.DeathRetryLimit == 0 || trip.DeathRecoveryArea == null || ui.Cancelled) throw;
            var frame = Capture(ui);
            if (frame.Character != trip.Character || !frame.PlayerDead || !frame.InjuryMenuVisible ||
                !AtEncounter(frame,trip.DeathRecoveryArea)) throw;
            RecoverDungeonDeath(ui,trip,trip.Character,spec.Cleared);
            return false;
        }
    }

    internal static bool RunDungeonBoundary(IBjxDungeonEncounterUi ui, DungeonEncounter spec, DungeonTrip trip, bool weeklyRoute = false,
        Action<string, int, bool> onResume = null,Func<string,string,bool> chestClaimed=null,Func<string,int,bool> sweepPersonal=null,
        Action<string,string> onEntered=null)
    {
        bool canRecover = spec.Operation == "DungeonEnter" && spec.DeathRetries > 0 && !weeklyRoute;
        trip.NextPathProgress = null;
        BjxTenSoloFrame last = null;
        Func<BjxTenSoloFrame,bool> boundaryHud = f => {
            last = f;
            return f.CloseRoster==null && (canRecover && f.AtlasPanelOpen && f.AtlasDungeon==spec.Dungeon ||
                f.Character != null && (f.PlayerHealth > 0 && !f.PlayerDead && (IsMain(f) || f.DungeonExit != null) ||
                canRecover && f.PlayerDead && f.InjuryMenuVisible && AtEncounter(f,spec)));
        };
        bool coldEntry=spec.Operation=="DungeonEnter" && trip.Character==null;
        Func<BjxTenSoloFrame,bool> injuredParty=f=>coldEntry && canRecover && f.PlayerDead && f.InjuryMenuVisible &&
            f.Character!=null && f.DungeonExit!=null && !f.BossesDefeated.HasValue && f.QuestTab!=null;
        var current=WaitFor(ui,f=>boundaryHud(f) || coldEntry && f.UnsubmittedRosterClose!=null || injuredParty(f));
        if (current!=null && injuredParty(current))
        {
            string injuredCharacter=current.Character;
            if (trip.Portrait.Bound!=null && trip.Portrait.Bound!=injuredCharacter)
                throw new InvalidOperationException("重伤界面的角色与接续角色不同");
            ui.Click(current.QuestTab);
            ui.Log("BJX 已从重伤队伍页打开任务追踪，核实当前进度后再回营");
            current=WaitFor(ui,f=>f.Character==injuredCharacter && f.BossesDefeated.HasValue && boundaryHud(f),12);
        }
        if (current!=null && current.UnsubmittedRosterClose!=null)
        {
            var confirmed=Capture(ui);
            if (confirmed.UnsubmittedRosterClose==null || confirmed.SelectionCount!=current.SelectionCount)
                throw new InvalidOperationException("未提交的召请页发生变化，无法确认关闭入口");
            ui.Click(confirmed.UnsubmittedRosterClose);
            ui.Log("BJX 已关闭上次未提交的召请页，正在重新核对角色和秘境进度");
            current=WaitFor(ui,f=>boundaryHud(f) && f.Character!=null && f.DungeonExit!=null,12);
            if (current!=null && trip.Portrait.Bound!=null && current.Character!=trip.Portrait.Bound)
                throw new InvalidOperationException("关闭召请页后角色与本次任务不同");
        }
        if (current!=null && current.AtlasPanelOpen)
        {
            ui.Log("BJX 已认出当前打开的"+spec.Dungeon+"大地图，关闭后核对角色和现有进度");
            current=RestoreAtlasHud(ui,trip,spec,current,trip.Character ?? trip.Portrait.Bound,null,true);
        }
        if (current == null) throw new InvalidOperationException("无法确认秘境内外或角色身份" + DungeonHudEvidence(last));
        string character = current.Character;
        bool arrivedInjured = current.PlayerDead;
        if (canRecover && (trip.Character != null && trip.Character != character ||
            trip.Portrait.Bound != null && trip.Portrait.Bound != character))
            throw new InvalidOperationException("重试任务与当前角色不符");
        if (spec.Operation == "DungeonEnter")
        {
            if (trip.Character!=character || trip.Dungeon!=spec.Dungeon || trip.Outside || IsMain(current))
                trip.SelectedCompanions=null;
            if (trip.Dungeon != spec.Dungeon || trip.Outside) { trip.DeathsAtProgress.Clear(); trip.BadeEndingReady=false; }
            trip.DeathRetryLimit = canRecover ? spec.DeathRetries : 0;
            trip.DeathRecoveryArea = canRecover ? spec : null;
            if (current.PlayerDead)
                current = RecoverDungeonDeath(ui,trip,character,null);
        }
        if (weeklyRoute && trip.Character != null && trip.Character != character)
            throw new InvalidOperationException("周刷路线中途切换了角色");
        bool outside = IsMain(current);
        bool terminalMap=spec.Operation=="DungeonExitQuota" && !weeklyRoute && trip.Character==character &&
            !trip.Outside && trip.Dungeon==spec.Dungeon && trip.DeathRecoveryArea!=null &&
            trip.DeathRecoveryArea.Dungeon==spec.Dungeon && trip.DeathRecoveryArea.Total==spec.Total;
        if (terminalMap) spec.RouteEntry=trip.DeathRecoveryArea;
        if (weeklyRoute && trip.Character == null && !outside)
            throw new InvalidOperationException("请从副本外启动周刷路线，以便先核对本周侠行点额度");
        if ((spec.Operation=="DungeonEnter" || terminalMap) && !outside && current.DungeonExit!=null && !current.BossesDefeated.HasValue &&
            current.QuestTab!=null && current.PartyTab==null && current.ActiveParty!=null && current.ActiveParty.Length>0 &&
            current.ActiveParty[0]==character && !current.PlayerDead && current.PlayerHealth>1 && !current.BossMenuVisible)
        {
            ui.Click(current.QuestTab);
            ui.Log("BJX 已从本人队伍页切回任务追踪，读取本内进度");
            current=EncounterWait(ui,character,f=>f.DungeonExit!=null && f.PlayerHealth>1 &&
                f.BossesDefeated.HasValue && f.PartyTab!=null,10,"本内任务追踪页与通关进度");
        }
        if ((spec.Operation=="DungeonEnter" || terminalMap && current.BossesDefeated==spec.Total) &&
            !outside && !AtEncounter(current,spec) && current.DungeonExit!=null &&
            current.BossesDefeated.HasValue && current.PlayerHealth>1 && !current.PlayerDead)
        {
            int seen=current.BossesDefeated.Value;
            ui.Log("BJX 已读到本人和本内进度 " + seen + "/" + spec.Total + "，正在复读小地图");
            var mapUi=ui as IBjxDungeonMapCheck;
            bool earlyMap=coldEntry && mapUi!=null && spec.Dungeon=="一之窟" && spec.Total==9 &&
                (seen==6 || seen==7) && AtlasHud(current,character,seen,spec.Total);
            Func<BjxTenSoloFrame,bool> knownMinimap=f=>{
                if (f.Character!=null && f.Character!=character || f.Character==character && f.PlayerDead)
                    throw new InvalidOperationException("复读小地图时角色已改变或重伤");
                return f.Character==character && f.PlayerHealth>1 && f.BossesDefeated==seen && AtEncounter(f,spec);
            };
            current=WaitFor(ui,knownMinimap,earlyMap ? 4 : 18);
            if (current==null && mapUi!=null) current=mapUi.VerifyDungeonMap(character,seen,terminalMap ? spec.RouteEntry : spec);
            if (current==null && earlyMap) current=WaitFor(ui,knownMinimap,14);
            if (current==null || current.Character!=character || current.PlayerHealth<=1 || !current.PlayerHealth.HasValue ||
                current.PlayerDead || current.DungeonExit==null || current.BossesDefeated!=seen)
                throw new InvalidOperationException("原角色和进度已识别，仍未核实"+spec.Dungeon+"的指定地图");
        }
        if (!outside && !AtEncounter(current, spec)) throw new InvalidOperationException("当前小地图不属于脚本指定的" + spec.Dungeon);
        bool sameTrip = trip.Character == character && trip.Dungeon == spec.Dungeon;
        if (spec.Operation == "DungeonExitQuota" && trip.Character != null && !sameTrip)
            throw new InvalidOperationException("秘境或角色与本次脚本的入本记录不同");
        if (!outside)
        {
            if (current.QuestTab != null)
            {
                ui.Click(current.QuestTab);
                current = EncounterWait(ui, character, f => AtEncounter(f, spec) && f.BossesDefeated.HasValue, 8, "同一秘境的通关进度");
            }
            if (!current.BossesDefeated.HasValue) throw new InvalidOperationException("无法读取当前秘境进度");
            if (trip.UnverifiedRouteAt.HasValue && current.BossesDefeated>trip.UnverifiedRouteAt) trip.UnverifiedRouteAt=null;
            if (canRecover && !arrivedInjured && (!sameTrip || trip.Outside) && current.BossesDefeated > 0 &&
                current.BossesDefeated < spec.Total)
                current = StopCampWalking(ui,spec,character,current);
        }
        if (spec.Operation == "DungeonEnter")
        {
            trip.RecoveredChestThisEntry = false;
            trip.PendingFinalExitRunId = null;
            trip.ResumedProgress = !outside && (!sameTrip || trip.Outside) && current.BossesDefeated > 0 &&
                current.BossesDefeated < spec.Total ? current.BossesDefeated : null;
            if (!outside)
            {
                if (!sameTrip || trip.Outside) { trip.BeforeQuota = null; trip.BeforeHeld = null; }
                trip.Character = character; trip.Dungeon = spec.Dungeon; trip.Outside = false; trip.EnteredRaid = spec;
                if (onEntered!=null) onEntered(character,spec.Dungeon);
                ui.Log("BJX 副本脚本从" + spec.Dungeon + "现有进度 " + current.BossesDefeated + "/" + spec.Total + " 接续");
                if (onResume != null) onResume(character, current.BossesDefeated.Value, true);
                return true;
            }
            int? held;
            int? quota;
            if (weeklyRoute && trip.Outside && trip.ExitQuota.HasValue)
            {
                quota = trip.ExitQuota;
                held = trip.ExitHeld;
                trip.ExitQuota = trip.ExitHeld = null;
            }
            else
            {
                string who;
                quota = ReadWeeklyRemaining(ui, out who, out held, character);
            }
            if (!quota.HasValue) throw new InvalidOperationException("入本前重开背包仍无法确认本周侠行点额度");
            trip.Character = character; trip.Dungeon = spec.Dungeon; trip.BeforeQuota = quota; trip.BeforeHeld = held; trip.Outside = false;
            ui.Log("BJX 副本脚本入本前" + Balance(held, quota.Value));
            if (quota == 0)
            {
                if (weeklyRoute || !spec.AllowZeroWeekly) { ui.Log("BJX 本周侠行点额度已用完，结束本脚本"); return false; }
                ui.Log("BJX 本任务允许周额度归零后继续挑战，已核实原角色额度为零");
            }
            if (spec.RequiresAutoWalk) VerifyEntryWalk(ui,character);
            trip.WeeklyTravelUntil=null;
            var entered = EnterNamedRaid(ui, character, spec.Dungeon, spec.Total, f => AtEncounter(f, spec), false);
            if (onEntered!=null) onEntered(character,spec.Dungeon);
            if (spec.RequiresAutoWalk && entered.BossesDefeated<spec.Total) VerifyEntryCommands(ui,character,entered);
            trip.EnteredRaid=spec;
            trip.Outside = false;
            if (onResume != null && entered.BossesDefeated > 0) onResume(character, entered.BossesDefeated.Value, false);
            return true;
        }

        if (spec.Operation != "DungeonExitQuota") throw new ArgumentException("未知秘境边界动作");
        if (trip.UnverifiedRouteAt.HasValue) throw new InvalidOperationException("停步后未核实本内后续路线或进度，保留当前副本");
        if (!outside)
        {
            bool pendingFinalExit = sameTrip && current.BossesDefeated == spec.Total && trip.PendingFinalExitRunId != null;
            bool badeEnding=sameTrip && spec.Dungeon=="一之窟" && spec.Total==9 && current.BossesDefeated==9 && sweepPersonal!=null;
            if (badeEnding) WaitForBadeEnding(ui,trip,character,false);
            if (sweepPersonal!=null && sameTrip && current.BossesDefeated>0)
                trip.RecoveredChestThisEntry=sweepPersonal(character,current.BossesDefeated.Value) || trip.RecoveredChestThisEntry;
            if (!badeEnding && terminalMap && current.BossesDefeated==spec.Total && trip.FinalChestBoss!=null)
            {
                if (chestClaimed==null || !chestClaimed(spec.Dungeon,trip.FinalChestBoss))
                    throw new InvalidOperationException("已核实终点进度，尚缺"+trip.FinalChestBoss+"个人宝箱的完整领取回执，角色留在副本内");
            }
            if (spec.OnlyAfterRecovery && !pendingFinalExit && (!sameTrip || !trip.RecoveredChestThisEntry))
            {
                trip.Outside = false;
                ui.Log("BJX " + spec.Dungeon + " " + current.BossesDefeated + "/" + spec.Total +
                    " 本次接续没有新增已核实的拾取，角色留在副本内");
                return true;
            }
            if (!sameTrip) { trip.Character = character; trip.Dungeon = spec.Dungeon; }
            if (pendingFinalExit) ui.Log("BJX 已承接同进程同角色" + spec.Total + "/" + spec.Total + "的中止回执 " +
                trip.PendingFinalExitRunId + "，继续完成退本");
            else if (spec.OnlyAfterRecovery) ui.Log("BJX 已核实本次补领，退出" + spec.Dungeon + "并核对侠行点");
            ExitRaid(ui, character, BattleFailure.None, f => AtEncounter(f, spec),badeEnding);
            trip.Outside = true;
        }
        else if (!sameTrip || !trip.Outside) throw new InvalidOperationException("当前在秘境外，没有本次退出该秘境的记录");
        string returned;
        int? afterHeld;
        int? after = ReadWeeklyRemaining(ui, out returned, out afterHeld, character);
        if (!after.HasValue) throw new InvalidOperationException("已确认退本，重开背包仍无法读取周额度");
        ui.Log("BJX 副本脚本确认同一角色已退出" + spec.Dungeon + "，" + Balance(afterHeld, after.Value));
        if (trip.BeforeQuota.HasValue)
        {
            string change = "本周剩余额度 " + trip.BeforeQuota + " → " + after;
            if (trip.BeforeHeld.HasValue && afterHeld.HasValue) change += "，持有 " + trip.BeforeHeld + " → " + afterHeld;
            ui.Log("BJX 副本脚本进出本核对：" + change);
        }
        if (weeklyRoute)
        {
            trip.ExitQuota = after;
            trip.ExitHeld = afterHeld;
            if (after.Value == 0)
            {
                ui.Log("BJX 本周侠行点已刷满，结束整条周刷路线");
                return false;
            }
        }
        return true;
    }

    internal static void WaitForBadeEnding(IBjxDungeonEncounterUi ui,DungeonTrip trip,string character,bool justKilled)
    {
        if (trip.BadeEndingReady) return;
        var start=ui.Now;
        var quietSince=start;
        DateTime? endSeen=null;
        DateTime? mountAttempt=null;
        int normalFrames=0, clearFrames=0;
        ui.CardStep(DungeonActivity.Story, "芭德");
        ui.Log("BJX 一之窟 9/9，等待芭德末段对白结束并回到可操作界面");
        EncounterWait(ui,character,f=>{
            bool hud=f.Character==character && f.DungeonExit!=null && f.PlayerHealth>1 && f.BossesDefeated==9 &&
                f.PartyTab!=null && !f.AtlasPanelOpen && !f.BossMenuVisible && f.ExitConfirm==null;
            if (!endSeen.HasValue && hud && (f.BadeFarewell || f.BadeLeftCombat)) endSeen=ui.Now;
            if (!hud || f.BadeDialogue || f.PortraitInCombat==true)
            {
                quietSince=ui.Now; normalFrames=0; clearFrames=0; return false;
            }
            normalFrames++;
            clearFrames=f.PortraitInCombat==false ? Math.Min(2,clearFrames+1) : 0;
            double quiet=(ui.Now-quietSince).TotalSeconds;
            if (!justKilled && !endSeen.HasValue && trip.PendingFinalExitRunId!=null && f.BossBar==null &&
                !f.ShortcutPanelVisible && !f.ShortcutEditorVisible && !f.BattleRecommendationVisible && quiet>=3 && normalFrames>=2)
            {
                if (clearFrames==2)
                {
                    endSeen=ui.Now;
                    ui.Log("BJX 已有同场终场拾取回执，头像连续两帧为脱战底纹，待剧情界面稳定再收尾");
                }
                else if (f.PortraitInCombat==null && !mountAttempt.HasValue && f.Mounted==false)
                {
                    ui.TapGameKey('T');
                    mountAttempt=ui.Now;
                }
                else if (mountAttempt.HasValue && ui.Now-mountAttempt.Value<=TimeSpan.FromSeconds(4) && f.MountCast)
                {
                    endSeen=ui.Now;
                    ui.Log("BJX 既有终场拾取回执与本次骑乘读条均已核实，待剧情界面稳定再收尾");
                }
            }
            return normalFrames>=2 && (endSeen.HasValue && (ui.Now-endSeen.Value).TotalSeconds>=3 && quiet>=3 ||
                !justKilled && quiet>=60);
        },150,"芭德终场对白结束后的原角色 9/9 主界面",pollMs:320,onUnknownRole:()=>{
            quietSince=ui.Now; normalFrames=0; clearFrames=0;
        });
        trip.BadeEndingReady=true;
        ui.Log("BJX 已核实芭德终场结束，复查锤子里的个人拾取");
    }

    private static string Balance(int? held, int remaining)
    {
        return (held.HasValue ? "侠行点持有 " + held + "，" : "") + "本周还可获得 " + remaining;
    }
}

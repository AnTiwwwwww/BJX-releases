using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

internal interface IBjxDungeonEncounterUi : IBjxTenSoloUi
{
    void TapGameKey(char key);
    void ExpectWalkingToast(bool enabled);
    void Jump();
    void HoldMovementKey(char key, int milliseconds);
}

internal interface IBjxDungeonFightCapture
{
    BjxTenSoloFrame CaptureFightFrame(string character);
}

internal sealed class DungeonInjuryException : InvalidOperationException
{
    internal DungeonInjuryException() : base("副本脚本确认角色本人死亡") {}
}

internal interface IBjxDungeonMapCheck
{
    BjxTenSoloFrame VerifyDungeonMap(string role, int progress, DungeonEncounter spec);
}

internal sealed partial class BjxTenSoloFrame
{
    internal bool AtlasPanelOpen;
    internal string AtlasDungeon;
    internal BjxLoginText AtlasClose;
    internal BjxLoginText TaijiMapOpen, XingMarker, XingAutoPath, CombatMenuClose;
    internal BjxLoginText TrackingMenu, MenuBag;
    internal int? MenuProgress;
    internal BjxLoginText LiangTalk, LiangStart;
    internal int? LiangDistance;
    internal bool HouAhead;
}

internal sealed class DungeonEncounter
{
    internal string Boss, ChestOwner, Operation, Dungeon, RideFrom, RouteOrigin;
    internal bool TaijiFirst { get { return Operation=="DungeonBoss" && Boss=="马英俊" && ChestOwner=="邢廷恩" && Cleared==0 && Total==6; } }
    internal string[] Areas;
    internal bool RequiresAutoWalk;
    internal bool LiangEntry;
    internal string NearBossName,NearBossNode;
    internal string[] NearBossAreas,NearDefaultNext;
    internal bool NearBossReached,CheckArrivalMount,RidePath;
    internal DungeonEncounter RouteEntry;
    internal int Cleared, Total, TravelSeconds, CombatSeconds, DeathRetries;
    internal bool Orbit, Rear, RearWithoutMu, Prepare, InPlace, FollowTarget, RetryTravelDeath, OnlyAfterRecovery;
    internal bool MountedNext, AllowZeroWeekly, VerifyRouteAfterStop, OrbitOnEngage, ResumeOrbitAtTarget;
    internal int TargetDistance;
    internal bool Ranged { get { return TargetDistance > 0; } }
    internal bool BadeTankPull { get { return Operation == "DungeonBoss" && Boss == "芭德" && Cleared == 8 && Total == 9 && FollowTarget && !InPlace; } }
    internal char StopKey;

    internal static DungeonEncounter Parse(object raw, string operation = "DungeonBoss")
    {
        var fields = raw as Dictionary<string, object>;
        string[] allowed;
        switch (operation)
        {
            case "DungeonPath": allowed = new[] { "areas", "cleared", "total", "prepare_party", "ride_path", "travel_seconds" }; break;
            case "DungeonVictory": allowed = new[] { "boss", "areas", "cleared", "total", "combat_seconds", "approach" }; break;
            case "DungeonEnter": allowed = new[] { "dungeon", "areas", "total", "allow_zero_weekly", "death_retries", "route_origin" }; break;
            case "DungeonExitQuota": allowed = new[] { "dungeon", "areas", "total", "only_after_recovery" }; break;
            case "DungeonBoss": allowed = new[] { "boss", "chest_owner", "areas", "cleared", "total", "mode", "mode_without_mu", "approach", "ride_from", "ride_path", "retry_travel_death", "stop_key", "prepare_party", "travel_seconds", "combat_seconds", "orbit_start" }; break;
            default: throw new ArgumentException("未知副本动作");
        }
        if (fields == null || fields.Keys.Except(allowed).Any()) throw new ArgumentException("副本首领参数无效");
        object recovery;
        if (!fields.TryGetValue("only_after_recovery", out recovery)) recovery = false;
        if (!(recovery is bool)) throw new ArgumentException("only_after_recovery 应为布尔值");
        object allowZero;
        if (!fields.TryGetValue("allow_zero_weekly", out allowZero)) allowZero = false;
        if (!(allowZero is bool)) throw new ArgumentException("allow_zero_weekly 应为布尔值");
        bool boundary = operation == "DungeonEnter" || operation == "DungeonExitQuota";
        object b = "", dungeon = null, a, mode = "stationary", key, prepare, approach;
        if (boundary && (!fields.TryGetValue("dungeon", out dungeon) || !Label(dungeon))) throw new ArgumentException("填写秘境目录中的完整名称");
        if ((!boundary && operation != "DungeonPath" && (!fields.TryGetValue("boss", out b) || !Label(b))) || !fields.TryGetValue("areas", out a) ||
            !(a is object[]) || ((object[])a).Length < 1 || ((object[])a).Length > 24 || !((object[])a).All(Label))
            throw new ArgumentException("填写首领名及 1 至 24 个副本小地图区域名");
        if (operation == "DungeonBoss" && (!fields.TryGetValue("mode", out mode) ||
            !new[] { "stationary", "orbit", "rear", "ranged_15", "ranged_22" }.Contains(mode as string)))
            throw new ArgumentException("请选择 stationary、orbit、rear、ranged_15 或 ranged_22");
        object chestOwner;
        if (!fields.TryGetValue("chest_owner",out chestOwner)) chestOwner=b;
        else if (!Label(chestOwner)) throw new ArgumentException("chest_owner 须填写完整箱主名");
        object orbitStart;
        if (fields.TryGetValue("orbit_start",out orbitStart) && (!Object.Equals(mode,"orbit") ||
            !(Object.Equals(orbitStart,"on_engage") || Object.Equals(orbitStart,"after_damage"))))
            throw new ArgumentException("orbit_start 仅允许旋转使用 on_engage 或 after_damage");
        int deaths = Number(fields,"death_retries",0,3,0);
        object origin;
        if (fields.TryGetValue("route_origin",out origin) && (deaths == 0 || !Label(origin) || !((object[])a).Contains(origin)))
            throw new ArgumentException("route_origin 必须是启用回营重试的入本区域之一");
        object withoutMu;
        bool conditionalRear = fields.TryGetValue("mode_without_mu", out withoutMu);
        if (conditionalRear && (!Object.Equals(mode, "stationary") || !Object.Equals(withoutMu, "rear")))
            throw new ArgumentException("mode_without_mu 仅支持 stationary 首领在无沐晴柔时切换到 rear");
        if (!fields.TryGetValue("stop_key", out key)) key = "W";
        if (!(key is string) || !new[] { "W", "A", "S", "D" }.Contains((string)key)) throw new ArgumentException("结束行走键须为 W/A/S/D");
        if (!fields.TryGetValue("prepare_party", out prepare)) prepare = false;
        if (!(prepare is bool)) throw new ArgumentException("prepare_party 应为布尔值");
        if (!fields.TryGetValue("approach", out approach)) approach = "next";
        bool liang=Object.Equals(approach,"liang_dialogue") && operation=="DungeonVictory" && Object.Equals(b,"侯青") &&
            Number(fields,"cleared",0,98)==2 && Number(fields,"total",1,99)==6 && ((object[])a).Contains("甘露殿前");
        if (!liang && (!new[] { "next", "in_place", "follow_in_place", "follow_next", "mounted_next" }.Contains(approach as string) ||
            operation=="DungeonVictory" && fields.ContainsKey("approach")))
            throw new ArgumentException("请选择支持的接近首领方式");
        object ridePath;
        if (!fields.TryGetValue("ride_path",out ridePath)) ridePath=false;
        if (!(ridePath is bool) || (bool)ridePath && !Object.Equals(approach,"next") && !Object.Equals(approach,"follow_next") ||
            operation=="DungeonPath" && fields.ContainsKey("travel_seconds") && !(bool)ridePath)
            throw new ArgumentException("ride_path 仅用于游戏寻路转场");
        object rideFrom;
        bool hasOrigin = fields.TryGetValue("ride_from", out rideFrom);
        if (hasOrigin != Object.Equals(approach, "mounted_next") || hasOrigin && (!Label(rideFrom) || ((object[])a).Contains(rideFrom)))
            throw new ArgumentException("mounted_next 需要独立于目标区域的骑乘出发地 ride_from");
        object retry;
        if (!fields.TryGetValue("retry_travel_death", out retry)) retry = false;
        if (!(retry is bool) || (bool)retry && !Object.Equals(approach, "follow_next"))
            throw new ArgumentException("retry_travel_death 仅支持在 follow_next 寻路期间免费回营");
        int total = Number(fields, "total", 1, 99);
        return new DungeonEncounter {
            Operation = operation, Boss = (string)b, ChestOwner = (string)chestOwner, Dungeon = dungeon as string, Areas = ((object[])a).Cast<string>().ToArray(), Total = total,
            Cleared = boundary ? -1 : Number(fields, "cleared", 0, total - 1), Orbit = (string)mode == "orbit",
            OrbitOnEngage = Object.Equals(orbitStart,"on_engage"),
            Rear = (string)mode == "rear", RearWithoutMu = conditionalRear,
            TargetDistance = (string)mode == "ranged_15" ? 15 : (string)mode == "ranged_22" ? 22 : 0,
            Prepare = (bool)prepare, StopKey = ((string)key)[0], InPlace = liang || (string)approach == "in_place" || (string)approach == "follow_in_place", LiangEntry=liang,
            MountedNext = hasOrigin, RidePath = (bool)ridePath, RideFrom = rideFrom as string, AllowZeroWeekly = (bool)allowZero, DeathRetries = deaths, RouteOrigin = origin as string,
            FollowTarget = (string)approach == "follow_in_place" || (string)approach == "follow_next", RetryTravelDeath = (bool)retry, OnlyAfterRecovery = (bool)recovery,
            TravelSeconds = Number(fields, "travel_seconds", 5, 600, 120),
            CombatSeconds = Number(fields, "combat_seconds", 10, 3600, 900)
        };
    }

    private static bool Label(object value)
    {
        return value is string && Regex.IsMatch((string)value, @"\A[\u3400-\u9fff·]{1,24}\z");
    }

    internal void SetNearBranch(Dictionary<string,object> options)
    {
        object node,boss,areas,defaults;
        if (!options.TryGetValue("near_boss_node",out node)) return;
        if (Operation!="DungeonPath" || String.IsNullOrWhiteSpace(node as string) ||
            !options.TryGetValue("near_boss_name",out boss) || !Label(boss) ||
            !options.TryGetValue("near_boss_areas",out areas) || !(areas is object[]) || ((object[])areas).Length==0 ||
            !((object[])areas).All(Label) || !options.TryGetValue("near_default_next",out defaults) || !(defaults is object[]) ||
            ((object[])defaults).Any(n=>String.IsNullOrWhiteSpace(n as string)))
            throw new ArgumentException("近距首领分支缺少目标、区域或原有后继");
        NearBossName=(string)boss; NearBossNode=(string)node;
        NearBossAreas=((object[])areas).Cast<string>().ToArray(); NearDefaultNext=((object[])defaults).Cast<string>().ToArray();
    }

    private static int Number(Dictionary<string, object> fields, string name, int min, int max, int fallback = -1)
    {
        object value;
        if (!fields.TryGetValue(name, out value) && fallback != -1) return fallback;
        if (!(value is int) || (int)value < min || (int)value > max) throw new ArgumentException("副本参数超出范围：" + name);
        return (int)value;
    }
}

internal sealed class BjxEncounterShortcuts
{
    private static readonly string[] Required = { "自动行走","侠客开战","召请侠客" };
    private readonly IBjxDungeonEncounterUi ui;
    private readonly string role;
    private readonly Func<BjxTenSoloFrame> read;
    private BjxTenSoloFrame page;

    internal BjxEncounterShortcuts(IBjxDungeonEncounterUi ui,string role,BjxTenSoloFrame page,Func<BjxTenSoloFrame> read)
    {
        this.ui=ui; this.role=role; this.page=page; this.read=read;
    }

    private bool FindPage(Func<BjxShortcutSetting[],bool> found)
    {
        if (found(page.ShortcutSettings)) return true;
        var controls=ui as IBjxShortcutScroll;
        if (controls==null) return false;
        foreach (bool down in new[] {true,false})
            for (int step=0;step<4;step++)
            {
                var before=page.ShortcutSettings;
                controls.ScrollShortcutSettings(down);
                ui.Delay(400);
                page=read();
                if (found(page.ShortcutSettings)) return true;
                if (before.Length>0 && before.Length==page.ShortcutSettings.Length &&
                    before.Zip(page.ShortcutSettings,(a,b)=>a.Name==b.Name && Math.Abs(a.Button.Y-b.Button.Y)<=3).All(same=>same))
                    break;
            }
        return false;
    }

    private bool SetChecked(string name,bool selected)
    {
        if (!FindPage(items=>items.Any(i=>i.Name==name)))
            throw new InvalidOperationException(role+"的侠客快捷无法定位「"+name+"」");
        var item=page.ShortcutSettings.Single(i=>i.Name==name);
        if (item.Selected==selected) return true;
        ui.Click(item.Button);
        for (int check=0;check<3;check++)
        {
            ui.Delay(350);
            page=read();
            item=page.ShortcutSettings.SingleOrDefault(i=>i.Name==name);
            if (item!=null && item.Selected==selected) return true;
        }
        if (item==null) throw new InvalidOperationException("点击后未能核实侠客快捷「"+name+"」，暂停改动");
        return false;
    }

    internal void Prepare()
    {
        for (int change=0;change<=Required.Length;change++)
        {
            var marks=new Dictionary<string,bool>();
            Action<BjxShortcutSetting[]> observe=items=>{
                foreach (var item in items)
                {
                    bool previous;
                    if (marks.TryGetValue(item.Name,out previous) && previous!=item.Selected)
                        throw new InvalidOperationException("检查期间侠客快捷勾选发生变化，请重新核实");
                    marks[item.Name]=item.Selected;
                }
            };
            if (!FindPage(items=>{observe(items);return Required.All(marks.ContainsKey);}))
                throw new InvalidOperationException("未能读清"+role+"的战斗所需侠客快捷，尚未入本");
            string missing=Required.FirstOrDefault(name=>!marks[name]);
            if (missing==null) return;
            if (change==Required.Length) break;
            int occupied=marks.Count(m=>m.Value);
            if (occupied<3 && SetChecked(missing,true))
            {
                ui.Log("BJX "+role+"已勾选侠客快捷「"+missing+"」");
                continue;
            }
            if (!FindPage(items=>{observe(items);return marks.Count(m=>m.Value)>=3;}) || marks.Count(m=>m.Value)!=3)
                throw new InvalidOperationException("未能核实三个已占用的侠客快捷位，尚未入本");
            string extra=marks.Where(m=>m.Value && !Required.Contains(m.Key)).Select(m=>m.Key)
                .OrderBy(name=>name=="侠客跟随"?0:1).ThenBy(name=>name,StringComparer.Ordinal).First();
            if (!SetChecked(extra,false)) throw new InvalidOperationException("未能取消侠客快捷「"+extra+"」");
            if (!SetChecked(missing,true))
            {
                bool restored=SetChecked(extra,true);
                throw new InvalidOperationException("未能勾选「"+missing+"」，原快捷「"+extra+"」"+(restored?"已恢复":"待核实"));
            }
            ui.Log("BJX "+role+"已将侠客快捷「"+extra+"」换为「"+missing+"」，已回读两个勾选");
        }
        throw new InvalidOperationException("侠客快捷调整后仍未核实全部三个所需项，尚未入本");
    }
}

internal static partial class BjxTenSoloTask
{
    private static void VerifyEntryCommands(IBjxDungeonEncounterUi ui,string role,BjxTenSoloFrame entered)
    {
        if (entered.Summon==null || entered.Engage==null)
        {
            var panel=OpenLeiyuShortcutPanel(ui,entered,role);
            if (panel==null) throw new InvalidOperationException("入本后无法打开侠客快捷操作核对召请和开战");
            try
            {
                if (panel.PanelSummon==null || panel.PanelEngage==null)
                    throw new InvalidOperationException("入本后未同时核实「召请侠客」与「侠客开战」，尚未开始首领路线");
            }
            finally { CloseLeiyuShortcutPanel(ui,role); }
        }
        ui.Log("BJX 入本后已核实可用的「召请」和「开战」入口");
    }

    private static void VerifyEntryWalk(IBjxDungeonEncounterUi ui,string role)
    {
        Func<Func<BjxTenSoloFrame,bool>,string,BjxTenSoloFrame> observe=(matches,label)=>
            EncounterWait(ui,role,f=>f.Character==role && f.PlayerHealth>1 && f.DungeonExit==null && matches(f),8,label);
        var world=observe(f=>IsMain(f) && f.ShortcutSwitch!=null && !f.ShortcutEditorVisible && !f.ShortcutPanelVisible,"本外快捷切换入口");
        ui.Click(world.ShortcutSwitch);
        var page=observe(f=>f.BackFromShortcutEditor!=null && f.ShortcutSchemeList!=null,"快捷配置方案");
        try
        {
            if (!page.CompanionScheme)
            {
                ui.Click(page.ShortcutSchemeList);
                page=observe(f=>f.CompanionSchemeChoice!=null,"侠客快捷方案选项");
                ui.Click(page.CompanionSchemeChoice);
            }
            page=observe(f=>f.CompanionScheme && f.CompanionSchemeChoice==null && f.BackFromShortcutEditor!=null,"侠客快捷配置页");
            var editor=new BjxEncounterShortcuts(ui,role,page,()=>observe(
                f=>f.CompanionScheme && f.CompanionSchemeChoice==null && f.BackFromShortcutEditor!=null,"本人侠客快捷配置"));
            editor.Prepare();
            ui.Log("BJX 入本前已核实"+role+"的侠客快捷「自动行走、侠客开战、召请侠客」全部勾选");
        }
        finally
        {
            if (!ui.Cancelled)
            {
                var here=Capture(ui);
                if (here.Character==role && here.DungeonExit==null && here.BackFromShortcutEditor!=null)
                {
                    ui.Click(here.BackFromShortcutEditor);
                    var drawer=observe(f=>f.CloseShortcutPanel!=null || IsMain(f) && !f.ShortcutEditorVisible && !f.ShortcutPanelVisible,"返回本外快捷操作");
                    if (drawer.CloseShortcutPanel!=null) ui.Click(drawer.CloseShortcutPanel);
                }
            }
        }
        observe(f=>IsMain(f) && !f.ShortcutEditorVisible && !f.ShortcutPanelVisible,"快捷检查后返回原角色主界面");
    }
    private static bool AtlasRoute(BjxTenSoloFrame f,DungeonEncounter spec)
    {
        return spec.RouteEntry!=null && !spec.InPlace && spec.Total==spec.RouteEntry.Total &&
            f.MapVerifiedDungeon!=null && f.MapVerifiedDungeon==spec.RouteEntry.Dungeon && f.DungeonExit!=null &&
            f.BossesDefeated==spec.Cleared && (spec.Operation=="DungeonBoss" || spec.Operation=="DungeonPath");
    }

    private static bool AtRouteDestination(BjxTenSoloFrame f,DungeonEncounter spec)
    {
        return f.MinimapLabels!=null && f.MinimapLabels.Any(spec.Areas.Contains) ||
            AtlasRoute(f,spec) && spec.Operation=="DungeonBoss" && f.BossBar!=null && f.BossHealth>0 && f.MinimapLabels!=null &&
                !f.MinimapLabels.Any(spec.RouteEntry.Areas.Contains);
    }

    private static bool OnRideStage(BjxTenSoloFrame f,DungeonEncounter spec)
    {
        return spec.RidePath && spec.RouteEntry!=null && spec.RouteEntry.Total==spec.Total &&
            (f.MapVerifiedDungeon==null || f.MapVerifiedDungeon==spec.RouteEntry.Dungeon) &&
            AtlasHud(f,null,spec.Cleared,spec.Total);
    }

    private static bool NamedRideTarget(BjxTenSoloFrame f,string boss)
    {
        return !String.IsNullOrEmpty(boss) && f.BossBar!=null && f.BossBar.Text==boss+"血条" &&
            !f.DifferentBossSelected && f.BossHealth>0 && LeiyuBossInReach(f,25);
    }

    private static bool CanFollowWeirousi(BjxTenSoloFrame f,DungeonEncounter spec)
    {
        return spec.Boss=="韦柔丝" && spec.RidePath && spec.Cleared==3 && spec.Total==9 &&
            f.DungeonExit!=null && f.BossesDefeated==3 && f.PartyTab!=null && f.MinimapLabels!=null &&
            f.MinimapLabels.Contains("无常窟") && f.BossBar!=null && f.BossBar.Text=="韦柔丝血条" &&
            !f.DifferentBossSelected && f.BossDistance>25 && LeiyuBossInReach(f,35);
    }

    private static bool AtEncounter(BjxTenSoloFrame f, DungeonEncounter spec)
    {
        if (OnRideStage(f,spec) && NamedRideTarget(f,spec.Boss)) return true;
        if (f.DungeonExit!=null && f.MapVerifiedDungeon!=null && (spec.Operation=="DungeonEnter" &&
            f.MapVerifiedDungeon==spec.Dungeon || spec.Operation=="DungeonExitQuota" && spec.RouteEntry!=null &&
            spec.RouteEntry.Dungeon==spec.Dungeon && spec.RouteEntry.Total==spec.Total && f.BossesDefeated==spec.Total &&
            f.MapVerifiedDungeon==spec.Dungeon || AtlasRoute(f,spec) && AtRouteDestination(f,spec))) return true;
        return f.DungeonExit != null && f.MinimapLabels != null &&
            !(spec.Dungeon == null && spec.RouteOrigin != null && f.MinimapLabels.Contains(spec.RouteOrigin)) &&
            (f.MinimapLabels.Any(spec.Areas.Contains) || spec.RideFrom != null && f.MinimapLabels.Contains(spec.RideFrom));
    }

    private static bool AtEncounterStart(BjxTenSoloFrame f, DungeonEncounter spec)
    {
        if (OnRideStage(f,spec)) return true;
        if (AtlasRoute(f,spec) && f.PathToNext != null) return true;
        return AtEncounter(f,spec) || spec.RouteOrigin != null && !spec.InPlace && f.DungeonExit != null &&
            f.MinimapLabels != null && f.MinimapLabels.Contains(spec.RouteOrigin);
    }

    internal static bool RunEncounter(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string expectedCharacter = null,
        Action<string> onVictory = null, bool restartAtCamp = false, bool arrivingFromPath = false, Action<int> verifyNextRoute = null,
        DungeonTrip trip = null)
    {
        SushiTargetLost lost=null;
        for (int retry=0;;retry++)
        {
            try
            {
                return RunEncounterAttempt(ui,spec,expectedCharacter,onVictory,restartAtCamp,arrivingFromPath,verifyNextRoute,lost,trip);
            }
            catch (SushiTargetLost e)
            {
                if (ui.Cancelled) throw;
                if (retry>=2) throw new InvalidOperationException("苏什脱战重试两次后仍持续失去目标，已停止本首领");
                lost=e;
                expectedCharacter=e.Role;
                ui.CardStep(DungeonActivity.Navigate, spec.Boss, retry: "sushiLost");
                ui.Log("BJX 苏什黄沙震荡后持续失去目标，同一角色存活、进度未变。脱战重试 "+(retry+1)+"/2，复核原队并重新寻路");
            }
        }
    }

    private sealed class SushiTargetLost : Exception
    {
        internal readonly string Role;
        internal readonly string[] Party;
        internal readonly decimal Maximum;
        internal SushiTargetLost(string role,string[] party,decimal maximum) : base("苏什击退后持续失去目标")
        { Role=role; Party=party; Maximum=maximum; }
    }

    private static bool RunEncounterAttempt(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string expectedCharacter,
        Action<string> onVictory,bool restartAtCamp,bool arrivingFromPath,Action<int> verifyNextRoute,SushiTargetLost lost,DungeonTrip trip)
    {
        bool sawRouteHud = false;
        Func<BjxTenSoloFrame,bool> canStart = f => {
            if (expectedCharacter != null && f.Character != null && f.Character != expectedCharacter)
                throw new InvalidOperationException("当前角色与本次脚本的入本记录不同");
            if (f.Character != null && f.PlayerDead) throw new InvalidOperationException("副本脚本确认角色本人死亡");
            if (expectedCharacter!=null && f.Character==expectedCharacter && f.PlayerHealth>1 &&
                f.DungeonExit!=null && f.BossesDefeated==spec.Cleared && f.PathToNext!=null) sawRouteHud=true;
            return AtEncounterStart(f, spec) && f.Character != null && f.PlayerHealth > 0 &&
                (f.BossesDefeated.HasValue || f.QuestTab != null);
        };
        DateTime arrivalLimit = ui.Now.AddSeconds(Math.Min(90,spec.TravelSeconds));
        BjxTenSoloFrame start = WaitFor(ui, canStart, spec.InPlace ? spec.TravelSeconds : 6);
        if (start == null && arrivingFromPath && sawRouteHud && ui.Now < arrivalLimit)
        {
            ui.Log("BJX 上一步寻路已推进至 " + spec.Cleared + "/" + spec.Total + "，等待进入" + spec.Boss + "的目标区域");
            int remaining = (int)Math.Ceiling((arrivalLimit-ui.Now).TotalSeconds);
            start = WaitFor(ui, f => canStart(f) && f.BossesDefeated == spec.Cleared && AtEncounter(f,spec), remaining);
        }
        var mapUi=ui as IBjxDungeonMapCheck;
        if (start==null && sawRouteHud && spec.RouteEntry!=null && mapUi!=null)
        {
            var verified=mapUi.VerifyDungeonMap(expectedCharacter,spec.Cleared,spec.RouteEntry);
            if (verified!=null && canStart(verified) && AtlasRoute(verified,spec)) start=verified;
        }
        if (start == null) throw new InvalidOperationException("需要进入指定副本区域并显示角色和任务或队伍面板");
        string character = start.Character;
        if (start.QuestTab != null)
        {
            if (spec.Operation == "DungeonVictory") throw new InvalidOperationException("观察击杀需要先显示任务追踪页");
            ui.Click(start.QuestTab);
        }
        start = EncounterWait(ui, character, f => AtEncounterStart(f, spec) && f.BossesDefeated.HasValue, 8, "秘境进度");
        if (start.BossesDefeated > spec.Cleared && spec.Operation == "DungeonBoss")
        {
            if (lost!=null)
            {
                if (start.BossesDefeated!=spec.Cleared+1) throw new InvalidOperationException("脱战重试时进度不再对应原首领");
                ui.Log("BJX 脱战重试前确认原首领已掉血且进度推进，转入具名宝箱核对");
                if (onVictory!=null) onVictory(character);
                return true;
            }
            ui.Log("BJX 副本脚本跳过已过进度的" + spec.Boss);
            return true;
        }
        if (start.BossesDefeated != spec.Cleared) throw new InvalidOperationException("秘境进度与动作要求不符");
        ui.CardStep(spec.Operation == "DungeonVictory" ? DungeonActivity.Fight : DungeonActivity.Check,
            spec.Boss ?? spec.NearBossName ?? "");
        if (spec.ResumeOrbitAtTarget && spec.Operation=="DungeonBoss" && spec.Orbit && spec.Boss=="宋泉" &&
            spec.Cleared==5 && spec.Total==9 && expectedCharacter==character && trip!=null &&
            trip.Character==character && trip.Dungeon=="一之窟" && !trip.Outside &&
            (start.PortraitInCombat==true || start.BossBar!=null && start.BossBar.Text=="宋泉血条" &&
                start.BossHealth>0 && start.BossHealth<start.BossMaximum))
        {
            ResumeSongquanFight(ui,spec,character,start,trip,onVictory,verifyNextRoute);
            return true;
        }
        CheckOrbitShortcuts(spec, start);
        if (spec.ResumeOrbitAtTarget && spec.Orbit && AtlasHud(start,character,spec.Cleared,spec.Total) &&
            AtEncounter(start,spec) && start.BossBar!=null && LeiyuBossInReach(start,25))
        {
            ui.TapGameKey(spec.StopKey);
            ui.ExpectWalkingToast(false);
            start=EncounterWait(ui,character,f=>AtlasHud(f,character,spec.Cleared,spec.Total) && AtEncounter(f,spec),
                8,"旋转续打停步后的原角色与进度");
            ui.Log("BJX 原地续打"+spec.Boss+"，已短按 "+spec.StopKey+" 结束可能残留的行走，已复核本人进度");
        }
        if (spec.Operation == "DungeonVictory")
        {
            if (spec.LiangEntry) start=EnterHouArena(ui,spec,character,start);
            AwaitEncounterVictory(ui, spec, character, new EncounterDamage(), start);
            if (onVictory != null) onVictory(character);
            return true;
        }
        string[] companions = null;
        decimal? atlasTargetMaximum=null;
        Func<BjxTenSoloFrame,bool> atTarget = f => AtEncounter(f,spec) && (!spec.MountedNext || AtRouteDestination(f,spec)) ||
            atlasTargetMaximum.HasValue && f.QuestTab!=null && f.Character==character && f.DungeonExit!=null &&
                f.PlayerHealth>1 && !f.PlayerDead && f.BossBar!=null && f.BossHealth>0 && f.BossMaximum==atlasTargetMaximum &&
                (!f.BossesDefeated.HasValue || f.BossesDefeated==spec.Cleared);
        Func<BjxTenSoloFrame, bool> ready = f => atTarget(f) &&
            IsLeiyuParty(f, character, companions) && LeiyuBossInReach(f, 4) && !f.BossMenuVisible;
        EncounterDamage damage;
        BjxTenSoloFrame current;
        bool rear = false;
        while (true)
        {
            companions = StartEncounterRoute(ui, spec, start, character, lost==null?null:lost.Party,trip);
            if (spec.Operation == "DungeonPath")
            {
                if (spec.NearBossReached) return true;
                if (spec.VerifyRouteAfterStop) VerifyPathProgress(ui,spec,character);
                return true;
            }
            if (spec.InPlace) ui.Log("BJX 副本脚本从当前位置确认" + spec.Boss);
            damage = new EncounterDamage();
            var target = FindEncounterTarget(ui, spec, character, damage);
            if ((spec.RidePath || spec.CheckArrivalMount) && !target.PlayerDead && target.BossesDefeated==spec.Cleared)
                target=ConfirmOnFoot(ui,spec,character,target,spec.Boss);
            atlasTargetMaximum = (CanFollowWeirousi(target,spec) || OnRideStage(target,spec) && NamedRideTarget(target,spec.Boss) ||
                AtlasRoute(target,spec) && AtRouteDestination(target,spec) && LeiyuBossInReach(target,spec.MountedNext?8:25))
                ? target.BossMaximum : null;
            if (!target.PlayerDead)
            {
                rear = spec.Rear || spec.RearWithoutMu && !companions.Contains("沐晴柔");
                if (spec.RearWithoutMu) ui.Log(rear ? "BJX 当前出战阵容无沐晴柔，保持近战并站到首领背后" : "BJX 沐晴柔已出战，保持近身站桩");
                if (target.BossesDefeated == spec.Cleared + 1)
                {
                    ui.Log("BJX 副本脚本寻路中已确认" + spec.Boss + "击败和进度增加");
                    if (onVictory != null) onVictory(character);
                    return true;
                }
                if (lost!=null && (target.BossBar==null || target.BossBar.Text!=spec.Boss+"血条" ||
                    target.BossMaximum!=lost.Maximum || !(target.BossHealth>0) || target.BossHealth>lost.Maximum))
                    throw new InvalidOperationException("苏什脱战重试未核实原首领与原气血上限");
                if (!spec.FollowTarget && !spec.Orbit && !rear && !spec.Ranged && target.BossMaximum.HasValue && target.BossHealth < target.BossMaximum)
                {
                    ui.Log("BJX 副本脚本寻路中已观察到指定首领受伤，等待秘境进度增加");
                    AwaitEncounterVictory(ui, spec, character, damage, target, companions:companions);
                    if (onVictory != null) onVictory(character);
                    return true;
                }
                current = ApproachEncounterBoss(ui, spec, character, companions, target, atTarget, ready);
                if (!current.PlayerDead) break;
            }
            if (restartAtCamp) throw new InvalidOperationException("寻路中角色重伤");
            start = ResumeRouteAtCamp(ui, spec, character);
        }
        Func<BjxTenSoloFrame,bool> assistantConfirmed = spec.BadeTankPull ?
            (Func<BjxTenSoloFrame,bool>)(f => atTarget(f) && f.PlayerHealth > 1 && !f.BossMenuVisible &&
                IsLeiyuParty(f,character,companions) && f.BossBar != null && LeiyuBossInReach(f,35)) : ready;
        if (current.AssistantOff)
        {
            ui.Click(current.Assistant);
            current = EncounterWait(ui, character, f => assistantConfirmed(f) && f.AssistantActive || f.BattleRecommendationCancel != null, 12, "武学助手启用");
            if (current.BattleRecommendationCancel != null)
                current = KeepLeiyuBattleSetup(ui, current, character, companions);
        }
        if (current == null || !assistantConfirmed(current) || !current.AssistantActive) throw new InvalidOperationException("开战前无法确认满员、目标和武学助手");
        if (lost!=null)
        {
            if (current.BossBar==null || current.BossBar.Text!=spec.Boss+"血条" || current.BossMaximum!=lost.Maximum ||
                !(current.BossHealth>0) || current.BossHealth>lost.Maximum)
                throw new InvalidOperationException("苏什脱战重试未在原队近身时核实首领血量");
            if (current.BossHealth<lost.Maximum)
            {
                ui.Log("BJX 苏什已受伤，原队就地接续战斗");
                RestoreLeiyuTracking(ui,character);
                AwaitEncounterVictory(ui,spec,character,damage,current,companions:companions);
                if (onVictory!=null) onVictory(character);
                return true;
            }
            ui.Log("BJX 脱战重试两次读到苏什回满原气血，已核实原队十人及近距，重新开战");
        }
        var position = rear || spec.Ranged ? new DungeonCombatPosition(spec, ui, rear) : null;
        if (rear)
        {
            current = EncounterWait(ui, character, f => ready(f) && f.AssistantActive && position.Adjust(f), 45, "开战前站到首领背后");
            position.StartCombat();
        }
        int commandRange = spec.Orbit ? 25 : 4;
        if (spec.Orbit)
        {
            CheckOrbitShortcuts(spec, current);
            if (!current.BossLocked)
            {
                if (current.LockBoss == null) throw new InvalidOperationException("指定首领的开锁图标无法确认");
                ui.Click(current.LockBoss);
            }
            current = EncounterWait(ui, character, f => AtEncounter(f,spec) && f.BossBar != null &&
                ReadyAtLeiyuBoss(f,character,companions,commandRange) && f.BossLocked && f.AssistantActive,
                8, "指定首领的金色闭锁");
            if (spec.OrbitOnEngage && spec.Boss=="韦柔丝" && spec.Cleared==3 && spec.Total==9 &&
                trip!=null && trip.Dungeon=="一之窟" && (trip.DeathsAtProgress.ContainsKey(3) || spec.ResumeOrbitAtTarget))
                current=SpaceWeirousiRetry(ui,spec,character,companions,current);
        }
        damage.Observe(current);
        bool startedWalking = false;
        try
        {
            Func<BjxTenSoloFrame,bool> sameOrbit=null;
            if (spec.OrbitOnEngage && spec.Orbit)
            {
                decimal? maximum=current.BossMaximum;
                sameOrbit=f=>f.WalkingStopped==null && f.LockBoss==null && !f.DifferentBossSelected &&
                    (!f.BossMaximum.HasValue || f.BossMaximum==maximum) && (!f.BossesDefeated.HasValue || f.BossesDefeated==spec.Cleared);
                Func<BjxTenSoloFrame,bool> openingHud=f => atTarget(f) && f.Character==character && f.PlayerHealth>1 &&
                    f.DungeonExit!=null && !f.ShortcutPanelVisible && !f.ShortcutEditorVisible && !f.BossMenuVisible &&
                    !f.BattleRecommendationVisible && !f.DifferentBossSelected && f.BossBar!=null && f.BossLocked &&
                    maximum.HasValue && f.BossMaximum==maximum && LeiyuBossInReach(f,commandRange) && f.AssistantActive;
                if (current.AutoWalk==null)
                {
                    if (current.QuestTab!=null) ui.Click(current.QuestTab);
                    current=EncounterWait(ui,character,f=>openingHud(f) && f.AutoWalk!=null &&
                        (f.BossesDefeated==spec.Cleared || IsLeiyuParty(f,character,companions)),8,"开战前的原首领与行走按钮");
                }
                if (!openingHud(current) || current.Walking!=null)
                    throw new InvalidOperationException("开战前无法确认原首领闭锁及本次行走起点");
                startedWalking=true;
                ui.Log("BJX 已核实"+spec.Boss+"闭锁，先点行走");
                ui.Click(current.AutoWalk);
                ui.ExpectWalkingToast(true);
                current=ConfirmOrbitStart(ui,spec,character,companions,atTarget);
                ui.Log("BJX 已确认自动前进开启及近身首领金色闭锁，准备指挥侠客开战");
                Func<BjxTenSoloFrame,bool> readyToCommand=f=>{
                    if (!sameOrbit(f)) throw new InvalidOperationException("指挥开战前行走、闭锁、首领或进度已变化");
                    return openingHud(f) && IsLeiyuParty(f,character,companions);
                };
                if (!readyToCommand(current))
                {
                    if (current.PartyTab!=null && current.QuestTab==null && openingHud(current) && current.BossesDefeated==spec.Cleared)
                        ui.Click(current.PartyTab);
                    current=EncounterWait(ui,character,readyToCommand,8,"行走后的原首领、武学助手和十人原队");
                }
                damage.Observe(current);
            }
            if (!spec.BadeTankPull && !CommandLeiyuParty(ui,current,character,companions,commandRange,sameOrbit))
                throw new InvalidOperationException("无法确认侠客开战指令");
            if (!spec.BadeTankPull && (!startedWalking || current.Engage==null)) CloseLeiyuShortcutPanel(ui,character);
            RestoreLeiyuTracking(ui,character);
            if (spec.Orbit && !startedWalking)
            {
                current = EncounterWait(ui, character, f => {
                    if (!AtEncounter(f, spec)) return false;
                    damage.Observe(f);
                    return damage.Confirmed && (f.BossesDefeated == spec.Cleared + 1 || f.BossesDefeated == spec.Cleared &&
                        f.BossLocked && LeiyuBossInReach(f, 25) && f.AutoWalk != null);
                }, 30, "开战后指定首领掉血、金色闭锁与行走入口");
                if (current.BossesDefeated == spec.Cleared + 1)
                {
                    if (onVictory != null) onVictory(character);
                    return true;
                }
                if (current.Walking != null) throw new InvalidOperationException("自动前进已经开启，无法确认本次动作的起点");
                startedWalking = true;
                ui.Click(current.AutoWalk);
                ui.ExpectWalkingToast(true);
                current=ConfirmOrbitStart(ui,spec,character,companions,atTarget);
            }
            AwaitEncounterVictory(ui, spec, character, damage, current, startedWalking, position, companions,()=>startedWalking=false);
            if (startedWalking)
            {
                Action<string> collect = onVictory;
                onVictory = null;
                CompleteOrbitStop(ui,spec,character,spec.Cleared+1,spec.StopKey,collect,verifyNextRoute,()=>startedWalking=false);
            }
            ui.Log("BJX 副本脚本已确认" + spec.Boss + "击败，通关进度 " + (spec.Cleared + 1) + "/" + spec.Total);
            if (onVictory != null) onVictory(character);
            return true;
        }
        catch (DungeonInjuryException)
        {
            startedWalking=false;
            throw;
        }
        finally
        {
            if (startedWalking && !ui.Cancelled)
            {
                try
                {
                    EncounterWait(ui,character,f=>f.Character==character && f.PlayerHealth>1 &&
                        !f.BattleRecommendationVisible && !f.BossMenuVisible && (f.DungeonExit!=null ||
                        f.QuestTab!=null && f.BossBar!=null && f.BossLocked && LeiyuBossInReach(f,25) &&
                        IsLeiyuParty(f,character,companions)),5,"中止时原角色的存活秘境界面");
                    StopEncounterWalking(ui,spec,character);
                }
                catch (InvalidOperationException e) { ui.Log("BJX 副本脚本中止时的停步结果：" + e.Message); }
            }
        }
    }

    private static void ResumeSongquanFight(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string character,
        BjxTenSoloFrame start,DungeonTrip trip,Action<string> onVictory,Action<int> verifyNextRoute)
    {
        Func<BjxTenSoloFrame,bool> inArena=f=>f.Character==character && f.PlayerHealth>1 && !f.PlayerDead &&
            f.DungeonExit!=null && AtEncounter(f,spec) && !f.BattleRecommendationVisible && !f.BossMenuVisible;
        Func<BjxTenSoloFrame,bool> fighting=f=>inArena(f) && f.PortraitInCombat==true && f.AssistantActive &&
            !f.DifferentBossSelected && f.BossBar!=null && f.BossBar.Text=="宋泉血条" && f.BossHealth>0 &&
            f.BossHealth<f.BossMaximum && LeiyuBossInReach(f,25);
        Func<BjxTenSoloFrame,bool> tracking=f=>fighting(f) && f.BossesDefeated==5 && f.PartyTab!=null;
        var initial=tracking(start) ? start : EncounterWait(ui,character,tracking,12,"接续中的宋泉实名、头像战斗与 5/9");
        var damage=new EncounterDamage();
        damage.Observe(initial);
        var lower=EncounterWait(ui,character,f=>tracking(f) && f.BossMaximum==initial.BossMaximum &&
            f.BossHealth<initial.BossHealth && damage.Observe(f),20,"接续中的宋泉同上限气血下降");
        ui.Click(lower.PartyTab);
        var party=EncounterWait(ui,character,f=>inArena(f) && f.QuestTab!=null &&
            FullEncounterParty(f,character,trip.SelectedCompanions),12,"宋泉接续的本人及九位出战侠客");
        var companions=party.ActiveParty.Skip(1).ToArray();
        ui.Click(party.QuestTab);
        var current=EncounterWait(ui,character,f=>inArena(f) && f.PartyTab!=null && (f.BossesDefeated==6 ||
            tracking(f) && f.BossMaximum==initial.BossMaximum && f.BossHealth<=lower.BossHealth),
            12,"原队返回宋泉实战或同场 6/9");
        trip.SelectedCompanions=companions;
        ui.Log("BJX 已核实同角色 5/9 宋泉实战、同上限气血下降与原队十人，承接本场战斗");
        if (current.BossesDefeated==5)
            AwaitEncounterVictory(ui,spec,character,damage,current,companions:companions);
        else ui.Log("BJX 副本脚本已核实宋泉掉血及进度增加");
        CompleteOrbitStop(ui,spec,character,6,spec.StopKey,onVictory,verifyNextRoute);
        ui.Log("BJX 副本脚本已确认宋泉击败，通关进度 6/9");
    }

    private static BjxTenSoloFrame SpaceWeirousiRetry(IBjxDungeonEncounterUi ui,DungeonEncounter spec,
        string character,string[] companions,BjxTenSoloFrame current)
    {
        decimal? maximum=current.BossMaximum;
        Func<BjxTenSoloFrame,bool> ready=f=>AtEncounter(f,spec) && f.BossBar!=null && f.BossBar.Text=="韦柔丝血条" &&
            maximum.HasValue && f.BossMaximum==maximum && ReadyAtLeiyuBoss(f,character,companions,25) && f.PlayerHealth>1 &&
            f.AssistantActive && f.BossLocked && !f.DifferentBossSelected && !f.ShortcutPanelVisible && !f.ShortcutEditorVisible;
        if (!ready(current)) throw new InvalidOperationException("重试拉距前无法核实韦柔丝、原队与闭锁");
        for (int pulse=0; pulse<4 && current.BossDistance<14 && !current.ArenaBoundaryWarning; pulse++)
        {
            decimal before=current.BossDistance.Value;
            ui.HoldMovementKey('S',before<10 ? 650 : 350);
            current=EncounterWait(ui,character,ready,5,"后撤后的韦柔丝距离和金锁",pollMs:150);
            if (current.BossDistance<=before) break;
        }
        ui.Log("BJX 韦柔丝接续，原队和金色闭锁已核实，距首领 "+current.BossDistance+" 尺准备旋转");
        return current;
    }

    private static void CheckOrbitShortcuts(DungeonEncounter spec, BjxTenSoloFrame frame)
    {
        if (spec.Operation == "DungeonBoss" && spec.Orbit && frame.AllShortcutSlotsExcludeWalk)
            throw new InvalidOperationException(spec.Boss + "需要自动行走。三个侠客快捷位均已核实为开战、跟随、召请，请配置「行走」后重试");
    }

    private static BjxTenSoloFrame ConfirmOrbitStart(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string character,
        string[] companions,Func<BjxTenSoloFrame,bool> atTarget)
    {
        // Both callers just checked this living named boss, gold lock and party before sending the walk click.
        DateTime? toastAt=null;
        return EncounterWait(ui,character,f=>{
            if (f.DifferentBossSelected || f.LockBoss!=null || f.WalkingStopped!=null ||
                f.BossesDefeated.HasValue && f.BossesDefeated!=spec.Cleared)
                throw new InvalidOperationException("开启自动前进后首领、闭锁或当前行走状态改变");
            if (!atTarget(f) || f.Character!=character || !(f.PlayerHealth>1) || f.DungeonExit==null ||
                f.BossMenuVisible || f.BattleRecommendationVisible)
            {
                toastAt=null;
                return false;
            }
            bool locked=f.BossBar!=null && f.BossLocked && LeiyuBossInReach(f,25);
            if (f.Walking!=null)
            {
                if (locked) return true;
                if (f.BossesDefeated==spec.Cleared || f.ActiveParty!=null && f.ActiveParty.Length==10 &&
                    IsLeiyuParty(f,character,companions)) toastAt=ui.Now;
                return false;
            }
            bool adjacent=toastAt.HasValue && ui.Now-toastAt.Value<=TimeSpan.FromSeconds(4);
            toastAt=null;
            return adjacent && locked;
        },7,"指定首领的金色闭锁与本次已开启自动前进",pollMs:150,onUnknownRole:()=>toastAt=null);
    }

    private static void StopEncounterWalking(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character)
    {
        ui.TapGameKey(spec.StopKey);
        ui.ExpectWalkingToast(false);
        string reason = "已短按 " + spec.StopKey;
        ui.Log("BJX 副本脚本" + reason + "，等待关闭提示");
        EncounterWait(ui, character, f => AtEncounter(f, spec) && f.WalkingStopped != null, 5,
            "「已关闭自动前进」（" + reason + "，后续寻路已停止）");
    }

    private static void VerifyPathProgress(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character)
    {
        Func<BjxTenSoloFrame,bool> progress = f => {
            if (f.Character != null && f.Character != character || f.Character==character && f.PlayerDead)
                throw new InvalidOperationException("寻路期间角色已改变或重伤");
            return f.Character==character && f.PlayerHealth>1 && f.DungeonExit!=null && f.BossesDefeated==spec.Cleared+1;
        };
        if (WaitFor(ui,progress,180)!=null) return;
        var retry=EncounterWait(ui,character,f=>AtEncounterStart(f,spec) && f.PlayerHealth>1 &&
            f.BossesDefeated==spec.Cleared && f.PathToNext!=null && !f.BossMenuVisible,6,"未推进时的原生寻路按钮");
        ui.TapGameKey(spec.StopKey);
        ui.Click(retry.PathToNext);
        ui.CardStep(DungeonActivity.Navigate, retry: "pathStalled");
        ui.Log("BJX 原生寻路未见进度，已补发一次停步键并重试寻路");
        if (WaitFor(ui,progress,180)==null) throw new InvalidOperationException("原生寻路一次重试后进度仍未推进，保留当前副本");
    }

    internal static void CompleteOrbitStop(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character, int cleared,
        char key, Action<string> collect, Action<int> verifyNextRoute = null, Action onKeySent = null)
    {
        Func<BjxTenSoloFrame,bool> stage = f => {
            if (f.Character != null && f.Character != character || f.Character == character && f.PlayerDead)
                throw new InvalidOperationException("停步核对期间角色已改变或重伤");
            return f.Character == character && f.PlayerHealth > 1 && f.DungeonExit != null && f.BossesDefeated == cleared &&
                f.PathToNext != null && !f.BossMenuVisible && !f.BattleRecommendationVisible;
        };
        Func<BjxTenSoloFrame,bool> stopped = f => stage(f) && f.WalkingStopped != null;
        if (WaitFor(ui,stage,6) == null) throw new InvalidOperationException("无法核实停步前的原角色、所在秘境和已过进度");
        ui.TapGameKey(key);
        if (onKeySent != null) onKeySent();
        ui.ExpectWalkingToast(false);
        ui.Log("BJX 已确认通关进度 " + cleared + "/" + spec.Total + "，已短按 " + key + "，等待关闭提示");
        bool confirmed = WaitFor(ui,stopped,3) != null;
        if (collect != null) collect(character);
        if (confirmed) return;
        if (verifyNextRoute == null || cleared>=spec.Total)
            throw new InvalidOperationException("已发送停步键，未见关闭提示且无同本后续路线可复核，停止后续操作");
        verifyNextRoute(cleared);
        ui.Log("BJX 已发送停步键，未见关闭提示，继续本内原生寻路并核对具名首领或通关进度");
    }

    private sealed class EncounterDamage
    {
        private decimal? maximum, lowest, previous;
        private int? phase, phaseCount;
        internal bool Confirmed;
        internal bool Observe(BjxTenSoloFrame frame)
        {
            if (frame.BossBar == null || !frame.BossHealth.HasValue || !frame.BossMaximum.HasValue) return false;
            bool same = frame.BossMaximum == maximum;
            // A healed boss or one previously misread low must still renew the idle
            // deadline when two consecutive readings above that low actually decrease.
            bool declinedAfterRise = frame.BossHealth > lowest && frame.BossHealth < previous;
            bool dropped = same && (frame.BossHealth < lowest || declinedAfterRise);
            bool hitZero = frame.BossHealth == 0 && lowest != 0;
            bool nextPhase = frame.BossPhaseCount == phaseCount && frame.BossPhase > phase;
            if (dropped || hitZero) Confirmed = true;
            if (dropped || maximum != frame.BossMaximum) { maximum = frame.BossMaximum; lowest = frame.BossHealth; }
            previous = frame.BossHealth;
            if (frame.BossPhase.HasValue && (!phase.HasValue || nextPhase || frame.BossPhaseCount != phaseCount))
            { phase = frame.BossPhase; phaseCount = frame.BossPhaseCount; }
            return dropped || hitZero || nextPhase;
        }
    }

    private static BjxTenSoloFrame RecoverSongquanAfterStop(IBjxDungeonEncounterUi ui,DungeonEncounter spec,
        string character,string[] companions,decimal maximum,bool observedAtlasBoss,Action onStop)
    {
        Func<BjxTenSoloFrame,bool> hud=f=>f.Character==character && f.PlayerHealth>1 && !f.PlayerDead &&
            f.DungeonExit!=null && f.PartyTab!=null && !f.BossMenuVisible && !f.BattleRecommendationVisible &&
            !f.ShortcutPanelVisible && !f.ShortcutEditorVisible && !f.AtlasPanelOpen &&
            (AtEncounter(f,spec) || observedAtlasBoss && f.BossesDefeated==spec.Cleared+1);
        EncounterWait(ui,character,f=>hud(f) && (f.BossesDefeated==spec.Cleared || f.BossesDefeated==spec.Cleared+1),
            5,"宋泉停步前的原角色与秘境进度");
        ui.TapGameKey(spec.StopKey);
        onStop();
        ui.ExpectWalkingToast(false);
        ui.Log("BJX 宋泉战中闭锁读数中断，已短按 "+spec.StopKey+" 停步并复核原战斗");
        var stopped=EncounterWait(ui,character,f=>hud(f) && f.WalkingStopped!=null &&
            (f.BossesDefeated==spec.Cleared || f.BossesDefeated==spec.Cleared+1),5,"宋泉战中的关闭自动前进回执");
        if (stopped.BossesDefeated==spec.Cleared+1) return stopped;
        decimal? lastHealth=null;
        bool relocked=false;
        var proof=EncounterWait(ui,character,f=>{
            if (!hud(f)) return false;
            if (f.BossesDefeated==spec.Cleared+1) return true;
            if (f.DifferentBossSelected || f.BossesDefeated.HasValue && f.BossesDefeated!=spec.Cleared ||
                f.BossBar!=null && (f.BossBar.Text!=spec.Boss+"血条" || f.BossMaximum.HasValue && f.BossMaximum!=maximum))
                throw new InvalidOperationException("宋泉停步后目标、气血上限或进度改变");
            if (f.BossesDefeated!=spec.Cleared || f.BossBar==null || f.BossMaximum!=maximum ||
                !(f.BossHealth>0 && f.BossHealth<maximum) || !LeiyuBossInReach(f,25) || !f.AssistantActive ||
                (f.BossTargetName!=character && !companions.Contains(f.BossTargetName))) return false;
            if (f.LockBoss!=null && !f.BossLocked && !relocked)
            {
                ui.Click(f.LockBoss);
                relocked=true;
                lastHealth=null;
                return false;
            }
            if (!f.BossLocked || f.LockBoss!=null) return false;
            bool falling=f.BossHealth<lastHealth;
            lastHealth=f.BossHealth;
            return falling;
        },25,"停步后同一受伤宋泉的金锁、原队目标及继续掉血，或六阶段进度");
        if (proof.BossesDefeated==spec.Cleared)
            ui.Log("BJX 已核实停步后宋泉继续掉血、武学助手开启，原队继续当前战斗");
        return proof;
    }

    private static void AwaitEncounterVictory(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character,
        EncounterDamage damage, BjxTenSoloFrame first, bool monitorLock = false, DungeonCombatPosition position = null,
        string[] companions = null,Action onOrbitStop = null)
    {
        ui.CardStep(DungeonActivity.Fight, spec.Boss);
        damage.Observe(first);
        bool observedAtlasBoss = (AtlasRoute(first,spec) || OnRideStage(first,spec)) && first.BossBar!=null;
        DateTime lastLocked = ui.Now;
        DateTime idleDeadline = ui.Now.AddSeconds(spec.CombatSeconds);
        DateTime nextHealthLog = ui.Now.AddMinutes(2);
        var badeFollow = spec.BadeTankPull ? new DungeonBadeFollow() : null;
        DungeonSwordTurn sword = position != null && spec.Rear && spec.Boss == "钟不归" ?
            new DungeonSwordTurn(ui, (f,onSword) => CommandEncounterTarget(ui,f,character,onSword)) : null;
        var sushi = spec.Operation == "DungeonBoss" && spec.Boss == "苏什" && spec.Cleared == 7 && spec.Total == 9 ?
            new DungeonSushiEvasion() : null;
        bool retrySushi=sushi!=null && companions!=null && companions.Length==9 && !spec.InPlace && !spec.Orbit &&
            !spec.FollowTarget && !spec.Ranged && !spec.Rear && !spec.RearWithoutMu;
        decimal? hurtMaximum=null;
        DateTime? mountProbe=null;
        bool sawCombat=false,reportedExit=false,continuedAfterStop=false;
        int clearFrames=0;
        DateTime nextMenuClose=DateTime.MinValue;
        EncounterWait(ui, character, frame => {
            if (frame.CombatMenuClose!=null && frame.Character==character && frame.PlayerHealth>1 && !frame.PlayerDead &&
                (frame.MenuProgress==spec.Cleared || frame.MenuProgress==spec.Cleared+1))
            {
                if (frame.MenuProgress==spec.Cleared && frame.BossBar!=null && frame.BossBar.Text==spec.Boss+"血条" &&
                    first.BossMaximum.HasValue && frame.BossMaximum==first.BossMaximum && !frame.DifferentBossSelected && damage.Observe(frame))
                    idleDeadline=ui.Now.AddSeconds(spec.CombatSeconds);
                if (ui.Now>=nextMenuClose)
                {
                    ui.Click(frame.CombatMenuClose);
                    nextMenuClose=ui.Now.AddSeconds(3);
                    ui.Log("BJX 已关闭遮挡小地图的主菜单，回到原角色秘境界面复核进度");
                }
                return false;
            }
            bool? portrait=frame.Character==character && frame.DungeonExit!=null && frame.PlayerHealth>1 ? frame.PortraitInCombat : null;
            clearFrames=portrait==false && sawCombat ? Math.Min(2,clearFrames+1) : 0;
            if (portrait==true)
            {
                if (!sawCombat || reportedExit) ui.Log("BJX "+spec.Boss+"：本人头像双剑出现，已进入战斗");
                sawCombat=true;
                reportedExit=false;
            }
            else if (clearFrames==2 && !reportedExit)
            {
                reportedExit=true;
                ui.Log("BJX "+spec.Boss+"：本人头像连续两帧恢复底纹，已脱战，复核首领与进度");
            }
            if (retrySushi && damage.Confirmed && frame.Character==character)
            {
                if (frame.BossBar!=null && frame.BossBar.Text==spec.Boss+"血条" && frame.BossHealth>0 &&
                    frame.BossHealth<frame.BossMaximum && frame.BossesDefeated==spec.Cleared)
                    hurtMaximum=frame.BossMaximum;
                bool missing=AtlasHud(frame,character,spec.Cleared,spec.Total) && frame.PartyTab!=null &&
                    !frame.InjuryMenuVisible && !frame.ShortcutPanelVisible && !frame.ShortcutEditorVisible &&
                    !frame.AtlasPanelOpen && frame.BossBar==null && !frame.DifferentBossSelected && !frame.SushiBossCasting;
                if (hurtMaximum.HasValue)
                {
                    DateTime observedAt=ui.Now;
                    bool lost=sushi.LostAfterKnockback(observedAt,missing && portrait!=true);
                    bool canProbe=missing && sushi.CanProbeMount(observedAt);
                    if (canProbe && clearFrames==2)
                        lost=true;
                    if (missing && portrait!=true && mountProbe.HasValue && observedAt-mountProbe.Value<=TimeSpan.FromSeconds(4) && frame.MountCast)
                    {
                        ui.Log("BJX 苏什击退后目标消失，已从本次骑乘读条确认脱战，提前复核原阵容和首领");
                        lost=true;
                    }
                    if (lost) throw new SushiTargetLost(character,companions,hurtMaximum.Value);
                    if (!mountProbe.HasValue && canProbe && portrait!=true && frame.Mounted==false)
                    {
                        ui.TapGameKey('T');
                        mountProbe=ui.Now;
                    }
                }
            }
            if ((AtlasRoute(frame,spec) || OnRideStage(frame,spec)) && frame.BossBar!=null) observedAtlasBoss=true;
            if (continuedAfterStop && frame.BossesDefeated==spec.Cleared && (frame.DifferentBossSelected ||
                frame.BossBar!=null && (frame.BossBar.Text!=spec.Boss+"血条" ||
                    frame.BossMaximum.HasValue && frame.BossMaximum!=first.BossMaximum)))
                throw new InvalidOperationException("宋泉战中接续后目标或气血上限改变");
            bool nextAfterNamedDamage = observedAtlasBoss && damage.Confirmed && frame.Character==character &&
                frame.DungeonExit!=null && frame.PlayerHealth>1 && frame.BossesDefeated==spec.Cleared+1;
            if (AtEncounter(frame, spec) || nextAfterNamedDamage)
            {
                bool progressing = damage.Observe(frame);
                if (progressing)
                {
                    idleDeadline = ui.Now.AddSeconds(spec.CombatSeconds);
                    if (ui.Now >= nextHealthLog)
                    {
                        ui.Log("BJX " + spec.Boss + " 实名气血 " + frame.BossHealth + "/" + frame.BossMaximum + "，继续等待秘境进度");
                        nextHealthLog = ui.Now.AddMinutes(2);
                    }
                }
                if (frame.BossesDefeated == spec.Cleared + 1)
                {
                    if (!damage.Confirmed) throw new InvalidOperationException("秘境进度增加，但未观察到指定首领掉血或血量归零");
                    ui.Log("BJX 副本脚本已核实" + spec.Boss + "掉血及进度增加");
                    return true;
                }
                if (frame.BossLocked && LeiyuBossInReach(frame, 25)) lastLocked = ui.Now;
                if (badeFollow != null && frame.BossesDefeated == spec.Cleared)
                    badeFollow.Update(ui,frame);
                if (sushi != null && frame.BossesDefeated == spec.Cleared && !frame.BattleRecommendationVisible &&
                    sushi.ReturnAfterKnockback(ui,frame)) return false;
                if (sushi != null && frame.BossesDefeated == spec.Cleared && !frame.BossMenuVisible &&
                    !frame.BattleRecommendationVisible && frame.PlayerHealth > 0 && !frame.PlayerDead)
                {
                    sushi.Update(ui, frame.SushiCast, frame.SushiLowerMarker);
                    var probe=ui as IDungeonSushiProbe;
                    if (probe!=null && frame.BossBar!=null && frame.PlayerHealth>1)
                    {
                        DateTime until=ui.Now.AddSeconds(3);
                        DateTime limit=until.AddSeconds(3);
                        do {
                            ui.Delay(100);
                            var fresh=probe.ReadSushiProbe(character);
                            if (fresh!=null)
                            {
                                until=fresh.ExtendProbeWindow(until,limit);
                                sushi.Update(ui,fresh);
                            }
                        } while (!ui.Cancelled && ui.Now<until);
                    }
                }
                if (position != null && frame.BossesDefeated == spec.Cleared && frame.PlayerHealth > 0 && !frame.BattleRecommendationVisible)
                {
                    bool turning = sword != null && sword.Update(frame,position);
                    if (!turning && !frame.BossMenuVisible) position.Adjust(frame, progressing);
                }
            }
            bool awaitingProgress=damage.Confirmed && clearFrames>0 && (ui.Now-lastLocked).TotalSeconds<10;
            if (monitorLock && !awaitingProgress && (frame.LockBoss != null || (ui.Now - lastLocked).TotalSeconds >= 6))
            {
                if (spec.Boss!="宋泉" || spec.Cleared!=5 || spec.Total!=9 || !damage.Confirmed || onOrbitStop==null ||
                    !first.BossMaximum.HasValue || companions==null || companions.Length!=9)
                    throw new InvalidOperationException("自动前进中失去指定首领的近距金色闭锁");
                var recovered=RecoverSongquanAfterStop(ui,spec,character,companions,first.BossMaximum.Value,observedAtlasBoss,onOrbitStop);
                monitorLock=false;
                if (recovered.BossesDefeated==spec.Cleared+1) return true;
                continuedAfterStop=true;
                damage.Observe(recovered);
                idleDeadline=ui.Now.AddSeconds(spec.CombatSeconds);
            }
            return false;
        }, spec.CombatSeconds, "指定首领掉血、阶段推进或击杀进度", monitorLock ? 6 : 0, () => idleDeadline,
            pollMs: sushi == null ? 750 : 100, onUnknownRole:()=>{clearFrames=0; if(sushi!=null) sushi.LostAfterKnockback(ui.Now,false);},
            fightCapture:ui as IBjxDungeonFightCapture);
    }

    private static bool CommandEncounterTarget(IBjxDungeonEncounterUi ui, BjxTenSoloFrame frame, string character, bool sword)
    {
        if (frame.Engage != null) { ui.Click(frame.Engage); return true; }
        var panel = OpenLeiyuShortcutPanel(ui,frame,character);
        try
        {
            if (panel == null || panel.Character != character || panel.PlayerDead || panel.PlayerHealth <= 0 || panel.PanelEngage == null) return false;
            bool matches = sword ? panel.SwordHealth > 0 && panel.SwordDistance <= 35 :
                panel.BossBar != null && panel.BossHealth > 0 && panel.BossDistance <= 4;
            if (matches) ui.Click(panel.PanelEngage);
            return matches;
        }
        finally { if (panel != null) CloseLeiyuShortcutPanel(ui,character); }
    }

    private static string[] StartEncounterRoute(IBjxDungeonEncounterUi ui, DungeonEncounter spec, BjxTenSoloFrame start,
        string character,string[] retryParty,DungeonTrip trip)
    {
        string[] selected=retryParty ?? (trip!=null && trip.Character==character ? trip.SelectedCompanions : null);
        Func<BjxTenSoloFrame,bool> atStart=f=>AtEncounterStart(f,spec) && f.BossesDefeated==spec.Cleared && f.PartyTab!=null;
        var tracking=start;
        bool prepare=spec.Prepare && selected==null;
        if (!prepare)
        {
            if (!atStart(tracking)) tracking=EncounterWait(ui,character,atStart,8,"开战前队伍入口");
            bool atlas=AtlasRoute(tracking,spec) || OnRideStage(tracking,spec);
            ui.Click(tracking.PartyTab);
            Func<BjxTenSoloFrame,bool> teamPage=f=>f.QuestTab!=null && f.DungeonExit!=null &&
                (!f.BossesDefeated.HasValue || f.BossesDefeated==spec.Cleared) &&
                (AtEncounterStart(f,spec) || atlas && f.Character==character && f.PlayerHealth>1 && !f.PlayerDead);
            bool canRepair=retryParty==null && selected!=null && trip!=null;
            DateTime? firstMismatch=null;
            int mismatches=0;
            var team=EncounterWait(ui,character,f=>{
                if (!teamPage(f)) return false;
                if (FullEncounterParty(f,character,selected)) return true;
                if (!canRepair) return false;
                if (!firstMismatch.HasValue) firstMismatch=ui.Now;
                return ++mismatches>=3 && ui.Now-firstMismatch.Value>=TimeSpan.FromSeconds(2);
            },12,"本人及九位存活侠客");
            prepare=!FullEncounterParty(team,character,selected);
            if (selected==null) selected=team.ActiveParty.Skip(1).ToArray();
            ui.Click(team.QuestTab);
            if (prepare)
            {
                ui.Log("BJX 队伍面板未核实原九位侠客全部存活，返回召请名单重新选择");
                tracking=EncounterWait(ui,character,atStart,8,"队伍核对后返回原进度");
            }
            else if (trip!=null && trip.SelectedCompanions!=null)
                ui.Log("BJX 队伍面板已核实本人及原九位侠客全部存活，沿用本次阵容");
        }
        if (prepare)
        {
            string rosterError = PrepareLeiyuRoster(ui, tracking, character, false, out selected);
            if (rosterError != null) throw new InvalidOperationException(rosterError);
            if (trip!=null && trip.Character==character) trip.SelectedCompanions=selected;
            tracking=EncounterWait(ui,character,atStart,8,"召请核实后返回原进度");
        }
        if (spec.MountedNext)
            RideToEncounter(ui, spec, character);
        else if (!spec.InPlace)
        {
            Func<BjxTenSoloFrame,bool> routeHud=f=>AtEncounterStart(f,spec) && f.BossesDefeated==spec.Cleared && f.PathToNext!=null;
            var mapUi=ui as IBjxDungeonMapCheck;
            DateTime mapAfter=ui.Now.AddSeconds(2);
            BjxTenSoloFrame mappedPath=null;
            var path=EncounterWait(ui,character,f=>{
                if (routeHud(f) || SameCampAfterParty(tracking,f,spec,character)) return true;
                if (ui.Now<mapAfter || mapUi==null || spec.RouteEntry==null ||
                    f.PathToNext==null || !AtlasHud(f,character,spec.Cleared,spec.RouteEntry.Total)) return false;
                // The party page was verified. A clipped minimap label after returning to tracking
                // is not location evidence. Reacquire the registered map and then a fresh button.
                mappedPath=mapUi.VerifyDungeonMap(character,spec.Cleared,spec.RouteEntry);
                if (mappedPath==null || !AtlasRoute(mappedPath,spec) || !routeHud(mappedPath) ||
                    !AtlasHud(mappedPath,character,spec.Cleared,spec.RouteEntry.Total))
                    throw new InvalidOperationException("核对满员后无法由大地图和原角色进度确认寻路入口");
                return true;
            },8,"寻路至下个目标点");
            if (mappedPath!=null) path=mappedPath;
            if (AtFirstBossGate(path,spec,character))
            {
                spec.NearBossReached=WaitAtFirstBossGate(ui,spec,character,spec.TravelSeconds);
                return selected;
            }
            if (spec.NearBossName!=null && TryNearbyBoss(ui,spec,character,ref path))
            {
                spec.NearBossReached=true;
                return selected;
            }
            if (spec.BadeTankPull)
            {
                Func<BjxTenSoloFrame,bool> onRoute=f=>routeHud(f) && f.Character==character && f.PlayerHealth>1 &&
                    f.PartyTab!=null && !f.BossMenuVisible && !f.BattleRecommendationVisible;
                if (!onRoute(path) || !path.AssistantOff && !(path.AssistantActive && path.Assistant!=null))
                    path=EncounterWait(ui,character,f=>onRoute(f) && (f.AssistantOff || f.AssistantActive && f.Assistant!=null),
                        8,"芭德寻路前的武学助手状态");
                if (!path.AssistantOff)
                {
                    bool oldToast=path.AssistantStoppedToast;
                    ui.Click(path.Assistant);
                    path=EncounterWait(ui,character,f=>onRoute(f) && !f.AssistantActive &&
                        (f.AssistantOff || !oldToast && f.AssistantStoppedToast),8,"芭德蛇路前武学助手已关闭",pollMs:150);
                }
                ui.Log("BJX 芭德寻路前已核实原队十人、8/9及武学助手关闭，由侠客坦克先手");
            }
            if (spec.RidePath && NamedRideTarget(path,spec.Boss) || CanFollowWeirousi(path,spec) ||
                spec.BadeTankPull && AtEncounter(path,spec) && path.BossBar!=null && LeiyuBossInReach(path,25))
                ui.Log("BJX 已到"+spec.Boss+" "+path.BossDistance+" 尺，直接准备近身开战");
            else
            {
                bool liftApproach=spec.NearBossName=="骆耀阳" && spec.Cleared==0 && spec.Total==9 && path.Mounted==false &&
                    path.MinimapLabels!=null && !path.MinimapLabels.Contains("梭梭林营地") &&
                    (path.MinimapLabels.Contains("一之窟") || path.MinimapLabels.Contains("宝光岩"));
                if (spec.RidePath && !liftApproach) path=MountForPath(ui,path,character,routeHud);
                ui.Click(path.PathToNext);
                if (spec.RidePath) ui.Log("BJX "+spec.Cleared+"/"+spec.Total+" "+(path.Mounted==true?"骑乘":"步行")+"，已点击寻路至下个目标点");
                if (!String.IsNullOrEmpty(spec.Boss)) ui.Log("BJX 副本脚本已启动原生寻路，目标"+spec.Boss);
                else if (!spec.RidePath) ui.Log("BJX 副本脚本已确认满员并点击寻路至下个目标点");
                if (spec.RidePath && spec.NearBossName!=null) ObserveFirstRoute(ui,spec,character);
            }
        }
        return selected;
    }

    private static bool FullEncounterParty(BjxTenSoloFrame frame,string character,string[] expected)
    {
        return frame.ActiveParty!=null && frame.ActiveParty.Length==10 && frame.ActiveParty[0]==character &&
            frame.ActiveParty.Distinct().Count()==10 && (expected==null || IsLeiyuParty(frame,character,expected));
    }

    internal static bool SameCampAfterParty(BjxTenSoloFrame tracking,BjxTenSoloFrame current,DungeonEncounter spec,string role)
    {
        var entry=spec.RouteEntry;
        if (entry==null || entry.Dungeon!="一之窟" || entry.RouteOrigin!="梭梭林营地" || spec.RouteOrigin!=entry.RouteOrigin ||
            spec.Cleared!=3 || spec.Total!=9 || entry.Total!=spec.Total || spec.InPlace ||
            !AtlasHud(tracking,role,spec.Cleared,spec.Total) || !AtlasHud(current,role,spec.Cleared,spec.Total) ||
            tracking.MinimapLabels==null || current.MinimapLabels==null || current.PartyTab==null) return false;
        bool originalCamp=tracking.MinimapLabels.Contains(entry.RouteOrigin) || AtlasRoute(tracking,spec);
        return originalCamp && !current.MinimapLabels.Any(area=>entry.Areas.Contains(area) && area!=entry.RouteOrigin) &&
            current.MinimapLabels.Any(area=>area.Length>=3 && entry.RouteOrigin.StartsWith(area,StringComparison.Ordinal));
    }

    private static bool TryNearbyBoss(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string character,ref BjxTenSoloFrame current)
    {
        Func<BjxTenSoloFrame,bool> atDestination=f=>f.Character==character && f.PlayerHealth>1 && !f.PlayerDead &&
            f.DungeonExit!=null && f.PartyTab!=null && f.BossesDefeated==spec.Cleared && f.PathToNext!=null &&
            !f.BattleRecommendationVisible && !f.BossMenuVisible && f.MinimapLabels!=null && f.MinimapLabels.Any(spec.NearBossAreas.Contains);
        if (!atDestination(current)) return false;
        Func<BjxTenSoloFrame,bool> named=f=>f.BossBar!=null && f.BossBar.Text==spec.NearBossName+"血条";
        if (!named(current) && current.SelectTarget!=null)
        {
            ui.Click(current.SelectTarget);
            var selected=WaitFor(ui,f=>{
                if (f.Character!=null && f.Character!=character || f.PlayerDead ||
                    f.BossesDefeated.HasValue && f.BossesDefeated!=spec.Cleared)
                    throw new InvalidOperationException("近距首领核查时角色或秘境进度改变");
                return atDestination(f) && named(f);
            },5);
            if (selected==null)
            {
                current=EncounterWait(ui,character,f=>AtEncounterStart(f,spec) && f.BossesDefeated==spec.Cleared &&
                    f.PathToNext!=null && !f.BossMenuVisible,6,"近距目标未证实后的原生寻路入口");
                return false;
            }
            current=selected;
        }
        if (!named(current) || !LeiyuBossInReach(current,25) || !current.Mounted.HasValue) return false;
        if (current.Mounted.Value) current=ConfirmOnFoot(ui,spec,character,current,spec.NearBossName);
        ui.Log("BJX 已核实原队十人、"+spec.NearBossName+" "+current.BossDistance+" 尺与步行状态，直接进入具名首领步骤");
        return true;
    }

    private static bool AtFirstBossGate(BjxTenSoloFrame frame,DungeonEncounter spec,string role)
    {
        return spec.RidePath && spec.NearBossName=="骆耀阳" && spec.RouteEntry!=null && spec.RouteEntry.Dungeon=="一之窟" &&
            spec.Cleared==0 && spec.Total==9 && spec.NearBossAreas.Contains("行苦窟") &&
            AtlasHud(frame,role,0,9) && frame.PartyTab!=null && frame.MinimapLabels!=null && frame.MinimapLabels.Contains("行苦窟");
    }

    private static bool WaitAtFirstBossGate(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string role,int remaining)
    {
        ui.Log("BJX 已到行苦窟，沿用当前路线，在骆耀阳门前等剧情开门");
        DateTime nextSelect=ui.Now;
        var target=WaitFor(ui,f=>{
            if (f.Character!=null && f.Character!=role || f.Character==role && f.BossesDefeated.HasValue && f.BossesDefeated!=0)
                throw new InvalidOperationException("骆耀阳门前的角色或秘境进度已改变");
            if (f.Character==role && f.PlayerDead) throw new DungeonInjuryException();
            if (!AtFirstBossGate(f,spec,role)) return false;
            if (NamedRideTarget(f,spec.NearBossName) && f.Mounted.HasValue) return true;
            if (f.BossBar==null && f.SelectTarget!=null && ui.Now>=nextSelect)
            {
                ui.Click(f.SelectTarget);
                nextSelect=ui.Now.AddSeconds(8);
            }
            return false;
        },Math.Min(60,Math.Max(0,remaining)));
        if (target==null)
        {
            ui.Log("BJX 门前等待结束仍未核实近距骆耀阳，转入具名地图标记寻路");
            return false;
        }
        if (target.Mounted==true) target=ConfirmOnFoot(ui,spec,role,target,spec.NearBossName);
        ui.Log("BJX 门前已核实骆耀阳 "+target.BossDistance+" 尺及步行状态，直接进入首领步骤");
        return true;
    }

    private static BjxTenSoloFrame MountForPath(IBjxDungeonEncounterUi ui,BjxTenSoloFrame path,string character,
        Func<BjxTenSoloFrame,bool> routeHud)
    {
        if (path.Mounted!=false) return path;
        ui.TapGameKey('T');
        bool cast=false;
        var mounted=WaitFor(ui,f=>{
            if (f.Character!=null && f.Character!=character || f.PlayerDead)
                throw new InvalidOperationException("上马期间角色已改变或重伤");
            if (f.Character!=character || !routeHud(f)) return false;
            if (!cast && f.MountCast)
            {
                ui.Log("BJX 已从本次骑乘读条核实脱战，等上马完成后接续寻路");
                cast=true;
            }
            return f.Mounted==true;
        },8);
        if (mounted!=null) return mounted;
        ui.Log("BJX 未出现骑乘标志，复核当前进度并继续游戏寻路");
        return EncounterWait(ui,character,routeHud,6,"骑乘未确认后的寻路入口");
    }

    private static void ObserveFirstRoute(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string character)
    {
        int readings=0;
        byte[] terrain=null;
        int stationaryFrames=0;
        bool dismount=false,footRetried=false,footStuck=false;
        DateTime began=ui.Now, unchangedSince=began;
        Func<BjxTenSoloFrame,bool> atArena=f=>{
            if (f.Character!=null && f.Character!=character || f.PlayerDead ||
                f.Character==character && f.BossesDefeated.HasValue && f.BossesDefeated!=spec.Cleared)
                throw new InvalidOperationException("首段寻路期间角色、存活或进度改变");
            bool inArea=AtlasHud(f,character,spec.Cleared,spec.Total) && f.PartyTab!=null && f.MinimapLabels!=null &&
                f.MinimapLabels.Any(spec.NearBossAreas.Contains);
            readings=inArea?readings+1:0;
            return inArea && (NamedRideTarget(f,spec.NearBossName) || readings>=2);
        };
        Func<BjxTenSoloFrame,bool> observeRoute=f=>{
            if (atArena(f)) return true;
            if (!footRetried && f.Mounted==true && AtlasHud(f,character,0,9) && f.MinimapLabels!=null && f.MinimapLabels.Contains("宝光岩"))
            {
                dismount=true;
                return true;
            }
            var observed=f.FirstRouteTerrain;
            if (observed==null || observed.Length!=60 || !AtlasHud(f,character,0,9) || !f.Mounted.HasValue ||
                f.PartyTab==null || f.PathToNext==null || f.BossMenuVisible || f.BattleRecommendationVisible ||
                f.MinimapLabels==null || !f.MinimapLabels.Contains("一之窟"))
            { terrain=null; stationaryFrames=0; return false; }
            if (terrain==null || Enumerable.Range(0,60).Count(i=>Math.Abs(observed[i]-terrain[i])>14)>4)
            { terrain=observed; stationaryFrames=1; unchangedSince=ui.Now; return false; }
            stationaryFrames++;
            if (stationaryFrames<4 || ui.Now-began<TimeSpan.FromSeconds(20) || ui.Now-unchangedSince<TimeSpan.FromSeconds(15))
                return false;
            if (f.Mounted.Value) { dismount=!footRetried; return dismount; }
            if (footRetried) { footStuck=true; return true; }
            ui.Click(f.PathToNext);
            ui.Log("BJX 首段步行小地图持续静止，复点一次原生任务寻路");
            footRetried=true; terrain=null; stationaryFrames=0;
            return false;
        };
        var arrival=WaitFor(ui,observeRoute,spec.TravelSeconds);
        if (dismount)
        {
            Func<BjxTenSoloFrame,bool> route=f=>AtlasHud(f,character,0,9) && f.MinimapLabels!=null &&
                (f.MinimapLabels.Contains("一之窟") || f.MinimapLabels.Contains("宝光岩") || f.MinimapLabels.Any(spec.NearBossAreas.Contains));
            ui.TapGameKey('T');
            var foot=WaitFor(ui,f=>{
                if (f.PlayerDead || f.Character!=null && f.Character!=character)
                    throw new InvalidOperationException("升降台前下马期间角色已改变或重伤");
                return route(f) && f.Mounted==false;
            },8);
            if (foot==null) {
                EncounterWait(ui,character,route,4,"升降台前下马未确认后的原角色和秘境进度");
                ui.Log("BJX 首段下马未确认，已复核原角色和进度，转入骆耀阳地图标记寻路");
                return;
            }
            ui.Click(foot.PathToNext);
            ui.Log("BJX 已在升降台前确认步行，重新点击任务追踪寻路，等待进入行苦窟");
            int remaining=(int)Math.Ceiling((began.AddSeconds(spec.TravelSeconds)-ui.Now).TotalSeconds);
            footRetried=true; terrain=null; stationaryFrames=0;
            arrival=remaining>0?WaitFor(ui,observeRoute,remaining):null;
        }
        if (footStuck)
        {
            ui.Log("BJX 首段步行复点后小地图仍持续静止，提前转入骆耀阳具名地图标记寻路");
            return;
        }
        if (arrival!=null && AtFirstBossGate(arrival,spec,character))
        {
            int remaining=(int)Math.Ceiling((began.AddSeconds(spec.TravelSeconds)-ui.Now).TotalSeconds);
            spec.NearBossReached=WaitAtFirstBossGate(ui,spec,character,remaining);
        }
        else if (arrival!=null && TryNearbyBoss(ui,spec,character,ref arrival)) spec.NearBossReached=true;
        else ui.Log(arrival==null?"BJX 首段寻路已到等待上限，转入原地图标记寻路":"BJX 已抵达目标分区，转入地图标记寻路");
    }

    private static BjxTenSoloFrame ConfirmOnFoot(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string character,
        BjxTenSoloFrame current,string boss)
    {
        Func<BjxTenSoloFrame,bool> near=f=>f.DungeonExit!=null && f.PartyTab!=null && f.PlayerHealth>1 &&
            f.BossesDefeated==spec.Cleared && (NamedRideTarget(f,boss) || CanFollowWeirousi(f,spec)) &&
            (AtEncounterStart(f,spec) || f.MinimapLabels!=null && f.MinimapLabels.Any(spec.Areas.Contains));
        if (!near(current) || !current.Mounted.HasValue)
            current=EncounterWait(ui,character,f=>near(f) && f.Mounted.HasValue,12,"实名首领前的坐骑状态");
        if (current.Mounted==false) return current;
        ui.TapGameKey('T');
        current=EncounterWait(ui,character,f=>near(f) && f.Mounted==false,12,"实名首领前下马后的步行技能");
        ui.Log("BJX 已在"+boss+" "+current.BossDistance+" 尺确认下马");
        return current;
    }

    private static void RideToEncounter(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character)
    {
        Func<BjxTenSoloFrame,bool> tracking = f => AtEncounterStart(f,spec) && f.BossesDefeated == spec.Cleared &&
            f.PlayerHealth > 1 && f.PartyTab != null && !f.BossMenuVisible && !f.BattleRecommendationVisible;
        Func<BjxTenSoloFrame,bool> arrived = f => AtEncounter(f,spec) && AtRouteDestination(f,spec) && f.BossBar != null &&
            f.BossHealth > 0 && LeiyuBossInReach(f,8);
        bool wujingyuan=spec.Boss=="伍靖远" && spec.Cleared==6 && spec.Total==9 && spec.RideFrom=="真如洞" &&
            spec.RouteEntry!=null && spec.RouteEntry.Dungeon=="一之窟";
        Func<BjxTenSoloFrame,bool> nativeHud=f=>wujingyuan && f.Character==character && f.DungeonExit!=null &&
            !f.MountCast && !f.ShortcutPanelVisible && !f.ShortcutEditorVisible && !f.AtlasPanelOpen && tracking(f);
        Func<BjxTenSoloFrame,bool> combatBar=f=>nativeHud(f) && !f.Mounted.HasValue && f.CombatSkillBar;
        var current = EncounterWait(ui,character,f => tracking(f) && f.PathToNext != null && (f.Mounted.HasValue || nativeHud(f)),
            12,"骑乘前的副本进度、坐骑状态和寻路按钮");
        bool nativeRoute=!current.Mounted.HasValue;
        Func<BjxTenSoloFrame,bool> arrival=f=>arrived(f) && (!wujingyuan || NamedRideTarget(f,spec.Boss)) &&
            (f.Mounted.HasValue || combatBar(f));
        if (!arrival(current))
        {
            if (current.Mounted==false)
            {
                ui.TapGameKey('T');
                DateTime afterCast=ui.Now.AddSeconds(4);
                current = EncounterWait(ui,character,f => tracking(f) && f.PathToNext != null &&
                    (f.Mounted==true || ui.Now>=afterCast && nativeHud(f)),
                    12,"上马后的坐骑标志");
                nativeRoute=current.Mounted!=true;
            }
            ui.Click(current.PathToNext);
            ui.Log(nativeRoute ? "BJX 6/9 已核实原角色、路线和任务寻路按钮，使用游戏寻路至伍靖远" :
                "BJX 已核实骑乘，游戏自动寻路至" + spec.Boss);
            DateTime nextSelect = ui.Now, retryAt = ui.Now.AddSeconds(70);
            bool retried = false, checkedMap = false;
            var mapUi=ui as IBjxDungeonMapCheck;
            current = EncounterWait(ui,character,f => {
                if (!tracking(f))
                {
                    if (!checkedMap && ui.Now>=retryAt && mapUi!=null && spec.RouteEntry!=null &&
                        AtlasHud(f,character,spec.Cleared,spec.Total) && (f.Mounted.HasValue || wujingyuan) && f.PartyTab!=null)
                    {
                        checkedMap=true;
                        var verified=mapUi.VerifyDungeonMap(character,spec.Cleared,spec.RouteEntry);
                        if (verified!=null && AtlasHud(verified,character,spec.Cleared,spec.Total) && AtlasRoute(verified,spec))
                            ui.Log("BJX 寻路途中小地图未读全，已由大地图核实"+spec.RouteEntry.Dungeon+"和原进度，继续寻路");
                    }
                    return false;
                }
                if (!f.Mounted.HasValue && !nativeHud(f)) return false;
                bool destination=AtRouteDestination(f,spec);
                if (arrival(f)) return true;
                if (!retried && ui.Now >= retryAt && f.PathToNext != null &&
                    (destination || AtlasRoute(f,spec) || spec.VerifyRouteAfterStop))
                {
                    if (spec.VerifyRouteAfterStop && !destination) ui.TapGameKey(spec.StopKey);
                    ui.Click(f.PathToNext);
                    retried = true;
                    ui.Log("BJX 尚未到达具名首领，补一次任务寻路至" + spec.Boss);
                }
                else if (!destination && !AtlasRoute(f,spec)) return false;
                else if (f.BossBar == null && f.SelectTarget != null && ui.Now >= nextSelect)
                {
                    ui.Click(f.SelectTarget);
                    nextSelect = ui.Now.AddSeconds(8);
                }
                return false;
            },spec.TravelSeconds,"寻路到具名首领八尺内");
        }
        if (current.Mounted == true)
        {
            ui.TapGameKey('T');
            current=EncounterWait(ui,character,f => tracking(f) && arrival(f) &&
                (f.Mounted==false || combatBar(f) && NamedRideTarget(f,spec.Boss)),
                12,"下马后具名首领、距离和步行技能");
        }
        ui.Log(combatBar(current) ? "BJX 已核实伍靖远八尺内和可用战斗技能栏，继续核对十人和近身状态" :
            "BJX 已在" + spec.Boss + "八尺内确认下马，继续核对十人和近身状态");
    }

    private static BjxTenSoloFrame ApproachEncounterBoss(IBjxDungeonEncounterUi ui, DungeonEncounter spec,
        string character, string[] companions, BjxTenSoloFrame target, Func<BjxTenSoloFrame,bool> atTarget, Func<BjxTenSoloFrame,bool> ready)
    {
        ui.Click(target.PartyTab);
        var current = EncounterWait(ui, character, f => atTarget(f) && IsLeiyuParty(f, character, companions) &&
            f.BossBar != null && !f.BossMenuVisible, 12, "目标首领和原队十人", returnTravelInjury: spec.RetryTravelDeath);
        if (current.PlayerDead) return current;
        if (spec.BadeTankPull) return ApproachBade(ui,spec,character,companions,current,atTarget,ready);
        if (spec.FollowTarget || !LeiyuBossInReach(current, 4))
        {
            ui.Click(current.BossBar);
            var menu = EncounterWait(ui, character, f => f.BossFollow != null && (IsLeiyuParty(f,character,companions) ||
                f.FullLivePartyVisible && f.Character==character && f.PlayerHealth>1 && f.DungeonExit!=null &&
                f.BossMenuVisible && f.BossBar!=null && f.BossBar.Text==spec.Boss+"血条" && f.BossMaximum>0 &&
                f.BossMaximum==current.BossMaximum && f.BossHealth>0 && !f.DifferentBossSelected),
                8, "指定首领的跟随菜单", returnTravelInjury: spec.RetryTravelDeath);
            if (menu.PlayerDead) return menu;
            ui.Click(menu.BossFollow);
            if (spec.FollowTarget) ui.Log("BJX 已从" + spec.Boss + "实名目标菜单点击跟随");
        }
        return EncounterWait(ui, character, f => ready(f) && (f.AssistantActive || f.AssistantOff),
            60, "近距目标与武学助手", returnTravelInjury: spec.RetryTravelDeath);
    }

    private static BjxTenSoloFrame ApproachBade(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character,
        string[] companions, BjxTenSoloFrame current, Func<BjxTenSoloFrame,bool> atTarget, Func<BjxTenSoloFrame,bool> ready)
    {
        var eligible = companions.Where(TankPriority.Contains).ToArray();
        string tank = spec.Prepare && TankPriority.Contains(companions[0]) ? companions[0] : eligible.Length == 1 ? eligible[0] : null;
        if (tank == null) throw new InvalidOperationException("无法核实本次芭德出战阵容的坦克");
        Func<BjxTenSoloFrame,bool> atPull=f=>atTarget(f) && f.BossBar!=null && f.AssistantOff &&
            ReadyAtLeiyuBoss(f,character,companions,25);
        if (!atPull(current))
        {
            current=EncounterWait(ui,character,atPull,12,"芭德25尺内的原队十人和已关闭助手",
                returnTravelInjury:spec.RetryTravelDeath,pollMs:250);
            if (current.PlayerDead) return current;
        }

        Func<BjxTenSoloFrame,bool> nearUntouched=f=>LeiyuBossInReach(f,4) && f.BossMaximum>0 &&
            f.BossHealth==f.BossMaximum && (String.IsNullOrEmpty(f.BossTargetName) || f.BossTargetName==character);
        bool prefollow=nearUntouched(current);
        if (prefollow)
        {
            ui.Click(current.BossBar);
            var menu = EncounterWait(ui,character,f => atTarget(f) && f.PlayerHealth > 1 && f.AssistantOff &&
                f.BossFollow != null && f.BossMenuVisible && f.BossBar != null && nearUntouched(f),
                8,"芭德满血时的近身跟随菜单",returnTravelInjury:spec.RetryTravelDeath);
            if (menu.PlayerDead) return menu;
            ui.Click(menu.BossFollow);
            ui.Log("BJX 芭德满血，在首领脚下已从实名菜单点击跟随，保持武学助手关闭");
            current=EncounterWait(ui,character,f=>atTarget(f) && f.PlayerHealth>1 && f.AssistantOff &&
                ReadyAtLeiyuBoss(f,character,companions,25),8,"跟随后原十人队和已关闭助手",returnTravelInjury:spec.RetryTravelDeath);
            if (current.PlayerDead) return current;
        }
        ui.Log("BJX 芭德 " + current.BossDistance + " 尺，先指挥九侠客，由" + tank + "接仇恨");
        if (!CommandLeiyuParty(ui,current,character,companions,25)) throw new InvalidOperationException("芭德坦克先手未核实侠客开战按钮");
        if (current.Engage == null) CloseLeiyuShortcutPanel(ui,character);
        current = EncounterWait(ui,character,f=>atTarget(f) && f.PlayerHealth>1 && !f.BossMenuVisible &&
            !f.BattleRecommendationVisible && LeiyuBossInReach(f,35) && f.AssistantOff && f.BossBar != null &&
            f.BossTargetName == tank,25,"芭德目标已转向本次出战坦克" + tank,pollMs:200);
        ui.Log("BJX 芭德目标已核实为" + tank);
        if (prefollow && ready(current)) return current;

        var follow = new DungeonBadeFollow();
        if (!prefollow) follow.Open(ui,current);
        else follow.Update(ui,current);
        return EncounterWait(ui,character,f=>{
            if (!atTarget(f) || !f.AssistantOff || f.PlayerHealth <= 1 || f.BattleRecommendationVisible) return false;
            if (ready(f) && f.BossTargetName == tank && (prefollow || follow.Requested)) return true;
            if (f.BossTargetName == tank || follow.MenuRequested) follow.Update(ui,f);
            return false;
        },60,"芭德坦克持仇恨并已跟随至4尺内",pollMs:200);
    }

    private sealed class DungeonBadeFollow
    {
        private DateTime nextRequest = DateTime.MinValue;
        internal bool MenuRequested { get; private set; }
        internal bool Requested { get; private set; }
        private bool returning;

        internal void Open(IBjxDungeonEncounterUi ui, BjxTenSoloFrame frame)
        {
            ui.Click(frame.BossBar);
            MenuRequested = true;
            nextRequest = ui.Now.AddSeconds(2);
        }

        internal void Update(IBjxDungeonEncounterUi ui, BjxTenSoloFrame frame)
        {
            if (frame.PlayerDead || frame.PlayerHealth <= 1 || frame.BattleRecommendationVisible ||
                frame.BossBar == null || frame.BossHealth <= 0 || !LeiyuBossInReach(frame,35)) return;
            if (MenuRequested && frame.BossMenuVisible && frame.BossFollow != null)
            {
                ui.Click(frame.BossFollow);
                ui.Log("BJX 芭德 " + frame.BossDistance + " 尺，已从实名菜单跟随首领");
                Requested = returning = true;
                MenuRequested = false;
                nextRequest = ui.Now.AddSeconds(2);
            }
            else if (frame.BossDistance <= 4 && !frame.BossMenuVisible)
            {
                if (returning) ui.Log("BJX 芭德已跟回首领 " + frame.BossDistance + " 尺");
                returning = MenuRequested = false;
            }
            else if (frame.BossDistance >= 6 && !frame.BossMenuVisible && ui.Now >= nextRequest) Open(ui,frame);
        }
    }

    private static BjxTenSoloFrame ResumeRouteAtCamp(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character)
    {
        return RestAtVerifiedCamp(ui,spec,character,spec.Cleared,null,spec.Boss);
    }

    private static BjxTenSoloFrame RecoverDungeonDeath(IBjxDungeonEncounterUi ui, DungeonTrip trip, string character, int? cleared)
    {
        if (trip.DeathRetryLimit < 1 || trip.DeathRecoveryArea == null) throw new InvalidOperationException("没有可用的重伤重试配置");
        return RestAtVerifiedCamp(ui,trip.DeathRecoveryArea,character,cleared,trip,null);
    }

    private static BjxTenSoloFrame RestAtVerifiedCamp(IBjxDungeonEncounterUi ui, DungeonEncounter spec,
        string character, int? cleared, DungeonTrip retry, string boss)
    {
        bool requestedQuest = false;
        var injured = WaitFor(ui, f => {
            if (f.Character != null && f.Character != character) throw new InvalidOperationException("重伤后角色已改变");
            if (f.Character != character || !f.PlayerDead || f.RestAtCamp == null || !AtEncounter(f, spec) ||
                retry != null && !f.InjuryMenuVisible) return false;
            if (f.BossesDefeated.HasValue && (cleared.HasValue ? f.BossesDefeated == cleared :
                f.BossesDefeated >= 0 && f.BossesDefeated < spec.Total)) return true;
            if (!requestedQuest && !f.BossesDefeated.HasValue && f.QuestTab != null && f.PartyTab == null)
            {
                requestedQuest = true;
                ui.Click(f.QuestTab);
            }
            return false;
        }, 15);
        if (injured == null) throw new InvalidOperationException("寻路重伤后无法核实当前秘境进度和免费回营入口");
        int progress = injured.BossesDefeated.Value;
        if (retry != null)
        {
            int used;
            retry.DeathsAtProgress.TryGetValue(progress,out used);
            if (used >= retry.DeathRetryLimit) throw new InvalidOperationException("进度 " + progress + "/" + spec.Total +
                " 的重伤重试 " + used + " 次已用尽");
            retry.DeathsAtProgress[progress] = used + 1;
            ui.Log("BJX " + character + " 在" + spec.Dungeon + "进度 " + progress + "/" + spec.Total +
                " 重伤，回营重试 " + (used+1) + "/" + retry.DeathRetryLimit);
        }
        ui.Click(injured.RestAtCamp);
        ui.CardStep(DungeonActivity.Revive, retry: "camp");
        if (retry == null) ui.Log("BJX 去" + boss + "途中本人重伤，已点击回营地休息");
        var camp = WaitFor(ui, f => {
            if (f.Character != null && f.Character != character) throw new InvalidOperationException("回营后角色已改变");
            return f.Character == character && !f.PlayerDead && f.PlayerHealth > 1 && AtEncounter(f, spec) &&
                f.BossesDefeated == progress && f.PathToNext != null;
        }, 90);
        if (camp == null) throw new InvalidOperationException("回营后无法核实原角色、进度和寻路入口");
        if (retry != null) camp = StopCampWalking(ui,spec,character,camp);
        if (retry != null) ui.Log("BJX 回营已确认" + character + "气血恢复、进度 " + progress + "/" + spec.Total + "，将从当前进度重新组队寻路");
        return camp;
    }

    private static BjxTenSoloFrame StopCampWalking(IBjxDungeonEncounterUi ui, DungeonEncounter spec,
        string character, BjxTenSoloFrame camp)
    {
        if (spec.RouteOrigin == null || !AtEncounter(camp,spec) || !camp.MinimapLabels.Contains(spec.RouteOrigin)) return camp;
        Func<BjxTenSoloFrame,bool> atCamp = f => f.Character==character && f.PlayerHealth>1 && !f.PlayerDead &&
            AtEncounter(f,spec) && f.MinimapLabels.Contains(spec.RouteOrigin) && f.BossesDefeated==camp.BossesDefeated && f.PathToNext!=null;
        if (!atCamp(camp)) throw new InvalidOperationException("无法确认营地停步前的角色、进度和寻路入口");
        ui.TapGameKey(spec.StopKey);
        ui.ExpectWalkingToast(false);
        var stopped = EncounterWait(ui,character,atCamp,5,"停步后的原角色、营地、进度和寻路入口");
        ui.Log("BJX " + spec.RouteOrigin + " 已短按 " + spec.StopKey + " 停步，" +
            (stopped.WalkingStopped!=null ? "游戏已确认关闭自动前进" : "未显示关闭提示，已核实角色和当前进度"));
        return stopped;
    }

    private static BjxTenSoloFrame FindEncounterTarget(IBjxDungeonEncounterUi ui, DungeonEncounter spec, string character, EncounterDamage damage)
    {
        DateTime nextSelect = ui.Now.AddSeconds(3);
        var stall = spec.TaijiFirst ? new TaijiRouteStall() : null;
        bool usedMap = false;
        return EncounterWait(ui, character, f => {
            if (!usedMap && stall!=null && stall.Observe(f,character,ui.Now))
            {
                usedMap=true;
                FollowXingMarker(ui,f,character);
                return false;
            }
            bool inTargetArea=AtEncounter(f,spec);
            if ((!inTargetArea && !AtlasRoute(f,spec) && !OnRideStage(f,spec)) || f.PartyTab==null) return false;
            if (inTargetArea) damage.Observe(f);
            if (f.BossesDefeated == spec.Cleared + 1)
            {
                if (!damage.Confirmed) throw new InvalidOperationException("寻路期间进度增加，但未观察到指定首领掉血或血量归零");
                return true;
            }
            if (f.BossesDefeated != spec.Cleared) return false;
            if (inTargetArea && f.BossBar != null && f.BossHealth > 0 && (f.BossDistance <= 25 || CanFollowWeirousi(f,spec))) return true;
            if (ui.Now >= nextSelect && f.SelectTarget != null)
            {
                ui.Click(f.SelectTarget);
                nextSelect = ui.Now.AddSeconds(8);
            }
            return false;
        }, spec.TravelSeconds, "指定首领" + spec.Boss, returnTravelInjury: spec.RetryTravelDeath);
    }

    internal static BjxTenSoloFrame EnterHouArena(IBjxDungeonEncounterUi ui,DungeonEncounter spec,string role,BjxTenSoloFrame start)
    {
        Func<BjxTenSoloFrame,bool> stage=f=>AtlasHud(f,role,2,6) && AtEncounter(f,spec) && f.PartyTab!=null;
        Func<BjxTenSoloFrame,bool> target=f=>stage(f) && f.BossBar!=null && f.BossBar.Text=="侯青血条" &&
            f.BossHealth>0 && LeiyuBossInReach(f,8) && !f.DifferentBossSelected;
        Func<BjxTenSoloFrame,bool> fighting=f=>target(f) && f.BossHealth<f.BossMaximum;
        if (!fighting(start))
        {
            var atNpc=EncounterWait(ui,role,f=>fighting(f) || stage(f) && f.LiangTalk!=null,180,"梁天火交互或场内受伤的侯青");
            if (!fighting(atNpc))
            {
                ui.Click(atNpc.LiangTalk);
                var dialog=WaitFor(ui,f=>f.LiangStart!=null && (f.Character==null || f.Character==role),8);
                if (dialog==null) throw new InvalidOperationException("未核实梁天火与「我们上吧！」");
                ui.Click(dialog.LiangStart);
                var position=EncounterWait(ui,role,f=>stage(f) && f.HouAhead && f.LiangDistance<=4,10,"梁天火身旁与正前方的侯青");
                // Release W after each pulse. Distance from Liang is visible even before targeting Hou.
                for (int step=0;step<4 && position.LiangDistance<9;step++)
                {
                    int prior=position.LiangDistance.Value;
                    ui.HoldMovementKey('W',prior<6 ? 550 : 320);
                    position=EncounterWait(ui,role,f=>stage(f) && f.LiangDistance>prior,3,"松开 W 后复核与梁天火的距离");
                }
                if (position.LiangDistance<9 || position.LiangDistance>12 || position.LiangTalk!=null)
                    throw new InvalidOperationException("未到场内停步位置，已停止移动并保留 2/6");
                if (position.SelectTarget==null) throw new InvalidOperationException("场内未核实选敌按钮，已停步");
                ui.Click(position.SelectTarget);
            }
        }
        var current=EncounterWait(ui,role,f=>target(f) && f.Assistant!=null && (f.AssistantOff || f.AssistantActive),12,"八尺内的侯青与武学助手");
        if (current.AssistantOff)
        {
            ui.Click(current.Assistant);
            current=EncounterWait(ui,role,f=>target(f) && f.AssistantActive,8,"侯青场内已启用的武学助手");
        }
        if (current.Engage!=null) ui.Click(current.Engage);
        return EncounterWait(ui,role,f=>fighting(f) && f.AssistantActive,20,"近距侯青已掉血，继续观察至 3/6");
    }

    internal sealed class TaijiRouteStall
    {
        private byte[] terrain;
        private int frames;
        private DateTime since;

        internal bool Observe(BjxTenSoloFrame f,string role,DateTime now)
        {
            var sample=f.FirstRouteTerrain;
            if (f.TaijiMapOpen==null || !AtlasHud(f,role,0,6) || f.PartyTab==null || f.BossBar!=null || f.DifferentBossSelected ||
                sample==null || sample.Length!=60)
            { terrain=null; frames=0; return false; }
            if (terrain==null || Enumerable.Range(0,60).Count(i=>Math.Abs(terrain[i]-sample[i])>14)>4)
            { terrain=sample; frames=1; since=now; return false; }
            return ++frames>=4 && now-since>=TimeSpan.FromSeconds(15);
        }
    }

    internal static void FollowXingMarker(IBjxDungeonEncounterUi ui,BjxTenSoloFrame hud,string role)
    {
        ui.Log("BJX 太极宫 0/6 小地图持续静止，打开地图核对 1-邢廷恩");
        ui.Click(hud.TaijiMapOpen);
        var map=WaitFor(ui,f=>f.AtlasPanelOpen,8);
        if (map!=null && map.AtlasDungeon=="太极宫" && map.XingAutoPath==null && map.XingMarker!=null)
        {
            ui.Click(map.XingMarker);
            map=WaitFor(ui,f=>f.AtlasPanelOpen && f.AtlasDungeon=="太极宫" && f.XingAutoPath!=null,5);
        }
        if (map==null || map.AtlasDungeon!="太极宫" || map.XingAutoPath==null)
        {
            var last=ui.Capture();
            if (!ui.Cancelled && last.AtlasPanelOpen && last.AtlasClose!=null) ui.Click(last.AtlasClose);
            throw new InvalidOperationException("未核实太极宫 1-邢廷恩及自动寻路按钮，保留当前副本");
        }
        ui.Click(map.XingAutoPath);
        EncounterWait(ui,role,f=>AtlasHud(f,role,0,6),8,"地图寻路后的原角色与太极宫首关进度");
    }

    private static BjxTenSoloFrame EncounterWait(IBjxDungeonEncounterUi ui, string character, Func<BjxTenSoloFrame, bool> condition,
        int seconds, string stage, int missingCharacterSeconds = 0, Func<DateTime> renewedDeadline = null, bool returnTravelInjury = false,
        int pollMs = 750, Action onUnknownRole = null, IBjxDungeonFightCapture fightCapture = null)
    {
        var deadline = ui.Now.AddSeconds(seconds);
        var lastCharacter = ui.Now;
        BjxTenSoloFrame lastFrame = null;
        do
        {
            if (ui.Cancelled) throw new OperationCanceledException();
            var frame = fightCapture==null ? ui.Capture() : fightCapture.CaptureFightFrame(character);
            if (ui.Cancelled) throw new OperationCanceledException();
            lastFrame = frame;
            if (frame.Character==null && onUnknownRole!=null) onUnknownRole();
            if (frame.Character != null && frame.Character != character) throw new InvalidOperationException("副本脚本运行期间角色已改变");
            if (frame.Character == character && frame.PlayerDead)
            {
                if (returnTravelInjury) return frame;
                throw new DungeonInjuryException();
            }
            if (frame.Character == character) lastCharacter = ui.Now;
            else if (missingCharacterSeconds > 0 && (ui.Now - lastCharacter).TotalSeconds >= missingCharacterSeconds)
                throw new InvalidOperationException("自动前进期间持续无法确认当前角色");
            if ((frame.Character == character || frame.BattleRecommendationVisible) && condition(frame)) return frame;
            ui.Delay(pollMs);
        } while (ui.Now < (renewedDeadline == null ? deadline : renewedDeadline()));
        string detail = "";
        if (lastFrame!=null && (stage=="停步后的原角色、营地、进度和寻路入口" || stage=="寻路至下个目标点"))
            detail="（角色 "+(lastFrame.Character ?? "?")+"，营地地名 "+String.Join("、",lastFrame.MinimapLabels ?? new string[0])+
                "，进度 "+(lastFrame.BossesDefeated.HasValue?lastFrame.BossesDefeated.Value.ToString():"?")+
                "，出口 "+(lastFrame.DungeonExit!=null)+"，寻路 "+(lastFrame.PathToNext!=null)+"）";
        if (lastFrame != null && stage == "目标首领和原队十人")
        {
            string area = String.Join("、", lastFrame.MinimapLabels ?? new string[0]);
            detail = "（区域 " + area + "，角色 " + lastFrame.Character + "，首领血条 " +
                (lastFrame.BossBar == null ? "未读到" : "已读到") + "，队伍 " +
                (lastFrame.ActiveParty == null ? "未读全" : String.Join("、", lastFrame.ActiveParty)) + "）";
        }
        throw new InvalidOperationException("副本脚本超时，无法确认" + stage + detail);
    }
}

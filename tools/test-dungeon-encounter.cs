using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

internal static class DungeonEncounterCases
{
    private static readonly bool HasFieldCrops = System.IO.File.Exists(
        System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portrait-combat.png"));

    private class Ui : IBjxDungeonEncounterUi
    {
        internal bool BriefWalkingToast;
        internal string OrbitToastScene;
        internal string ChangeWhileWalkingBeforeCommand;
        internal int WalkReceiptsBeforeCommand, CommandButtonX;
        internal bool MissingWalk, EngageInDrawer, DrawerOpen, StopInDrawer;
        private bool checkingAfterOrbitToast;
        internal bool HidePartyWalk,DamageOnlyWhileWalking,ThreeNonWalkShortcuts;
        private bool? pendingWalkingToast;
        public void ExpectWalkingToast(bool enabled)
        {
            pendingWalkingToast = Walking;
        }
        internal bool Party, Travelling, Walking, Commanded, AlreadyHurt, KillDuringTravel, Dead, HideWalkState, NoDamage, ShortParty, DieInFight;
        internal string Area = "沉沙滩";
        internal int StartingStage;
        internal string TargetAfterCommand;
        internal string WalkToArea;
        internal int ArriveAtMs;
        internal string AreaAfterTransit;
        internal bool OutsideDuringTransit;
        internal bool PushAfterBadeEngage, PushOnFirstFollow, UntargetedOnArrival;
        internal bool Locked, HideLock, LoseLock, HideStop, SwitchedDuringFight, InjuredWithOneHp;
        internal bool ObscureFirstStop, FirstKeyIgnored;
        internal bool RecheckedWalk;
        internal bool AssistantOff, RearSeen, InRear, RefuseOff, NoMovementFeedback;
        internal bool HideAssistantOnParty, ExitToastOnly, OldExitToast, WrongStageAfterToggle;
        internal bool WeiRetry, BoundaryNearWei;
        internal int ArrivalAssistantGaps;
        internal bool MuInParty, TargetMenu, BlockFollow;
        internal string MenuPartyScene;
        internal bool KnockBack, EarlyLowReading;
        internal bool HideCampRest;
        internal bool FreshAfterCamp;
        internal int CampStopKeys,PreCommandStops;
        internal bool RideTest, IsMounted, HideRideState, BlockMount, BlockDismount, StayAtOrigin, DismountedOnPath;
        internal bool NearProbe, RevealNear;
        internal string TerrainScene;
        internal string NearLabel="骆耀阳";
        internal bool NoNamedBoss;
        internal int? AtlasStage;
        internal string AtlasDungeon="一之窟";
        internal int MountKeys;
        internal bool MountProbeOnly;
        internal int TravelInjuries, FollowTravelInjuries;
        internal decimal Distance = 3;
        internal int DistanceAfterLock;
        internal readonly List<char> Moves = new List<char>();
        internal readonly List<int> MoveDurations = new List<int>();
        internal int Stage, Elapsed, Keys, Paths, EndAt = 2250;
        internal int AdvanceOnPath;
        internal readonly List<string> Clicks = new List<string>();
        public bool Cancelled { get; set; }
        public DateTime Now { get { return new DateTime(2026, 1, 1).AddMilliseconds(Elapsed); } }
        public void Delay(int milliseconds) { Elapsed += milliseconds; Update(); }
        private static BjxLoginText Button(string text) { return new BjxLoginText { Text = text }; }
        public virtual BjxTenSoloFrame Capture()
        {
            bool walkReply=pendingWalkingToast==true;
            var f = new BjxTenSoloFrame {
                Character = SwitchedDuringFight && Commanded && Elapsed > 0 ? "另一角色" : "主角",
                PlayerHealth = Dead ? (InjuredWithOneHp ? 1 : 0) : 100, InjuryMenuVisible = Dead && InjuredWithOneHp, DungeonExit = Button("退出"),
                MinimapLabels = new[] { Area }, AssistantActive = !AssistantOff, AssistantOff = AssistantOff, Assistant = Button("武学助手"),
                Engage = Button("开战"), AutoWalk = Button("行走"),
                Walking = Walking && !HideWalkState && (!BriefWalkingToast || pendingWalkingToast == true) ? Button("已开启自动前进") : null,
                WalkingStopped = !Walking && Keys > 0 && !HideStop && !(ObscureFirstStop && Keys==1 && !RecheckedWalk) &&
                    (!BriefWalkingToast || pendingWalkingToast == false) ? Button("已关闭自动前进") : null
            };
            if (OutsideDuringTransit) f.DungeonExit = null;
            if (MissingWalk || HidePartyWalk && Party) f.AutoWalk=null;
            f.Engage.X=Walking ? 43 : 38;
            if (EngageInDrawer && Walking)
            {
                f.ShortcutPanelEntry=Button("快捷操作"); f.Engage=null;
                if (DrawerOpen)
                {
                    f.ShortcutPanelVisible=true; f.PanelEngage=Button("开战"); f.CloseShortcutPanel=Button("关闭快捷操作");
                    if (StopInDrawer) f.WalkingStopped=Button("已关闭自动前进");
                }
            }
            if (ThreeNonWalkShortcuts) { f.AutoWalk = null; f.AllShortcutSlotsExcludeWalk = true; }
            bool turnedOff=Clicks.Contains("武学助手") && Paths==0;
            if (ExitToastOnly && turnedOff) f.AssistantOff=false;
            if (HideAssistantOnParty && Party && !Travelling) { f.AssistantActive=false; f.AssistantOff=false; }
            if (Party && Travelling && !Commanded && ArrivalAssistantGaps>0)
            { ArrivalAssistantGaps--; f.AssistantOff=false; f.AssistantActive=false; }
            f.AssistantStoppedToast=OldExitToast || ExitToastOnly && turnedOff;
            if (AtlasStage==Stage && !Party) f.MapVerifiedDungeon=AtlasDungeon;
            pendingWalkingToast = null;
            if ((RideTest || NearProbe || MountProbeOnly) && !HideRideState) f.Mounted = IsMounted;
            if (TerrainScene!=null && Travelling)
                f.FirstRouteTerrain=Enumerable.Range(0,60).Select(i=>(byte)((i*3+(TerrainScene=="移动"?Elapsed/40:0))%255)).ToArray();
            if (NearProbe) f.SelectTarget=Button("选择目标");
            if (Dead && InjuredWithOneHp && !HideCampRest) f.RestAtCamp = Button("回营地休息");
            if (Party) {
                f.QuestTab = Button("任务");
                f.ActiveParty = new[] { "主角","茸茸","阮闲舟","温辞秋","年小熊","鲤素","阮归云","温折枝","年小鹿","沈剑心" };
                if (MuInParty) f.ActiveParty[2] = "沐晴柔";
                if (ShortParty) f.ActiveParty = f.ActiveParty.Take(9).ToArray();
            } else {
                f.BossesDefeated = WrongStageAfterToggle && turnedOff ? Stage-1 : Stage;
                f.PathToNext = Button("寻路");
                f.PartyTab = Button("队伍");
            }
            if (Travelling && Stage == StartingStage && !NoNamedBoss) {
                f.BossLocked = Locked;
                if (!Locked && !HideLock) f.LockBoss = Button("锁定首领");
                f.BossBar = Button(NearProbe?NearLabel+"血条":"血条"); f.BossMaximum = 100; f.BossHealth = AlreadyHurt ? 70 : 100;
                if (Elapsed > 0 && !NoDamage && (!DamageOnlyWhileWalking || Walking) &&
                    (AlreadyHurt || KillDuringTravel || Commanded)) f.BossHealth -= 50 * Elapsed / EndAt;
                if (EarlyLowReading && Commanded && Elapsed == 750) f.BossHealth = 1;
                f.BossDistance = KillDuringTravel ? 30 : Distance;
                if (WeiRetry) { f.BossBar.Text="韦柔丝血条"; f.ArenaBoundaryWarning=BoundaryNearWei; }
                f.BossTargetName = Commanded ? TargetAfterCommand : UntargetedOnArrival ? null : "主角";
                f.BossMenuVisible = TargetMenu;
                if (TargetMenu && !BlockFollow) f.BossFollow = Button("跟随首领");
                if (TargetMenu && MenuPartyScene!=null)
                {
                    f.ActiveParty=null;
                    f.FullLivePartyVisible=MenuPartyScene!="缺队员";
                    f.BossBar.Text=(MenuPartyScene=="错首领"?"其他人":"田承嗣")+"血条";
                    if (MenuPartyScene=="血量上限变化") f.BossMaximum=103;
                }
                if (RearSeen) f.Facing = new DungeonGroundFacing { Distance = InRear ? -7 : 15, Away = Commanded ? 'D' : 'A' };
            }
            if (OrbitToastScene!=null)
            {
                if (walkReply && f.Walking!=null)
                {
                    checkingAfterOrbitToast=true;
                    f.BossBar=null; f.BossDistance=null; f.BossLocked=false; f.LockBoss=null;
                    if (OrbitToastScene=="换目标") f.DifferentBossSelected=true;
                    if (OrbitToastScene=="异角色") f.Character="另一角色";
                    if (OrbitToastScene=="异地") f.DungeonExit=null;
                    if (OrbitToastScene=="变进度") f.BossesDefeated=Stage+1;
                }
                else if (checkingAfterOrbitToast)
                {
                    checkingAfterOrbitToast=false;
                    if (OrbitToastScene=="超时") Elapsed+=5000;
                    if (OrbitToastScene=="未闭锁") { f.BossLocked=false; f.LockBoss=Button("锁定首领"); }
                    if (OrbitToastScene=="下一帧仍缺名") f.BossBar=null;
                    if (OrbitToastScene=="下一帧角色不明") f.Character=null;
                }
            }
            if (Walking && !Commanded)
            {
                if (f.Walking!=null) WalkReceiptsBeforeCommand++;
                if (ChangeWhileWalkingBeforeCommand=="缺员") f.ActiveParty=null;
                if (ChangeWhileWalkingBeforeCommand=="换首领") f.DifferentBossSelected=true;
                if (ChangeWhileWalkingBeforeCommand=="上限改变") f.BossMaximum=101;
                if (ChangeWhileWalkingBeforeCommand=="助手关闭") f.AssistantActive=false;
            }
            return f;
        }
        public virtual void Click(BjxLoginText target)
        {
            if (Area == "未识别过渡地点") throw new Exception("过渡地名未确认时不能点击" + target.Text);
            Clicks.Add(target.Text);
            switch (target.Text) {
                case "队伍": Party = true; break;
                case "任务": Party = false; break;
                case "寻路":
                    if (RideTest && Stage!=6 && !IsMounted && !(DismountedOnPath && Paths>0)) throw new Exception("骑乘回执前不能寻路");
                    if (RideTest && !StayAtOrigin) Area = "涅槃窟";
                    if (WalkToArea != null) Area = WalkToArea;
                    Paths++; Travelling = true;
                    if (DismountedOnPath) IsMounted=false;
                    if (AdvanceOnPath>0 && Paths==AdvanceOnPath) Stage++;
                    if (TravelInjuries > 0) { TravelInjuries--; Dead = InjuredWithOneHp = true; }
                    break;
                case "回营地休息": Dead = Travelling = false;
                    if (FreshAfterCamp) Commanded = Walking = Locked = Party = false;
                    break;
                case "锁定首领": Locked = true; if (DistanceAfterLock>0) Distance=DistanceAfterLock; break;
                case "行走": if (Stage==StartingStage && !Locked) throw new Exception("行走前须锁定首领");
                    if (Stage!=StartingStage) RecheckedWalk=true;
                    Walking = !Walking; break;
                case "开战": CommandButtonX=target.X; Commanded = true; InRear = false; break;
                case "快捷操作": DrawerOpen=true; break;
                case "关闭快捷操作": DrawerOpen=false; break;
                case "血条": case "苏什血条": case "韦柔丝血条": case "伍靖远血条": TargetMenu = true; break;
                case "跟随首领":
                    TargetMenu = false;
                    if (TargetAfterCommand != null || RideTest) Distance = 3;
                    if (PushOnFirstFollow && Commanded) { PushOnFirstFollow=false; Distance=14; }
                    if (FollowTravelInjuries > 0) { FollowTravelInjuries--; Dead = InjuredWithOneHp = true; }
                    break;
                case "扶摇": if (target.Width < 1 || target.Height < 1 || target.Window != 17) throw new Exception("扶摇热键坐标失效"); break;
                case "武学助手": if (!RefuseOff) AssistantOff = !AssistantOff; break;
                case "选择目标": if (RevealNear) NoNamedBoss=false; break;
                case "寒山剑剑身": case "钟不归血条": case "跟随钟不归": break;
                default: throw new Exception("未预期的点击 " + target.Text);
            }
        }
        public void TapGameKey(char key) {
            if (key==(char)27 && TargetMenu) { TargetMenu=false; Clicks.Add("关闭目标菜单"); return; }
            if (key=='W' && Area=="梭梭林营地" && !Dead) { CampStopKeys++; Walking=false; return; }
            if (key == 'T' && (RideTest || NearProbe || MountProbeOnly)) {
                MountKeys++;
                if (!(IsMounted ? BlockDismount : BlockMount)) IsMounted = !IsMounted;
                return;
            }
            if (key != 'A') throw new Exception("结束键错误");
            if (!Commanded) PreCommandStops++;
            Keys++;
            if (!(FirstKeyIgnored && Keys==1)) Walking = false;
        }
        public void Jump() { Clicks.Add("空格起跳"); }
        public void HoldMovementKey(char key, int milliseconds) {
            if (Dead || milliseconds < 60 || milliseconds > 1250) throw new Exception("无效位移");
            Moves.Add(key); MoveDurations.Add(milliseconds);
            if (NoMovementFeedback) return;
            if (WeiRetry && !Commanded)
            {
                if (!Locked || Walking || key!='S') throw new Exception("韦柔丝拉距必须在闭锁后、行走前");
                Distance+=6;
                return;
            }
            if (RearSeen) InRear = true;
            else if (!Commanded || !AssistantOff) throw new Exception("拉距前应已开战且助手关闭");
            else Distance = key == 'S' ? 12 : key == 'A' ? 15 : 14;
        }
        public void Log(string text) {}
        public void Fill(BjxLoginText target, string value) { throw new NotSupportedException(); }
        public void ScrollRoster(bool down) { throw new NotSupportedException(); }
        internal void Update() {
            if (AreaAfterTransit != null && Elapsed >= ArriveAtMs) Area = AreaAfterTransit;
            if (PushAfterBadeEngage && Commanded && !AssistantOff && Elapsed>=750) { Distance=23; PushAfterBadeEngage=false; }
            if (Commanded && DieInFight && Elapsed >= 750) Dead = true;
            if (LoseLock && Walking) Locked = false;
            if (KnockBack && Distance == 15 && Elapsed >= 4500) { KnockBack = false; Distance = 19; }
            if (Travelling && (AlreadyHurt || KillDuringTravel || Commanded) && Elapsed >= EndAt) Stage = StartingStage + 1;
        }
    }
    private sealed class MapUi : Ui, IBjxDungeonMapCheck
    {
        internal int Checks;
        internal int MapAt;
        internal string Result;
        public BjxTenSoloFrame VerifyDungeonMap(string role,int progress,DungeonEncounter spec)
        {
            if (role!="主角" || progress!=StartingStage || spec.Dungeon!="一之窟" || Clicks.Any(c=>c!="任务"))
                throw new Exception("必须先被动等候同一角色、同一阶段");
            Checks++;
            MapAt=Elapsed;
            if (Result=="大地图未读清") return null;
            Area=Result=="其他地点" ? "未知处" : "涅槃窟";
            var frame=Capture();
            if (Result=="换人") frame.Character="另一角色";
            if (Result=="进度变化") frame.BossesDefeated=7;
            if (Result=="副本外") frame.DungeonExit=null;
            if (Result=="重伤") frame.PlayerHealth=1;
            return frame;
        }
    }
    private sealed class CombatBarRouteUi : Ui
    {
        internal string Scene;
        internal CombatBarRouteUi(string scene)
        {
            Scene=scene;
            RideTest=true; BlockMount=true; Area="真如洞"; Stage=StartingStage=6; Distance=3;
            IsMounted=scene=="下马后仅战斗栏" || scene=="五包冷接在马";
            if (scene=="五包按T骑乘" || scene=="五包冷接在马") BlockMount=false;
        }
        public override BjxTenSoloFrame Capture()
        {
            var f=base.Capture();
            f.Mounted=IsMounted ? true : Scene=="上马后未核实" && MountKeys==0 ? false : (bool?)null;
            f.CombatSkillBar=!f.Mounted.HasValue && Scene!="无技能栏" && !(Scene=="到场无技能栏" && Paths>0);
            if (Scene=="出发无技能栏" && Paths==0) f.CombatSkillBar=false;
            if (Scene=="五包按T骑乘" || Scene=="五包冷接在马")
            {
                f.CombatSkillBar=false;
                f.Mounted=IsMounted;
                if (Scene=="五包按T骑乘" && MountKeys==1 && !sawCast)
                {
                    sawCast=true;
                    f.MountCast=true;
                    f.Mounted=null;
                }
            }
            if (Scene=="无寻路入口") f.PathToNext=null;
            if (Paths>0 && Scene=="换角色") f.Character="另一角色";
            if (Paths>0 && Scene=="进度变化") f.BossesDefeated=7;
            if (Paths>0 && Scene=="到场助手不可用") { f.Assistant=null; f.AssistantActive=f.AssistantOff=false; }
            if (Paths>0 && Scene=="到场原队不同" && f.ActiveParty!=null) f.ActiveParty[2]="别的侠客";
            if (f.BossBar!=null) f.BossBar.Text=Scene=="错首领" ? "宋泉血条" : "伍靖远血条";
            return f;
        }
        public override void Click(BjxLoginText target)
        {
            if (target.Text=="寻路")
            {
                Clicks.Add(target.Text); Paths++; Travelling=true; Area="涅槃窟";
                return;
            }
            base.Click(target);
        }
        private bool sawCast;
    }

    private sealed class StageMapUi : Ui, IBjxDungeonMapCheck
    {
        internal int Checks;
        public BjxTenSoloFrame VerifyDungeonMap(string role,int progress,DungeonEncounter spec)
        {
            if (role!="主角" || progress!=Stage || spec.Dungeon!="一之窟" || spec.Operation!="DungeonEnter")
                throw new Exception("下一阶段地图复核须绑定原入口与本次进度");
            Checks++;
            AtlasStage=Stage;
            return Capture();
        }
    }
    private static DungeonEncounter Spec(string mode,string orbitStart=null)
    {
        var fields = new JavaScriptSerializer().DeserializeObject("{\"boss\":\"铁黎\",\"areas\":[\"沉沙滩\"],\"mode\":\"" +
            mode + "\",\"cleared\":0,\"total\":9,\"stop_key\":\"A\"}");
        if (orbitStart!=null) ((Dictionary<string,object>)fields)["orbit_start"]=orbitStart;
        return DungeonEncounter.Parse(fields);
    }
    private static void Require(bool ok, string description) { if (!ok) throw new Exception(description); Console.WriteLine("PASS " + description); }
    private static bool Refused(Ui ui, DungeonEncounter spec)
    {
        try { BjxTenSoloTask.RunEncounter(ui, spec); }
        catch (InvalidOperationException) { return true; }
        return false;
    }
    private static bool Refused(Ui ui, string mode) { return Refused(ui, Spec(mode)); }

    private sealed class TripUi : IBjxDungeonEncounterUi, IBjxDungeonMapCheck, IBjxShortcutScroll
    {
        public void ExpectWalkingToast(bool enabled) { throw new NotSupportedException(); }
        internal string Page = "户外", Query, Role = "主角", Area = "沉沙滩";
        internal bool TravelCooling, TrackingOnly;
        internal readonly Dictionary<string,bool> Settings = new Dictionary<string,bool> {
            {"自动行走",true},{"召请侠客",true},{"侠客开战",true}
        };
        internal string IgnoreSetting;
        internal int SettingsScrolls;
        public void ScrollShortcutSettings(bool down) { if (Page!="侠客方案") throw new Exception(); SettingsScrolls++; }
        internal string AfterRosterClose="在本";
        internal bool RosterCountChanges;
        private int rosterReads;
        internal string AtlasName;
        internal DungeonTrip AtlasTrip;
        internal int Checks, IgnoreClose;
        public BjxTenSoloFrame VerifyDungeonMap(string role,int progress,DungeonEncounter entry)
        {
            if (role!=Role || progress!=Cleared || AtlasTrip==null || entry.Operation!="DungeonEnter")
                throw new Exception("意外的地图复核");
            Checks++;
            Page="地图";
            return BjxTenSoloTask.RestoreAtlasHud(this,AtlasTrip,entry,Capture(),role,progress,AtlasName==entry.Dungeon);
        }
        internal int Quota = 2000, Held = 1300, Cleared, CombatExitRejections;
        internal bool ChangeProgressAfterRejectedExit;
        internal List<string> Messages = new List<string>(), Clicks = new List<string>();
        public bool Cancelled { get { return false; } }
        public DateTime Now { get; private set; }
        public void Delay(int ms) { Now = Now.AddMilliseconds(ms); }
        public void Log(string message) { Messages.Add(message); }
        public void Fill(BjxLoginText entry, string value) { Query = value; }
        public void ScrollRoster(bool down) { throw new Exception(); }
        public void TapGameKey(char key) { throw new Exception(); }
        public void Jump() { throw new Exception(); }
        public void HoldMovementKey(char key, int milliseconds) { throw new Exception(); }
        private static BjxLoginText B(string s) { return new BjxLoginText { Text = s }; }
        public BjxTenSoloFrame Capture()
        {
            var f = new BjxTenSoloFrame { Character = Role, PlayerHealth = 100 };
            switch(Page) {
                case "旧召请":
                case "遮住召请":
                    return new BjxTenSoloFrame { CloseRoster=B("关闭召请"),
                        UnsubmittedRosterClose=Page=="旧召请"?B("关闭召请"):null,
                        SelectionCount=RosterCountChanges && rosterReads++>0?6:7 };
                case "地图": return new BjxTenSoloFrame {AtlasPanelOpen=true,AtlasDungeon=AtlasName,AtlasClose=B("关闭地图")};
                case "户外": f.BagEntry=B("背包"); f.MainMenu=B("菜单"); f.ShortcutSwitch=B("常用方案"); break;
                case "常用方案": case "选择方案": case "侠客方案":
                    f.ShortcutEditorVisible=true; f.ShortcutSchemeList=B("选择方案"); f.BackFromShortcutEditor=B("快捷操作");
                    if (Page=="选择方案") f.CompanionSchemeChoice=B("侠客方案");
                    if (Page=="侠客方案")
                    {
                        f.CompanionScheme=true;
                        f.ShortcutSettings=Settings.Select(s=>new BjxShortcutSetting {Name=s.Key,Selected=s.Value,Button=B(s.Key)}).ToArray();
                    }
                    break;
                case "快捷操作": f.ShortcutPanelVisible=true; f.CloseShortcutPanel=B("户外"); break;
                case "背包": f.BagClose=B("户外"); f.DetailVisible=true; f.WeeklyRemaining=Quota; f.HeldPoints=Held; break;
                case "菜单": f.DungeonMenu=B("秘境"); break;
                case "秘境": f.Directory=B("目录"); break;
                case "目录": f.TeamTab=B("团队"); break;
                case "团队": f.SearchField=B("输入"); if (Query=="敖龙岛") f.SearchSubmit=B("搜索"); break;
                case "搜索": f.NormalMode=B("普通"); break;
                case "普通": f.SoloEntry=B("单人前往"); break;
                case "单人前往":
                    if (TravelCooling && Now < DateTime.MinValue.AddSeconds(60)) { f.CancelTravelItem=B("普通"); f.TravelCooldownSeconds=60; }
                    else f.EnterConfirm=B("在本");
                    break;
                case "在本": f.BossesDefeated=Cleared; f.DungeonExit=B("退出"); f.MinimapLabels=new[]{Area}; f.Engage=B("开战");
                    if (TrackingOnly) { if(Cleared<9) f.PathToNext=B("寻路至下个目标点"); f.RaidProgressVisible=true; } else f.Summon=B("召请");
                    if (AtlasTrip!=null) AtlasTrip.ApplyMapProof(f,Now);
                    break;
                case "退出": f.ExitConfirm=B("户外"); break;
            }
            return f;
        }
        public void Click(BjxLoginText b) {
            Clicks.Add(b.Text);
            if (Page=="侠客方案" && Settings.ContainsKey(b.Text))
            {
                if (b.Text!=IgnoreSetting && (Settings[b.Text] || Settings.Count(s=>s.Value)<3)) Settings[b.Text]=!Settings[b.Text];
                return;
            }
            if (b.Text=="关闭召请") { Page=AfterRosterClose; return; }
            if (b.Text=="关闭地图") { if (IgnoreClose--<=0) Page="在本"; return; }
            if (Page=="退出" && b.Text=="户外" && CombatExitRejections>0) {
                CombatExitRejections--; Page="在本";
                if (ChangeProgressAfterRejectedExit) Cleared--;
            } else Page=b.Text;
        }
    }
    private static void CheckYizhiAtlas()
    {
        foreach(string input in new[]{"右半行有效","右半行识别为379","右半行分数冲突","放大整行分数冲突","两处都缺斜杠","错误营地"})
        {
            var campWords=new BjxLoginFrame{Window=7};
            campWords.Texts.Add(new BjxLoginText{Text=input=="错误营地"?"其他营地":"梭梭林营地",X=1741,Y=164,Width=81,Height=17,Window=7});
            campWords.Texts.Add(new BjxLoginText{Text=input=="放大整行分数冲突"?"通关进度.4/9":input=="两处都缺斜杠"?"通关进度.379":"通关进度.3/9",X=120,Y=178,Width=144,Height=23,Window=7});
            var whole=new BjxLoginText{Text="通关进度3/9",X=95,Y=176,Width=170,Height=26,Window=7};
            var right=new BjxLoginText{Text=input=="右半行有效"?"进度3/9":input=="右半行分数冲突"?"进度4/9":"进度379",X=177,Y=181,Width=84,Height=20,Window=7};
            BjxTenSoloVision.RecheckCampProgress(campWords,()=>new[]{whole},()=>new[]{right});
            Require(campWords.Texts.Contains(whole)==(input=="右半行有效"||input=="右半行识别为379"),"营地进度同帧复读："+input);
        }
        var campEntry=new DungeonEncounter{Dungeon="一之窟",Operation="DungeonEnter",Total=9,RouteOrigin="梭梭林营地",Areas=new[]{"梭梭林营地","行苦窟"}};
        var campBoss=new DungeonEncounter{Boss="韦柔丝",Operation="DungeonBoss",Cleared=3,Total=9,RouteEntry=campEntry,RouteOrigin=campEntry.RouteOrigin};
        Func<string,BjxLoginText> campButton=label=>new BjxLoginText{Text=label};
        foreach(string scenario in new[]{"营地完整后缺末字","大地图已核后缺末字","没有已核起点","角色改变","进度改变","存在另一已知地名","错误近似字","无寻路按钮","有弹窗"})
        {
            Func<string,BjxTenSoloFrame> campFrame=area=>new BjxTenSoloFrame{Character="无花空折",PlayerHealth=59406,
                MinimapLabels=new[]{area},BossesDefeated=3,DungeonExit=campButton("退出"),PathToNext=campButton("寻路"),PartyTab=campButton("队伍")};
            var before=campFrame(scenario=="没有已核起点" || scenario=="大地图已核后缺末字"?"未知":"梭梭林营地");
            if(scenario=="大地图已核后缺末字")before.MapVerifiedDungeon="一之窟";
            var after=campFrame(scenario=="错误近似字"?"俊梭林营":"梭梭林营");
            if(scenario=="角色改变")after.Character="另一角色";
            if(scenario=="进度改变")after.BossesDefeated=4;
            if(scenario=="存在另一已知地名")after.MinimapLabels=new[]{"梭梭林营","行苦窟"};
            if(scenario=="无寻路按钮")after.PathToNext=null;
            if(scenario=="有弹窗")after.ExitConfirm=campButton("确认");
            Require(BjxTenSoloTask.SameCampAfterParty(before,after,campBoss,"无花空折")==
                (scenario=="营地完整后缺末字" || scenario=="大地图已核后缺末字"),"十人确认后营地原生寻路："+scenario);
        }
        Func<string,int,int,BjxLoginText> word = (s,x,y) => new BjxLoginText {Window=55,Text=s,X=x,Y=y,Width=90,Height=35};
        var panel=word("常用神行地图（0/5）",1598,105);
        var camp=word("梭梭林营地",1146,166);
        var rooms=new[]{word("【故城楼】",604,208),word("[无常窟】",844,343),word("【行苦窟】",1172,474)};
        var image=new BjxLoginFrame {Window=55};
        image.Texts.Add(panel); image.Texts.Add(camp); image.Texts.AddRange(rooms);
        Require(BjxTenSoloVision.YizhiAtlas(image),"游戏地图面板、营地与三个不同区域共同指向一之窟");
        camp.Text="其他营地";
        Require(!BjxTenSoloVision.YizhiAtlas(image),"别的营地不能核实一之窟");
        camp.Text="梭梭林营地"; rooms[0].X=1200;
        Require(!BjxTenSoloVision.YizhiAtlas(image),"域外文字不能成为地图标记");
        rooms[0].X=604; panel.Window=17;
        Require(!BjxTenSoloVision.YizhiAtlas(image),"异窗的地图标签不作为依据");
        panel.Window=55; panel.Text="常用神行地图 (0/5)";
        Require(BjxTenSoloVision.YizhiAtlas(image),"地图栏目标题允许计数前的真实空格");
        var close=word("X",1820,23); close.Width=50; close.Height=42;
        var search=word("搜索",1592,53); var display=word("显示",1688,61);
        image.Texts.Add(close); image.Texts.Add(search); image.Texts.Add(display);
        Require(BjxTenSoloVision.AtlasClose(image)==close,"同一地图工具栏的唯一关闭按钮");
        image.Texts.Add(close);
        Require(BjxTenSoloVision.AtlasClose(image)==null,"地图关闭目标重复时不点击");
        image.Texts.Remove(close); image.Texts.Remove(panel);
        Require(!BjxTenSoloVision.AtlasPanel(image),"仅搜索显示和X不能当地图");
        image.Texts.Add(word("前往世界地图添加您常",1570,232));
        Require(BjxTenSoloVision.AtlasClose(image)==close,"右栏标题漏读时工具栏与地图专属说明可以识别地图");
        foreach(var room in rooms) image.Texts.Remove(room);
        var suffix=word("之窟",94,136); suffix.Height=169; suffix.Width=80; image.Texts.Add(suffix);
        using(var pixels=new System.Drawing.Bitmap(1920,1080))
        {
            Require(!BjxTenSoloVision.YizhiAtlasFromImage(image,pixels),"竖题只有之窟时不能推测首字");
            using(var g=System.Drawing.Graphics.FromImage(pixels))
                g.FillRectangle(System.Drawing.Brushes.Gray,73,116,85,10);
            Require(BjxTenSoloVision.YizhiAtlasFromImage(image,pixels),"原位横笔、竖题后缀和独立营地组成完整一之窟题名");
            image.Texts.Remove(camp);
            Require(!BjxTenSoloVision.YizhiAtlasFromImage(image,pixels),"缺少独立地标时不接受竖题");
        }
        var now=DateTime.UtcNow;
        Func<DungeonTrip> binding=()=>new DungeonTrip {MapProofRole="甲",MapProofProgress=6,MapProofUntil=now.AddMinutes(5)};
        Func<BjxTenSoloFrame> hud=()=>new BjxTenSoloFrame{Character="甲",PlayerHealth=100,DungeonExit=camp,BossesDefeated=6};
        var trip=binding(); var frame=hud(); trip.ApplyMapProof(frame,now);
        Require(frame.MapVerifiedDungeon=="一之窟","相同角色进度与秘境出口承接地图核验");
        foreach(var change in new Action<BjxTenSoloFrame>[] { f=>f.Character="乙", f=>f.BossesDefeated=7, f=>f.PlayerHealth=0,
            f=>{f.DungeonExit=null;f.BagEntry=camp;} })
        {
            trip=binding(); frame=hud(); change(frame); trip.ApplyMapProof(frame,now);
            frame=hud(); trip.ApplyMapProof(frame,now);
            Require(frame.MapVerifiedDungeon==null,"换人、变进度、重伤或退本后原地图凭据失效");
        }
        trip=binding(); frame=hud(); frame.BossesDefeated=null; trip.ApplyMapProof(frame,now);
        Require(frame.MapVerifiedDungeon==null && trip.MapProofRole=="甲","面板遮住进度期间不把地图凭据赋予该帧");
        frame=hud(); trip.ApplyMapProof(frame,now.AddMinutes(6));
        Require(frame.MapVerifiedDungeon==null && trip.MapProofRole==null,"过期地图必须重验");
    }

    private static void CheckProgressSuffix()
    {
        var suffix = new BjxLoginText { Text = "进度2/6", X = 176, Y = 176, Width = 93, Height = 28 };
        foreach (string line in new[] { "通关进度276", "通关进度2/6", "通关进度2/8", "通关进度376", "无关进度276" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = line, X = 94, Y = 175, Width = 174, Height = 29 });
            frame.Texts.Add(new BjxLoginText { Text = "退出", X = 1640, Y = 60, Width = 49, Height = 23 });
            bool read = false;
            BjxTenSoloVision.AddScriptProgressSuffix(frame, delegate { read = true; return new[] { suffix }; });
            using (var pixels = new System.Drawing.Bitmap(1920, 1080))
            {
                var actual = BjxTenSoloVision.Analyze(pixels, frame, "许灵素", 6, true);
                Require((actual.BossesDefeated == 2) == (line == "通关进度276" || line == "通关进度2/6"),
                    "需同一行的准确进度标签、分数和一致数字：" + line);
                Require(BjxTenSoloVision.Analyze(pixels, frame, "许灵素", 9, true).BossesDefeated == null,
                    "分数总数不符时不接受窄区进度");
            }
            Require(read == (line == "通关进度276" || line == "通关进度376"), "清晰进度与缺标签画面不补读");
        }
        foreach (string ambiguous in new[] { "进度276", "进度3/6", "2/6" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = "通关进度276", X = 94, Y = 175, Width = 174, Height = 29 });
            suffix.Text = ambiguous;
            BjxTenSoloVision.AddScriptProgressSuffix(frame, () => new[] { suffix });
            Require(frame.Texts.Count == 1, "右侧缺少斜杠、数字不符或缺标签时不产生进度：" + ambiguous);
        }
    }

    private static void CheckTrackingEnlargement()
    {
        var whole = new BjxLoginText {Text="通关进度2/5",X=92,Y=172,Width=178,Height=34};
        var cropped = new BjxLoginText {Text="双通关进度 2/5",X=98,Y=178,Width=168,Height=22};
        var narrow = new BjxLoginText {Text="通关进度2/5",X=92,Y=174,Width=174,Height=31};
        var f = new BjxLoginFrame(); f.Texts.Add(whole);
        Action crop = () => { f.Texts.Clear(); f.Texts.Add(cropped); };
        BjxTenSoloVision.ReadScriptTracking(f,crop,()=>{throw new Exception("明确的整图进度无需第三读");});
        Require(f.Texts.Contains(whole),"洛阳放大后出现双字图标时保留原始清晰的2/5");
        cropped.Text="通关进度 3/5";
        f.Texts.Clear();f.Texts.Add(whole);
        BjxTenSoloVision.ReadScriptTracking(f,crop,()=>new[]{narrow});
        Require(f.Texts.SequenceEqual(new[]{narrow}),"整图与放大分数冲突，采用原尺寸独立核对结果");
        narrow.Text="通关进度4/5";
        f.Texts.Clear();f.Texts.Add(whole);
        BjxTenSoloVision.ReadScriptTracking(f,crop,()=>new[]{narrow});
        Require(f.Texts.Count==0,"三种分数互不相符时不进入或续接副本");
    }

    private static void CheckProgressIcon()
    {
        var icon = new BjxLoginText { Text = "x通关进度 1/6", X = 92, Y = 172, Width = 176, Height = 34 };
        var frame = new BjxLoginFrame();
        frame.Texts.Add(icon);
        frame.Texts.Add(new BjxLoginText { Text = "退出", X = 1632, Y = 63, Width = 52, Height = 30 });
        var hint = BjxTenSoloVision.FindScriptProgressIcon(frame);
        var clean = new BjxLoginText { Text = "通关进度1/6", X = 93, Y = 177, Width = 169, Height = 28 };
        using (var pixels = new System.Drawing.Bitmap(1920, 1080))
        {
            Require(hint == icon && !BjxTenSoloVision.Analyze(pixels, frame, "钟不归", 6, true).BossesDefeated.HasValue,
                "开阳画面中的 x 通关进度只能触发重读");
            foreach (string different in new[] { "通关进度2/6", "通关进度1/8", "进度1/6", "x通关进度 1/6" })
            {
                clean.Text = different;
                BjxTenSoloVision.RecheckScriptProgressIcon(frame, hint, () => new[] { clean });
                Require(frame.Texts.Count == 2, "无完整相符窄读不接受：" + different);
            }
            clean.Text = "通关进度1/6";
            BjxTenSoloVision.RecheckScriptProgressIcon(frame, hint, () => new[] { clean, clean });
            Require(frame.Texts.Count == 2, "多个窄读结果维持未知进度");
            BjxTenSoloVision.RecheckScriptProgressIcon(frame, hint, () => new[] { clean });
            Require(BjxTenSoloVision.Analyze(pixels, frame, "钟不归", 6, true).BossesDefeated == 1 &&
                !BjxTenSoloVision.Analyze(pixels, frame, "钟不归", 9, true).BossesDefeated.HasValue,
                "开阳同一行窄区 1/6 通过，总进度不符则拒绝");
            BjxTenSoloVision.RecheckScriptProgressIcon(frame, hint, () => { throw new Exception("清晰进度不应重读"); });
            frame.Texts.Remove(clean);
            icon.Text = "X通关进度6/9";
            clean.Text = "通关进度6/9";
            hint = BjxTenSoloVision.FindScriptProgressIcon(frame);
            Require(hint == icon && !BjxTenSoloVision.Analyze(pixels,frame,"伍靖远",9,true).BossesDefeated.HasValue,
                "伍靖远的叉剑图标只能触发同一行重读");
            BjxTenSoloVision.RecheckScriptProgressIcon(frame,hint,()=>new[]{clean});
            Require(BjxTenSoloVision.Analyze(pixels,frame,"伍靖远",9,true).BossesDefeated == 6,
                "伍靖远大写叉剑与独立普通进度均为6/9才采信");
            icon.X = 3;
            Require(BjxTenSoloVision.FindScriptProgressIcon(frame) == null, "任务栏以外的前缀不会触发补读");
            foreach (string scene in new[]{"实机","宽框冲突","宽框歧义","已有冲突","已有歧义","文字框冲突","异窗","移行","重复","无停步提示"})
            {
                var stopped=new BjxLoginFrame{Window=17};
                var decorated=new BjxLoginText{Window=17,Text="x通关进度6/9",X=90,Y=168,Width=182,Height=40};
                var wide=new BjxLoginText{Window=17,Text=scene=="宽框冲突"?"通关进度5/9":
                    scene=="宽框歧义"?"通关进度6/9":"通关进度619",X=94,Y=174,Width=172,Height=31};
                var fixedRow=new BjxLoginText{Window=scene=="异窗"?18:17,Text=scene=="文字框冲突"?"通关进度7/9":"通关进度6/9",
                    X=118,Y=scene=="移行"?194:180,Width=145,Height=18};
                stopped.Texts.Add(decorated);
                stopped.Texts.Add(new BjxLoginText{Window=17,Text="退出",X=1636,Y=65,Width=47,Height=29});
                stopped.Texts.Add(new BjxLoginText{Window=17,Text="寻路至下个目标点",X=100,Y=222,Width=225,Height=33});
                stopped.Texts.Add(new BjxLoginText{Window=17,Text="已关闭自动前进",X=858,Y=287,Width=206,Height=34});
                if (scene.StartsWith("已有"))
                {
                    var earlier=new BjxLoginText{Window=17,Text="通关进度5/9",X=118,Y=180,Width=145,Height=18};
                    stopped.Texts.Add(earlier);
                    if (scene=="已有歧义") stopped.Texts.Add(fixedRow);
                }
                int extraReads=0;
                Func<IEnumerable<BjxLoginText>> fixedRead=null;
                if (scene!="无停步提示") fixedRead=()=>{extraReads++;return scene=="重复"?new[]{fixedRow,fixedRow}:new[]{fixedRow};};
                BjxTenSoloVision.RecheckScriptProgressIcon(stopped,BjxTenSoloVision.FindScriptProgressIcon(stopped),
                    ()=>scene=="宽框歧义"?new[]{wide,wide}:new[]{wide},fixedRead);
                var analyzed=BjxTenSoloVision.Analyze(pixels,stopped,"宋泉",9,true);
                Require((analyzed.BossesDefeated==6 && analyzed.WalkingStopped!=null)==(scene=="实机") &&
                    extraReads==(scene.StartsWith("宽框") || scene.StartsWith("已有") || scene=="无停步提示"?0:1),
                    "停步帧的原进度和独立文字框复核："+scene);
            }
        }
    }

    private static void CheckFixedTrackingHud()
    {
        foreach (var seen in new[]{"乘号","其它图案","分子不同","分母不同","误读斜线","错行","多读","非通关任务","仅乘号数值","缺出口","缺寻路"})
        {
            var ui=new BjxLoginFrame{Window=17};
            var hint=new BjxLoginText{Window=17,Text=seen=="非通关任务"?"击败敌人6/9":seen=="仅乘号数值"?"×6/9":
                seen=="其它图案"?"⚔通关进度 6/9":"×通关进度6/9",X=92,Y=172,Width=178,Height=34};
            ui.Texts.Add(hint);
            if (seen!="缺出口") ui.Texts.Add(new BjxLoginText{Window=17,Text="退出",X=1632,Y=63,Width=52,Height=30});
            if (seen!="缺寻路") ui.Texts.Add(new BjxLoginText{Window=17,Text="寻路至下个目标点",X=100,Y=218,Width=230,Height=42});
            var row=new BjxLoginText{Window=17,Text="通关进度6/9",X=116,Y=177,Width=151,Height=22};
            var tail=new BjxLoginText{Window=17,Text=seen=="分子不同"?"5/9":seen=="分母不同"?"6/8":
                seen=="误读斜线"?"679":" 6/9",X=218,Y=seen=="错行"?210:177,Width=47,Height=25};
            if (BjxTenSoloVision.HasTrackingHud(ui))
                BjxTenSoloVision.RecheckFixedTracking(ui,BjxTenSoloVision.FindScriptProgressIcon(ui),()=>new[]{row},
                    ()=>seen=="多读"?new[]{tail,tail}:new[]{tail});
            Require(ui.Texts.Contains(row)==(seen=="乘号" || seen=="其它图案"),
                "原人物秘境跟踪行的文字及独立分数复查："+seen);
        }
    }

    private static void CheckPortraitNames()
    {
        foreach (var scene in new[]{"同名双读","第二框异人","无头像气血","整框异人","异窗","掉落页雪河","掉落标题异窗"})
        {
            var f=new BjxLoginFrame{Window=17};
            bool loot=scene.StartsWith("掉落");
            f.Texts.Add(new BjxLoginText{Window=17,Text=loot?"雪河":scene=="整框异人"?"另一人":"然云雪河",X=178,Y=25,Width=112,Height=22});
            if(!loot && scene!="无头像气血") f.Texts.Add(new BjxLoginText{Window=17,Text="57026/57026",X=180,Y=51,Width=136,Height=20});
            int reads=0;
            bool ok=BjxTenSoloVision.RecheckCrowdedPortrait(f,"云雪河",(x,y,w,h)=>{
                reads++;
                return new[]{new BjxLoginText{Window=scene=="异窗"?18:17,Text=reads==2 && scene=="第二框异人"?"云雪川":"云雪河",X=x,Y=y,Width=w,Height=h}};
            },lootList:scene=="掉落页雪河");
            Require(ok==(scene=="同名双读" || scene=="掉落页雪河") && f.Texts.Any(t=>t.Text=="云雪河")==ok,"户外及掉落页头像缺字须同窗两框读到本次角色："+scene);
        }
        foreach (string scene in new[]{"背包","无背包","不同人","未绑定","白字冲突","窄框异人","白字错窗","白字偏位","两条姓名","缺气血"})
        {
            const string role="橘子獭獭";
            var f=new BjxLoginFrame{Window=17};
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>f.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
            add(scene=="不同人"?"天一橘子懒懒":"天一橘子獭獭",142,19,152,32);
            if (scene=="两条姓名") add("橘子",200,23,48,24);
            if (scene!="缺气血") add("59496/59496",178,51,146,22);
            if (scene!="无背包") { add("全部",1828,123,68,37); add("临期",1828,218,66,40); add("装备",1830,408,62,42); add("货币",1828,599,66,44); }
            Func<BjxLoginText> white=null;
            if (scene!="未绑定") white=()=>new BjxLoginText{Window=scene=="白字错窗"?18:17,Text=scene=="白字冲突"?"天一橘子獭獭":role,
                X=scene=="白字偏位"?219:196,Y=23,Width=95,Height=23};
            bool ok=BjxTenSoloVision.RecheckCrowdedPortrait(f,role,(x,y,w,h)=>{
                bool tight=x==191 && y==14 && w==113 && h==39;
                return new[]{new BjxLoginText{Window=17,Text=tight?(scene=="窄框异人"?"橘子懒懒":role):"一橘子獭獭",
                    X=tight?196:x,Y=23,Width=tight?94:110,Height=23}};
            },false,white);
            Require(ok==(scene=="背包") && f.Texts.Any(t=>t.Text==role)==ok,"背包头像前缀须与原角色的整栏白字和原色窄框同时相符："+scene);
        }
        foreach (string test in new[]{"完整","越界","异窗","错名","首领目标"})
        {
            var frame=new BjxLoginFrame{Window=17};
            frame.Texts.Add(new BjxLoginText{Window=17,Text="雪河",X=236,Y=27,Width=40,Height=16});
            frame.Texts.Add(new BjxLoginText{Window=17,Text="57026/57026",X=178,Y=51,Width=138,Height=20});
            var wide=new BjxLoginText{Window=17,Text="云雪河",X=210,Y=23,Width=70,Height=23};
            var confirm=new BjxLoginText{Window=test=="异窗" ? 18:17,Text=test=="错名"?"另雪河":"云雪河",
                X=test=="首领目标"?960:155,Y=18,Width=182,Height=test=="越界"?38:37};
            bool usable=BjxTenSoloVision.CheckScriptPortraitName(frame,new DungeonPortrait(),()=>new[]{wide},()=>new[]{confirm});
            Require(usable==(test=="完整") && (!usable || frame.Texts.Contains(wide)),
                "实拍头像整帧仅有雪河，两个左上裁区独立读全原姓名并允许原裁区55边界："+test);
        }
        string bound = "橘子獭獭";
        foreach (var entry in new[] {
            new[] { "子獭獭", bound, "59096/59096", bound },
            new[] { "獭獭", bound, "59096/59096", bound },
            new[] { bound, "不用复核", "59096/59096", bound },
            new[] { "其他角色", "其他角色", "700/700", "其他角色" },
            new[] { "子獭獭", "子獭獭", "700/700", "子獭獭" },
            new[] { "其他角色", bound, "700/700", "" },
            new[] { "橘子獭子", bound, "59096/59096", bound },
            new[] { "橘子獭子", bound, "700/700", "" },
            new[] { "橘子獭子", "橘子獭子", "700/700", "橘子獭子" },
            new[] { "子獭獭", bound, "0/59096", bound }
        })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = entry[0], X = 206, Y = 25, Width = 84, Height = 20 });
            frame.Texts.Add(new BjxLoginText { Text = entry[2], X = 178, Y = 51, Width = 144, Height = 20 });
            bool read = false;
            var trip = new DungeonTrip();
            trip.Portrait.Bound = bound;
            Func<bool> verify = () => BjxTenSoloVision.CheckScriptPortraitName(frame, trip.Portrait, delegate {
                read = true;
                return new[] { new BjxLoginText { Text = entry[1], X = 198, Y = 21, Width = 98, Height = 28 } };
            }, () => new[] { new BjxLoginText { Text = entry[3], X = 198, Y = 23, Width = 95, Height = 25 } });
            bool usable = verify();
            if (entry[3].Length > 0 && entry[3] != bound)
            {
                Require(!usable, "首次读到不同角色只等待，不接受任何游戏操作");
                usable = verify();
            }
            using (var pixels = new System.Drawing.Bitmap(1920, 1080))
            {
                var result = BjxTenSoloVision.Analyze(pixels, frame, "罗芬", 8, true);
                Require((usable ? result.Character : "") == entry[3] && read == (entry[0] != bound) &&
                    result.PlayerDead == entry[2].StartsWith("0/"), "同帧头像姓名、换号与血量：" + entry[0] + "/" + entry[1] + "/" + entry[2]);
            }
        }
    }

    private static void CheckNonPortraitMenu()
    {
        var firstFrame = new BjxLoginFrame();
        var whole = new BjxLoginText { Text="云雪河", X=210, Y=25, Width=74, Height=22 };
        firstFrame.Texts.Add(whole);
        firstFrame.Texts.Add(new BjxLoginText { Text="57026/57026", X=178, Y=51, Width=138, Height=20 });
        Func<IEnumerable<BjxLoginText>> empty = () => new BjxLoginText[0];
        Func<string,BjxLoginText[]> line = text => new[] { new BjxLoginText { Text=text, X=175, Y=20, Width=140, Height=30 } };
        Require(BjxTenSoloVision.CheckScriptPortraitName(firstFrame, new DungeonPortrait(), empty, empty, word => line("云雪河")),
            "首次全帧实名和居中窄框一致，可在树荫背景识别云雪河");
        Require(!BjxTenSoloVision.CheckScriptPortraitName(firstFrame, new DungeonPortrait(), empty, empty, word => line("云雪")),
            "首次校验不接受部分角色名");
        Require(!BjxTenSoloVision.CheckScriptPortraitName(firstFrame, new DungeonPortrait(), () => line("云雪河社"), empty, word => line("云雪")),
            "整帧与宽框姓名不一致时，无法重复核实的尾字不能绑定");
        Require(!BjxTenSoloVision.CheckScriptPortraitName(firstFrame, new DungeonPortrait { Bound="其他角色" }, empty, empty, word => line("云雪河")),
            "首次姓名裁剪不得用于取代已绑定角色的换人验证");
        var frame = new BjxLoginFrame();
        frame.Texts.Add(new BjxLoginText { Text = "我的背包", X = 198, Y = 21, Width = 96, Height = 28 });
        var state = new DungeonPortrait { Bound = "橘子獭獭", Pending = "其他角色" };
        Func<IEnumerable<BjxLoginText>> unused = () => { throw new Exception("无头像血条的菜单不复读人物名"); };
        Require(BjxTenSoloVision.CheckScriptPortraitName(frame, state, unused, unused) && state.Pending == null,
            "无头像血条的菜单不会当作换号，中断连续新姓名证据");
    }

    private static void DrawDirectorySearch(System.Drawing.Bitmap pixels, int left, bool handle)
    {
        using (var drawing = System.Drawing.Graphics.FromImage(pixels))
        using (var pen = new System.Drawing.Pen(System.Drawing.Color.Gray, 3)) {
            drawing.DrawRectangle(pen,left,17,359,59);
            pen.Width=6;
            drawing.DrawEllipse(pen,left+14,30,26,24);
            if (handle) drawing.DrawLine(pen,left+36,51,left+47,63);
        }
    }

    private static void CheckJiulaoDirectory()
    {
        var frame = new BjxLoginFrame();
        Action<string,int,int,int,int> add = (s,x,y,w,h) => frame.Texts.Add(new BjxLoginText { Text=s, X=x,Y=y,Width=w,Height=h });
        add("秘境大全",44,15,188,56); add("九老洞",92,238,112,43); add("九老洞",1358,29,98,38);
        add("团队秘境",1040,1006,144,42); add("领奖记录",1324,452,156,36); add("单人前往",1428,881,144,42);
        add("小队秘境",744,1005,140,42);
        add("10人",1762,194,68,42); add("普通",1762,224,74,46);
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            foreach (var y in new[] {980,986}) pixels.SetPixel(1107,y,System.Drawing.Color.White);
            DrawDirectorySearch(pixels,1286,true);
            pixels.SetPixel(1797,166,System.Drawing.Color.Gold); pixels.SetPixel(1773,186,System.Drawing.Color.Gold);
            Require(BjxTenSoloVision.Analyze(pixels,frame,null,6,true,"九老洞").SoloEntry != null,
                "九老洞领奖记录文字框包含至1480像素时可由十人普通的单人前往入本");
            frame.Texts.Single(t => t.Text == "领奖记录").X += 220;
            Require(BjxTenSoloVision.Analyze(pixels,frame,null,6,true,"九老洞").SoloEntry == null,
                "目录中其他位置的领奖记录不能佐证单人入口");
        }
    }

    private sealed class ColdSongquanUi : Ui, IBjxDungeonEncounterUi
    {
        private readonly string scene;
        internal ColdSongquanUi(string scene)
        {
            this.scene=scene;
            Area="真如洞"; StartingStage=Stage=5; Travelling=AlreadyHurt=true;
            EndAt=scene=="正常" ? 5500 : 60000;
        }
        public override BjxTenSoloFrame Capture()
        {
            if (Party && scene=="读队伍时推进") Stage=6;
            var f=base.Capture();
            f.PortraitInCombat=Stage==5 && scene!="无双剑";
            if (f.BossBar!=null)
            {
                f.BossBar.Text=(scene=="错目标" ? "伍靖远" : "宋泉")+"血条";
                f.BossHealth=82m-(scene=="血量静止" ? 0 : Elapsed/1000m);
                f.BossMaximum=scene=="上限改变" && Elapsed>0 ? 188m : 201m;
                f.BossDistance=scene=="距离过远" ? 40 : 5;
            }
            if (scene=="助手关闭") f.AssistantActive=false;
            if (scene=="途中换人" && Elapsed>0) f.Character="另一角色";
            if (scene=="离开秘境" && Elapsed>0) f.DungeonExit=null;
            if (scene=="异地" && Elapsed>0) f.MinimapLabels=new[]{"七秀坊"};
            if (scene=="队员不同" && Party) f.ActiveParty[2]="别的侠客";
            if (scene=="缺员" && Party) f.ActiveParty=f.ActiveParty.Take(9).ToArray();
            if (scene=="掉血前推进" && Elapsed>0 && !Party) f.BossesDefeated=6;
            if (scene=="读队伍时变为7" && Clicks.Contains("任务") && !Party) f.BossesDefeated=7;
            return f;
        }
        void IBjxDungeonEncounterUi.TapGameKey(char key)
        {
            if (key!='W' || Stage!=6) throw new Exception("冷接续仅在确认 6/9 后结算停步");
            base.TapGameKey('A');
        }
    }

    private static void CheckColdSongquanFight()
    {
        foreach (string scene in new[]{"正常","读队伍时推进","无双剑","错目标","上限改变","血量静止","距离过远",
            "助手关闭","途中换人","离开秘境","异地","队员不同","缺员","掉血前推进","读队伍时变为7"})
        {
            var ui=new ColdSongquanUi(scene);
            var spec=Spec("orbit","on_engage");
            spec.Boss="宋泉"; spec.Cleared=5; spec.StopKey='W'; spec.Areas=new[]{"真如洞"}; spec.ResumeOrbitAtTarget=true;
            var trip=new DungeonTrip{Character="主角",Dungeon="一之窟"};
            if (scene=="队员不同")
                trip.SelectedCompanions=new[]{"茸茸","阮闲舟","温辞秋","年小熊","鲤素","阮归云","温折枝","年小鹿","沈剑心"};
            int collects=0;
            bool passed=false;
            try
            {
                passed=BjxTenSoloTask.RunEncounter(ui,spec,"主角",role=>{
                    if (role!="主角" || ui.Stage!=6) throw new Exception("领箱前必须核实本人和 6/9");
                    collects++;
                },trip:trip);
            }
            catch (InvalidOperationException) {}
            bool shouldPass=scene=="正常" || scene=="读队伍时推进";
            Require(passed==shouldPass && ui.Paths==0 && !ui.Commanded && ui.Moves.Count==0 &&
                ui.Clicks.All(c=>c=="队伍" || c=="任务") && ui.Keys==(shouldPass ? 1 : 0) &&
                collects==(shouldPass ? 1 : 0) && (!shouldPass || trip.SelectedCompanions.Length==9 &&
                    ui.Clicks.SequenceEqual(new[]{"队伍","任务"})), "宋泉 5/9 冷接续只观察同场实战并在 6/9 领取一次："+scene);
        }
    }

    private static void CheckSongquanAssistant()
    {
        var wu=new BjxLoginFrame {Window=17};
        Action<string,int,int,int,int> add=(s,x,y,w,h)=>wu.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
        add("伍靖远1尺",714,13,110,28);
        add("2562.84万/2562.84万",795,47,192,20);
        add("助手[]",1676,539,47,16); var wuLabel=wu.Texts.Last();
        add("Tab",1804,541,38,14); var wuTab=wu.Texts.Last();
        using(var scenes=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wujingyuan-assistant-controls.png")))
        using(var image=new System.Drawing.Bitmap(1920,1080))
        using(var g=System.Drawing.Graphics.FromImage(image))
        {
            Func<BjxTenSoloFrame> readWu=()=>BjxTenSoloVision.Analyze(image,wu,"伍靖远",9,true,"一之窟");
            for(int i=0;i<2;i++)
                using(var part=scenes.Clone(new System.Drawing.Rectangle(0,84*i,205,84),scenes.PixelFormat))
                {
                    g.DrawImageUnscaled(part,1639,483);
                    var f=readWu();
                    Require(f.BossDistance==1 && f.BossHealth==25628400 && f.AssistantOff && !f.AssistantActive &&
                        f.Assistant!=null && f.Assistant.X==1702 && f.Assistant.Y==522,
                        "伍靖远1尺两张实拍：上排助手[]、同排Tab和白剑确认关闭："+i);
                }
            wuLabel.Text="助手";
            Require(readWu().AssistantOff,"图标与同排目标键配对时允许快捷键字样缺失");
            wuLabel.Text="助手[O]"; wuTab.Text="[Tab]";
            Require(readWu().AssistantOff,"图标证实语义按钮后可容忍短快捷键误读");
            wuTab.Y+=55;
            Require(readWu().Assistant==null,"伍靖远上排助手旁无目标键时不接受下排目标键");
            wuTab.Y-=55; wuTab.Window=99;
            Require(readWu().Assistant==null,"助手和目标键必须来自同窗");
            wuTab.Window=17; wuLabel.Text="其他助手[]";
            Require(readWu().Assistant==null,"武学助手按钮须为独立语义标签");
            wuLabel.Text="助手[]"; add("[Tab]",1846,596,35,15);
            Require(readWu().Assistant==null,"两排同时出现目标键不能选择助手位置");
            wu.Texts.RemoveAt(wu.Texts.Count-1); g.Clear(System.Drawing.Color.White);
            Require(readWu().Assistant==null,"上排缺少白剑轮廓时不能仅凭助手字样判断关闭");
        }
        var words=new BjxLoginFrame {Window=1};
        words.Texts.Add(new BjxLoginText {Text="宋泉2尺",X=721,Y=14,Width=91,Height=28,Window=1});
        var assistant=new BjxLoginText {Text="助手[M]",X=1752,Y=595,Width=49,Height=17,Window=1};
        var target=new BjxLoginText {Text="[Tab]",X=1846,Y=596,Width=35,Height=15,Window=1};
        words.Texts.Add(assistant);
        words.Texts.Add(target);
        using(var strip=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"songquan-assistant-controls.png")))
        using(var lower=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lower-battle-controls.png")))
        using(var image=new System.Drawing.Bitmap(1920,1080))
        using(var g=System.Drawing.Graphics.FromImage(image))
        {
            Func<BjxTenSoloFrame> read=()=>BjxTenSoloVision.Analyze(image,words,"宋泉",9,true,"一之窟");
            for(int i=0;i<2;i++)
            {
                using(var patch=strip.Clone(new System.Drawing.Rectangle(0,84*i,205,84),strip.PixelFormat))
                    g.DrawImageUnscaled(patch,1715,538);
                var f=read();
                Require(f.AssistantOff && !f.AssistantActive && f.Assistant!=null &&
                    f.Assistant.X==1778 && f.Assistant.Y==577,"宋泉两次2尺停帧：助手[M]、同排[Tab]和白剑应确认关闭 "+i);
            }
            using(var gold=lower.Clone(new System.Drawing.Rectangle(0,84,205,84),lower.PixelFormat))
                g.DrawImageUnscaled(gold,1715,538);
            var active=read();
            Require(active.AssistantActive && !active.AssistantOff,"低位[M]配合实际金剑确认开启");
            Action<string> unknown=why=>{
                var f=read();
                Require(f.Assistant==null && !f.AssistantOff && !f.AssistantActive,why);
            };
            target.Y-=55;
            unknown("上排目标键不能佐证低位[M]");
            target.Y+=55;
            var upper=new BjxLoginText {Text="[Tab]",X=1800,Y=541,Width=36,Height=17,Window=1};
            words.Texts.Add(upper);
            unknown("两排目标键矛盾时不接纳[M]");
            words.Texts.Remove(upper);
            target.Window=2;
            unknown("其他窗口的目标键不能佐证低位助手");
            target.Window=1;
            assistant.Text="[M]";
            unknown("孤立[M]不能标记助手");
            assistant.Text="助手[M]";
            assistant.X-=30;
            unknown("偏离按钮的文字不能佐证低位助手");
            assistant.X+=30;
            g.Clear(System.Drawing.Color.Gold);
            unknown("成片金色缺少剑形边界");
            g.Clear(System.Drawing.Color.Black);
            image.SetPixel(1778,558,System.Drawing.Color.Gold);
            unknown("孤立亮点缺少三段金剑");
            g.Clear(System.Drawing.Color.White);
            unknown("成片白色缺少剑形边界");

            assistant.X-=76; assistant.Y-=55; assistant.Text="助手[~]";
            target.X-=42; target.Y-=55;
            for(int i=2;i<4;i++)
            {
                using(var patch=strip.Clone(new System.Drawing.Rectangle(0,84*i,205,84),strip.PixelFormat))
                    g.DrawImageUnscaled(patch,1639,483);
                var f=read();
                Require(f.Assistant!=null && f.AssistantActive==(i==2) && f.AssistantOff==(i==3),
                    "橘子獭獭关闭前金剑和关闭后暗灰剑 "+i);
            }
        }
    }

    private static void CheckHoverAssistant()
    {
        var frame = new BjxLoginFrame();
        frame.Texts.Add(new BjxLoginText { Text = "魏华2尺", X=716, Y=16, Width=93, Height=28 });
        frame.Texts.Add(new BjxLoginText { Text = "助手[~]", X=1668, Y=539, Width=70, Height=23 });
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            int[] levels = { 506,516,527 };
            var gold = new[] { System.Drawing.Color.FromArgb(186,160,41), System.Drawing.Color.FromArgb(191,173,86),
                System.Drawing.Color.FromArgb(192,183,129) };
            for (int j=0; j<levels.Length; j++)
                for(int x=1701; x<=1702; x++) pixels.SetPixel(x,levels[j],gold[j]);
            Require(BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true).AssistantActive,
                "魏华助手点击后按钮变暗，仍可从剑身三段和深色边缘确认已打开");
            pixels.SetPixel(1706,506,gold[0]);
            Require(!BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true).AssistantActive,
                "整块暗金背景没有剑尖与边缘反差时不确认启用");
            frame.Texts.Clear();
            frame.Texts.Add(new BjxLoginText { Text="魏华",X=706,Y=15,Width=57,Height=29 });
            frame.Texts.Add(new BjxLoginText { Text="5尺",X=811,Y=16,Width=45,Height=25 });
            Require(BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true).BossDistance == 5,
                "目标栏魏华与独立5尺相隔48像素时仍核实距离");
            frame.Texts.Add(new BjxLoginText { Text="其他",X=766,Y=16,Width=40,Height=25 });
            Require(!BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true).BossDistance.HasValue,
                "名字和距离间有其他目标文字时不产生距离");
        }
    }

    private static void CheckInvalidBossFraction()
    {
        var frame = new BjxLoginFrame();
        frame.Texts.Add(new BjxLoginText {Text="魏华2尺",X=711,Y=16,Width=88,Height=25});
        frame.Texts.Add(new BjxLoginText {Text="261410万/2614.10万",X=803,Y=50,Width=175,Height=13});
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            Require(!BjxTenSoloVision.HasBossHealth(frame) && BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true).BossBar == null,
                "分子超过最大血量时触发首领血条局部重读");
            BjxTenSoloVision.RecheckBossHealth(frame, () => new[] {
                new BjxLoginText {Text="2614.10万/2614.10万",X=803,Y=49,Width=178,Height=18}});
            var boss = BjxTenSoloVision.Analyze(pixels,frame,"魏华",6,true);
            Require(boss.BossHealth == 26141000 && boss.BossMaximum == 26141000 && boss.BossDistance == 2,
                "同一具名血条原尺寸近读确认小数点和单位后才可开战");
        }
        var luo = new BjxLoginFrame();
        luo.Texts.Add(new BjxLoginText {Text="突利和顺14尺",X=712,Y=15,Width=142,Height=28});
        luo.Texts.Add(new BjxLoginText {Text="3471.36",X=806,Y=49,Width=62,Height=14});
        luo.Texts.Add(new BjxLoginText {Text="1/3471.36万",X=884,Y=49,Width=96,Height=20});
        Require(!BjxTenSoloVision.HasBossHealth(luo),"洛阳实拍满血右半框 1/3471.36万 不算气血");
        BjxTenSoloVision.RecheckBossHealth(luo,() => new[] {
            new BjxLoginText {Text="3471.36万",X=805,Y=51,Width=88,Height=12},
            new BjxLoginText {Text="/3471.36万",X=888,Y=49,Width=95,Height=16} });
        Require(!BjxTenSoloVision.HasBossHealth(luo),"两段原尺寸重读仍不完整，进入放大重读");
        luo.Texts.Add(new BjxLoginText {Text="3471.36万/3471.36万",X=802,Y=50,Width=178,Height=14});
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            var boss = BjxTenSoloVision.Analyze(pixels,luo,"突利和顺",5,true);
            Require(boss.BossHealth == 34713600 && boss.BossMaximum == 34713600,"同帧放大读回实名突利和顺真实满血");
        }
        luo.Texts.Clear();
        luo.Texts.Add(new BjxLoginText {Text="1/3471.36万",X=839,Y=49,Width=110,Height=19});
        Require(BjxTenSoloVision.HasBossHealth(luo),"真正居中的 1 血仍可识别");
        var longFight = Spec("stationary");
        longFight.CombatSeconds = 10;
        var rising = new Ui { EarlyLowReading = true, EndAt = 24000 };
        Require(BjxTenSoloTask.RunEncounter(rising,longFight),"一次低误读后，连续实名真掉血可续期超过两轮，无进展时限保持原值");
    }

    private static void CheckOffsetRoster()
    {
        // Names on the Jiulao drag settled at y=287 and y=623; only the first row's stamina was visible.
        var frame = new BjxLoginFrame();
        Action<string,int,int,int,int> add = (s,x,y,w,h) => frame.Texts.Add(new BjxLoginText {Text=s,X=x,Y=y,Width=w,Height=h});
        add("请确认需要召请的侠客(5/9)",692,105,430,43);
        add("卫庄75级",124,288,124,34); add("体3000/3000",120,541,186,34); add("景天55级",120,623,128,34);
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            int offset=90;
            var ink=System.Drawing.Color.FromArgb(210,236,246);
            using (var g=System.Drawing.Graphics.FromImage(pixels))
            using (var brush=new System.Drawing.SolidBrush(ink)) {
                g.FillRectangle(brush,125,202+offset,5,5); g.FillRectangle(brush,141,202+offset,5,5);
                g.FillRectangle(brush,123,219+offset,9,7); g.FillRectangle(brush,140,219+offset,9,7);
            }
            var page = BjxTenSoloVision.Analyze(pixels,frame,null,6,true);
            Require(page.RosterReadable && page.RosterCards.Count == 1 && page.RosterCards[0].Name == "卫庄" &&
                page.RosterCards[0].Stamina == 3000 && page.RosterCards[0].Role == BjxTenSoloRole.Damage &&
                Math.Abs(page.RosterCards[0].Target.Y - 430) <= 2 && page.RosterAnchors.Count == 2 && page.RosterFullCards.Count == 1,
                "按滚动后实测行位置辨认完整卡，底部半张只保留翻页证据");
            frame.Texts.RemoveAll(w => w.Text.StartsWith("体",StringComparison.Ordinal));
            Require(!BjxTenSoloVision.Analyze(pixels,frame,null,6,true).RosterReadable,
                "整张可见而没有读到本卡体力时拒绝提交");
        }
    }

    private static void CheckShenjianxinDeployment()
    {
        using (var copies = new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"shenjianxin-roster-copies.png")))
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        using (var g = System.Drawing.Graphics.FromImage(pixels))
        {
            // Show the two real cards side by side, preserving the normal horizontal spacing and crop coordinates.
            for (int i=0;i<2;i++)
                using (var part=copies.Clone(new System.Drawing.Rectangle(i*205,0,205,317),copies.PixelFormat))
                    g.DrawImageUnscaled(part,108+250*i,180);
            foreach (string sample in new[] { "valid","wrong digit","wrong power","partial","only upper","neighbor",
                "wrong window","no green","borrowed","ambiguous" })
            {
                var words=new BjxLoginFrame {Window=7};
                Func<string,int,int,int,int,BjxLoginText> hit=(text,x,y,w,h)=>
                    new BjxLoginText {Window=7,Text=text,X=x,Y=y,Width=w,Height=h};
                words.Texts.Add(hit("请确认需要召请的侠客(9/9)",694,107,426,41));
                words.Texts.Add(hit("沈剑心43级4",116,196,178,38));
                words.Texts.Add(hit("X沈剑心90级",366,196,158,37));
                words.Texts.Add(hit("体1874/3000",120,452,176,34));
                words.Texts.Add(hit(sample=="wrong power" ? "1205出战" : "1206出战",114,408,182,60));
                BjxTenSoloVision.RecheckRosterStamina(words,(x,y,w,h)=>{
                    if (x==195 && y==411) return new[] {hit("民出战",195,411,108,52)};
                    if (x==195 && y==416 && sample!="only upper")
                        return new[] {hit("3000",211,458,79,17),hit("出战",229,425,61,33)};
                    if (x!=200 || y!=408) return new BjxLoginText[0];
                    var upper=hit(sample=="wrong digit" ? "8已出战" : sample=="partial" ? "6出战" : "6已出战",
                        sample=="neighbor" ? 450 : 200,408,105,49);
                    if (sample=="wrong window") upper.Window=8;
                    return sample=="ambiguous" ? new[] {upper,upper} : new[] {upper};
                },(x,y)=>sample!="borrowed" && BjxTenSoloVision.HasOwnedStaminaIcon(pixels,x,y),
                  (x,y)=>sample!="no green" && BjxTenSoloVision.GreenSelection(pixels,x,y));
                var cards=BjxTenSoloVision.Analyze(pixels,words,null,9,true).RosterCards;
                Require(cards.Count==2 && cards[0].Name=="沈剑心" && cards[0].Level=="43" && cards[0].Selected &&
                    !cards[0].Loaned && cards[0].Deployed==(sample=="valid") && cards[1].Name=="沈剑心" &&
                    cards[1].Level=="90" && cards[1].Loaned && !cards[1].Selected && !cards[1].Deployed,
                    "五包两张实拍同名卡和提交后实读，只给确选结交卡确认出战 "+sample);
            }
        }
    }

    private static void CheckDeployedStamina()
    {
        foreach (string sample in new[] { "first", "last", "grade", "disagree", "other-name", "neighbor", "multiple" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text="请确认需要召请的侠客(7/9)",X=690,Y=105,Width=432,Height=43 });
            var label = new BjxLoginText { Text=sample=="last"?"鹊75级":"白75级",X=372,Y=198,Width=122,Height=34 };
            frame.Texts.Add(label);
            BjxTenSoloVision.RecheckRosterName(frame,(x,y,w)=>new[] { label }, (x,y,w)=> {
                var hit = new BjxLoginText { X=sample=="neighbor"?x+250:x+3,Y=y+3,Width=95,Height=30,
                    Text=sample=="grade"?"白鹊76级": sample=="other-name"?"沈剑心75级":sample=="disagree" && x==401?"白羽75级":"白鹊75级" };
                return sample=="multiple"?new[] {hit,hit}:new[] {hit};
            });
            Require((label.Text=="白鹊75级")==(sample=="first" || sample=="last"),"残名双框放大同卡同级复核 " + sample);
        }
        foreach (string reading in new[] { "2856/3000","286473000","完全遮挡" })
        foreach (string maximum in new[] { "3000","300" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText {Text="请确认需要召请的侠客(9/9)",X=690,Y=105,Width=432,Height=43});
            frame.Texts.Add(new BjxLoginText {Text="沈剑心13级5",X=1118,Y=196,Width=172,Height=38});
            frame.Texts.Add(new BjxLoginText {Text="出战",X=1194,Y=418,Width=102,Height=48});
            BjxTenSoloVision.RecheckRosterStamina(frame,(x,y,w,h) => {
                string text = x == 1195 ? "已出战" : x == 1147 ? reading : x == 1148 && w == 72 ? "2864" : x == 1231 ? maximum : "";
                return new[] {new BjxLoginText {Text=text,X=x,Y=y,Width=w,Height=h}};
            },(x,y) => x == 1000 && y == 0);
            bool complete = reading == "2856/3000";
            Require(frame.Texts.Any(t => t.Text=="已出战") && frame.Texts.Any(t => t.Text == "2856/3000") == complete &&
                frame.Texts.Any(t => t.Text == "2864/3000") == (!complete && maximum == "3000"),
                "自有卡印章和分区体力独立确认 " + reading + " " + maximum);
        }
        foreach (string scenario in new[] {"valid","unchecked","borrowed","wrong-line","wrong-number","wrong-maximum","neighbor","ambiguous","over-cap"})
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText {Text="请确认需要召请的侠客(9/9)",X=690,Y=105,Width=432,Height=43});
            frame.Texts.Add(new BjxLoginText {Text="沈剑心75级",X=1371,Y=196,Width=161,Height=38});
            BjxTenSoloVision.RecheckRosterStamina(frame,(x,y,w,h) => {
                string amount=scenario=="over-cap" ? "3001" : "2724";
                string text;
                if (x==1397 && y==455) text=scenario=="wrong-line" ? "2720/000" : amount+"73000";
                else if (x==1398 && y==456) text=amount;
                else if (x==1401 && y==455) text=scenario=="wrong-number" ? "2727" : amount;
                else if (x==1479 && y==455) text=scenario=="wrong-maximum" ? "300" : "3000";
                else return new BjxLoginText[0];
                var hit=new BjxLoginText{Text=text,X=scenario=="neighbor"?x+250:x,Y=y,Width=w,Height=h};
                return scenario=="ambiguous" ? new[]{hit,hit} : new[]{hit};
            },(x,y)=>scenario!="borrowed",(x,y)=>scenario!="unchecked");
            Require(frame.Texts.Any(t=>t.Text=="2724/3000")==(scenario=="valid"),"自有选中卡核对被斜章覆盖的体力 "+scenario);
        }
        var owned = new BjxTenSoloCard {Selected=true,Deployed=true};
        foreach (var scenario in new[] { "owned", "borrowed", "unchecked", "other-column", "only-wide", "partial-word", "ambiguous" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText {Text="请确认需要召请的侠客(9/9)",X=690,Y=105,Width=432,Height=43});
            frame.Texts.Add(new BjxLoginText {Text="沈剑心83级",X=615,Y=196,Width=150,Height=38});
            BjxTenSoloVision.RecheckRosterStamina(frame,(x,y,w,h) => {
                if (x!=695 && x!=705 || y!=416 && y!=420) return new BjxLoginText[0];
                var hit = new BjxLoginText {Text=scenario=="partial-word" ? "出战" : "已出战",X=scenario=="other-column"?x+250:x,Y=y,Width=w,Height=h};
                if (scenario=="only-wide" && x==705) return new BjxLoginText[0];
                return scenario=="ambiguous" ? new[] { hit, hit } : new[] { hit };
            },(x,y) => scenario!="borrowed", (x,y) => scenario!="unchecked");
            Require(frame.Texts.Any(t=>t.Text=="已出战")== (scenario=="owned" || scenario=="borrowed"),
                "同名原卡绿角和双框完整出战章 " + scenario);
        }
        Require(owned.RetainOnly && owned.Available, "体力未知但已选在场的自有卡仅供原队核实");
        owned.Stamina=0;
        Require(!owned.Available && !owned.RetainOnly, "已读到零体力即使在场也不参与配队");
        owned.Stamina=null; owned.Deployed=false;
        Require(!owned.Available && !owned.RetainOnly, "未出战且体力不明的预选卡不参与配队");
    }

    private static void ReplayFacing(string directory)
    {
        foreach (var expected in new[] {
            new[] { "zhong-two-pull-position", "front", "A" }, new[] { "zhong-two-pre-rear", "rear", "A" },
            new[] { "zhong-two-rear-pull", "front", "D" }, new[] { "zhong-two-first-cast", "rear", "D" },
            new[] { "zhong-two-half", "rear", "D" }, new[] { "zhong-two-second-sword-location", "rear", "D" },
            new[] { "zhong-two-after-flank", "unknown", "" }, new[] { "zhong-two-clear-check", "unknown", "" } })
        {
            using (var bitmap = new System.Drawing.Bitmap(System.IO.Path.Combine(directory,expected[0] + ".png")))
            {
                var facing = DungeonGroundFacing.Read(bitmap);
                Require(expected[1] == "unknown" ? facing == null : facing != null &&
                    (expected[1] == "rear" ? facing.Distance <= -3 : facing.Distance > 0) && facing.Away.ToString() == expected[2],
                    "实拍正面半圆、玩家脚点及横移方向 " + expected[0] + " " + expected[1]);
            }
        }
        foreach (bool off in new[] { false, true })
        {
            string file = off ? "luo-three-manual-spacing.png" : "luo-three-feet-outside-party.png";
            using (var bitmap = new System.Drawing.Bitmap(System.IO.Path.Combine(directory,file)))
            {
                var words = new BjxLoginFrame();
                words.Texts.Add(new BjxLoginText {Text="突利和顺12尺",X=710,Y=16,Width=140,Height=26});
                words.Texts.Add(new BjxLoginText {Text="助手[~]",X=1668,Y=539,Width=70,Height=23});
                var result = BjxTenSoloVision.Analyze(bitmap,words,"突利和顺",9,true);
                Require(off ? result.AssistantOff && !result.AssistantActive : result.AssistantActive && !result.AssistantOff,
                    "突利和顺现场助手剑身启停识别 " + file);
            }
        }
    }

    private static void CheckSummonNames()
    {
        foreach (string variant in new[] { "match", "different name", "different level", "other window", "next card", "two labels", "no second read" })
        {
            var frame = new BjxLoginFrame { Window = 7 };
            frame.Texts.Add(new BjxLoginText { Window=7, Text="请确认需要召请的侠客(7/9)", X=694, Y=107, Width=424, Height=41 });
            var label = new BjxLoginText { Window=7, Text="姜棠79级.", X=368, Y=532, Width=136, Height=35 };
            frame.Texts.Add(label);
            BjxTenSoloVision.RecheckRosterName(frame, (x,y,w) => {
                if (w > 125) return new[] {
                    new BjxLoginText { Window=7, Text="姜棠79级，", X=402, Y=539, Width=116, Height=23 },
                    new BjxLoginText { Window=7, Text="5", X=519, Y=543, Width=15, Height=16 }
                };
                bool second = x == 398 && y == 527 && w == 103;
                if (!second && !(x == 397 && y == 525 && w == 108) || second && variant == "no second read")
                    return new BjxLoginText[0];
                var result = new BjxLoginText { Window=7, Text="姜棠79级", X=x+4, Y=y+10, Width=91, Height=25 };
                if (second && variant == "different name") result.Text = "姜案79级";
                if (second && variant == "different level") result.Text = "姜棠78级";
                if (second && variant == "other window") result.Window = 8;
                if (second && variant == "next card") result.X += 250;
                return second && variant == "two labels" ? new[] {result,result} : new[] {result};
            });
            Require((label.Text == "姜棠79级") == (variant == "match"), "选中姜棠后，两次从编号左侧读到同一姓名和等级才保留这张卡 " + variant);
        }
        foreach (string cropped in new[]{"鹊羽90级","鹊羽80级","鹤羽90级",""}) {
            var noisy = new BjxLoginFrame();
            noisy.Texts.Add(new BjxLoginText {Text="请确认需要召请的侠客(9/9)",X=694,Y=107,Width=428,Height=41});
            noisy.Texts.Add(new BjxLoginText {Text="X鹊羽90级C",X=1614,Y=528,Width=152,Height=41});
            BjxTenSoloVision.RecheckRosterName(noisy,(x,y,w) => x==1649 && y==525 && w==148 ?
                new[]{new BjxLoginText{Text=cropped,X=1652,Y=542,Width=81,Height=15}} : new BjxLoginText[0]);
            Require(noisy.Texts.Any(t=>t.Text=="X鹊羽90级")==(cropped=="鹊羽90级"),
                "鹊羽等级后的花纹须在同卡局部独立复核完整姓名和等级");
        }
        var tall = new BjxLoginFrame();
        Action<string,int,int,int,int> word=(s,x,y,w,h) => tall.Texts.Add(new BjxLoginText {Text=s,X=x,Y=y,Width=w,Height=h});
        word("请确认需要召请的侠客(9/9)",694,107,428,41);
        word("茸茸90级",118,196,138,38);
        word("X阮归云90级2",366,192,178,48);
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        using (var g = System.Drawing.Graphics.FromImage(pixels))
        using (var brush = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(210,236,246))) {
            foreach (int left in new[]{0,250}) {
                g.FillRectangle(brush,left+125,202,5,5); g.FillRectangle(brush,left+141,202,5,5);
                g.FillRectangle(brush,left+123,219,9,7); g.FillRectangle(brush,left+140,219,9,7);
                g.FillRectangle(System.Drawing.Brushes.Red,left+124,240,5,18);
            }
            var page=BjxTenSoloVision.Analyze(pixels,tall,"骆耀阳",9,true,"一之窟");
            Require(page.RosterReadable && page.RosterCards.Select(c=>c.Name).SequenceEqual(new[]{"茸茸","阮归云"}),
                "一之窟阮归云前的剑徽令姓名框延至240px，仍须与该列真实卡片对应");
            tall.Texts.Add(new BjxLoginText {Text="其他侠客44级",X=372,Y=200,Width=155,Height=34});
            Require(!BjxTenSoloVision.Analyze(pixels,tall,"骆耀阳",9,true,"一之窟").RosterReadable,
                "同一行同一格出现两份不同姓名，即使坐标接近也不选");
        }
        foreach (string second in new[]{"温折枝1级","温折枝90级","其他1级","温折枝级"})
        {
            var frame=new BjxLoginFrame {Window=1};
            frame.Texts.Add(new BjxLoginText {Text="请确认需要召请的侠客(9/9)",Window=1,X=694,Y=107,Width=428,Height=41});
            var label=new BjxLoginText {Text="温折枝级",Window=1,X=118,Y=530,Width=150,Height=36};
            frame.Texts.Add(label);
            BjxTenSoloVision.RecheckRosterName(frame,(x,y,w)=>new[]{new BjxLoginText {
                Text=x==145?"温折枝1级":second,Window=1,X=x+4,Y=y+7,Width=98,Height=29
            }});
            Require(label.Text==(second=="温折枝1级"?second:"温折枝级"),"同名借用及自有侠客只从本卡两框补全等级："+second);
        }
        foreach (string narrow in new[] { "鹊羽90级", "鹤羽90级", "鹊羽89级", "鹊羽", "其他90级" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = "请确认需要召请的侠客(9/9)", X = 690, Y = 105, Width = 432, Height = 43 });
            var label = new BjxLoginText { Text = "鹤羽90级", X = 866, Y = 530, Width = 140, Height = 37 };
            frame.Texts.Add(label);
            BjxTenSoloVision.RecheckRosterName(frame, delegate(int x, int y, int w) {
                Require(x == 899 && (y == 525 || y == 523) && w == 148 || x == 901 && y == 522 && w == 146, "召请重读限于原卡姓名框");
                return new[] { new BjxLoginText { Text = narrow } };
            });
            string accepted = frame.Texts.Contains(label) ? label.Text : "";
            Require(accepted == (narrow == "鹊羽90级" || narrow == "鹤羽90级" ? narrow : ""),
                "同一卡完整姓名和等级须确认：" + narrow);
        }
        foreach (string wider in new[] { "鹊羽90级", "鹊羽89级", "羽90级" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = "请确认需要召请的侠客(9/9)", X = 692, Y = 107, Width = 432, Height = 41 });
            var label = new BjxLoginText { Text = "鹤羽90级", X = 368, Y = 530, Width = 136, Height = 37 };
            frame.Texts.Add(label);
            BjxTenSoloVision.RecheckRosterName(frame, delegate(int x, int y, int w) {
                Require(y == 525 && (x == 399 && w == 148 || x == 395 && w == 152) ||
                    y == 523 && x == 399 && w == 148 || y == 522 && x == 401 && w == 146, "阆风现场复核不得越过原卡姓名");
                return new[] { new BjxLoginText { Text = x == 399 ? "羽90级" : wider }, new BjxLoginText { Text = "9" } };
            });
            Require(wider == "鹊羽90级" ? frame.Texts.Contains(label) && label.Text == wider : !frame.Texts.Contains(label),
                "阆风现场姓名首字缺失仍须二次读到完整实名和相同等级：" + wider);
        }
    }

    private static void CheckMinimapFloors()
    {
        string[] areas = { "阆风悬城", "阆风悬城一层", "阆风悬城二层" };
        foreach (string area in new[] { "阆风悬城", "阆风悬城一层", "阆风悬城二层", "阅风悬城一层" })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text=area, X=1731, Y=163, Width=101, Height=18 });
            bool complete = area == areas[1] || area == areas[2];
            Require(BjxTenSoloVision.HasCompleteScriptArea(frame,areas) == complete, "阆风小地图地名与楼层须读完整：" + area);
            Require(BjxTenSoloVision.HasCompleteScriptArea(frame,new[] {areas[1]}) == (area == areas[1]),
                "阆风一层与二层分别验名：" + area);
        }
        foreach (string confirm in new[] {"湿樂窟","真如洞","湿窟",""})
        {
            var frame = new BjxLoginFrame();
            BjxTenSoloVision.RecheckPaleMap(frame,new[] {"湿樂窟","真如洞"},(scale,radius) => {
                Require(scale==2 && radius==2 || scale==3 && radius==4,"浅色地图使用两种独立锐化范围");
                return new[] {new BjxLoginText {Text=scale==2 ? "湿樂窟" : confirm,X=1752,Y=161,Width=56,Height=20}};
            });
            Require(frame.Texts.Any(t=>t.Text=="湿樂窟")== (confirm=="湿樂窟"),"临界地图两种尺度须独立读到相同的完整允许地名");
        }
        foreach (string third in new[]{"湿樂窟","涅樂窟","真如洞",""})
        {
            var frame = new BjxLoginFrame();
            var allowed = new[]{"涅槃窟","湿樂窟","涅樂窟","真如洞"};
            BjxTenSoloVision.RecheckPaleMap(frame,allowed,(scale,radius) => new[]{
                new BjxLoginText {Text=scale==2?"湿樂窟":radius==4?"涅樂窟":third,X=1753,Y=163,Width=52,Height=19}});
            Require(frame.Texts.Any(t=>t.Text==third) == (third=="湿樂窟" || third=="涅樂窟"),
                "伍靖远小地图两个已声明异读只有第三次同格复现其中一个才确认");
        }
        foreach (string scenario in new[]{"same","wrong","offset","duplicate","no-exit","undeclared","known"})
        {
            var frame=new BjxLoginFrame();
            if (scenario!="no-exit") frame.Texts.Add(new BjxLoginText {Text="退出",X=1633,Y=64,Width=47,Height=25});
            if (scenario=="known") frame.Texts.Add(new BjxLoginText {Text="真如洞",X=1755,Y=162,Width=51,Height=19});
            string[] mapAreas=scenario=="undeclared" ? new[]{"涅槃窟","真如洞"} : new[]{"涅槃窟","涅樂窟","真如洞"};
            int calls=0;
            BjxTenSoloVision.RecheckNirvanaMap(frame,mapAreas,(scale,radius)=>{
                calls++;
                Require(scale==2 && radius==12 || scale==4 && radius==6,"复查涅槃窟使用两种独立原图采样");
                var word=new BjxLoginText {Text=scale==4 && scenario=="wrong" ? "湿乐窟" : "涅樂窟",X=scale==4 && scenario=="offset" ? 1770 : 1755,Y=162,Width=51,Height=19};
                return scale==4 && scenario=="duplicate" ? new[]{word,word} : new[]{word};
            });
            Require(frame.Texts.Any(t=>t.Text=="涅樂窟")== (scenario=="same"),"6/9 对应小地图只有同格两次同一完整认可名才通过："+scenario);
            Require((calls==0)==(scenario=="no-exit" || scenario=="undeclared" || scenario=="known"),"已有确切地名或不具备补读条件不再取图："+scenario);
        }
        foreach (string scenario in new[]{"实读","混读湿樂窟","混读涅樂窟","第二框空","框位偏移","异窗","重复","错地","无退出"})
        {
            var frame=new BjxLoginFrame {Window=17};
            var wuAreas=new[]{"真如洞","涅槃窟","涅樂窟"};
            if (scenario!="无退出") frame.Texts.Add(new BjxLoginText {Window=17,Text="退出",X=1632,Y=63,Width=54,Height=30});
            int reads=0;
            BjxTenSoloVision.RecheckNirvanaMap(frame,wuAreas,(scale,radius)=>{
                reads++;
                bool first=reads==1;
                Require(first ? scale==2 && radius==12 : reads==2 && scale==3 && radius==11,
                    "五包伍靖远实图用预定的两种独立锐化，不轮试其他读数");
                // 15:34:43 original boxes: (119,32,107,38) at 2x; (174,41,156,59) at 3x.
                var word=new BjxLoginText {Window=!first && scenario=="异窗"?18:17,
                    Text=first && scenario=="错地" ? "七宝台" : !first && scenario.StartsWith("混读") ? scenario.Substring(2) : "涅楽窟",
                    X=first?1753:scenario=="框位偏移"?1764:1754,Y=first?163:162,Width=first?54:52,Height=first?19:20};
                if (!first && scenario=="第二框空") return new BjxLoginText[0];
                return !first && scenario=="重复" ? new[]{word,word} : new[]{word};
            });
            Require(BjxTenSoloVision.HasCompleteScriptArea(frame,wuAreas)==(scenario=="实读") &&
                (scenario!="无退出" || reads==0) && (scenario!="错地" || reads==1),
                "五包伍靖远战中只把同出口同窗同格两次涅楽窟确认为涅槃窟："+scenario);
        }
    }

    private static void CheckShortcutSlots()
    {
        string[] names = { "行走", "开战", "召请" };
        for (int shift = 0; shift < names.Length; shift++)
        {
            var f = new BjxLoginFrame();
            BjxTenSoloVision.RecheckHudSlots(f,(x,y,w,h) => {
                if (x == 8) return new BjxLoginText[0];
                int slot = (y - 926) / 57;
                return new[] { new BjxLoginText { Text=names[(slot + shift) % 3], X=21, Y=y+5, Width=35, Height=22 } };
            },null);
            Require(f.Texts.Count == 3 && f.Texts[1].Text == names[(1 + shift) % 3], "快捷槽位更换顺序应以该槽的文字为准");
        }
        var menu = new BjxLoginFrame();
        menu.Texts.Add(new BjxLoginText { Text="快捷操作", X=1234,Y=19,Width=142,Height=42 });
        menu.Texts.Add(new BjxLoginText { Text="编辑快捷指令",X=1306,Y=998,Width=214,Height=46 });
        menu.Texts.Add(new BjxLoginText { Text="主界面设置",X=1624,Y=998,Width=180,Height=46 });
        menu.Texts.Add(new BjxLoginText { Text="侠客跟随侠客开战 侠客攻击 侠客停留",X=1350,Y=815,Width=536,Height=34 });
        foreach (int x in new[] { 1640, 1506 })
        {
            var button = new BjxLoginText { Text="侠客开战", X=x,Y=817,Width=114,Height=29 };
            BjxTenSoloVision.RecheckShortcutCards(menu,(left,top,w,h) => {
                Require(left==1210 && top==804 && w==690 && h==56, "面板开战须从实际侠客按钮行复核");
                return new[] {button};
            });
            Require(menu.Texts.Contains(button) == (x==1506), "同名按钮还要位于开战列");
        }
    }

    private static void CheckPartyLabelOverlay()
    {
        using (var image = new System.Drawing.Bitmap(1920,1080))
        {
            foreach (string scene in new[]{"双框一致","两框不一致","侠客倒地","读到另一人","错窗"})
            {
                var f=new BjxLoginFrame{Window=17};
                f.Texts.Add(new BjxLoginText{Window=17,Text="10/25",X=26,Y=335,Width=52,Height=18});
                f.Texts.Add(new BjxLoginText{Window=17,Text="1~3",X=119,Y=176,Width=41,Height=24});
                f.Texts.Add(new BjxLoginText{Window=17,Text="全部",X=302,Y=174,Width=51,Height=25});
                f.Texts.Add(new BjxLoginText{Window=17,Text="李道遥",X=94,Y=392,Width=46,Height=16});
                image.SetPixel(102,410,scene=="侠客倒地"?System.Drawing.Color.Black:System.Drawing.Color.FromArgb(0,168,230));
                BjxTenSoloVision.RecheckPartyNames(image,f,(x,y,w,h)=>{
                    string name=scene=="读到另一人" || scene=="两框不一致" && w==75?"另一人":"李逍遥";
                    return new[]{new BjxLoginText{Window=scene=="错窗"?19:17,Text=name,X=94,Y=392,Width=46,Height=16}};
                },null,new HashSet<string>{"李逍遥"});
                Require(f.Texts.Any(t=>t.Text=="李逍遥")==(scene=="双框一致"),"队伍页姓名替字只按同窗存活格的两个完整实读结果修正："+scene);
            }
            foreach (string scene in new[]{"同格","另一格","读数冲突","错窗"})
            {
                var f=new BjxLoginFrame{Window=17};
                f.Texts.Add(new BjxLoginText{Window=17,Text="10/25",X=26,Y=335,Width=52,Height=18});
                f.Texts.Add(new BjxLoginText{Window=17,Text="1~3",X=119,Y=176,Width=41,Height=24});
                f.Texts.Add(new BjxLoginText{Window=17,Text="全部",X=302,Y=174,Width=51,Height=25});
                image.SetPixel(199,358,System.Drawing.Color.FromArgb(0,153,232));
                BjxTenSoloVision.RecheckPartyNames(image,f,(x,y,w,h)=>new BjxLoginText[0],null,
                    new HashSet<string>{"李星云"},tight=>new[]{new BjxLoginText{Window=scene=="错窗"?18:17,
                        Text=scene=="读数冲突" && tight?"李星":"李星云",X=scene=="另一格" && tight?95:188,Y=342,Width=46,Height=16}});
                Require(f.Texts.Any(t=>t.Text=="李星云")==(scene=="同格"),"队伍半透明姓名须在两个去背景裁框的同一存活格读到："+scene);
            }
            for (int x = 190; x <= 231; x++)
            {
                image.SetPixel(x,450,System.Drawing.Color.White);
                image.SetPixel(x,451,System.Drawing.Color.White);
            }
            foreach (string confirmation in new[] {"年小鹿","别名",""})
            {
                var f = new BjxLoginFrame();
                f.Texts.Add(new BjxLoginText { Text="10/25", X=26,Y=335,Width=52,Height=18 });
                f.Texts.Add(new BjxLoginText { Text="1~3", X=119,Y=176,Width=41,Height=24 });
                f.Texts.Add(new BjxLoginText { Text="全部", X=302,Y=174,Width=51,Height=25 });
                f.Texts.Add(new BjxLoginText { Text="年小鹿友游头", X=188,Y=441,Width=87,Height=19 });
                BjxTenSoloVision.RecheckPartyNames(image,f,(x,y,w,h) => {
                    Require(y==439 && (x==184 && w==51 && h==22 || x==186 && w==50 && h==21),
                        "透字队伍卡位的两次读取均限在白色姓名笔画和生命条之间");
                    string value = x==184 ? "年小鹿" : confirmation;
                    return value=="" ? new BjxLoginText[0] : new[] {new BjxLoginText { Text=value,X=188,Y=446,Width=44,Height=13 }};
                });
                Require(!f.Texts.Any(t => t.Text=="年小鹿友游头") && f.Texts.Any(t=>t.Text=="年小鹿")== (confirmation=="年小鹿"),
                    "同一队伍格两次独立识别须完整一致，缺字或不同名均保留未识别状态");
            }
            foreach (string sample in new[] {"matching","disagree","different","neighbor","unrelated"})
            {
                var f=new BjxLoginFrame();
                f.Texts.Add(new BjxLoginText {Text="10/25",X=26,Y=335,Width=52,Height=18});
                f.Texts.Add(new BjxLoginText {Text="1~3",X=119,Y=176,Width=41,Height=24});
                f.Texts.Add(new BjxLoginText {Text="全部",X=302,Y=174,Width=51,Height=25});
                f.Texts.Add(new BjxLoginText {Text="沈剑心溅衣",X=sample=="unrelated"?209:187,Y=441,Width=98,Height=19});
                BjxTenSoloVision.RecheckPartyNames(image,f,(x,y,w,h)=>new BjxLoginText[0],(x,y,w,h)=>{
                    string value=sample=="different" || sample=="disagree" && x==184 ? "沈剑山":"沈剑心";
                    return new[]{new BjxLoginText {Text=value,X=sample=="neighbor"?250:188,Y=446,Width=44,Height=13}};
                });
                Require(f.Texts.Any(t=>t.Text=="沈剑心")==(sample=="matching") && !f.Texts.Any(t=>t.Text=="沈剑山"),
                    "队伍格边界外的长词须在本格姓名白字处二次实名 " + sample);
            }
        }
    }

    private static void CheckTargetButtonCrop()
    {
        var rail=new BjxLoginFrame { Window=18 };
        for (int i=0;i<4;i++)
        {
            rail.Texts.Clear();
            rail.Texts.Add(new BjxLoginText {Window=18,Text="切换",X=20,Y=883+i*56,Width=40,Height=21});
            Require(BjxTenSoloVision.ShortcutSwitchButton(rail).Y==870+i*56,"切换按钮随实际快捷位上移或下移");
        }
        rail.Texts.Add(new BjxLoginText{Window=18,Text="切换",X=20,Y=883,Width=40,Height=21});
        Require(BjxTenSoloVision.ShortcutSwitchButton(rail)==null,"多个切换标签不点击");
        foreach (string label in new[] {"Tab", "[Tab]", "Ta", "[Tab", "Tab攻击"})
        foreach (int x in new[] {1798, 1500})
        {
            var frame = new BjxLoginFrame();
            var hint = new BjxLoginText { Text=label,X=x,Y=539,Width=48,Height=21 };
            BjxTenSoloVision.RecheckTargetButton(frame,() => new[] {hint});
            bool expected = x == 1798 && (label == "Tab" || label == "[Tab]");
            Require(frame.Texts.Contains(hint) == expected, "寻敌键仅收专用位置的完整 Tab 或 [Tab]");
        }
        foreach (var mode in new[] {"correct","partial","wrong key","wrong row","other label","no button","two labels","two zoom results"})
        {
            var frame = new BjxLoginFrame();
            var partial = new BjxLoginText {Text=mode=="other label" ? "攻击" : "[Tab",X=1797,Y=536,Width=48,Height=25};
            var full = new BjxLoginText {Text=mode=="partial" ? "[Tab" : mode=="wrong key" ? "[T]" : "[Tab]",
                X=1798,Y=mode=="wrong row" ? 516 : 540,Width=48,Height=20};
            BjxTenSoloVision.RecheckTargetButton(frame,
                () => mode=="no button" ? new BjxLoginText[0] : mode=="two labels" ? new[]{partial,partial} : new[]{partial},
                () => mode=="two zoom results" ? new[]{full,full} : new[]{full});
            Require(frame.Texts.Contains(full)==(mode=="correct"), "右侧目标键须有同帧原位半括号和窄裁唯一完整键名：" + mode);
        }
        foreach (var sample in new[] {"[Tab]", "Tab", "[T]", "重复", "偏移"}) {
            var f = new BjxLoginFrame();
            var raw = new BjxLoginText { Text=sample=="重复" || sample=="偏移" ? "[Tab]" : sample, X=1792,Y=537,Width=64,Height=26 };
            var zoom = new BjxLoginText { Text="[Tab]", X=sample=="偏移"?1793:1798,Y=541,Width=sample=="偏移"?10:48,Height=18 };
            BjxTenSoloVision.RecheckTargetButton(f,()=>new BjxLoginText[0],()=>new[]{zoom},()=>sample=="重复"?new[]{raw,raw}:new[]{raw});
            Require(f.Texts.Contains(zoom)==(sample=="[Tab]"),"灰色选敌键的原图与放大图须唯一、完整且中心一致：" + sample);
        }
    }

    private static void CheckDirectorySearchBox()
    {
        using (var pixels = new System.Drawing.Bitmap(1920,1080)) {
            DrawDirectorySearch(pixels,1186,false);
            Require(BjxTenSoloVision.DirectorySearchLeft(pixels)==0,"缺少放大镜手柄时停止");
            DrawDirectorySearch(pixels,1186,true);
            Require(BjxTenSoloVision.DirectorySearchLeft(pixels)==1186,"识别左移的秘境搜索栏");
            DrawDirectorySearch(pixels,1286,true);
            Require(BjxTenSoloVision.DirectorySearchLeft(pixels)==0,"同时命中两个搜索栏时停止");
        }
        foreach (string recognized in new[] { "一之窟", "之窟", "一之窟二层", "阆风悬城" })
        foreach (int controlLeft in new[] { 1186, 1286, 0 })
        foreach (int x in new[] { controlLeft + 67, 108 })
        {
            var f = new BjxLoginFrame();
            f.Texts.Add(new BjxLoginText { Text="秘境大全", X=44, Y=15, Width=188, Height=56 });
            f.Texts.Add(new BjxLoginText { Text="小队秘境", X=740, Y=1010, Width=142, Height=36 });
            f.Texts.Add(new BjxLoginText { Text="团队秘境", X=1040, Y=1006, Width=144, Height=42 });
            f.Texts.Add(new BjxLoginText { Text="之窟", X=1370, Y=19, Width=66, Height=34 });
            var value = new BjxLoginText { Text=recognized, X=x, Y=18, Width=80, Height=33 };
            BjxTenSoloVision.RecheckDirectoryQuery(f,"一之窟",controlLeft,left => {
                Require(left == controlLeft + 59, "查询区域跟随已识别的放大镜");
                return new[] {value};
            });
            bool accepted = recognized == "一之窟" && controlLeft != 0 && x == controlLeft + 67;
            Require(f.Texts.Contains(value) == accepted, "搜索只认输入框内的完整目标秘境名：" + recognized);
            if (accepted) BjxTenSoloVision.RecheckDirectoryQuery(f,"一之窟",controlLeft,left => { throw new Exception("已确认查询无需重读"); });
        }
    }

    private static void CheckInjuryMenu()
    {
        foreach (var hp in new[] { "1/59096", "2/59096" })
        foreach (bool both in new[] { false, true })
        {
            var frame = new BjxLoginFrame();
            frame.Texts.Add(new BjxLoginText { Text = "橘子獭獭", X = 198, Y = 21, Width = 96, Height = 28 });
            frame.Texts.Add(new BjxLoginText { Text = hp, X = 204, Y = 51, Width = 92, Height = 22 });
            frame.Texts.Add(new BjxLoginText { Text = "原地疗伤", X = 1560, Y = 1018, Width = 122, Height = 34 });
            if (both) frame.Texts.Add(new BjxLoginText { Text = "回营地休息", X = 1712, Y = 1014, Width = 148, Height = 40 });
            using (var pixels = new System.Drawing.Bitmap(1920, 1080))
            {
                var result = BjxTenSoloVision.Analyze(pixels, frame, "李系", 6, true);
                Require(result.PlayerDead == (both && hp.StartsWith("1/")) && result.PlayerHealth > 0,
                    "保留正数血量，仅 1 血并显示两项重伤菜单时确认倒地");
            }
        }
    }

    private static void CheckBoundedCampRecovery()
    {
        var enter = new DungeonEncounter { Operation="DungeonEnter", Dungeon="一之窟", Areas=new[]{"无常窟"},Total=9,DeathRetries=2 };
        var boss = Spec("orbit"); boss.Cleared=3; boss.Areas=enter.Areas;
        var trip=new DungeonTrip();
        var ui=new Ui { Area="无常窟",Stage=3,StartingStage=3,Dead=true,InjuredWithOneHp=true,FreshAfterCamp=true,EndAt=1000000 };
        Require(BjxTenSoloTask.RunDungeonBoundary(ui,enter,trip) && !ui.Dead && trip.DeathsAtProgress[3]==1 &&
            ui.Clicks.Count(t=>t=="回营地休息")==1,"完整挑战从同本3/9本人重伤页免费回营并实读原进度");
        ui.DieInFight=true;
        int chests=0;
        Require(!BjxTenSoloTask.RunRecoverableEncounter(ui,boss,trip,c=>chests++) && !ui.Dead && !ui.Walking &&
            ui.Clicks.Count(t=>t=="回营地休息")==2 && chests==0,"战中本人重伤消耗同进度第二次，回到已核实营地，无掉落回执");
        Require(BjxTenSoloTask.RunDungeonBoundary(ui,enter,trip) && trip.DeathsAtProgress[3]==2,"同一任务重进既有入口保留已用次数");
        try { BjxTenSoloTask.RunRecoverableEncounter(ui,boss,trip,c=>chests++); throw new Exception("重试上限失效"); }
        catch (InvalidOperationException ex) { Require(ex.Message.Contains("已用尽") && ui.Clicks.Count(t=>t=="回营地休息")==2,"同一进度第三次重伤停止"); }
        ui.DieInFight=false; ui.Stage=ui.StartingStage=4;
        Require(BjxTenSoloTask.RunDungeonBoundary(ui,enter,trip) && trip.DeathsAtProgress[4]==1,"已推进到不同进度重新计数");
        enter.Areas=new[]{"梭梭林营地","无常窟"}; enter.RouteOrigin="梭梭林营地"; enter.StopKey='W';
        var freshTrip=new DungeonTrip();
        var aliveAtCamp=new Ui {Area="梭梭林营地",Stage=3,StartingStage=3,WalkToArea="无常窟"};
        var freshBoss=Spec("orbit"); freshBoss.Cleared=3; freshBoss.Areas=new[]{"无常窟"};
        Require(BjxTenSoloTask.RunDungeonBoundary(aliveAtCamp,enter,freshTrip) && freshTrip.DeathsAtProgress.Count==0 && aliveAtCamp.CampStopKeys==1 &&
            BjxTenSoloTask.RunRecoverableEncounter(aliveAtCamp,freshBoss,freshTrip,null) && aliveAtCamp.Paths==1 && aliveAtCamp.Commanded,
            "新任务从已存活的3/9营地接续，不依赖上一次回营计数");
        var wall=new Ui {Area="梭梭林营地",Stage=3,StartingStage=3,Dead=true,InjuredWithOneHp=true,Walking=true};
        var injuredParty=new Ui {Area="无常窟",Stage=3,StartingStage=3,Dead=true,InjuredWithOneHp=true,Party=true};
        Require(BjxTenSoloTask.RunDungeonBoundary(injuredParty,enter,new DungeonTrip()) &&
            injuredParty.Clicks.IndexOf("任务")>=0 && injuredParty.Clicks.IndexOf("回营地休息")>injuredParty.Clicks.IndexOf("任务"),
            "重伤停在队伍页时，先恢复追踪实读3/9，再免费回营");
        var originalParty=new Ui{Party=true}.Capture().ActiveParty.Skip(1).ToArray();
        var returning=new DungeonTrip{Character="主角",Dungeon=enter.Dungeon,SelectedCompanions=originalParty};
        var recovered=new Ui{Area="梭梭林营地",Stage=3,StartingStage=3,Dead=true,InjuredWithOneHp=true};
        Require(BjxTenSoloTask.RunDungeonBoundary(recovered,enter,returning) && recovered.Clicks.Contains("回营地休息") &&
            returning.SelectedCompanions==originalParty,"同一角色同一趟回营后保留九个目标姓名供下次队伍页核实");
        var once=new DungeonTrip();
        Require(BjxTenSoloTask.RunDungeonBoundary(wall,enter,once) && wall.CampStopKeys==1 && !wall.Walking &&
                BjxTenSoloTask.RunDungeonBoundary(wall,enter,once) && wall.CampStopKeys==1,
            "重伤回营后仅对已复活角色按一次W，原任务重入不会重复停步");
        foreach(string scenario in new[]{"depart","stuck","wrong-zone","wrong-progress","in-place"})
        {
            var check=new DungeonTrip { Character="主角",Dungeon="一之窟",DeathRecoveryArea=enter,DeathRetryLimit=2 };
            var next=Spec("orbit");next.Cleared=3;next.Areas=new[]{"无常窟"};next.InPlace=scenario=="in-place";
            var camp=new Ui {Stage=scenario=="wrong-progress"?2:3,StartingStage=3,Area=scenario=="wrong-zone"?"外图":"梭梭林营地",
                WalkToArea=scenario=="depart"?"无常窟":null};
            bool passed=false;
            try { passed=BjxTenSoloTask.RunRecoverableEncounter(camp,next,check,null); } catch(InvalidOperationException){}
            Require(passed==(scenario=="depart") && camp.Commanded==(scenario=="depart") &&
                camp.Paths==(scenario=="depart" || scenario=="stuck"?1:0),"同一之窟3/9营地仅限寻路起点 "+scenario);
        }
        foreach (string reason in new[]{"其他区","其他人","无回营","未启用","活人"})
        {
            var other=new Ui { Area=reason=="其他区"?"外图":"无常窟",Dead=reason!="活人",InjuredWithOneHp=true,HideCampRest=reason=="无回营",Stage=3 };
            var guard=new DungeonTrip { Character=reason=="其他人"?"别的角色":null };
            enter.DeathRetries=reason=="未启用"?0:2;
            try { BjxTenSoloTask.RunDungeonBoundary(other,enter,guard); } catch(InvalidOperationException){}
            Require(!other.Clicks.Contains("回营地休息"),"回营前拒绝误操作 " + reason);
        }
    }

    private static void CheckPathArrival()
    {
        var path = new DungeonEncounter { Operation="DungeonPath", Areas=new[]{"无常窟"}, Cleared=4,Total=9 };
        var song = Spec("orbit");
        song.Boss="宋泉"; song.Areas=new[]{"真如洞"}; song.Cleared=5; song.TravelSeconds=480;
        foreach (string scenario in new[]{"到场","原地","无上段","错进度","副本外","换人","重新入本"})
        {
            var trip = new DungeonTrip { Character="主角", Dungeon="一之窟" };
            var ui = new Ui { Area="无常窟",Stage=4,StartingStage=4,EndAt=50000 };
            if (scenario!="无上段")
                Require(BjxTenSoloTask.RunRecoverableEncounter(ui,path,trip,null) && ui.Paths==1,"四阶段原生寻路成功 "+scenario);
            if (scenario=="重新入本")
                BjxTenSoloTask.RunDungeonBoundary(ui,new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Areas=path.Areas,Total=9},trip);
            int clicks=ui.Clicks.Count, paths=ui.Paths;
            ui.Stage=ui.StartingStage=scenario=="错进度" ? 4 : 5;
            ui.Area="未识别过渡地点"; ui.ArriveAtMs=36000;
            if (scenario=="到场") ui.AreaAfterTransit="真如洞";
            ui.OutsideDuringTransit=scenario=="副本外";
            if (scenario=="换人") trip.Character="其他角色";
            bool finished=false;
            try { finished=BjxTenSoloTask.RunRecoverableEncounter(ui,song,trip,null); }
            catch (InvalidOperationException) {}
            if (scenario=="到场")
                Require(finished && ui.Commanded && ui.Paths==paths+1 && ui.Stage==6 && ui.Keys==1,
                    "前段寻路4/9到5/9后等36秒地名稳定，再核对十人、寻路、旋转、确认6/9");
            else
                Require(!finished && !ui.Commanded && ui.Clicks.Count==clicks && (scenario=="原地" ?
                    ui.Elapsed>=90000 && ui.Elapsed<92000 : ui.Elapsed<8000),
                    "过渡区未获到场证据时无输入，限定等候 "+scenario);
        }
    }

    private static void CheckRouteAfterStop()
    {
        var routeEntry=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Total=9,Areas=new[]{"涅槃窟","宝光岩","故城楼","营地"}};
        foreach(var variant in new[]{"苏什","芭德","自定义首领","错秘境","错进度","原地作战","无实名","重验新阶段"})
        {
            int expected=variant=="芭德"?8:7;
            var trip=new DungeonTrip{Character="主角",Dungeon="一之窟",DeathRecoveryArea=routeEntry,DeathRetryLimit=2};
            var encounter=Spec("stationary");
            encounter.Boss=variant=="芭德" || variant=="自定义首领"?variant:"苏什"; encounter.Total=9;
            encounter.Cleared=expected; encounter.Areas=new[]{"宝光岩","故城楼"}; encounter.InPlace=variant=="原地作战";
            encounter.FollowTarget=variant=="芭德";
            var ui=new StageMapUi{Area="模糊地点",Stage=expected,StartingStage=expected,
                AtlasStage=variant=="重验新阶段"?(int?)null:expected,AtlasDungeon=variant=="错秘境"?"别的秘境":"一之窟",
                NoNamedBoss=variant=="无实名",TargetAfterCommand=variant=="芭德"?"茸茸":null,Distance=variant=="芭德"?22:3,EndAt=18000};
            if (variant=="错进度") ui.Stage=expected-1;
            bool ok=false;
            try {ok=BjxTenSoloTask.RunRecoverableEncounter(ui,encounter,trip,null);}
            catch(InvalidOperationException error){if(variant=="苏什" || variant=="芭德" || variant=="自定义首领" || variant=="重验新阶段")Console.WriteLine(error.Message);}
            bool allowed=variant=="苏什" || variant=="芭德" || variant=="自定义首领" || variant=="重验新阶段";
            Require(ok==allowed && ui.Commanded==allowed && (!allowed || ui.Stage==expected+1) &&
                (!allowed || ui.Paths==1) && (variant!="重验新阶段" || ui.Checks==1),
                "脚本声明的同本进度可原生寻路、仍靠实名目标确认到场 "+variant);
        }
        var fromParty=new MapUi{Party=true,Area="石壁背景",Stage=6,StartingStage=6,Result="同一副本"};
        var mapEntry=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Areas=new[]{"涅槃窟"},Total=9};
        Require(BjxTenSoloTask.RunDungeonBoundary(fromParty,mapEntry,new DungeonTrip()) && fromParty.Checks==1 &&
            fromParty.Clicks.SequenceEqual(new[]{"任务"}),"冷启动在十人队伍页，原生先读任务进度再核定地图，全程只切一次面板");
        foreach (string result in new[]{"同一副本","换人","进度变化","副本外","重伤","其他地点"})
        {
            var map=new MapUi {Area="未识别过渡地点",Stage=6,StartingStage=6,Result=result};
            var enter=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Areas=new[]{"涅槃窟"},Total=9};
            bool ok=false;
            try {ok=BjxTenSoloTask.RunDungeonBoundary(map,enter,new DungeonTrip());}
            catch(InvalidOperationException){}
            Require(ok==(result=="同一副本") && map.Checks==1 && map.MapAt==4000 && map.Clicks.Count==0,"六关短等后只接受地图核验返回的同角色与同进度 "+result);
        }
        foreach(int stage in new[]{5,6,7,8})
        {
            bool early=stage==6 || stage==7;
            var map=new MapUi {Area="未识别过渡地点",Stage=stage,StartingStage=stage,Result="大地图未读清",
                ArriveAtMs=9000,AreaAfterTransit=early?"涅槃窟":null};
            var enter=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Areas=new[]{"涅槃窟"},Total=9};
            bool ok=false;
            try {ok=BjxTenSoloTask.RunDungeonBoundary(map,enter,new DungeonTrip());}
            catch(InvalidOperationException){}
            Require(ok==early && map.Checks==1 && map.MapAt==(early?4000:18000) && map.Elapsed>=(early?9000:18000),
                "本内接续按实见进度选择地图等待，大地图不明时仍可等到原角色小地图 "+stage);
        }
        foreach (bool returns in new[]{true,false})
        {
            var map=new Ui {Area="未识别过渡地点",Stage=6,StartingStage=6,ArriveAtMs=6000,AreaAfterTransit=returns?"涅槃窟":null};
            var enter=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Areas=new[]{"涅槃窟"},Total=9};
            bool ok=false;
            try {ok=BjxTenSoloTask.RunDungeonBoundary(map,enter,new DungeonTrip());}
            catch(InvalidOperationException){}
            Require(ok==returns && map.Clicks.Count==0 && map.Elapsed>=(returns?6000:18000),"副本入口同人同进度的首帧地名不稳时多帧核白名单 "+returns);
        }
        foreach(int arrival in new[]{1,2,3})
        {
            var trip=new DungeonTrip{Character="主角",Dungeon="一之窟",DeathRetryLimit=2,UnverifiedRouteAt=4};
            var path=new DungeonEncounter{Operation="DungeonPath",Areas=new[]{"无常窟"},Total=9,Cleared=4,StopKey='A'};
            var ui=new Ui{Area="无常窟",Stage=4,StartingStage=4,AdvanceOnPath=arrival};
            bool done=false;
            try {done=BjxTenSoloTask.RunRecoverableEncounter(ui,path,trip,null);}
            catch(InvalidOperationException){}
            Require(done==(arrival<=2) && (trip.UnverifiedRouteAt==null)==done && ui.Paths==Math.Min(2,arrival) &&
                ui.Keys==(arrival==1?0:1) && !ui.Clicks.Contains("行走"),"同本原生寻路只凭实际进度验证，最多补发一次 "+arrival);
        }
        var bound=new DungeonTrip{Character="主角",Dungeon="一之窟",DeathRetryLimit=2,UnverifiedRouteAt=6};
        var area=new[]{ "涅槃窟" };
        var exit=new DungeonEncounter{Operation="DungeonExitQuota",Dungeon="一之窟",Areas=area,Total=9};
        var traveler=new Ui{Area=area[0],Stage=6,StartingStage=6};
        try {BjxTenSoloTask.RunDungeonBoundary(traveler,exit,bound);throw new Exception("未验目的地时错误离开副本");}
        catch(InvalidOperationException){}
        Require(bound.UnverifiedRouteAt==6 && !traveler.Clicks.Contains("退出"),"未见关闭提示、后续未到场也无进度时禁止退本");
        var boss=Spec("stationary");boss.Boss="伍靖远";boss.Areas=area;boss.Cleared=6;
        Require(BjxTenSoloTask.RunRecoverableEncounter(traveler,boss,bound,null) && bound.UnverifiedRouteAt==null &&
            traveler.Paths==1 && traveler.Commanded && traveler.Stage==7 && !traveler.Clicks.Contains("行走"),
            "六阶段不重新开启行走，以原生寻路、伍靖远实名、满队与七阶段解除待验证状态");
    }

    private static void CheckSwordTurn()
    {
        var ui = new Ui();
        var position = new DungeonCombatPosition(Spec("rear"),ui,true);
        var orders = new List<string>();
        var turn = new DungeonSwordTurn(ui,(selected, sword) => {
            if (sword && selected.SwordHealth > 0) orders.Add("寒山剑");
            else if (!sword && selected.BossBar != null && selected.BossHealth > 0 && selected.BossDistance <= 4) orders.Add("钟不归");
            else throw new Exception("未核对顶部实名目标就下达指令");
            return true;
        });
        var f = new BjxTenSoloFrame { BossBar = new BjxLoginText { Text="钟不归血条" }, BossHealth=500,
            BossDistance=2, SwordField=new BjxLoginText {Text="寒山剑剑身"}, SelectTarget=new BjxLoginText {Text="选择目标"} };
        var target = new BjxTenSoloFrame { SwordHealth=100, SwordDistance=14, SelectTarget=f.SelectTarget };
        var missing = new BjxTenSoloFrame { SelectTarget=f.SelectTarget };
        for (int wave=0; wave<2; wave++)
        {
            f.BossDistance=2;
            Require(turn.Update(f,position) && ui.Clicks.Last()=="寒山剑剑身","在实名红条下选择剑身");
            turn.Update(missing,position);
            Require(ui.Clicks.Last()=="选择目标" && orders.Count==wave*2,"场景点击落空，轮选时不向未知目标出击");
            target.SwordHealth=100;
            turn.Update(target,position);
            turn.Update(target,position);
            Require(orders.Count==wave*2+1 && orders.Last()=="寒山剑","独立顶部目标确认后只对同一波剑下令一次");
            if (wave==0) { target.SwordHealth=0; turn.Update(target,position); }
            else { turn.Update(missing,position); turn.Update(missing,position); }
            f.BossDistance=14;
            turn.Update(f,position);
            Require(ui.Clicks.Last()=="钟不归血条","剑零血或离开选中后，实名重选并跟随远处钟不归");
            var menu = new BjxTenSoloFrame { BossMenuVisible=true, BossFollow=new BjxLoginText {Text="跟随钟不归"} };
            turn.Update(menu,position);
            Require(ui.Clicks.Last()=="跟随钟不归","只点击钟不归的跟随菜单");
            f.BossDistance=3;
            Require(!turn.Update(f,position) && orders.Last()=="钟不归","跟近钟不归后恢复开战和背后识别");
            Require(!turn.Update(f,position),"同波残留剑名牌不会马上重新转火");
            ui.Delay(6500);
        }
        var words = new BjxLoginFrame();
        words.Texts.Add(new BjxLoginText {Text="寒山剑14尺",X=711,Y=16,Width=133,Height=23});
        words.Texts.Add(new BjxLoginText {Text="96.1万/100万",X=790,Y=42,Width=190,Height=24});
        using (var bitmap = new System.Drawing.Bitmap(1920,1080))
        {
            var result=BjxTenSoloVision.Analyze(bitmap,words,"钟不归",6,true);
            Require(result.BossBar==null && result.BossHealth==null && result.SwordDistance==14 && result.SwordHealth==961000,
                "剑的实名距离和气血独立于钟不归击杀证据");
        }
    }

    private static void CheckConditionalExit()
    {
        var entry=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Total=9,DeathRetries=2,Areas=new[]{"梭梭林营地","七宝台"}};
        foreach (string mode in new[]{"已开七","已开错图","新开错图","回程换人","正常终点","终点未领","缺芭德回执","八不能退","错本不退"})
        {
            var trip=new DungeonTrip{Character="主角",Dungeon=mode=="错本不退" ? "九老洞" : "一之窟",DeathRecoveryArea=entry};
            var ui=new TripUi{Role="主角",Area="读不到",Page=mode.StartsWith("已开") || mode=="回程换人" ? "地图":"在本",TrackingOnly=true,
                Cleared=mode=="八不能退" ? 8 : mode=="正常终点" || mode=="终点未领" || mode=="错本不退" || mode=="缺芭德回执" ? 9 : 7,
                AtlasName=mode.Contains("错图") ? "九老洞" : "一之窟",AtlasTrip=trip,IgnoreClose=1};
            if (mode=="回程换人") ui.Role="另一个人";
            var exitSpec=new DungeonEncounter{Operation="DungeonExitQuota",Dungeon="一之窟",Total=9,Areas=entry.Areas,OnlyAfterRecovery=true};
            bool terminal=ui.Cleared>=8;
            if (mode=="正常终点") { trip.FinalChestBoss="芭德"; trip.PendingFinalExitRunId="具名芭德宝箱已核实"; }
            if (mode=="缺芭德回执") { trip.FinalChestBoss="芭德"; trip.RecoveredChestThisEntry=true; exitSpec.OnlyAfterRecovery=false; }
            bool accepted;
            try { accepted=BjxTenSoloTask.RunDungeonBoundary(ui,terminal?exitSpec:entry,trip,false,null,
                (raid,boss)=>mode=="正常终点" && raid=="一之窟" && boss=="芭德"); }
            catch (InvalidOperationException) { accepted=false; }
            if(mode=="已开七") Require(accepted && trip.MapProofProgress==7 && ui.Checks==0 && ui.Clicks.Count(c=>c=="关闭地图")==2,
                "已打开一之窟，真实关闭按钮未生效可复点，返回同一活人7/9才续跑");
            if(mode=="已开错图") Require(!accepted && ui.Page=="地图" && ui.Clicks.Count==0,"新任务遇预先打开的异地地图保留现场");
            if(mode=="新开错图") Require(!accepted && ui.Page=="在本" && ui.Checks==1 && trip.MapProofRole==null,"本任务开图时地图不符仍恢复游戏界面");
            if(mode=="回程换人") Require(!accepted && trip.MapProofRole==null,"地图关闭后角色换人停止");
            if(mode=="正常终点") Require(accepted && ui.Checks==1 && trip.Outside && ui.Page=="户外" && ui.Clicks.Contains("背包"),"相同完整入口在9/9无下一点按钮时重新核图、承接具名终点回执并退本核额");
            if(mode=="终点未领") Require(accepted && !trip.Outside && !ui.Clicks.Contains("退出"),"终点核图不会替代有条件退本的领取凭据");
            if(mode=="缺芭德回执") Require(!accepted && !ui.Clicks.Contains("退出"),"完整包终点必须核对指定首领的真实领取回执");
            if(mode=="八不能退" || mode=="错本不退") Require(!accepted && ui.Checks==0 && !ui.Clicks.Contains("退出"),"其他本或非终点不能靠全图资格退本："+mode);
        }
        var fields = new Dictionary<string,object> { {"dungeon","洛阳之战"}, {"areas",new object[]{"承圣门"}}, {"total",5} };
        var enter = DungeonEncounter.Parse(fields,"DungeonEnter");
        fields["only_after_recovery"] = true;
        var exit = DungeonEncounter.Parse(fields,"DungeonExitQuota");
        foreach (string caseName in new[]{"空箱","此前已领取","本次新补领"})
        {
            var ui = new TripUi { Page="在本", Area="承圣门", Cleared=2 };
            var trip = new DungeonTrip { RecoveredChestThisEntry=caseName=="此前已领取" };
            BjxTenSoloTask.RunDungeonBoundary(ui,enter,trip,false,(role,progress,discover) => {
                Require(!trip.RecoveredChestThisEntry && progress==2 && discover,"重新接续先清除旧凭据，核对洛阳2/5");
                if (caseName=="本次新补领") trip.RecoveredChestThisEntry = true;
            });
            Require(BjxTenSoloTask.RunDungeonBoundary(ui,exit,trip),"条件退本分支正常完成");
            if (caseName=="本次新补领")
                Require(trip.Outside && ui.Page=="户外" && ui.Clicks.Contains("退出") && ui.Clicks.Contains("背包") &&
                    ui.Messages.Any(s=>s.Contains("本周还可获得")), "本次新补领并核实后退本，再读取侠行点");
            else
                Require(!trip.Outside && ui.Page=="在本" && !ui.Clicks.Contains("退出") && !ui.Clicks.Contains("背包") &&
                    ui.Messages.Any(s=>s.Contains("留在副本内")), caseName+"的2/5接续保留现场");
        }
        foreach (bool changed in new[]{false,true})
        {
            var ui = new TripUi { Page="在本", Area="承圣门", Cleared=5, CombatExitRejections=1, ChangeProgressAfterRejectedExit=changed };
            var trip = new DungeonTrip();
            BjxTenSoloTask.RunDungeonBoundary(ui,enter,trip,false,(role,progress,discover) => trip.PendingFinalExitRunId="已核实中止的最终首领回执");
            bool exited;
            try { exited = BjxTenSoloTask.RunDungeonBoundary(ui,exit,trip) && trip.Outside; }
            catch (InvalidOperationException) { exited=false; }
            Require(exited == !changed && ui.Clicks.Count(x=>x=="退出") == (changed ? 1 : 2),
                changed ? "秘境进度改变不能重复退出" : "已核实的终点回执在战斗拒绝退本后重试并核对周额");
        }
        try { DungeonEncounter.Parse(fields,"DungeonEnter"); throw new Exception("入本接受了退本专用选项"); }
        catch (ArgumentException) { Require(true,"only_after_recovery只能用于退本"); }
        fields["only_after_recovery"] = "true";
        try { DungeonEncounter.Parse(fields,"DungeonExitQuota"); throw new Exception("条件退本接受字符串选项"); }
        catch (ArgumentException) { Require(true,"条件退本必须使用布尔值"); }
    }

    private static void CheckNearbyPath()
    {
        foreach (string mode in new[]{"近处骑乘","近处步行","单次选中","普通营地","异名","太远","未知坐骑状态","下马未生效","不足十人"})
        {
            var spec=new DungeonEncounter{Operation="DungeonPath",Cleared=0,Total=9,Areas=new[]{"梭梭林营地","行苦窟"}};
            spec.SetNearBranch(new Dictionary<string,object>{{"near_boss_node","包_老一"},{"near_boss_name","骆耀阳"},
                {"near_boss_areas",new object[]{"行苦窟"}},{"near_default_next",new object[]{"包_升降梯"}}});
            var ui=new Ui{NearProbe=true,Travelling=true,Area=mode=="普通营地"?"梭梭林营地":"行苦窟",Distance=mode=="太远"?26:4,
                ShortParty=mode=="不足十人",HideRideState=mode=="未知坐骑状态",IsMounted=mode!="近处步行",
                BlockDismount=mode=="下马未生效",NearLabel=mode=="异名"?"别的目标":"骆耀阳",
                NoNamedBoss=mode=="单次选中",RevealNear=mode=="单次选中"};
            bool completed=!Refused(ui,spec);
            bool shortcut=mode=="近处骑乘" || mode=="近处步行" || mode=="单次选中";
            bool stopped=mode=="不足十人" || mode=="下马未生效";
            Require(completed!=stopped && spec.NearBossReached==shortcut && ui.Paths==(shortcut || stopped?0:1) &&
                ui.MountKeys==(shortcut && mode!="近处步行" || mode=="下马未生效"?1:0) &&
                ui.Clicks.Count(c=>c=="选择目标")==(mode=="单次选中" || mode=="异名"?1:0),
                "满员、同阶段与目标区的近首领分派："+mode);
        }
    }

    private sealed class SongquanOrbitUi : Ui
    {
        internal string Scene;
        public override BjxTenSoloFrame Capture()
        {
            var f=base.Capture();
            if (f.BossBar==null) return f;
            f.BossBar.Text="宋泉血条";
            f.BossMaximum=20126800;
            f.BossHealth=Commanded ? 9471500-Elapsed*50 : f.BossMaximum;
            if (!Commanded || Party || Elapsed<3000) return f;
            f.BossDistance=Keys==0 ? 4 : 5;
            f.BossTargetName="茸茸";
            if (Keys==0)
            {
                f.BossLocked=false;
                f.LockBoss=null;
                return f;
            }
            f.BossHealth=Scene=="不掉血" ? 8208600 : 8208600-Elapsed*10;
            f.BossLocked=true;
            if (Scene=="要复锁" || Scene=="复锁无回执")
            {
                f.BossLocked=Scene=="要复锁" && Clicks.Count(s=>s=="锁定首领")==2;
                f.LockBoss=f.BossLocked ? null : new BjxLoginText {Text="锁定首领"};
            }
            if (Scene=="无停步回执") f.WalkingStopped=null;
            if (Scene=="换角色") f.Character="他人";
            if (Scene=="异首领") f.DifferentBossSelected=true;
            if (Scene=="换上限" || Scene=="接续后换上限" && Elapsed>=14500) f.BossMaximum=101;
            if (Scene=="进度不符") f.BossesDefeated=7;
            if (Scene=="非原队目标") f.BossTargetName="旁人";
            if (Scene=="超距") f.BossDistance=26;
            if (Scene=="助手关") { f.AssistantActive=false; f.AssistantOff=true; }
            if (Scene=="停步时击败") { Stage=6; f.BossesDefeated=6; f.BossBar=null; }
            return f;
        }
    }

    private static void CheckSongquanOrbitStop()
    {
        var words=new BjxLoginFrame {Window=7};
        Action<string,int,int,int,int> add=(text,x,y,w,h)=>
            words.Texts.Add(new BjxLoginText{Text=text,X=x,Y=y,Width=w,Height=h,Window=7});
        add("宋泉5尺",710,11,94,36); add("820.86万/2012.68万",776,45,224,23);
        add("茸茸",928,11,48,28); add("助手[]",1748,595,60,17); add("[Tab]",1845,595,35,15);
        if (HasFieldCrops)
        using (var pixels=new System.Drawing.Bitmap(1920,1080))
        using (var crop=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"songquan-orbit-stopped.png")))
        using (var g=System.Drawing.Graphics.FromImage(pixels))
        {
            g.DrawImageUnscaled(crop,1724,523);
            var f=BjxTenSoloVision.Analyze(pixels,words,"宋泉",9,true,"一之窟");
            Require(f.BossBar!=null && f.BossDistance==5 && f.BossHealth==8208600 && f.BossMaximum==20126800 &&
                f.BossLocked && f.LockBoss==null && f.AssistantActive && f.BossTargetName=="茸茸",
                "五包15:12:27停步实拍，5尺宋泉820.86/2012.68万、金锁、金助手和茸茸");
        }
        foreach (string scene in new[]{"金锁","要复锁","停步时击败","无停步回执","换角色","异首领","换上限",
            "进度不符","非原队目标","超距","助手关","不掉血","复锁无回执","接续后换上限"})
        {
            bool ok=scene=="金锁" || scene=="要复锁" || scene=="停步时击败";
            var ui=new SongquanOrbitUi {Scene=scene,Stage=5,StartingStage=5,EndAt=ok?21000:100000,BriefWalkingToast=true};
            var spec=Spec("orbit","on_engage"); spec.Boss="宋泉"; spec.Cleared=5;
            int victories=0;
            bool success;
            try { success=BjxTenSoloTask.RunEncounter(ui,spec,onVictory:role=>victories++); }
            catch (InvalidOperationException) { success=false; }
            Require(success==ok && victories==(ok?1:0) && ui.Keys==1 && !ui.Walking &&
                ui.Clicks.Count(s=>s=="开战")==1 && ui.Clicks.Count(s=>s=="行走")==1 &&
                ui.Clicks.Count(s=>s=="锁定首领")==((scene=="要复锁" || scene=="复锁无回执") ? 2 : 1),
                "宋泉战中安全停步，重新核实战斗且单次开战 "+scene);
        }
    }

    private static void CheckOrbitOpening()
    {
        foreach (string variant in new[] { "完整", "行走", "缺槽", "重名", "重框", "异窗" })
        {
            var frame = new BjxLoginFrame { Window = 7 };
            string[] slots = { "开战", "跟随", "召请" };
            for (int i = 0; i < slots.Length; i++)
            {
                if (i == 1 && variant == "缺槽") continue;
                var word = new BjxLoginText { Text = slots[i], Window = 7, X = 20, Y = 933 + i * 58, Width = 39, Height = 23 };
                if (i == 1 && variant == "行走") word.Text = "行走";
                if (i == 1 && variant == "重名") word.Text = "开战";
                if (i == 1 && variant == "异窗") word.Window = 8;
                frame.Texts.Add(word);
                if (i == 1 && variant == "重框") frame.Texts.Add(word);
            }
            Require(BjxTenSoloVision.ThreeShortcutsExcludeWalk(frame) == (variant == "完整"),
                "每个快捷位须各有一个本窗口的不同文字：" + variant);
        }
        var missing = new Ui { ThreeNonWalkShortcuts = true };
        Require(Refused(missing, Spec("orbit", "on_engage")) && !missing.Commanded && missing.Paths == 0,
            "已实读三个快捷位且缺行走时，须在寻路和开战前报错");
        Require(BjxTenSoloTask.RunEncounter(new Ui { ThreeNonWalkShortcuts = true }, Spec("stationary")),
            "无需旋转的首领沿用当前快捷栏");
        var quick=new Ui{DamageOnlyWhileWalking=true,BriefWalkingToast=true,EndAt=5500};
        int chests=0;
        Require(BjxTenSoloTask.RunEncounter(quick,Spec("orbit","on_engage"),null,c=>chests++) && chests==1 && quick.Keys==1 &&
            quick.Clicks.IndexOf("锁定首领")<quick.Clicks.IndexOf("行走") && quick.Clicks.IndexOf("行走")+1==quick.Clicks.IndexOf("开战") &&
            quick.WalkReceiptsBeforeCommand>0 && quick.CommandButtonX==43 && quick.Clicks.Skip(quick.Clicks.IndexOf("开战")+1).First()=="任务",
            "韦柔丝先闭锁、开启行走并得到回执，再点复核后的开战按钮");
        var old=new Ui{HidePartyWalk=true,EndAt=5500};
        foreach (string retryScene in new[]{"回营","本内接续","原地","场边","首战"})
        {
            var retryUi=new Ui{WeiRetry=true,Stage=3,StartingStage=3,EndAt=9500,NoMovementFeedback=retryScene=="原地",BoundaryNearWei=retryScene=="场边"};
            var retrySpec=Spec("orbit","on_engage");
            retrySpec.Boss="韦柔丝"; retrySpec.Cleared=3;
            var retryTrip=new DungeonTrip{Dungeon="一之窟",Character="主角"};
            if (retryScene=="本内接续") retrySpec.ResumeOrbitAtTarget=true;
            else if (retryScene!="首战") retryTrip.DeathsAtProgress[3]=1;
            int expectedPulses=retryScene=="回营" || retryScene=="本内接续"?2:retryScene=="原地"?1:0;
            Require(BjxTenSoloTask.RunEncounter(retryUi,retrySpec,"主角",trip:retryTrip) &&
                retryUi.Moves.Count==expectedPulses && retryUi.WalkReceiptsBeforeCommand>0,
                "韦柔丝同关重伤后按实读距离后撤，原队确认旋转后开战："+retryScene);
        }
        Require(BjxTenSoloTask.RunEncounter(old,Spec("orbit","on_engage")) && old.WalkReceiptsBeforeCommand>0 &&
            old.Clicks.IndexOf("行走")<old.Clicks.IndexOf("开战") && old.CommandButtonX==43,
            "队伍页缺行走时在任务页先开旋转，返回队伍页核原队再开战");
        var blind=new Ui{HideWalkState=true,EndAt=60000};
        Require(Refused(blind,Spec("orbit","on_engage")) && !blind.Commanded && blind.Clicks.Count(c=>c=="行走")==1 && blind.Keys==1 && !blind.Walking,
            "先开行走但没有回执时只停步，不开战或重复点击行走");
        var absent=new Ui{MissingWalk=true};
        Require(Refused(absent,Spec("orbit","on_engage")) && !absent.Commanded && absent.Keys==0,
            "任务页也读不到行走按钮时不指挥开战");
        foreach (bool stopped in new[]{false,true})
        {
            var panel=new Ui{EngageInDrawer=true,StopInDrawer=stopped,BriefWalkingToast=true,EndAt=14000};
            Require(Refused(panel,Spec("orbit","on_engage"))==stopped && panel.Commanded!=stopped &&
                !panel.Walking && !panel.DrawerOpen && panel.WalkReceiptsBeforeCommand>0,
                stopped?"开战抽屉内看到停步则取消开战":"先取得旋转回执，再从快捷抽屉核实名单点开战");
        }
        foreach(string change in new[]{"缺员","换首领","上限改变","助手关闭"})
        {
            var changed=new Ui{ChangeWhileWalkingBeforeCommand=change,EndAt=18000};
            Require(Refused(changed,Spec("orbit","on_engage")) && !changed.Commanded && !changed.Walking && changed.Keys==1,
                "行走后开战前重新核对原角色、队伍和首领："+change);
        }
        var noHit=new Ui{NoDamage=true,EndAt=3000};
        Require(Refused(noHit,Spec("orbit","on_engage")) && noHit.Commanded && noHit.Keys==1,"提早旋转仍须同名首领掉血才证实击杀");
        foreach (var policy in new string[]{null,"after_damage"})
        {
            var standard=new Ui{BriefWalkingToast=true,EndAt=12500};
            Require(BjxTenSoloTask.RunEncounter(standard,Spec("orbit",policy)) &&
                standard.Clicks.Skip(standard.Clicks.IndexOf("开战")+1).First()=="任务" &&
                standard.Clicks.IndexOf("行走")>standard.Clicks.IndexOf("开战")+1 && standard.Keys==1,
                "普通旋转先取得实名首击再按行走："+(policy ?? "缺省"));
        }
        var fullHealth=new Ui{DamageOnlyWhileWalking=true,EndAt=60000};
        Require(Refused(fullHealth,Spec("orbit")) && fullHealth.Commanded && !fullHealth.Clicks.Contains("行走"),
            "宋泉形式的普通旋转即使双按钮齐全也不能在首领仍满血时开走");
        var resumeUi=new Ui{Travelling=true,Walking=true,Stage=5,StartingStage=5,EndAt=12000,BriefWalkingToast=true};
        var resumeSpec=Spec("orbit"); resumeSpec.Cleared=5;
        var resumeTrip=new DungeonTrip{Character="主角",ResumedProgress=5};
        Require(BjxTenSoloTask.RunRecoverableEncounter(resumeUi,resumeSpec,resumeTrip,null) && resumeUi.PreCommandStops==1 &&
            resumeUi.Keys==2 && !resumeUi.Walking && resumeTrip.ResumedProgress==null &&
            resumeUi.Clicks.IndexOf("行走")>resumeUi.Clicks.IndexOf("开战")+1,
            "从5/9本人活着且已有实名近目标续打时，先停残留行走，再按常规首击后旋转，末尾仍停步");
        foreach (var bad in new[]{"bad","stationary"})
        {
            bool refused=false;
            try { Spec(bad=="bad"?"orbit":"stationary",bad=="bad"?"early":"on_engage"); } catch (ArgumentException) { refused=true; }
            Require(refused,"拒绝无效旋转时机："+bad);
        }
        var toast=new BjxLoginFrame{Window=17};
        var faded=new BjxLoginText{Text="开启自动前进",X=877,Y=302,Width=180,Height=20,Window=17};
        toast.Texts.Add(faded);
        Require(BjxTenSoloVision.WalkingToast(toast,"已开启自动前进")==faded &&
            BjxTenSoloVision.WalkingToast(toast,"已关闭自动前进")==null,"原生中央实拍省略已字仍可证明开启，不会误认关闭");
        faded.X=861; faded.Y=322; faded.Width=199; faded.Height=28; faded.Text="已开启自动前进";
        Require(BjxTenSoloVision.WalkingToast(toast,"已开启自动前进")==faded,"战斗提示叠放时完整的开启文字可以位于中央第二行");
        faded.Text="已关闭自动前进";
        Require(BjxTenSoloVision.WalkingToast(toast,"已关闭自动前进")==faded &&
            BjxTenSoloVision.WalkingToast(toast,"已开启自动前进")==null,"第二行真实关闭提示不会被用来确认开启");
        faded.Text="开启自动前进";
        faded.Y=264;
        Require(BjxTenSoloVision.WalkingToast(toast,"已开启自动前进")==faded,"进入战斗同时出现时向上移动的开启提示仍属于中央区域");
        faded.Y=1020;
        Require(BjxTenSoloVision.WalkingToast(toast,"已开启自动前进")==null,"聊天内重复开启字样不作为行走状态");
        var portrait=new BjxLoginFrame{Window=17};
        portrait.Texts.Add(new BjxLoginText{Text="云雪河",X=208,Y=21,Width=76,Height=28,Window=17});
        portrait.Texts.Add(new BjxLoginText{Text="36111757106",X=174,Y=47,Width=144,Height=28,Window=17});
        var reread=new BjxLoginText{Text="36111/57106",X=178,Y=51,Width=138,Height=22,Window=17};
        BjxTenSoloVision.RecheckWalkingHealth(portrait,"祖银",()=>{throw new Exception("异角不得补读本人气血");});
        var foreign=new BjxLoginText{Text=reread.Text,X=reread.X,Y=reread.Y,Width=reread.Width,Height=reread.Height,Window=18};
        BjxTenSoloVision.RecheckWalkingHealth(portrait,"云雪河",()=>new[]{foreign});
        BjxTenSoloVision.RecheckWalkingHealth(portrait,"云雪河",()=>new[]{reread,reread});
        Require(portrait.Texts.Count==2,"行走提示同帧的异窗或歧义气血读数须丢弃");
        BjxTenSoloVision.RecheckWalkingHealth(portrait,"云雪河",()=>new[]{reread});
        BjxTenSoloVision.RecheckWalkingHealth(portrait,"云雪河",()=>{throw new Exception("完整气血不重复读取");});
        Require(portrait.Texts.Count==3 && portrait.Texts.Contains(reread),"行走提示同帧丢失气血斜杠时从本人头像复读完整分数");
        var campHud=new BjxLoginFrame{Window=17};
        campHud.Texts.Add(new BjxLoginText{Text="退出",X=1620,Y=50,Width=77,Height=58,Window=17});
        var exitWord=new BjxLoginText{Text="退出",X=1623,Y=58,Width=68,Height=37,Window=17};
        Require(BjxTenSoloVision.DungeonExitLabel(campHud)==null,"宽框越出秘境出口时尚未核实");
        BjxTenSoloVision.RecheckDungeonExit(campHud,()=>new[]{exitWord},()=>{throw new Exception("有效出口不需再放大");});
        Require(BjxTenSoloVision.DungeonExitLabel(campHud)==exitWord,"营地骑乘实拍窄框替换越界的整块出口");
        BjxTenSoloVision.RecheckDungeonExit(campHud,()=>{throw new Exception("已有精确出口不重复识别");},()=>{});
        var foreignExit=new BjxLoginText{Text="退出",X=1623,Y=58,Width=68,Height=37,Window=18};
        campHud.Texts.Clear();
        BjxTenSoloVision.RecheckDungeonExit(campHud,()=>new[]{foreignExit},()=>{});
        Require(BjxTenSoloVision.DungeonExitLabel(campHud)==null,"异窗的退出不能接续寻路");
        BjxTenSoloVision.RecheckDungeonExit(campHud,()=>new[]{exitWord,exitWord},()=>{});
        Require(BjxTenSoloVision.DungeonExitLabel(campHud)==null,"同帧出现两个退出目标时保留歧义");
        var injured=new BjxLoginFrame{Window=17};
        Action<string,int,int,int> injuryText=(s,x,y,w)=>injured.Texts.Add(new BjxLoginText{Text=s,X=x,Y=y,Width=w,Height=20,Window=17});
        injuryText("云雪河",210,21,76); injuryText("1/57026",208,47,86);
        injuryText("退出",1634,65,48);injuryText("你可以原地疗伤或回营地休息",1534,831,378);injuryText("原地疗伤",1560,1018,122);
        Require(BjxTenSoloVision.AtInjuredDungeonPortrait(injured,"云雪河") && !BjxTenSoloVision.AtInjuredDungeonPortrait(injured,"祖银"),"只接续本内重伤界面的本人");
        injured.Texts[1].Text="1200/57026";
        Require(!BjxTenSoloVision.AtInjuredDungeonPortrait(injured,"云雪河"),"正常气血不进入重伤接续");
        using(var banner=new System.Drawing.Bitmap(1920,1080))
        using(var brush=System.Drawing.Graphics.FromImage(banner))
        {
            brush.Clear(System.Drawing.Color.DarkRed);
            Require(!BjxTenSoloVision.HasInjuryBanner(banner.GetPixel),"全屏泛红或红色技能不单独命中重伤图案");
            brush.FillRectangle(System.Drawing.Brushes.Salmon,1540,691,64,100);
            Require(BjxTenSoloVision.HasInjuryBanner(banner.GetPixel),"右下暗红底、浅红伤字、右上深红笔画共同触发局部确认");
        }
    }

    private static void CheckBossTitleBorder()
    {
        foreach (string sample in new[]{"真图","距离不同","名字不同","异框","尺误成R","双框","没有血量"})
        {
            var frame=new BjxLoginFrame{Window=1};
            var original=new BjxLoginText{Window=1,Text=sample=="名字不同"?"小怪2尺":"宋泉2尺",X=722,Y=17,Width=78,Height=22};
            frame.Texts.Add(original);
            if (sample!="没有血量")
                frame.Texts.Add(new BjxLoginText{Window=1,Text="2012.68万/2012.68万",X=800,Y=47,Width=185,Height=17});
            BjxTenSoloVision.RecheckBossTitle(frame,"宋泉",()=>{
                frame.Texts.Remove(original);
                var enlarged=new BjxLoginText{Window=1,Text=sample=="距离不同"?"宋泉3尺]":sample=="尺误成R"?"宋泉2R]":"宋泉2尺]",
                    X=sample=="异框"?850:711,Y=15,Width=91,Height=28};
                frame.Texts.Add(enlarged);
                if (sample=="双框") frame.Texts.Add(enlarged);
            });
            using (var pixels=new System.Drawing.Bitmap(1920,1080))
            {
                var result=BjxTenSoloVision.Analyze(pixels,frame,"宋泉",9,true);
                Require((result.BossBar!=null)==(sample=="真图") &&
                    (result.BossBar==null || result.BossDistance==2 && result.BossHealth==20126800),
                    "同帧全屏与放大首领框的边缘符号复核："+sample);
            }
        }
        foreach (var sample in new[]{"开启吐司帧","深入姓名框","距离中心未过右边","其它姓名","距离单位缺失","两份距离","异行"})
        {
            var frame=new BjxLoginFrame{Window=1};
            frame.Texts.Add(new BjxLoginText{Window=1,Text=sample=="其它姓名"?"小怪":"宋泉",X=712,Y=18,Width=49,Height=24});
            var distance=new BjxLoginText{Window=1,Text=sample=="距离单位缺失"?"1R":"1尺",
                X=sample=="深入姓名框"?735:750,Y=sample=="异行"?32:17,Width=sample=="距离中心未过右边"?18:50,Height=23};
            frame.Texts.Add(distance);
            if (sample=="两份距离") frame.Texts.Add(distance);
            frame.Texts.Add(new BjxLoginText{Window=1,Text="1949.54万/2012.68万",X=802,Y=49,Width=182,Height=18});
            using (var pixels=new System.Drawing.Bitmap(1920,1080))
            {
                var result=BjxTenSoloVision.Analyze(pixels,frame,"宋泉",9,true);
                Require((result.BossBar!=null)==(sample=="开启吐司帧") && (result.BossBar==null ||
                    result.BossDistance==1 && result.BossHealth==19495400),"实名与距离两框相邻边缘轻微交叠："+sample);
            }
        }
    }

    private static void CheckAdjacentOrbitReceipt()
    {
        foreach (var policy in new[]{"after_damage","on_engage"})
        foreach (var scenario in new[]{"同人进度近距金锁","换目标","异角色","异地","变进度","未闭锁","下一帧仍缺名","下一帧角色不明","超时"})
        {
            var ui=new Ui{BriefWalkingToast=true,OrbitToastScene=scenario,EndAt=22000};
            bool allowed=scenario=="同人进度近距金锁";
            Require(Refused(ui,Spec("orbit",policy))!=allowed && ui.Clicks.Count(x=>x=="行走")==1 && !ui.Walking &&
                (policy!="on_engage" || ui.Commanded==allowed),
                policy+" 开启回执帧遮挡首领后的紧邻一帧复核："+scenario);
        }
    }

    private static void CheckFineDistance()
    {
        var f = new BjxTenSoloFrame { BossBar=new BjxLoginText(), BossHealth=900, BossDistance=14, AssistantOff=true };
        var ui = new Ui { Commanded=true,AssistantOff=true,NoMovementFeedback=true };
        var position = new DungeonCombatPosition(Spec("ranged_15"),ui,false);
        position.Adjust(f);
        Require(ui.Moves.Count==0,"14尺首次读数先等复核");
        position.Adjust(f);
        f.BossDistance=16;
        for (int i=0;i<6;i++) position.Adjust(f);
        Require(ui.Moves.SequenceEqual(new[]{'A'}),"14微调跨到16时停在容差区，避免反复横移");
        f.BossDistance=13;
        position.Adjust(f);
        f.BossDistance=14;
        for (int i=0;i<6;i++) position.Adjust(f);
        Require(ui.Moves.Count==4 && ui.Moves.All(key=>key=='A'),"被击退出区后可重新收敛，两次微调不变就停");
    }

    private static void CheckOutsideTwenty()
    {
        var frame = new BjxTenSoloFrame { BossBar = new BjxLoginText(), BossHealth = 900, AssistantOff = true };
        var ui = new Ui { Commanded = true, AssistantOff = true, NoMovementFeedback = true };
        var position = new DungeonCombatPosition(Spec("ranged_22"), ui, false);
        foreach (int distance in new[] { 2, 12, 19, 22, 24, 8, 20, 23, 25, 23 })
        {
            frame.BossDistance = distance;
            position.Adjust(frame);
        }
        Require(new string(ui.Moves.ToArray()) == "SSSSSW",
            "柳公子22至24尺停步，被拉近后重新后撤，超过24尺只向内调整");
        var words = new BjxLoginFrame();
        words.Texts.Add(new BjxLoginText { Text="即将离开战斗区域", X=720,Y=150,Width=300 });
        frame.ArenaBoundaryWarning = DungeonCombatPosition.AtArenaBoundary(words);
        frame.BossDistance = 19;
        bool stopped = false;
        try { position.Adjust(frame); }
        catch (InvalidOperationException) { stopped = true; }
        Require(stopped && ui.Moves.Count == 6, "出现战场边界提示时不再发位移");
    }

    private static void ReplaySword(string directory)
    {
        foreach (string prefix in new[] {"024603","024611","024620","024630","024637","024748","024757","024805"})
        using (var bitmap = new System.Drawing.Bitmap(System.IO.Directory.GetFiles(directory,prefix+"-*.png").Single()))
        {
            var p = DungeonSwordNameplate.Locate(bitmap);
            int x = prefix=="024757" ? 1182 : prefix=="024611" || prefix=="024620" || prefix=="024630" ? 505 : -1;
            Require(x<0 ? !p.HasValue : p.HasValue && Math.Abs(p.Value.X-x)<=6,
                "九老洞实拍剑身、遮挡和召唤前后的空场 "+prefix);
        }
    }

    private sealed class SushiLossUi : Ui
    {
        internal string Scene;
        internal int Commands, RetryAt;
        internal bool MountSucceeds;
        internal bool? CombatWhenTargetLost;
        private int engagedAt, arrivedAt;
        internal SushiLossUi()
        {
            Stage=StartingStage=7; Area="七宝台"; Distance=2; EndAt=3600000;
        }
        public override void Click(BjxLoginText target)
        {
            base.Click(target);
            if (target.Text=="开战") { Commands++; engagedAt=Elapsed; }
            if (target.Text=="寻路" && Paths>1) { arrivedAt=Elapsed; if (Paths==2) RetryAt=Elapsed; Commanded=false; }
        }
        public override BjxTenSoloFrame Capture()
        {
            var f=base.Capture();
            f.MountCast=MountSucceeds && MountKeys>0;
            if (f.BossBar!=null) f.BossBar.Text="苏什血条";
            int elapsed=Elapsed-engagedAt;
            if (CombatWhenTargetLost.HasValue && Commanded)
                f.PortraitInCombat=Commands>1 || elapsed<3000 || CombatWhenTargetLost.Value;
            if (Paths>1 && Scene=="错误首领") { if (f.BossBar!=null) f.BossBar.Text="其他血条"; return f; }
            if (Paths>1 && Scene=="气血上限改变") { f.BossMaximum=101; return f; }
            if (Scene=="队伍变更" && Paths==1 && elapsed>=3000 && Party) f.ActiveParty[2]="新侠客";
            if (Paths>1 && Scene=="回去仍受伤")
            {
                f.BossHealth=Math.Max(1,70-(Elapsed-arrivedAt)/100);
                if (Elapsed-arrivedAt>=3000) Stage=8;
            }
            else if (Commanded)
            {
                f.BossHealth=Math.Max(1,100-elapsed/100);
                if (Scene=="没有实名掉血" || Scene=="复位后无新掉血" && Commands>1) f.BossHealth=100;
                if (Scene!="没有黄沙震荡" && (Commands==1 || Scene=="反复失去目标") && elapsed>=1800 && elapsed<2400)
                    f.SushiCast=new DungeonSushiCast{Name=DungeonSushiCast.Knockback,Progress=.7};
                if ((Commands==1 || Scene=="反复失去目标") && elapsed>=3000)
                {
                    f.BossBar=null; f.BossHealth=f.BossMaximum=f.BossDistance=null;
                    if (Scene=="短时失去后正常过关" && elapsed>=6000) Stage=8;
                    if (Scene=="本人重伤") { f.PlayerHealth=1; f.InjuryMenuVisible=true; }
                    if (Scene=="换了角色") f.Character="其他角色";
                    if (Scene=="菜单遮挡") f.BossMenuVisible=true;
                    if (Scene=="没有寻路") f.PathToNext=null;
                    if (Scene=="另选目标") f.DifferentBossSelected=true;
                    if (Scene=="进度缺失") f.BossesDefeated=null;
                }
                else if (Commands>1 && elapsed>=3000) Stage=8;
            }
            if (Stage==8 && !Party) f.BossesDefeated=8;
            return f;
        }
    }

    private static void CheckSushiDisengagement()
    {
        var spec=DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"苏什\",\"areas\":[\"七宝台\"],\"mode\":\"stationary\",\"cleared\":7,\"total\":9,\"combat_seconds\":30}"));
        foreach (string scene in new[]{"复位满血","回去仍受伤","短时失去后正常过关","本人重伤","错误首领","气血上限改变","队伍变更","反复失去目标",
            "没有实名掉血","没有黄沙震荡","换了角色","菜单遮挡","没有寻路","另选目标","进度缺失","复位后无新掉血"})
        {
            var ui=new SushiLossUi{Scene=scene};
            bool success=false;
            int victories=0;
            try {success=BjxTenSoloTask.RunEncounter(ui,spec,"主角",c=>victories++);}
            catch (InvalidOperationException) {}
            bool win=scene=="复位满血" || scene=="回去仍受伤" || scene=="短时失去后正常过关";
            int paths=scene=="反复失去目标"?3:new[]{"复位满血","回去仍受伤","错误首领","气血上限改变","复位后无新掉血"}.Contains(scene)?2:1;
            int commands=scene=="复位满血" || scene=="复位后无新掉血"?2:scene=="反复失去目标"?3:1;
            Require(success==win && victories==(win?1:0) && ui.Paths==paths && ui.Commands==commands,
                "苏什脱战重试："+scene+"（寻路"+ui.Paths+"、开战"+ui.Commands+"、掉落入口"+victories+"）");
        }
        var blocked=new SushiLossUi{Scene="复位满血",MountProbeOnly=true,BlockMount=true};
        var cast=new SushiLossUi{Scene="复位满血",MountProbeOnly=true,BlockMount=true,MountSucceeds=true};
        Require(BjxTenSoloTask.RunEncounter(blocked,spec,"主角") && BjxTenSoloTask.RunEncounter(cast,spec,"主角") &&
            blocked.MountKeys==1 && cast.MountKeys==1 && cast.RetryAt+5000<blocked.RetryAt &&
            cast.Commands==2 && blocked.Commands==2,"苏什击退丢失具名目标时只按一次T，确实读条可提早重找；均须复核后重新击败");
        var swordsOff=new SushiLossUi{Scene="复位满血",MountProbeOnly=true,BlockMount=true,CombatWhenTargetLost=false};
        var swordsOn=new SushiLossUi{Scene="复位满血",MountProbeOnly=true,BlockMount=true,CombatWhenTargetLost=true};
        Require(BjxTenSoloTask.RunEncounter(swordsOff,spec,"主角") && swordsOff.MountKeys==0 && swordsOff.Commands==2 &&
            swordsOff.RetryAt+5000<blocked.RetryAt && Refused(swordsOn,spec) && swordsOn.MountKeys==0 && swordsOn.Paths==1,
            "苏什头像从双剑恢复底纹可提前复核原首领；双剑仍在时保持战斗，全程无需上马");
    }

    private static void CheckMeleeSushiBand()
    {
        var earlyUi=new Ui {NoMovementFeedback=true};
        var earlyPolicy=new DungeonSushiEvasion();
        var narrow=new DungeonSushiCast {Name=DungeonSushiCast.Narrow,Progress=.05,Distance=2,Strafe='A',ObservedAt=earlyUi.Now};
        earlyPolicy.Update(earlyUi,narrow);
        Require(earlyUi.Moves.Count==0,"初见点名短于0.4秒，在真实读条内等待地贴");
        earlyUi.Delay(340);narrow.Progress=.15;narrow.ObservedAt=earlyUi.Now;earlyPolicy.Update(earlyUi,narrow);
        earlyUi.Delay(800);narrow.Progress=.46;narrow.ObservedAt=earlyUi.Now;narrow.AtFeet=true;narrow.Strafe='S';
        earlyPolicy.Update(earlyUi,narrow);
        Require(earlyUi.Moves.SequenceEqual(new[]{'A','S'}) && earlyUi.MoveDurations.SequenceEqual(new[]{650,1100}),
            "近身实名读条先短移，地贴实际水平时可立即修正为S穿过红带");
        foreach (int distance in new[]{2,10,22})
        {
            var ui=new Ui {NoMovementFeedback=true};
            var evasion=new DungeonSushiEvasion();
            var cast=new DungeonSushiCast {Name=DungeonSushiCast.Narrow, Progress=.20, AtFeet=true,
                Distance=distance, Strafe='A', ObservedAt=ui.Now};
            evasion.Update(ui,cast);
            ui.Delay(700); evasion.Update(ui,cast);
            cast.ObservedAt=ui.Now;cast.Progress=.48;evasion.Update(ui,cast);
            Require(ui.MoveDurations.SequenceEqual(new[]{distance==2?1100:distance==22?1250:480,480}),
                "沙葬腿依近身和击退距离给出穿越余量，同一旧帧不续走，新鲜仍覆盖才补一次");
        }
        var words=new BjxLoginFrame {Window=17};
        words.Texts.Add(new BjxLoginText {Text=DungeonSushiCast.Narrow, X=950, Y=76, Width=86, Height=28, Window=17});
        foreach (int direction in new[]{1,-1,0})
        using (var map=new System.Drawing.Bitmap(1920,1080))
        using (var draw=System.Drawing.Graphics.FromImage(map))
        using (var band=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(160,90,56)))
        {
            draw.Clear(System.Drawing.Color.FromArgb(165,128,85));
            draw.FillRectangle(System.Drawing.Brushes.Black,926,108,144,1);
            draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,76,1);
            var floor=new[]{new System.Drawing.Point(943,655),new System.Drawing.Point(1160,655),
                new System.Drawing.Point(1438,805),new System.Drawing.Point(1138,805)};
            if (direction<0) for (int i=0;i<floor.Length;i++) floor[i].X=1908-floor[i].X;
            if (direction==0) for (int i=0;i<floor.Length;i++) floor[i].X+=140;
            draw.FillPolygon(band,floor);
            // The actor and the ring occlude the near half of the floor pattern.
            draw.FillRectangle(System.Drawing.Brushes.Black,700,570,510,145);
            var cue=DungeonSushiCast.Read(map,words,"橘子懒懒",1);
            Require(cue!=null && cue.AtFeet==(direction!=0) &&
                (direction==0 || cue.Strafe==(direction>0 ? 'A' : 'D')),
                "苏什近身窄红带双缘穿过脚边时走向近侧，平行掠过则站定");
        }
        foreach (int y in new[]{585,650,495})
        using (var map=new System.Drawing.Bitmap(1920,1080))
        using (var draw=System.Drawing.Graphics.FromImage(map))
        using (var band=new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(160,90,56)))
        {
            draw.Clear(System.Drawing.Color.FromArgb(165,128,85));
            draw.FillRectangle(System.Drawing.Brushes.Black,926,108,144,1);
            draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,76,1);
            draw.FillRectangle(band,790,y,710,74);
            draw.FillRectangle(System.Drawing.Brushes.Black,800,540,370,200);
            var cue=DungeonSushiCast.Read(map,words,"橘子懒懒",2);
            Require(cue!=null && cue.AtFeet==(y!=495) && (y==495 || cue.Strafe==(y==585?'S':'W')),
                "水平沙葬腿向最近的上下带边移动，带边与本人分离则站定");
        }
    }

    private static void CheckSushiCasts()
    {
        const string role = "橘子懒懒";
        var words = new BjxLoginFrame { Window = 17 };
        var label = new BjxLoginText { Text=DungeonSushiCast.Narrow, X=950, Y=76, Width=86, Height=28, Window=17 };
        var mark = new BjxLoginText { Text="沈剑心", X=975, Y=3, Width=80, Height=19, Window=17 };
        var leap = new BjxLoginText { Text="扶摇[鼠标]", X=1658, Y=1025, Width=108, Height=26, Window=17 };
        var binding = new BjxLoginText { Text="跳跃[空格]", X=1450, Y=973, Width=110, Height=24, Window=17 };
        words.Texts.AddRange(new[] { label, mark, leap, binding });
        var policy = new DungeonSushiEvasion();
        var ui = new Ui { NoMovementFeedback=true };
        using (var map = new System.Drawing.Bitmap(1920,1080))
        using (var draw = System.Drawing.Graphics.FromImage(map))
        {
            draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,70,1);
            draw.FillRectangle(System.Drawing.Brushes.OrangeRed,937,472,60,300);
            var cue = DungeonSushiCast.Read(map,words,role);
            var fastStart=ui.Now;
            cue.ObservedAt=fastStart.AddSeconds(2.9);
            Require(cue.ExtendProbeWindow(fastStart.AddSeconds(3),fastStart.AddSeconds(6))>fastStart.AddSeconds(5),
                "刚出读条跨过三秒快采样尾部时，继续读局部HUD直到结算");
            cue.ObservedAt=fastStart.AddSeconds(5.8);
            Require(cue.ExtendProbeWindow(fastStart.AddSeconds(3),fastStart.AddSeconds(6))==fastStart.AddSeconds(6),
                "同一实名读条延长快采样仍不得跨过六秒全副本HUD复核期限");
            cue.ObservedAt=default(DateTime);
            draw.FillRectangle(System.Drawing.Brushes.Cyan,1688,966,22,28);
            Require(DungeonSushiCast.LeapReady(map),"沙地战斗中仅约611个青色像素、没有冷却数字的亮扶摇仍可用");
            draw.FillRectangle(System.Drawing.Brushes.White,1714,985,10,8);
            Require(!DungeonSushiCast.LeapReady(map),"仍看得见青光但有冷却数字，不把扶摇当作可用");
            draw.FillRectangle(System.Drawing.Brushes.Black,1688,966,50,46);
            Require(cue != null && cue.AtFeet && cue.Progress > .48 && cue.Progress < .49,"苏什实名细矩形、脚底覆盖及真实读条");
            policy.Update(ui,cue); policy.Update(ui,cue);
            Require(ui.Moves.SequenceEqual(new[]{'A'}),"沙葬腿向安全侧横移且相邻同帧不重发");
            label.X = 1490;
            Require(DungeonSushiCast.Read(map,words,role) == null,"右侧提前预告不代表首领正在读条");
            label.X = 950;
            draw.FillRectangle(System.Drawing.Brushes.Black,937,472,60,300);
            draw.FillRectangle(System.Drawing.Brushes.OrangeRed,1020,472,60,300);
            Require(!DungeonSushiCast.Read(map,words,role).AtFeet,"细矩形只在身旁时不横移");
            draw.FillRectangle(System.Drawing.Brushes.OrangeRed,702,502,520,250);
            draw.FillRectangle(System.Drawing.Brushes.Cyan,1688,966,50,46);
            draw.FillRectangle(System.Drawing.Brushes.Black,926,108,144,1);
            draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,24,1);
            label.Text = DungeonSushiCast.Broad; mark.Text = role;
            cue = DungeonSushiCast.Read(map,words,role);
            Require(cue.AtFeet && cue.Marked && cue.Leap != null && cue.JumpBound,"宽矩形、本人点名与扶摇和跳跃键位匹配");
            mark.Text = "沈剑心"; policy.Update(ui,DungeonSushiCast.Read(map,words,role));
            mark.Text = role; leap.Window = 21; policy.Update(ui,DungeonSushiCast.Read(map,words,role));
            leap.Window = 17; draw.FillRectangle(System.Drawing.Brushes.White,1692,984,41,24);
            policy.Update(ui,DungeonSushiCast.Read(map,words,role));
            Require(ui.Clicks.Count==0,"点名队友、跨窗口或扶摇有冷却数字都不挂扶摇");
            draw.FillRectangle(System.Drawing.Brushes.Cyan,1688,966,50,46);
            cue = DungeonSushiCast.Read(map,words,role); policy.Update(ui,cue); policy.Update(ui,cue);
            Require(ui.Clicks.SequenceEqual(new[]{"扶摇"}),"确认本人和宽矩形后先挂一次扶摇，保留晚跳");
            ui.Delay(1900); draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,79,1);
            mark.Text="沈剑心"; binding.Window=21;
            policy.Update(ui,DungeonSushiCast.Read(map,words,role));
            Require(ui.Clicks.SequenceEqual(new[]{"扶摇","空格起跳"}) && ui.Elapsed>=2360 && ui.Elapsed<=2430,
                "以实拍读条17%、55%间隔1.9秒预测近结算起跳；遮挡本人名字不丢掉已确认点名");
            ui.Delay(500); draw.FillRectangle(System.Drawing.Brushes.Gray,926,108,135,1);
            cue = DungeonSushiCast.Read(map,words,role); policy.Update(ui,cue); policy.Update(ui,cue);
            Require(ui.Clicks.SequenceEqual(new[]{"扶摇","空格起跳"}),"同次点名字幕已消失，仍在宽矩形内且结算临近，只按一次空格");
            var late = new Ui();
            var lateCue = new DungeonSushiCast { Name=DungeonSushiCast.Broad, AtFeet=true, Marked=true, Progress=.84,
                Leap=new BjxLoginText { Text="扶摇", Width=1, Height=1, Window=17 }, JumpBound=true };
            var latePolicy=new DungeonSushiEvasion();
            lateCue.ObservedAt=late.Now.AddSeconds(-2);
            latePolicy.Update(late,lateCue);
            Require(late.Clicks.Count==0,"过时截图不触发扶摇或空格");
            lateCue.ObservedAt=late.Now; latePolicy.Update(late,lateCue); latePolicy.Update(late,lateCue);
            Require(late.Clicks.SequenceEqual(new[]{"扶摇","空格起跳"}) && late.Elapsed>=150,"首帧已经临近结算时先挂扶摇、一次空格，避免等完整OCR后才起跳");
            latePolicy.Update(late,new DungeonSushiCast { Name=DungeonSushiCast.Narrow, Progress=.4 });
            lateCue.Marked=false; latePolicy.Update(late,lateCue);
            Require(late.Clicks.Count==2,"下一次读条不会沿用上次的点名和扶摇状态");
            var predictive = new Ui();
            var timedPolicy = new DungeonSushiEvasion();
            lateCue.ObservedAt=predictive.Now.AddSeconds(-1.8); lateCue.Marked=true; lateCue.Progress=24/144.0;
            timedPolicy.Update(predictive,lateCue); timedPolicy.Update(predictive,lateCue);
            Require(predictive.Clicks.SequenceEqual(new[]{"扶摇","空格起跳"}) && predictive.Elapsed>=615 && predictive.Elapsed<=618,
                "17%真帧花1.8秒读图后，挂扶摇并再等约0.62秒，预测剩1.75秒时仅按一次空格");
            words.Texts.Add(new BjxLoginText {Text="4尺 低处",Window=17,X=914,Y=695,Width=114,Height=31});
            using (var ring=new System.Drawing.Bitmap(1920,1080))
            using (var ground=System.Drawing.Graphics.FromImage(ring))
            using (var red=new System.Drawing.Pen(System.Drawing.Color.FromArgb(220,50,35),5))
            {
                label.Text=DungeonSushiCast.Knockback;
                ground.FillRectangle(System.Drawing.Brushes.Gray,926,108,32,1);
                Require(!DungeonSushiCast.Read(ring,words,role).AtFeet,"黄沙震荡刚开条但还没有落点外圈，不提前位移");
                ground.DrawEllipse(red,750,514,420,210);
                var shock=DungeonSushiCast.Read(ring,words,role);
                Require(shock.AtFeet && shock.Strafe=='A',"黄沙震荡确认多处相对的红色圆弧围住本人，选择向左出圈");
                var shockUi=new Ui{NoMovementFeedback=true}; var shockPolicy=new DungeonSushiEvasion();
                shockPolicy.Update(shockUi,shock); shockPolicy.Update(shockUi,shock);
                Require(shockUi.Moves.SequenceEqual(new[]{'A'}),"同帧只发一次黄沙震荡出圈位移");
                ground.FillRectangle(System.Drawing.Brushes.White,710,555,33,128);
                Require(DungeonSushiCast.Read(ring,words,role).Strafe=='D',"左侧退路有白色场界时，从右边离开红圈");
                ground.Clear(System.Drawing.Color.Black);
                ground.FillRectangle(System.Drawing.Brushes.Gray,926,108,65,1);
                ground.DrawEllipse(red,1009,514,420,210);
                var outside=DungeonSushiCast.Read(ring,words,role);
                shockUi.Delay(300); shockPolicy.Update(shockUi,outside);
                Require(!outside.AtFeet && shockUi.Moves.Count==1,"圆圈落在旁边或者横移后已出圈，不再追加移动");
                label.Text=DungeonSushiCast.Broad;
            }
            var bossInWorld = new BjxLoginText {Text="苏什·7.2尺",Window=17,X=903,Y=725,Width=116,Height=28};
            foreach (string scenario in new[]{"贴身","七尺击退","较远","普通推开","技能未结束","腾空中","已经换目标","误选首领","满血重置","缺少气血上限","本人重伤"})
            {
                var policyFollow=new DungeonSushiEvasion();
                var actor=new Ui{NoMovementFeedback=true};
                var frame=new BjxTenSoloFrame { BossBar=new BjxLoginText{Text="苏什血条"},BossHealth=5386400,
                    BossMaximum=26932000, BossDistance=scenario=="贴身"?2:scenario=="较远"?40:7, PlayerHealth=62364 };
                if (scenario=="七尺击退") policyFollow.Update(actor,new DungeonSushiCast{Name=DungeonSushiCast.Knockback,Progress=.85});
                if (scenario=="技能未结束") frame.SushiBossCasting=true;
                if (scenario=="腾空中") frame.SushiLowerMarker=true;
                if (scenario=="已经换目标") frame.DifferentBossSelected=true;
                if (scenario=="误选首领") frame.BossBar.Text="其他血条";
                if (scenario=="满血重置") frame.BossHealth=frame.BossMaximum;
                if (scenario=="缺少气血上限") frame.BossMaximum=null;
                if (scenario=="本人重伤") frame.PlayerHealth=1;
                bool safe=new[]{"贴身","七尺击退","较远","普通推开"}.Contains(scenario);
                bool opened=policyFollow.ReturnAfterKnockback(actor,frame);
                Require(!policyFollow.ReturnAfterKnockback(actor,frame),"等待菜单期间不重复点血条："+scenario);
                frame.BossMenuVisible=true;
                Require(!policyFollow.ReturnAfterKnockback(actor,frame),"尚未读到跟随按钮："+scenario);
                frame.BossFollow=new BjxLoginText{Text="跟随首领"};
                bool followed=policyFollow.ReturnAfterKnockback(actor,frame);
                Require(opened==safe && followed==safe && !policyFollow.ReturnAfterKnockback(actor,frame) &&
                    actor.Clicks.Count==(safe?2:0),"苏什空档跟随与目标核验："+scenario);
                if (!safe) continue;
                frame.BossMenuVisible=false; frame.BossDistance=2; actor.Delay(4000);
                Require(!policyFollow.ReturnAfterKnockback(actor,frame),"近身跟随后不重复开菜单");
                frame.BossDistance=7;
                Require(policyFollow.ReturnAfterKnockback(actor,frame),"再次被推开就重新跟随");
                frame.BossMenuVisible=true; frame.SushiBossCasting=true;
                frame.SushiCast=new DungeonSushiCast{Name=DungeonSushiCast.Knockback,Progress=.4,AtFeet=true,Strafe='D'};
                Require(policyFollow.ReturnAfterKnockback(actor,frame) && actor.Clicks.Last()=="关闭目标菜单" && actor.Moves.Last()=='D',
                    "打开跟随菜单期间出红圈，先关自己的菜单并立即横移");
            }
            words.Texts.Add(bossInWorld);
            Require(DungeonSushiCast.LowerMarkerNearBoss(words,"苏什"),"空格后读取首领身旁的实际「4尺低处」高度反馈");
            bossInWorld.Text="其他人·7.2尺";
            Require(!DungeonSushiCast.LowerMarkerNearBoss(words,"苏什"),"单独的「低处」标记不能证实首领与本人的高差");
            draw.FillRectangle(System.Drawing.Brushes.DarkGreen,926,108,144,1);
            Require(DungeonSushiCast.Read(map,words,role)==null,"读条背景不匹配时拒绝沿用上一帧");
        }
    }

    private sealed class BadeEndingUi : Ui
    {
        internal int? PortraitClearAt;
        internal bool ShowEnd, ChangeRole, CastAccepted;
        public override BjxTenSoloFrame Capture()
        {
            var f=base.Capture();
            f.MountCast=CastAccepted && MountKeys>0;
            f.BossesDefeated=9;
            if (PortraitClearAt.HasValue) f.PortraitInCombat=Elapsed<PortraitClearAt.Value;
            f.BadeDialogue=Elapsed>=16000 && Elapsed<18300 || Elapsed>=37400 && Elapsed<41000;
            f.BadeFarewell=ShowEnd && Elapsed>=38800 && Elapsed<40900;
            f.BadeLeftCombat=ShowEnd && Elapsed>=39700 && Elapsed<41000;
            if (ChangeRole && Elapsed>3000) f.Character="其他角色";
            return f;
        }
    }

    private static void CheckBadeEnding()
    {
        using (var hud=new System.Drawing.Bitmap(1920,1080))
        using (var draw=System.Drawing.Graphics.FromImage(hud))
        {
            var words=new BjxLoginFrame{Window=11};
            var cast=new BjxLoginText{Window=11,Text="骑乘（0.2/3.00）",X=882,Y=777,Width=154,Height=28};
            words.Texts.Add(cast);
            Require(!BjxTenSoloVision.ReadMountCast(hud,words),"单独的骑乘文字不能确认脱战");
            var dark=System.Drawing.Color.FromArgb(43,72,79);var fill=System.Drawing.Color.FromArgb(165,231,255);
            for(int x=780;x<=1150;x+=10) hud.SetPixel(x,820,x<=820?fill:dark);
            Require(BjxTenSoloVision.ReadMountCast(hud,words),"本人固定读条区的骑乘标题、有效秒数与青色进度条齐全");
            cast.Text="回城（0.2/3.00）";
            Require(!BjxTenSoloVision.ReadMountCast(hud,words),"其他读条不会确认脱战");
            cast.Text="骑乘（4.2/3.00）";
            Require(!BjxTenSoloVision.ReadMountCast(hud,words),"读条时间越界不采信");
        }
        using (var bitmap = new System.Drawing.Bitmap(1920,1080))
        {
            var words = new BjxLoginFrame { Window = 7 };
            var progress = new BjxLoginText { Window=7, Text="通关进度9/9", X=95, Y=168, Width=175, Height=37 };
            words.Texts.Add(progress);
            words.Texts.Add(new BjxLoginText { Window=7, Text="退出", X=1630, Y=61, Width=50, Height=30 });
            words.Texts.Add(new BjxLoginText { Window=7, Text="有缘再会。", X=738, Y=1040, Width=108, Height=34 });
            words.Texts.Add(new BjxLoginText { Window=7, Text="离开战斗", X=900, Y=264, Width=118, Height=33 });
            var ending = BjxTenSoloVision.Analyze(bitmap,words,"芭德",9,true,"一之窟");
            Require(ending.BossesDefeated==9 && ending.BadeFarewell && ending.BadeLeftCombat,
                "先读当帧9/9，再从实机位置读取芭德道别和脱战提示");
            progress.Text="通关进度8/9";
            var earlier = BjxTenSoloVision.Analyze(bitmap,words,"芭德",9,true,"一之窟");
            Require(earlier.BossesDefeated==8 && !earlier.BadeFarewell && !earlier.BadeLeftCombat,
                "战前进度8/9时不采纳终场信号");
        }
        var ui=new BadeEndingUi{ShowEnd=true};
        foreach (string scene in new[]{"终场","8/9","9/10","丢斜杠","缺退出","错窗寻路","两条进度"})
        {
            var hud=new BjxLoginFrame{Window=17};
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>hud.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
            if (scene!="缺退出") add("退出",1631,64,52,22);
            add("寻路至下个目标点",103,222,210,30);
            if (scene=="错窗寻路") hud.Texts.Last().Window=18;
            add("通关进度"+(scene=="8/9"||scene=="9/10"?scene:scene=="丢斜杠"?"979":"9/9"),113,172,151,27);
            if (scene=="两条进度") add("通关进度8/9",113,172,151,27);
            add("云雪河",210,25,74,20);add("58096758096",178,51,144,20);
            if (BjxTenSoloVision.HasCaveEndingHud(hud))
                BjxTenSoloVision.RecheckWalkingHealth(hud,"云雪河",()=>new[]{
                    new BjxLoginText{Window=17,Text="58096/58096",X=178,Y=51,Width=144,Height=20}});
            Require(hud.Texts.Any(t=>t.Text=="58096/58096")==(scene=="终场"),
                "终场只在同窗完整9/9和寻路、退出齐全时补读头像气血："+scene);
        }
        var trip=new DungeonTrip();
        BjxTenSoloTask.WaitForBadeEnding(ui,trip,"主角",true);
        int finished=ui.Elapsed;
        Require(trip.BadeEndingReady && finished>=43500 && finished<46000 && ui.Clicks.Count==0,
            "芭德9/9无对白空窗仍等剧情，末句与脱战后再核实可操作界面");
        BjxTenSoloTask.WaitForBadeEnding(ui,trip,"主角",false);
        Require(ui.Elapsed==finished,"同次末箱和退出共享已核实的剧情结果");
        foreach (var scene in new[]{"当场缺结束信号","已在9/9重入","角色改变"})
        {
            var probe=new BadeEndingUi{ChangeRole=scene=="角色改变"};
            var state=new DungeonTrip();
            try { BjxTenSoloTask.WaitForBadeEnding(probe,state,"主角",scene!="已在9/9重入"); }
            catch (InvalidOperationException) {}
            Require(state.BadeEndingReady==(scene=="已在9/9重入") && probe.Clicks.Count==0,"芭德剧情："+scene);
        }
        foreach(bool accepted in new[]{true,false})
        {
            var resume=new BadeEndingUi{RideTest=true,BlockMount=true,CastAccepted=accepted};
            var state=new DungeonTrip{PendingFinalExitRunId="已核实的终场拾取回执"};
            BjxTenSoloTask.WaitForBadeEnding(resume,state,"主角",false);
            Require(state.BadeEndingReady && resume.MountKeys==1 && (accepted?resume.Elapsed<10000:resume.Elapsed>=60000),
                "9/9原终场回执已核实时只按一次T，按实际读条或原等待完成收尾："+accepted);
        }
        foreach (int clearAt in new[]{0,7000,Int32.MaxValue})
        {
            var ui9=new BadeEndingUi{RideTest=true,BlockMount=true,PortraitClearAt=clearAt};
            var state=new DungeonTrip{PendingFinalExitRunId="已核实的终场拾取回执"};
            try { BjxTenSoloTask.WaitForBadeEnding(ui9,state,"主角",false); } catch (InvalidOperationException) {}
            Require(ui9.MountKeys==0 && state.BadeEndingReady==(clearAt!=Int32.MaxValue) &&
                (!state.BadeEndingReady || ui9.Elapsed>=clearAt+6000 && ui9.Elapsed<clearAt+7500),
                "终场已存回执，双剑消失后连续核实安静界面；仍在战斗时不试骑或退本："+clearAt);
        }
    }

    private sealed class FirstGateUi : Ui
    {
        internal string GateScene;
        public override BjxTenSoloFrame Capture()
        {
            var frame = base.Capture();
            if (Area != "行苦窟" || Party) return frame;
            if (GateScene == "换角色" && Elapsed >= 8000) frame.Character = "另一角色";
            if (GateScene == "进度跳变" && Elapsed >= 8000) frame.BossesDefeated = 1;
            if (Elapsed >= 12000 && GateScene != "门未开")
            {
                frame.BossBar = new BjxLoginText { Text = "骆耀阳血条" };
                frame.BossMaximum = frame.BossHealth = 100;
                frame.BossDistance = 3;
            }
            return frame;
        }
    }

    private static void CheckPortraitCombat()
    {
        var file=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"portrait-combat.png");
        using (var strip=new System.Drawing.Bitmap(file))
        using (var hud=new System.Drawing.Bitmap(1920,1080))
        using (var g=System.Drawing.Graphics.FromImage(hud))
        {
            for (int row=0;row<3;row++)
                for (int col=0;col<2;col++)
                {
                    using (var sample=strip.Clone(new System.Drawing.Rectangle(col*32,row*32,32,32),strip.PixelFormat))
                        g.DrawImageUnscaled(sample,28,64);
                    Require(BjxTenSoloVision.ReadPortraitCombat(hud)==(col==0),"三位角色头像的战斗双剑与脱战底纹 "+row+"/"+col);
                }
            g.Clear(System.Drawing.Color.Black);
            Require(BjxTenSoloVision.ReadPortraitCombat(hud)==null,"头像遮挡时战斗状态未知");
            g.Clear(System.Drawing.Color.Teal);
            Require(BjxTenSoloVision.ReadPortraitCombat(hud)==null,"整片蓝绿不能替代头像底纹");
            using(var left=strip.Clone(new System.Drawing.Rectangle(0,32,16,32),strip.PixelFormat))
            using(var right=strip.Clone(new System.Drawing.Rectangle(48,32,16,32),strip.PixelFormat))
            {
                g.DrawImageUnscaled(left,28,64);
                g.DrawImageUnscaled(right,44,64);
                Require(BjxTenSoloVision.ReadPortraitCombat(hud)==null,"不完整的双剑不能判为脱战");
            }
        }
    }

    private static void CheckCompanionShortcutMarks()
    {
        var frame=new BjxLoginFrame {Window=1};
        frame.Texts.Add(new BjxLoginText {Text="召请侠客侠客跟随 侠客开战 侠客攻击",Window=1,X=1236,Y=375,Width=524,Height=40});
        frame.Texts.Add(new BjxLoginText {Text="切换走路 自动行走 垂钓 寻宝",Window=1,X=1236,Y=720,Width=521,Height=40});
        var names=new[]{"召请侠客","侠客跟随","侠客开战","自动行走"};
        var columns=new[]{0,1,2,1};
        using(var strip=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"companion-shortcut-marks.png")))
        using(var image=new System.Drawing.Bitmap(1920,1080))
        using(var g=System.Drawing.Graphics.FromImage(image))
            for(int row=0;row<3;row++)
            {
                for(int i=0;i<names.Length;i++)
                    using(var patch=strip.Clone(new System.Drawing.Rectangle(i*27,row*26,27,26),strip.PixelFormat))
                        g.DrawImageUnscaled(patch,1324+132*columns[i],(i==3?740:395)-92);
                var settings=BjxTenSoloVision.ReadShortcutSettings(image,frame);
                var expected=new[]{true,row==0,true,row==2};
                Require(names.Select(n=>settings.Single(s=>s.Name==n).Selected).SequenceEqual(expected),
                    "实拍侠客快捷依次识别原三项、取消跟随、补上行走："+row);
                if (row==0)
                {
                    frame.Texts.Add(new BjxLoginText {Text="自绝经脉 玩家显示",Window=1,X=1234,Y=492,Width=256,Height=38});
                    frame.Texts.Add(new BjxLoginText {Text="屏蔽NPC战斗数据焦点列表",Window=1,X=1502,Y=492,Width=385,Height=38});
                    using(var mark=strip.Clone(new System.Drawing.Rectangle(0,0,27,26),strip.PixelFormat))
                        g.DrawImageUnscaled(mark,1324+132*4,511-92);
                    var chosen=BjxTenSoloVision.ReadShortcutSettings(image,frame).Single(s=>s.Name=="焦点列表");
                    Require(chosen.Selected && chosen.Button.X>1800,"其他快捷占满时，整排连字也能识别对应格的绿色勾选");
                }
            }
    }

    private static void CheckLowerBattleControls()
    {
        var frame=new BjxLoginFrame {Window=1};
        Action<string,int,int,int,int> label=(s,x,y,w,h)=>frame.Texts.Add(
            new BjxLoginText {Text=s,Window=1,X=x,Y=y,Width=w,Height=h});
        label("[Tab]",1846,596,35,15);label("助手[~]",1750,595,53,18);
        label("芭德 1尺",770,13,92,27);label("122万/122万",824,45,138,25);
        label("骑御[T]",1650,803,54,20);label("轻功[Shift]",1733,774,73,16);
        using(var strip=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"lower-battle-controls.png")))
        using(var image=new System.Drawing.Bitmap(1920,1080))
        using(var g=System.Drawing.Graphics.FromImage(image))
        {
            for(int i=0;i<3;i++)
                using(var part=strip.Clone(new System.Drawing.Rectangle(0,i*84,205,84),strip.PixelFormat))
                {
                    g.DrawImageUnscaled(part,1715,538);
                    var f=BjxTenSoloVision.Analyze(image,frame,"芭德",9,true,"一之窟");
                    Require(f.SelectTarget!=null && f.Assistant!=null && f.AssistantOff==(i==0) && f.AssistantActive==(i!=0) &&
                        (i!=1 || f.LockBoss!=null) && f.BossLocked==(i==2) && BjxTenSoloVision.OnFootSkillVisible(frame),
                        "五包橘子第二套按钮位置、助手状态、白锁、韦柔丝旋转金锁及步行状态："+i);
                }
            frame.Texts.RemoveAll(t=>t.Text=="骑御[T]");
            Require(!BjxTenSoloVision.OnFootSkillVisible(frame),"单独的轻功键不能证明已经下马");
            label("穹隆化生[1]",1714,929,87,20);
            Require(!BjxTenSoloVision.OnFootSkillVisible(frame),"单独的门派技能不能证明步行");
            label("后撤[C]",1714,1025,53,18);
            Require(BjxTenSoloVision.OnFootSkillVisible(frame),"战斗栏收起骑御后，核实同布局的穹隆化生和后撤");
            label("下马[T]",1650,801,54,22);
            Require(!BjxTenSoloVision.ReadMountHud(image,frame).HasValue,"出现下马按钮与步行双技能时继续观察");
        }
    }

    private static void CheckFirstBossGate()
    {
        foreach (string scene in new[]{"原生寻路抵达","门前接续","门未开","换角色","进度跳变"})
        {
            bool fromCamp = scene=="原生寻路抵达";
            var entry=new DungeonEncounter { Dungeon="一之窟",Total=9 };
            var path=new DungeonEncounter { Operation="DungeonPath",Cleared=0,Total=9,RidePath=true,RouteEntry=entry,
                NearBossName="骆耀阳",NearBossAreas=new[]{"行苦窟"},Areas=new[]{"梭梭林营地","行苦窟"},TravelSeconds=24 };
            var ui=new FirstGateUi { GateScene=scene,NearProbe=true,NoNamedBoss=true,Travelling=!fromCamp,
                Area=fromCamp?"梭梭林营地":"行苦窟",WalkToArea="行苦窟",DismountedOnPath=true };
            bool stopped=Refused(ui,path);
            Require(stopped==(scene=="换角色" || scene=="进度跳变") &&
                path.NearBossReached==(fromCamp || scene=="门前接续") && ui.Paths==(fromCamp?1:0) &&
                ui.MountKeys==(fromCamp?1:0) && !ui.Commanded && (stopped || ui.Elapsed>=12000) && ui.Elapsed<=25000,
                "在老一门前沿用原路线等剧情，识别到可接近的骆耀阳再移交："+scene);
        }
    }

    private static void CheckStageRiding()
    {
        var entry=new DungeonEncounter{Dungeon="一之窟",Total=9,Areas=new[]{"真如洞","行苦窟"}};
        foreach (var scene in new[]{"上马","原本在马","已到目标","到场仍在马","不能骑马","游戏自动下马","下马失败","目标不符","不足十人"})
        {
            var route=new DungeonEncounter{Operation="DungeonBoss",Boss="骆耀阳",Cleared=3,Total=9,Areas=new[]{"行苦窟"},
                RidePath=true,TravelSeconds=30,CombatSeconds=60,RouteEntry=entry};
            var ui=new Ui { NearProbe=true, Stage=3, StartingStage=3, Area="真如洞", WalkToArea="行苦窟",
                EndAt=30000, Distance=2, BlockMount=scene=="不能骑马", ShortParty=scene=="不足十人",
                NoNamedBoss=scene=="目标不符", IsMounted=scene=="原本在马" || scene=="到场仍在马",
                BlockDismount=scene=="下马失败", DismountedOnPath=scene=="游戏自动下马",
                Travelling=scene=="已到目标" || scene=="到场仍在马" };
            bool ok=!Refused(ui,route);
            bool expected=scene!="下马失败" && scene!="目标不符" && scene!="不足十人";
            int keys=scene=="上马" || scene=="下马失败"?2:scene=="不足十人" || scene=="已到目标"?0:1;
            int paths=scene=="不足十人" || scene=="已到目标" || scene=="到场仍在马"?0:1;
            Require(ok==expected && ui.Commanded==expected && ui.MountKeys==keys && ui.Paths==paths &&
                (!ok || !ui.IsMounted),"按 X/9 骑乘，识别实名目标后下马："+scene);
        }
        foreach (var scene in new[]{"近处实名","进入行苦窟","普通入口超时","静止","静止未下马","移动","宝光岩下马","升降台步行接续"})
        {
            var path=new DungeonEncounter { Operation="DungeonPath",Cleared=0,Total=9,Areas=new[]{"真如洞","一之窟","宝光岩","行苦窟"},RidePath=true,RouteEntry=entry,
                NearBossName="骆耀阳",NearBossAreas=new[]{"行苦窟"},TravelSeconds=24 };
            bool stationary=scene.StartsWith("静止",StringComparison.Ordinal);
            bool evidence=stationary || scene=="移动";
            bool walkIn=scene=="升降台步行接续", rock=scene=="宝光岩下马";
            var ui=new Ui{NearProbe=true,Area=walkIn?"一之窟":"真如洞",WalkToArea=rock?"宝光岩":evidence?"一之窟":scene=="普通入口超时"?"真如洞":"行苦窟",
                TerrainScene=evidence?scene:null,BlockDismount=scene=="静止未下马",
                ArriveAtMs=rock?6000:0,AreaAfterTransit=rock?"行苦窟":null,NoNamedBoss=scene!="近处实名",Distance=3};
            bool completed=BjxTenSoloTask.RunEncounter(ui,path,"主角");
            bool expectedTime=scene=="近处实名" ? ui.Elapsed<10000 : ui.Elapsed>=24000;
            Require(completed && ui.Paths==(rock || scene=="静止"?2:1) && path.NearBossReached==(scene=="近处实名") &&
                  expectedTime && ui.MountKeys==(walkIn?0:scene=="近处实名" || stationary || rock?2:1),
                "升降台到场且实名可见即接续，门前等候计入原寻路时限："+scene);
        }
        foreach (string terrain in new[]{"静止","移动",null})
        {
            var path=new DungeonEncounter { Operation="DungeonPath",Cleared=0,Total=9,Areas=new[]{"一之窟","行苦窟"},
                RidePath=true,RouteEntry=entry,NearBossName="骆耀阳",NearBossAreas=new[]{"行苦窟"},TravelSeconds=120 };
            var ui=new Ui {NearProbe=true,Area="一之窟",WalkToArea="一之窟",TerrainScene=terrain,NoNamedBoss=true};
            bool completed=BjxTenSoloTask.RunEncounter(ui,path,"主角");
            bool stuck=terrain=="静止";
            Require(completed && !path.NearBossReached && ui.MountKeys==0 && ui.Paths==(stuck?2:1) &&
                (stuck ? ui.Elapsed>=35000 && ui.Elapsed<60000 : ui.Elapsed>=120000),
                "步行原地复点一次，持续静止才提前交给骆耀阳地图标记："+(terrain??"无地形"));
        }
    }

    private static void CheckDungeonCard()
    {
        long now = 1000;
        var rows = new List<Dictionary<string,object>>();
        var json = new JavaScriptSerializer();
        var feed = new DungeonCardFeed(42, line => rows.Add(json.Deserialize<Dictionary<string,object>>(
            line.Substring(DungeonCardFeed.Prefix.Length))), () => now);
        feed.Step(DungeonActivity.Enter, raid:"一之窟");
        now += 1000;
        feed.Observe(null, 7, 9);
        feed.Observe("测试角色", 7, 9);
        feed.Step(DungeonActivity.Fight, "苏什");
        now += 1000;
        feed.Observe("其他角色", 8, 9);
        feed.Observe("测试角色", 7, 9);
        feed.Step(DungeonActivity.Fight, "苏什");
        Require(rows.Count == 3 && Convert.ToInt64(rows.Last()["since"]) == 2000 &&
            Convert.ToInt32(rows.Last()["cleared"]) == 7, "卡片仅接受原角色，重复采样保持本步起点");
        feed.Step(DungeonActivity.Revive, reason:"playerDown");
        feed.Step(DungeonActivity.Loot);
        feed.PersonalLoot("chest");
        Require((string)rows.Last()["loot"] == "chest" && (string)rows.Last()["retry"] == "playerDown",
            "核实一个首领宝箱后仍保留最近一次重试");
        now += 1000;
        feed.PersonalLoot("clear");
        Require((string)rows.Last()["loot"] == "clear" && Convert.ToInt64(rows.Last()["since"]) == 3000,
            "整页回执更新保留当前动作耗时");
        now += 1000;
        feed.Step(DungeonActivity.Enter, raid:"洛阳之战");
        Require(rows.Last()["cleared"] == null && rows.Last()["boss"] == null &&
            (string)rows.Last()["loot"] == "unchecked" && ((System.Collections.IList)rows.Last()["stages"]).Count == 3,
            "换本清理上个秘境进度，同时保留已经完成的阶段");
    }

    public static void Main(string[] args)
    {
        CheckDungeonCard();
        CheckYizhiAtlas();
        foreach (var scene in new[]{"二十六尺","三十五尺","太远","错首领","不在无常窟"})
        {
            var boss=Spec("stationary");
            boss.Boss="韦柔丝"; boss.Areas=new[]{"无常窟","一之窟"}; boss.Cleared=3; boss.Total=9; boss.RidePath=true; boss.TravelSeconds=8;
            var runner=new Ui{Area=scene=="不在无常窟"?"一之窟":"无常窟",StartingStage=3,Stage=3,NearProbe=true,RideTest=true,StayAtOrigin=true,
                NearLabel=scene=="错首领"?"其他首领":"韦柔丝",Distance=scene=="太远"?36:scene=="三十五尺"?35:26};
            bool success=false;
            try { success=BjxTenSoloTask.RunEncounter(runner,boss); }
            catch (InvalidOperationException e) { if (scene=="二十六尺" || scene=="三十五尺") Console.WriteLine(scene+" "+e.Message+" "+String.Join("、",runner.Clicks)); }
            Require(success==(scene=="二十六尺" || scene=="三十五尺") && runner.Clicks.Contains("跟随首领")==success &&
                runner.Commanded==success && (!success || runner.Distance<=4),
                "无常窟停在二十六至三十五尺时核实名下马跟随，到近身后再开战："+scene);
        }
        var selectedParty = new Ui { Party=true }.Capture().ActiveParty.Skip(1).ToArray();
        var rosterTrip = new DungeonTrip { Character="主角", Dungeon="一之窟" };
        rosterTrip.SelectedCompanions=selectedParty;
        var sameParty = new Ui();
        var nextRoute = Spec("stationary");
        nextRoute.Operation="DungeonPath"; nextRoute.Prepare=true;
        Require(BjxTenSoloTask.RunRecoverableEncounter(sameParty,nextRoute,rosterTrip,null) &&
            sameParty.Clicks.Count(x=>x=="队伍")==1 && sameParty.Clicks.Count(x=>x=="任务")==1 && sameParty.Paths==1,
            "同一队九人到齐只打开一次队伍面板即可寻路");
        foreach (var mismatch in new[]{new Ui { ShortParty=true },new Ui { MuInParty=true }})
        {
            bool refused=false;
            try { BjxTenSoloTask.RunRecoverableEncounter(mismatch,nextRoute,rosterTrip,null); }
            catch (InvalidOperationException) { refused=true; }
            Require(refused && mismatch.Paths==0 && mismatch.Clicks.Contains("任务"),"缺员或人员更换时返回任务页重新选人，未核实前不得寻路");
        }
        var optIn = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"dungeon\":\"敖龙岛\",\"areas\":[\"沉沙滩\"],\"total\":6,\"allow_zero_weekly\":true}"),"DungeonEnter");
        var challenge = new TripUi { Quota=0 };
        optIn.RequiresAutoWalk=true;
        foreach (string scenario in new[]{"已配好","空位","跟随占满","其他三项","读不清","点击未生效"})
        {
            var world = new TripUi();
            if (scenario!="已配好") world.Settings["自动行走"]=false;
            if (scenario=="跟随占满" || scenario=="点击未生效") world.Settings["侠客跟随"]=true;
            if (scenario=="其他三项")
            {
                world.Settings["召请侠客"]=world.Settings["侠客开战"]=false;
                foreach(string name in new[]{"摆摊","寻宝","焦点列表"}) world.Settings[name]=true;
            }
            if (scenario=="读不清") world.Settings.Remove("自动行走");
            if (scenario=="点击未生效") world.IgnoreSetting="自动行走";
            bool expected=scenario!="读不清" && scenario!="点击未生效";
            bool entered=false;
            try { entered=BjxTenSoloTask.RunDungeonBoundary(world,optIn,new DungeonTrip()); }
            catch (InvalidOperationException) { if (expected) throw; }
            Require(entered==expected && world.Clicks.Contains("菜单")==entered &&
                world.Clicks.IndexOf("常用方案")>world.Clicks.IndexOf("背包") && world.Clicks.Contains("快捷操作") &&
                (entered ? new[]{"自动行走","侠客开战","召请侠客"}.All(n=>world.Settings[n]) : world.Page=="户外") &&
                (scenario!="已配好" || !world.Clicks.Any(world.Settings.ContainsKey)) &&
                (scenario!="点击未生效" || world.Settings["侠客跟随"] && world.Clicks.Count(n=>n=="侠客跟随")==2),
                "本外侠客快捷"+scenario+"：核实原方案、容量和点击结果再入本");
        }
        var zeroWalk=new TripUi {Quota=0};
        Require(!BjxTenSoloTask.RunDungeonBoundary(zeroWalk,optIn,new DungeonTrip(),true) &&
            !zeroWalk.Clicks.Contains("常用方案"),"周额度归零先结束，不打开快捷页");
        optIn.RequiresAutoWalk=false;
        Require(BjxTenSoloTask.RunDungeonBoundary(challenge,optIn,new DungeonTrip()) && challenge.Page=="在本" &&
            challenge.Clicks.Contains("背包"),"显式完整挑战实读周余零后可入本");
        var weeklyZero = new TripUi { Quota=0 };
        Require(!BjxTenSoloTask.RunDungeonBoundary(weeklyZero,optIn,new DungeonTrip(),true) &&
            !weeklyZero.Clicks.Contains("菜单"),"周刷仍在零额度停止");
        var ride = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"伍靖远\",\"areas\":[\"涅槃窟\"],\"ride_from\":\"真如洞\",\"approach\":\"mounted_next\",\"mode\":\"stationary\",\"cleared\":6,\"total\":9}"));
        ride.RouteEntry=new DungeonEncounter{Operation="DungeonEnter",Dungeon="一之窟",Total=9,Areas=new[]{"真如洞","涅槃窟"}};
        // Native OCR from the two 6/9 runs: three fixed combat buttons, no mount or dismount button.
        foreach (int sample in new[]{0,1})
        {
            var words=new BjxLoginFrame {Window=17};
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>words.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
            add("生存[3]",1666,760,76,28); add("增益[2]",1580,851,sample==0?72:74,28);
            add("伤害[4]",sample==0?1786:1782,sample==0?764:758,sample==0?74:80,sample==0?22:34);
            Require(BjxTenSoloVision.CombatSkillBarVisible(words) && !BjxTenSoloVision.OnFootSkillVisible(words) &&
                !BjxTenSoloVision.DismountSkillVisible(words),"宋泉后原卡与接续实拍的战斗栏都不当作坐骑状态："+sample);
            if (HasFieldCrops)
            using(var samples=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wujingyuan-mount-status.png")))
            using(var image=new System.Drawing.Bitmap(1920,1080))
            using(var g=System.Drawing.Graphics.FromImage(image))
            using(var part=samples.Clone(new System.Drawing.Rectangle(0,sample*40,40,40),samples.PixelFormat))
            {
                g.DrawImageUnscaled(part,28,110);
                Require(BjxTenSoloVision.ReadMountHud(image,words)==(sample==0?(bool?)null:true) &&
                    !BjxTenSoloVision.ReadMountHud(image,words,true).HasValue,
                    "6/9关助手后旧绿图和同处新的马头图标，单独均不能确认坐骑："+sample);
                add("下马[T]",1650,801,54,22);
                Require(BjxTenSoloVision.ReadMountHud(image,words,true)==true,"6/9独立下马按钮可确认骑乘："+sample);
                words.Texts.RemoveAt(words.Texts.Count-1);
            }
            words.Texts.Last().X=1400;
            Require(!BjxTenSoloVision.CombatSkillBarVisible(words),"战斗栏三个固定技能必须同帧同布局");
        }
        if (HasFieldCrops)
        using (var crops=new System.Drawing.Bitmap(System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"five-ride-skill.png")))
        using (var image=new System.Drawing.Bitmap(1920,1080))
        using (var g=System.Drawing.Graphics.FromImage(image))
        {
            var words=new BjxLoginFrame {Window=17};
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>words.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
            add("[Tab]",1846,596,36,15); add("穹隆化生[1]",1712,925,94,27); add("跳跃[空格]",1796,1008,82,28);
            for(int i=0;i<2;i++)
            {
                using (var icon=crops.Clone(new System.Drawing.Rectangle(0,53*i,40,40),crops.PixelFormat))
                    g.DrawImageUnscaled(icon,28,110);
                using (var skill=crops.Clone(new System.Drawing.Rectangle(41,53*i,43,49),crops.PixelFormat))
                    g.DrawImageUnscaled(skill,1735,869);
                Require(BjxTenSoloVision.PrimarySkillEnabled(image,words)==(i==1) &&
                    BjxTenSoloVision.ReadMountHud(image,words,true)==(i==0 ? true : (bool?)null),
                    "五包实拍骑乘读条后的灰主技能与马头、战中彩色技能分辨："+i);
            }
            words.Texts.Last().X=1400;
            Require(!BjxTenSoloVision.PrimarySkillEnabled(image,words).HasValue,"键位跨栏不认主技能状态");
        }
        string upperSkillFile=System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"wujingyuan-upper-skill.png");
        if (System.IO.File.Exists(upperSkillFile))
        using (var crops=new System.Drawing.Bitmap(upperSkillFile))
        using (var image=new System.Drawing.Bitmap(1920,1080))
        using (var g=System.Drawing.Graphics.FromImage(image))
        {
            var words=new BjxLoginFrame {Window=17};
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>words.Texts.Add(new BjxLoginText{Window=17,Text=s,X=x,Y=y,Width=w,Height=h});
            add("[Tab]",1796,538,52,23); add("伤害[1]",1728,917,74,29); add("位移[2]",1576,851,82,28);
            add("伤害[3]",1664,760,80,30); add("伤害[4]",1780,752,84,40); add("跳跃[空格]",1452,968,114,28);
            for (int i=0;i<2;i++)
            {
                using (var icon=crops.Clone(new System.Drawing.Rectangle(0,53*i,40,40),crops.PixelFormat))
                    g.DrawImageUnscaled(icon,28,110);
                using (var skill=crops.Clone(new System.Drawing.Rectangle(41,53*i,43,49),crops.PixelFormat))
                    g.DrawImageUnscaled(skill,1735,869);
                Require(BjxTenSoloVision.PrimarySkillEnabled(image,words)==(i==1) &&
                    BjxTenSoloVision.ReadMountHud(image,words,true)==(i==0?(bool?)true:null),
                    "云雪河上排选敌布局的骑乘灰技能和步行彩技能："+i);
            }
            foreach (var label in words.Texts.ToArray())
            {
                label.Window=18;
                Require(!BjxTenSoloVision.PrimarySkillEnabled(image,words).HasValue,"上排技能栏需同窗完整按键："+label.Text);
                label.Window=17;
            }
            add("[Tab]",1846,596,36,15);
            Require(!BjxTenSoloVision.PrimarySkillEnabled(image,words).HasValue,"同帧混有上下两处选敌按钮时保留未知");
        }
        foreach (string scene in new[]{"初始坐骑未知","上马后未核实","下马后仅战斗栏","错首领","到场无技能栏","到场助手不可用","到场原队不同","无技能栏","无寻路入口","换角色","进度变化","出发无技能栏","五包按T骑乘","五包冷接在马"})
        {
            var hud=new CombatBarRouteUi(scene);
            bool ok=!Refused(hud,ride);
            bool shouldFight=scene=="初始坐骑未知" || scene=="上马后未核实" || scene=="下马后仅战斗栏" ||
                scene=="出发无技能栏" || scene=="五包按T骑乘" || scene=="五包冷接在马";
            int keys=scene=="五包按T骑乘"?2:scene=="上马后未核实" || scene=="下马后仅战斗栏" || scene=="五包冷接在马"?1:0;
            Require(ok==shouldFight && hud.Commanded==shouldFight && hud.MountKeys==keys &&
                (scene!="无寻路入口" || hud.Paths==0) && (scene!="无技能栏" || hud.Paths>=1 && hud.Paths<=2) &&
                (!shouldFight || hud.Paths==1 && hud.Stage==7 && !hud.IsMounted),
                "一之窟6/9依实读战斗栏寻路，抵达伍靖远八尺内后复核原队并打到7/9："+scene);
        }
        Func<Ui> startRide = () => new Ui { RideTest=true, NearProbe=true,NearLabel="伍靖远", Area="真如洞", Stage=6, StartingStage=6, Distance=5 };
        var rider = startRide();
        foreach(var road in new[]{"骑乘","自动下马","无法核实地图","踏入后没有实名"})
        {
            var turn=new StageMapUi{RideTest=true,Area="真如洞",Stage=6,StartingStage=6,Distance=3,
                WalkToArea="涅樂底",NearProbe=true,NearLabel="伍靖远",NoNamedBoss=true,EndAt=130000,
                RevealNear=road!="踏入后没有实名",DismountedOnPath=road=="自动下马"};
            if (road=="无法核实地图") turn.AtlasDungeon="别处";
            bool ok=!Refused(turn,ride);
            Require(turn.Checks==1 && ok==(road=="骑乘" || road=="自动下马") && turn.Commanded==ok &&
                turn.Paths==(road=="无法核实地图"?1:2) && turn.MountKeys==(road=="骑乘"?2:1) &&
                (road!="无法核实地图" || !turn.Clicks.Contains("选择目标")),
                "伍靖远途中地名连续模糊，核实大地图后最多补一次导航并按实际骑乘状态接近："+road);
        }
        foreach(string atlasCase in new[]{"实名伍靖远","没有实名","人数不足","已知仍在出发地"})
        {
            var atlas=startRide(); atlas.AtlasStage=6; atlas.Area=atlasCase=="已知仍在出发地"?"真如洞":"地名模糊";
            atlas.StayAtOrigin=true; atlas.NoNamedBoss=atlasCase=="没有实名"; atlas.ShortParty=atlasCase=="人数不足";
            bool ok=false;
            try {ok=BjxTenSoloTask.RunEncounter(atlas,ride);}
            catch(InvalidOperationException ex){if(atlasCase=="实名伍靖远") Console.WriteLine(ex.Message);}
            Require(ok==(atlasCase=="实名伍靖远") && atlas.Commanded==ok && (!ok || atlas.Stage==7 && atlas.Paths==1 && atlas.MountKeys==2),
                "已核实整张地图、队伍页隐藏进度，仅具名首领到场后开战 "+atlasCase);
        }
        Require(BjxTenSoloTask.RunEncounter(rider,ride) && rider.Stage==7 && rider.MountKeys==2 && rider.Paths==1 &&
            !rider.IsMounted && rider.Clicks.Contains("跟随首领"), "真如洞上马寻路，涅槃窟五尺下马，原队跟近伍靖远后开战到7/9");
        var waiting = startRide(); waiting.BlockMount=true;
        Require(!Refused(waiting,ride) && waiting.MountKeys==1 && waiting.Paths==1 && waiting.Commanded,"没有上马回执但仍明确步行，按原生任务寻路并核实名原队开战");
        var hidden = startRide(); hidden.HideRideState=true;
        Require(Refused(hidden,ride) && hidden.MountKeys==0 && hidden.Paths>=1 && hidden.Paths<=2 && !hidden.Commanded,
            "坐骑未知可点原生寻路，到场无步行或战斗技能证据不开战");
        var stillRiding = startRide(); stillRiding.BlockDismount=true;
        Require(Refused(stillRiding,ride) && stillRiding.MountKeys==2 && !stillRiding.Commanded,"下马无回执不得开战");
        var elsewhere = startRide(); elsewhere.StayAtOrigin=true;
        Require(Refused(elsewhere,ride) && elsewhere.MountKeys==1 && !elsewhere.Commanded,"未到目的地时即使有目标血条也不下马或开战");
        var nine = startRide(); nine.ShortParty=true;
        Require(Refused(nine,ride) && nine.MountKeys==0 && !nine.Commanded,"缺员时骑乘动作不启动");
        var wrongProgress = startRide(); wrongProgress.Stage=5;
        Require(Refused(wrongProgress,ride) && wrongProgress.MountKeys==0 && !wrongProgress.Commanded,"非6/9不执行伍靖远骑乘动作");
        var alreadyNear = startRide(); alreadyNear.Area="涅槃窟"; alreadyNear.Travelling=true;
        Require(BjxTenSoloTask.RunEncounter(alreadyNear,ride) && alreadyNear.MountKeys==0 && alreadyNear.Paths==0,"已下马在目标附近时避免重复切换");
        CheckBadeEnding();
        if (HasFieldCrops)
        {
            CheckPortraitCombat();
            CheckCompanionShortcutMarks();
            CheckLowerBattleControls();
        }
        CheckFirstBossGate();
        CheckStageRiding();
        CheckSushiCasts();
        CheckSushiDisengagement();
        CheckMeleeSushiBand();
        if (args.Length > 0 && args[0] != "-") ReplayFacing(args[0]);
        if (args.Length > 1) ReplaySword(args[1]);
        var followSpec = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"田承嗣\",\"areas\":[\"承圣门\"],\"mode\":\"stationary\",\"approach\":\"follow_in_place\",\"cleared\":0,\"total\":5}"));
        var nearTian = new Ui { Area="承圣门", Travelling=true, AlreadyHurt=true, AssistantOff=true, Distance=2 };
        Require(BjxTenSoloTask.RunEncounter(nearTian,followSpec) && nearTian.Paths==0 &&
            nearTian.Clicks.Where(x=>new[]{"血条","跟随首领","武学助手","开战"}.Contains(x))
                .SequenceEqual(new[]{"血条","跟随首领","武学助手","开战"}),
            "承圣门2尺已掉血仍原地实名跟随、开启武学助手、开战并确认进度");
        var noFollow = new Ui { Area="承圣门", Travelling=true, BlockFollow=true, Distance=2 };
        Require(Refused(noFollow,followSpec) && !noFollow.Commanded && !noFollow.Clicks.Contains("武学助手"),
            "实名菜单未出现跟随按钮时不越过此步开战");
        foreach (string view in new[]{"十人存活","缺队员","错首领","血量上限变化"})
        {
            var popup=new Ui{Area="承圣门",Travelling=true,Distance=2,MenuPartyScene=view};
            bool ok=!Refused(popup,followSpec);
            Require(ok==(view=="十人存活") && popup.Clicks.Contains("跟随首领")==ok && popup.Commanded==ok,
                "刚核实的原队遇到姓名遮挡，仅在十个存活格与同一首领菜单时跟随，接近再实名核队："+view);
        }
        var campSpec = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"芭德\",\"areas\":[\"七宝台\",\"故城楼\"],\"mode\":\"stationary\",\"approach\":\"follow_next\",\"retry_travel_death\":true,\"cleared\":0,\"total\":9}"));
        var snake = new Ui { Area="七宝台", TravelInjuries=2 };
        int chests=0;
        Require(BjxTenSoloTask.RunEncounter(snake,campSpec,null,c=>chests++) && snake.Paths==3 && chests==1 &&
            snake.Clicks.Count(s=>s=="回营地休息")==2 && snake.Clicks.Count(s=>s=="队伍")>=3 &&
            snake.Clicks.Contains("跟随首领"), "芭德途中两次重伤仅免费回营，重新核满员寻路，实名跟随并只结算一次");
        var noFreeCamp = new Ui { Area="故城楼", TravelInjuries=1, HideCampRest=true };
        var actualBade = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"芭德\",\"areas\":[\"故城楼\"],\"mode\":\"stationary\",\"approach\":\"follow_next\",\"retry_travel_death\":true,\"cleared\":8,\"total\":9}"));
        var tankPull = new Ui { Area="故城楼", StartingStage=8, Stage=8, Distance=22, TargetAfterCommand="茸茸" };
        int badeChests=0;
        Require(BjxTenSoloTask.RunEncounter(tankPull,actualBade,null,c=>badeChests++) && badeChests==1 && tankPull.Stage==9 &&
            tankPull.Clicks.IndexOf("武学助手")<tankPull.Clicks.IndexOf("寻路") && tankPull.Clicks.IndexOf("开战")<tankPull.Clicks.IndexOf("跟随首领") &&
            tankPull.Clicks.IndexOf("跟随首领")<tankPull.Clicks.LastIndexOf("武学助手") && tankPull.Clicks.Count(s=>s=="开战")==1,
            "芭德8/9寻路前关助手，22尺指挥九侠客，确认茸茸接仇恨才跟随，4尺内再开本人助手且不重复开战");
        var nearBade = new Ui { Area="故城楼", StartingStage=8, Stage=8, Travelling=true, Distance=2,
            UntargetedOnArrival=true, AssistantOff=true, TargetAfterCommand="茸茸", EndAt=9000 };
        Require(BjxTenSoloTask.RunEncounter(nearBade,actualBade) && nearBade.Clicks.IndexOf("跟随首领")<nearBade.Clicks.IndexOf("开战") &&
            nearBade.Clicks.IndexOf("开战")<nearBade.Clicks.IndexOf("武学助手") && nearBade.Clicks.Count(x=>x=="跟随首领")==1,
            "芭德满血2尺且无仇恨，先在脚下跟随，再令侠客开战，确认坦克后立即启动本人助手");
        foreach (string feedback in new[]{"灰色","刚退出","旧弹字","仍在启用","变进度"})
        {
            var road=new Ui { Area="故城楼",StartingStage=8,Stage=8,Distance=22,TargetAfterCommand="茸茸",HideAssistantOnParty=true,
                ExitToastOnly=feedback!="灰色",OldExitToast=feedback=="旧弹字",RefuseOff=feedback=="仍在启用",WrongStageAfterToggle=feedback=="变进度" };
            bool done=!Refused(road,actualBade);
            bool expected=feedback=="灰色" || feedback=="刚退出";
            Require(done==expected && road.Paths==(expected?1:0) && road.Clicks.IndexOf("任务")<road.Clicks.IndexOf("武学助手") &&
                road.Clicks.Count(c=>c=="武学助手")== (expected ? 2:1),"芭德本人原队核实后在8/9任务页只切换一次助手，出发前反馈："+feedback);
        }
        var pushedOnApproach = new Ui { Area="故城楼", StartingStage=8, Stage=8, Travelling=true, Distance=12,
            PushOnFirstFollow=true, TargetAfterCommand="茸茸", EndAt=9000 };
        Require(BjxTenSoloTask.RunEncounter(pushedOnApproach,actualBade) && pushedOnApproach.Clicks.Count(x=>x=="跟随首领")==2 &&
            pushedOnApproach.Clicks.LastIndexOf("跟随首领")<pushedOnApproach.Clicks.LastIndexOf("武学助手"),
            "芭德指挥坦克以后首次跟随被吹至14尺，在启用助手前再跟随到3尺");
        var nearPlayer=new Ui{Area="故城楼",StartingStage=8,Stage=8,Distance=2,AssistantOff=true,
            TargetAfterCommand="茸茸",ArrivalAssistantGaps=3};
        Require(BjxTenSoloTask.RunEncounter(nearPlayer,actualBade) && nearPlayer.Clicks.IndexOf("跟随首领")<nearPlayer.Clicks.IndexOf("开战") &&
            nearPlayer.Clicks.IndexOf("开战")<nearPlayer.Clicks.IndexOf("武学助手") && nearPlayer.Paths==1 && nearPlayer.ArrivalAssistantGaps==0,
            "满血芭德2尺已把本人作为目标，到场初帧助手被遮后复读关闭，再实名跟随、坦克先手及启用助手");
        var noTankAggro = new Ui { Area="故城楼", StartingStage=8, Stage=8, Distance=22, TargetAfterCommand="主角", EndAt=60000 };
        var pushedBade = new Ui { Area="故城楼", StartingStage=8, Stage=8, Travelling=true, Distance=12,
            TargetAfterCommand="茸茸", PushAfterBadeEngage=true, EndAt=6000 };
        Require(BjxTenSoloTask.RunEncounter(pushedBade,actualBade) && pushedBade.Paths==0 &&
            pushedBade.Clicks.Count(s=>s=="跟随首领")==2 && pushedBade.Clicks.Count(s=>s=="开战")==1 &&
            pushedBade.Distance==3, "芭德原地12尺由坦克先手，战中被吹至23尺重新跟随，回到3尺");
        Require(Refused(noTankAggro,actualBade) && noTankAggro.AssistantOff && noTankAggro.Clicks.Count(s=>s=="开战")==1 &&
            !noTankAggro.Clicks.Contains("跟随首领"),"芭德持续以本人为目标时不近身、不启用助手也不重复指挥");
        var lateSnake = new Ui { Area="故城楼", FollowTravelInjuries=1 };
        int lateChests=0;
        Require(BjxTenSoloTask.RunEncounter(lateSnake,campSpec,null,c=>lateChests++) && lateSnake.Paths==2 && lateChests==1 &&
            lateSnake.Clicks.Count(s=>s=="跟随首领")==2 && lateSnake.Clicks.Count(s=>s=="回营地休息")==1 &&
            lateSnake.Clicks.Count(s=>s=="开战")==1, "芭德已点跟随到四尺前重伤，切回任务核实进度，仅免费回营再接续");
        Require(Refused(noFreeCamp,campSpec) && noFreeCamp.Paths==1 && !noFreeCamp.Clicks.Contains("回营地休息"),
            "寻路重伤仅有原地疗伤或未核实免费回营时停止");
        var fightDeath = new Ui { Area="故城楼", DieInFight=true, InjuredWithOneHp=true };
        Require(Refused(fightDeath,campSpec) && fightDeath.Paths==1 && !fightDeath.Clicks.Contains("回营地休息"),
            "寻路重跑选项不在芭德开战后触发");
        CheckSwordTurn();
        CheckFineDistance();
        CheckOutsideTwenty();
        CheckTrackingEnlargement();
        CheckConditionalExit();
        CheckNearbyPath();
        CheckOrbitOpening();
        CheckSongquanOrbitStop();
        CheckBossTitleBorder();
        CheckFixedTrackingHud();
        CheckAdjacentOrbitReceipt();
        CheckProgressSuffix();
        CheckProgressIcon();
        CheckPortraitNames();
        CheckNonPortraitMenu();
        CheckJiulaoDirectory();
        if (HasFieldCrops) CheckSongquanAssistant();
        CheckColdSongquanFight();
        CheckHoverAssistant();
        CheckInvalidBossFraction();
        CheckOffsetRoster();
        CheckDeployedStamina();
        if (HasFieldCrops) CheckShenjianxinDeployment();
        CheckSummonNames();
        CheckMinimapFloors();
        CheckShortcutSlots();
        CheckPartyLabelOverlay();
        CheckTargetButtonCrop();
        CheckDirectorySearchBox();
        CheckInjuryMenu();
        CheckBoundedCampRecovery();
        CheckPathArrival();
        CheckRouteAfterStop();
        var injuredFrame = new BjxLoginFrame();
        injuredFrame.Texts.Add(new BjxLoginText {Text="橘子懒懒",X=198,Y=21,Width=98,Height=28});
        injuredFrame.Texts.Add(new BjxLoginText {Text="1/57126",X=208,Y=51,Width=84,Height=22});
        injuredFrame.Texts.Add(new BjxLoginText {Text="向营地休息",X=1712,Y=1014,Width=148,Height=40});
        injuredFrame.Texts.Add(new BjxLoginText {Text="原地疗伤",X=1562,Y=1018,Width=120,Height=34});
        injuredFrame.Texts.Add(new BjxLoginText {Text="你可以原地疗伤或回营地休息",X=1534,Y=831,Width=378,Height=34});
        using (var pixels = new System.Drawing.Bitmap(1920,1080))
        {
            Require(BjxTenSoloVision.Analyze(pixels,injuredFrame,"魏华",6,true).PlayerDead,
                "橘子懒懒1/57126，重伤说明和原地疗伤同屏即可识别本人重伤");
            injuredFrame.Texts.RemoveAt(injuredFrame.Texts.Count-1);
            Require(!BjxTenSoloVision.Analyze(pixels,injuredFrame,"魏华",6,true).PlayerDead,
                "只见1血和一个恢复按钮时继续等待完整证据");
        }
        var rear = new Ui { RearSeen = true, EndAt = 6000 };
        var conditional = DungeonEncounter.Parse(new JavaScriptSerializer().DeserializeObject(
            "{\"boss\":\"魏华\",\"areas\":[\"沉沙滩\"],\"mode\":\"stationary\",\"mode_without_mu\":\"rear\",\"cleared\":0,\"total\":9}"));
        var noMu = new Ui { RearSeen = true, EndAt = 6000 };
        var withMu = new Ui { MuInParty = true, EndAt = 6000 };
        Require(BjxTenSoloTask.RunEncounter(noMu, conditional) && noMu.Moves.SequenceEqual(new[] { 'A','D' }) &&
            BjxTenSoloTask.RunEncounter(withMu, conditional) && withMu.Moves.Count == 0,
            "魏华按实际出战名单选择近身背后或站桩，同一配置可跨角色复用");
        Require(BjxTenSoloTask.RunEncounter(rear, Spec("rear")) && rear.Moves.SequenceEqual(new[] { 'A', 'D' }) && rear.Stage == 1,
            "先验背、开战转向后重新站背并核对进度");
        var obscured = new Ui();
        Require(Refused(obscured, "rear") && !obscured.Commanded && obscured.Moves.Count == 0, "没有可辨识朝向时不移动、不开战");
        var ranged = new Ui { EndAt = 8000 };
        Require(BjxTenSoloTask.RunEncounter(ranged, Spec("ranged_15")) && ranged.Moves.SequenceEqual(new[] { 'S', 'A' }) &&
            ranged.Distance == 15 && ranged.Clicks.IndexOf("武学助手") > ranged.Clicks.IndexOf("开战"), "侠客开战、关闭助手、靠实名距离回读后退横移并保持十五尺");
        var noOff = new Ui { RefuseOff = true, EndAt = 90000 };
        Require(Refused(noOff, "ranged_15") && noOff.Moves.Count == 0 && noOff.Clicks.Count(x => x == "武学助手") == 1, "未确认关闭助手时不移动、不反复切换");
        var blocked = new Ui { NoMovementFeedback = true, EndAt = 90000 };
        Require(Refused(blocked, "ranged_15") && blocked.Moves.Count < 12, "距离无改善时有限次尝试后停止");
        var knocked = new Ui { KnockBack = true, EndAt = 12000 };
        Require(BjxTenSoloTask.RunEncounter(knocked, Spec("ranged_15")) &&
            knocked.Moves.SequenceEqual(new[] { 'S','A','D','A' }) && knocked.Distance == 15,
            "保持距离后受到击退，按先前横移的反方向缩距，再次进入范围停步");
        var idle = new Ui();
        Require(BjxTenSoloTask.RunEncounter(idle, Spec("stationary")) && idle.Commanded && idle.Keys == 0, "站桩路线完整回放");
        var orbit = new Ui();
        foreach (int rebound in new[]{9,25,26})
        {
            var pushed=new Ui {DistanceAfterLock=rebound};
            if (rebound<=25)
                Require(BjxTenSoloTask.RunEncounter(pushed,Spec("orbit")) && pushed.Commanded && pushed.Keys==1,
                    "近身后金锁回弹仍在旋转范围内十人实名开战 " + rebound);
            else Require(Refused(pushed,"orbit") && !pushed.Commanded && !pushed.Walking,"超出旋转距离拒绝下令");
        }
        Require(BjxTenSoloTask.RunEncounter(orbit, Spec("orbit")) && orbit.Commanded && orbit.Keys == 1 && !orbit.Walking, "旋转开战后按指定移动键恢复");
        var unknown = new Ui { HideWalkState = true };
        var brief = new Ui { BriefWalkingToast = true };
        Require(BjxTenSoloTask.RunEncounter(brief,Spec("orbit")) && brief.Keys == 1 && !brief.Walking,
            "短提示只在开关行走后的第一张对应画面出现，检查金锁与同名首领后才旋转，停步只按一次");
        Require(Refused(unknown, "orbit") && unknown.Commanded && unknown.Keys == 1, "开战后行走提示未确认，短按移动键中止");
        var noLock = new Ui { HideLock = true };
        Require(Refused(noLock, "orbit") && !noLock.Commanded && !noLock.Walking, "仅选中首领且挂锁未确认时不开战或前进");
        var lost = new Ui { LoseLock = true };
        Require(Refused(lost, "orbit") && lost.Keys == 1 && !lost.Walking, "战中丢失金色闭锁时中止自动前进");
        var noStop = new Ui { HideStop = true };
        Require(Refused(noStop, "orbit") && noStop.Keys == 1 && !noStop.Walking && noStop.Stage == 1, "无同本后续路线的独立任务保留一次停步，不再次开启行走");
        foreach (string situation in new[]{"首按已停","首按被遮挡且未停","无关闭回执","已在六阶段","错角色","错进度","副本外","重伤"})
        {
            var after=new Ui { Stage=6,Area="真如洞",Walking=true,StartingStage=5,BriefWalkingToast=true,ObscureFirstStop=true };
            var realm=new DungeonEncounter {Areas=new[]{"真如洞"},Total=9};
            if (situation=="首按被遮挡且未停") after.FirstKeyIgnored=true;
            if (situation=="无关闭回执") after.HideStop=true;
            if (situation=="已在六阶段") after.Walking=false;
            if (situation=="错进度") after.Stage=7;
            if (situation=="副本外") after.OutsideDuringTransit=true;
            if (situation=="重伤") after.Dead=after.InjuredWithOneHp=true;
            int collections=0, deferred=0;
            bool completed=false;
            try {
                BjxTenSoloTask.CompleteOrbitStop(after,realm,situation=="错角色" ? "他人" : "主角",6,'A',role=>{
                    if (after.RecheckedWalk || after.Keys!=1) throw new Exception("先按移动键再领具名掉落");
                    collections++;
                },p=>deferred=p);
                completed=true;
            } catch (InvalidOperationException){}
            bool eligible=situation=="首按已停" || situation=="首按被遮挡且未停" || situation=="无关闭回执" || situation=="已在六阶段";
            Require(completed==eligible && collections==(eligible?1:0) && deferred==(eligible?6:0) &&
                after.Keys==(eligible?1:0) && after.Clicks.Count==0,
                "六阶段按键后保留缺失提示，交原生目的地核验，全程不再开行走 "+situation);
        }
        var outside = new Ui { Area = "错误地域" };
        Require(Refused(outside, "stationary") && outside.Clicks.Count == 0, "错误地图不输入");
        var shortMap = Spec("stationary");
        shortMap.Areas = new[] { "人道" };
        var partialMap = new Ui { Area = "道" };
        Require(Refused(partialMap, shortMap) && partialMap.Clicks.Count == 0, "达摩洞短地名只读到道时不输入");
        var completeMap = new Ui { Area = "人道" };
        Require(BjxTenSoloTask.RunEncounter(completeMap, shortMap) && completeMap.Commanded, "达摩洞完整地名人道可接续");
        var skip = new Ui { Stage = 1 };
        Require(BjxTenSoloTask.RunEncounter(skip, Spec("orbit")) && skip.Paths == 0 && skip.Keys == 0, "进度已完成时跳过");
        var dead = new Ui { Dead = true };
        Require(Refused(dead, "stationary") && dead.Clicks.Count == 0, "本人死亡不启动");
        var dieInFight = new Ui { DieInFight = true };
        Require(Refused(dieInFight, "orbit") && dieInFight.Commanded && dieInFight.Keys == 0 && dieInFight.Stage == 0, "战斗中本人死亡中止且不向死亡角色发移动键");
        var injured = new Ui { DieInFight = true, InjuredWithOneHp = true };
        Require(Refused(injured, "orbit") && injured.Commanded && injured.Keys == 0 && injured.Stage == 0, "战中重伤保留 1 血时中止且不发送移动键");
        var switched = new Ui { SwitchedDuringFight = true };
        Require(Refused(switched, "stationary") && switched.Commanded && switched.Keys == 0 && switched.Stage == 0, "战斗中确实换名即停止");
        var automatic = new Ui { AlreadyHurt = true };
        Require(BjxTenSoloTask.RunEncounter(automatic, Spec("stationary")) && !automatic.Commanded && automatic.Paths == 1, "寻路自动接战后等进度");
        var enRoute = new Ui { KillDuringTravel = true };
        Require(BjxTenSoloTask.RunEncounter(enRoute, Spec("stationary")) && !enRoute.Commanded, "寻路途中确认过首领后进度增加");
        var noDamage = new Ui { KillDuringTravel = true, NoDamage = true };
        Require(Refused(noDamage, "stationary"), "只见剧情进度而首领未掉血不计击杀");
        var json = new JavaScriptSerializer();
        var path = DungeonEncounter.Parse(json.DeserializeObject("{\"areas\":[\"沉沙滩\"],\"cleared\":0,\"total\":9}"), "DungeonPath");
        var custom = new Ui();
        Require(BjxTenSoloTask.RunEncounter(custom, path) && custom.Clicks.SequenceEqual(new[] {"队伍","任务","寻路"}), "独立寻路先验满员再点击路线");
        var shortParty = new Ui { ShortParty = true };
        Require(Refused(shortParty, path) && shortParty.Paths == 0, "独立寻路缺人时不前往目标点");
        var wait = DungeonEncounter.Parse(json.DeserializeObject("{\"boss\":\"铁黎\",\"areas\":[\"沉沙滩\"],\"cleared\":0,\"total\":9}"), "DungeonVictory");
        var slow = new Ui { Travelling = true, AlreadyHurt = true, EndAt = 33000 };
        wait.CombatSeconds = 10;
        Require(BjxTenSoloTask.RunEncounter(slow, wait) && slow.Elapsed >= 33000, "具名首领持续掉血时可超过无进展时限");
        var stalled = new Ui { Travelling = true, NoDamage = true };
        Require(Refused(stalled, wait) && stalled.Elapsed < 12000, "长期无新伤害与进度时结束等待");
        custom.AlreadyHurt = true;
        int before = custom.Clicks.Count;
        Require(BjxTenSoloTask.RunEncounter(custom, wait) && custom.Clicks.Count == before, "独立判胜只观察具名首领掉血和进度");
        var hiddenQuest = new Ui { Party = true };
        Require(Refused(hiddenQuest, wait) && hiddenQuest.Clicks.Count == 0, "独立判胜在非追踪页不操作");
        var boundary = json.DeserializeObject("{\"dungeon\":\"敖龙岛\",\"areas\":[\"沉沙滩\"],\"total\":6}");
        Require(BjxTenSoloVision.DirectoryQuery("冰火岛·荒血路") == "荒血路" &&
            BjxTenSoloVision.DirectoryQuery("敖龙岛") == "敖龙岛", "带地域的长秘境名称使用完整短名作为查询词");
        var enter = DungeonEncounter.Parse(boundary, "DungeonEnter");
        foreach (string scene in new[]{"实读原角色","遮住召请","关闭后仍遮挡","人数变动","角色变动","回到户外","地图不符","非冷启动","退本节点"})
        {
            var oldPage=new TripUi { Page=scene=="遮住召请"?"遮住召请":"旧召请", Cleared=2,
                RosterCountChanges=scene=="人数变动", Role=scene=="角色变动"?"其他角色":"主角",
                Area=scene=="地图不符"?"其他秘境":"沉沙滩",
                AfterRosterClose=scene=="回到户外"?"户外":scene=="关闭后仍遮挡"?"旧召请":"在本" };
            var original=new DungeonTrip{Character=scene=="非冷启动"?"主角":null};
            original.Portrait.Bound="主角";
            if (scene=="地图不符") { oldPage.AtlasTrip=original; oldPage.AtlasName="其他秘境"; oldPage.TrackingOnly=true; }
            bool resumed=false,ok=false;
            try { ok=BjxTenSoloTask.RunDungeonBoundary(oldPage,scene=="退本节点"?DungeonEncounter.Parse(boundary,"DungeonExitQuota"):enter,
                original,false,(who,n,inside)=>resumed=who=="主角" && n==2 && inside); }
            catch (InvalidOperationException) {}
            bool shouldClose=scene!="遮住召请" && scene!="人数变动" && scene!="非冷启动" && scene!="退本节点";
            var actions=scene=="地图不符"?new[]{"关闭召请","关闭地图"}:shouldClose?new[]{"关闭召请"}:new string[0];
            Require(ok==(scene=="实读原角色") && resumed==ok &&
                oldPage.Clicks.SequenceEqual(actions),"冷启动遗留召请页："+scene);
        }
        var hudWithoutShortcuts = new TripUi { TrackingOnly=true,Cleared=2 };
        Require(BjxTenSoloTask.RunDungeonBoundary(hudWithoutShortcuts,enter,new DungeonTrip()) &&
            hudWithoutShortcuts.Page=="在本","角色、指定地图、退出及任务追踪证实入本，无可读召请快捷也可接续");
        var exit = DungeonEncounter.Parse(boundary, "DungeonExitQuota");
        var trips = new TripUi();
        var contexts = new DungeonTrips();
        var window = new IntPtr(101);
        var trip = contexts.Get(321, window);
        var previousEntry = new TripUi { Cleared = 2 };
        var resumeCases = new List<bool>();
        Action<string,int,bool> onResume = (who, stage, discover) => {
            Require(who == "主角" && stage == 2 && previousEntry.Page == "在本", "必须在重新进入指定副本后确认同一角色与通关进度");
            resumeCases.Add(discover);
        };
        var previousTrip = new DungeonTrip();
        BjxTenSoloTask.RunDungeonBoundary(previousEntry, enter, previousTrip, false, onResume);
        BjxTenSoloTask.RunDungeonBoundary(previousEntry, enter, previousTrip, false, onResume);
        Require(resumeCases.SequenceEqual(new[]{false, true}), "从户外返回仅可恢复显式待领取记录；本内接续可查具名可领取宝箱");
        Require(BjxTenSoloTask.RunDungeonBoundary(trips, enter, trip) && trips.Page=="在本" && trips.Query=="敖龙岛" &&
            trip.BeforeQuota==2000 && trip.BeforeHeld==1300, "从户外查额度后进入具名十人普通单人秘境");
        var cooling = new TripUi { TravelCooling = true };
        Require(BjxTenSoloTask.RunDungeonBoundary(cooling, enter, new DungeonTrip()) && cooling.Page=="在本" &&
            cooling.Clicks.Count(click => click == "单人前往") == 2 &&
            cooling.Messages.Any(m => m.Contains("保留除滞散")), "读出神行倒计时，保留道具，冷却后再次核对单人前往");
        int steps = trips.Clicks.Count;
        Require(BjxTenSoloTask.RunDungeonBoundary(trips, enter, trip) && trips.Clicks.Count==steps, "已在同一秘境按现有进度续跑");
        trips.Held += 260; trips.Quota -= 260;
        Require(BjxTenSoloTask.RunDungeonBoundary(trips, exit, contexts.Get(321, window)) && trips.Page=="户外" &&
            trips.Messages.Any(m=>m.Contains("2000 → 1740") && m.Contains("1300 → 1560")), "同一角色退本并复核持有和周额度两组差额");
        try { contexts.Get(321, new IntPtr(202)); throw new Exception("同一任务换窗口后仍然继续"); }
        catch (InvalidOperationException) { Require(true, "同一任务切换绑定窗口时中止"); }
        Require(contexts.Get(322, window).BeforeQuota == null, "同一窗口开始新任务时清空上一趟的余额");
        var zero = new TripUi { Quota=0 };
        var weeklyUi = new TripUi();
        var weeklyTrip = new DungeonTrip();
        Require(BjxTenSoloTask.RunDungeonBoundary(weeklyUi, enter, weeklyTrip, true), "周刷有额度时入本");
        weeklyUi.Quota = 0;
        Require(!BjxTenSoloTask.RunDungeonBoundary(weeklyUi, exit, weeklyTrip, true) && weeklyUi.Page == "户外",
            "退本核实额度归零时结束整条周刷路线");
        weeklyUi.Quota = 260;
        weeklyTrip = new DungeonTrip();
        Require(BjxTenSoloTask.RunDungeonBoundary(weeklyUi, enter, weeklyTrip, true) &&
            BjxTenSoloTask.RunDungeonBoundary(weeklyUi, exit, weeklyTrip, true), "实读仍有额度则继续，即使本次没有收益");
        Require(!BjxTenSoloTask.RunDungeonBoundary(zero, enter, new DungeonTrip()) && !zero.Clicks.Contains("菜单"), "周额归零不入本");
        var changedRole = new TripUi { Page="在本", Role="其他角色" };
        try { BjxTenSoloTask.RunDungeonBoundary(changedRole, exit, trip); throw new Exception("换角色后仍然退本"); }
        catch (InvalidOperationException) { Require(changedRole.Clicks.Count == 0, "退本前发现已切角色不点击"); }
    }
}

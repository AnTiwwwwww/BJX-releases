using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class DungeonPortrait
{
    internal string Bound, Pending, Expected;
}

internal sealed partial class BjxTenSoloFrame
{
    internal byte[] FirstRouteTerrain;
    internal string MapVerifiedDungeon;
    internal string Character;
    internal string[] MinimapLabels;
    internal BjxLoginText MainMenu, DungeonMenu, Directory, TeamTab, SearchField, SearchSubmit, NormalMode;
    internal BjxLoginText RewardRecord, CloseProgress, SoloEntry, EnterConfirm, MissingMapCancel, KeepCurrentRoster;
    internal BjxLoginText CancelTravelItem;
    internal int TravelCooldownSeconds;
    internal BjxLoginText DungeonExit, ExitConfirm, Summon, PathToNext, NpcTalk, Teleport;
    internal bool BadeDialogue, BadeFarewell, BadeLeftCombat;
    internal bool? PortraitInCombat;
    internal bool LeiyuArea, RaidProgressVisible;
    internal int? BossesDefeated;
}

internal sealed partial class DungeonTrip
{
    internal string MapProofRole;
    internal int MapProofProgress;
    internal DateTime MapProofUntil;

    internal void ApplyMapProof(BjxTenSoloFrame frame, DateTime now)
    {
        if (MapProofRole == null) return;
        if (now > MapProofUntil || frame.PlayerDead || BjxTenSoloTask.IsMain(frame) ||
            frame.Character != null && frame.Character != MapProofRole ||
            frame.BossesDefeated.HasValue && frame.BossesDefeated.Value != MapProofProgress)
        {
            MapProofRole = null;
            return;
        }
        if (frame.Character == MapProofRole && frame.DungeonExit != null && frame.PlayerHealth > 1 &&
            frame.BossesDefeated == MapProofProgress) frame.MapVerifiedDungeon = "一之窟";
    }
}

internal static partial class BjxTenSoloVision
{
    internal static bool? ReadPortraitCombat(Bitmap image)
    {
        if (image.Width!=1920 || image.Height!=1080) return null;
        var leftTip=image.GetPixel(37,72);
        var rightTip=image.GetPixel(50,72);
        var cross=image.GetPixel(44,79);
        var leftHilt=image.GetPixel(36,87);
        var rightHilt=image.GetPixel(52,87);
        Func<Color,bool> blade=p=>p.R>=215 && p.G>=185 && p.B>=185 && Math.Abs(p.G-p.B)<=24;
        Func<Color,bool> hilt=p=>p.R>=155 && p.R-p.G>=36 && p.R-p.B>=32 && Math.Abs(p.G-p.B)<=28;
        if (blade(leftTip) && blade(rightTip) && blade(cross) && cross.R-cross.G>=18 && hilt(leftHilt) && hilt(rightHilt))
            return true;
        if (blade(leftTip) || blade(rightTip) || hilt(leftHilt) || hilt(rightHilt)) return null;
        // With the swords gone, the teal portrait ornament shows through both the blade and the grip.
        Func<Color,bool> teal=p=>p.G-p.R>=17 && p.B-p.R>=18;
        var lowerWing=image.GetPixel(53,88);
        return teal(rightTip) && teal(image.GetPixel(52,80)) && teal(lowerWing) &&
            lowerWing.G-image.GetPixel(44,86).G>=25 ? (bool?)false : null;
    }

    internal static byte[] ReadFirstRouteTerrain(Bitmap image)
    {
        if (image.Width!=1920 || image.Height!=1080) return null;
        var samples=new List<byte>(60);
        for (int dy=-42;dy<=42;dy+=12)
            for (int dx=-42;dx<=42;dx+=12)
            {
                if (Math.Abs(dx)<=6 && Math.Abs(dy)<=6) continue;
                var p=image.GetPixel(1780+dx,103+dy);
                samples.Add((byte)((3*p.R+6*p.G+p.B)/10));
            }
        return samples.Max()-samples.Min()>=28 ? samples.ToArray() : null;
    }
    internal static void ReadTaijiMap(Bitmap pixels,BjxLoginFrame words,BjxTenSoloFrame map)
    {
        if (!map.AtlasPanelOpen || pixels.Width!=1920 || pixels.Height!=1080 || !AtlasToolbar(words) ||
            Find(words,"太极宫",25,34,226,355)==null) return;
        map.AtlasDungeon="太极宫";
        if (FindRaid(words,new Regex(@"^1\s*[-－]\s*邢廷恩$"),1020,845,1375,947)!=null &&
            Find(words,"追踪",1035,945,1250,1038)!=null)
            map.XingAutoPath=Find(words,"自动寻路",1240,945,1470,1038);
        // The gold rim and the two orange sides identify the marker at the default map scale.
        Func<int,int,bool> gold=(x,y)=>{ var p=pixels.GetPixel(x,y); return p.R>220 && p.G>175 && p.G-p.B>48; };
        Func<int,bool> orange=x=>{ var p=pixels.GetPixel(x,951); return p.R-p.G>50 && p.G-p.B>38; };
        if (gold(942,951) && gold(978,951) && gold(960,963) && orange(950) && orange(970))
            map.XingMarker=Point(words,"首关地图标记",960,951);
    }

    internal static int? WeeklyTravelSeconds(BjxLoginFrame words)
    {
        if (Find(words,"神行",1560,846,1662,889)==null) return null;
        var timer=FindRaid(words,new Regex(@"^([1-9][0-9]?)\s*\.?\s*([ms])$"),1560,796,1662,854);
        if (timer==null) return null;
        int value=Int32.Parse(Regex.Match(timer.Text,"[0-9]+").Value,CultureInfo.InvariantCulture);
        return timer.Text.EndsWith("m") ? 60*value : value;
    }

    internal static bool AtlasPanel(BjxLoginFrame frame)
    {
        return frame.Texts.Any(t => t.Window == frame.Window && t.X >= 1540 && t.X < 1650 && t.Y >= 85 && t.Y < 154 &&
            Regex.IsMatch(t.Text, @"^常用神行地图\s*(?:[（(]\s*[0-5]\s*/\s*5\s*[)）])?\s*$")) ||
            AtlasToolbar(frame) && frame.Texts.Any(t => t.Window == frame.Window && t.X >= 1540 && t.X < 1640 &&
                t.Y >= 180 && t.Y < 325 && (t.Text == "前往世界地图添加您常" || t.Text == "用的神行地图。"));
    }

    private static bool AtlasToolbar(BjxLoginFrame frame)
    {
        return frame.Texts.Any(t => t.Window == frame.Window && t.Text == "搜索" && t.X >= 1560 && t.X < 1650 && t.Y >= 30 && t.Y < 87) &&
            frame.Texts.Any(t => t.Window == frame.Window && t.Text == "显示" && t.X >= 1650 && t.X < 1740 && t.Y >= 30 && t.Y < 87);
    }

    internal static BjxLoginText AtlasClose(BjxLoginFrame frame)
    {
        if (!AtlasPanel(frame) || !AtlasToolbar(frame)) return null;
        var close = frame.Texts.Where(t => t.Window == frame.Window && (t.Text == "X" || t.Text == "×" || t.Text == "✕") &&
            t.X >= 1800 && t.X < 1860 && t.Y >= 4 && t.Y < 49 && t.Width >= 30 && t.Width < 75 &&
            t.Height >= 22 && t.Height < 71).Take(2).ToArray();
        return close.Length == 1 ? close[0] : null;
    }

    private static bool AtlasLandmarks(BjxLoginFrame frame, bool completeTitle)
    {
        Func<string,int,int,int,int,bool> label = (name,x,y,width,height) => frame.Texts.Any(t =>
            t.Window == frame.Window && t.X >= x && t.X < x+width && t.Y >= y && t.Y < y+height &&
            t.Text.Trim('[',']','【','】') == name);
        // Five map landmarks retain their relative geography while the sidebar finishes opening.
        bool camp = label("梭梭林营地",1110,130,155,90);
        var rooms = new[] { label("故城楼",560,160,140,115), label("七宝台",570,548,160,150),
            label("无常窟",790,290,120,114), label("行苦窟",1112,420,145,120), label("宝光岩",1000,205,150,105) };
        return completeTitle ? camp || rooms.Any(value => value) : camp && rooms.Count(value => value) >= 3;
    }

    internal static bool YizhiAtlas(BjxLoginFrame frame)
    {
        return AtlasPanel(frame) && AtlasLandmarks(frame,false);
    }

    internal static bool YizhiAtlasFromImage(BjxLoginFrame frame, Bitmap image)
    {
        if (!AtlasPanel(frame)) return false;
        if (AtlasLandmarks(frame,false)) return true;
        if (image.Width != 1920 || image.Height != 1080) return false;
        var titles = frame.Texts.Where(t => t.Window == frame.Window && t.X >= 70 && t.X <= 116 &&
            t.Y >= 88 && t.Y <= 175 && t.Width >= 41 && t.Width <= 102 && t.Y+t.Height >= 270 &&
            t.Y+t.Height <= 320 && (t.Text == "一之窟" || t.Text == "之窟")).ToArray();
        if (titles.Length != 1 || !AtlasLandmarks(frame,true)) return false;
        if (titles[0].Text == "一之窟") return true;
        // The game draws 一 as a single pale horizontal stroke. Compare to all four surrounding margins.
        int completeRows = 0;
        for (int y = 118; y <= 122; y += 2)
        {
            int stroke = 0;
            int sides = Math.Max(image.GetPixel(67,y).G,image.GetPixel(161,y).G);
            for (int x = 75; x <= 150; x += 5)
            {
                int surrounding = Math.Max(sides,Math.Max(image.GetPixel(x,y-8).G,image.GetPixel(x,y+8).G));
                if (image.GetPixel(x,y).G-surrounding > 16) stroke++;
            }
            if (stroke >= 14) completeRows++;
        }
        return completeRows >= 2;
    }
}

internal static partial class BjxTenSoloTask
{
    internal delegate string FightBoss(IBjxTenSoloUi ui, string character, string[] companions, out BattleFailure failure);

    internal sealed class Raid
    {
        internal readonly string Name, Mode;
        internal readonly int BossCount;
        internal readonly Func<IBjxTenSoloUi, string, BjxTenSoloFrame> Enter;
        internal readonly Func<BjxTenSoloFrame, bool> InRaid;
        internal readonly IReadOnlyList<Target> Targets;

        internal Raid(string name, string mode, int bossCount, Func<IBjxTenSoloUi, string, BjxTenSoloFrame> enter,
            Func<BjxTenSoloFrame, bool> inRaid, params Target[] targets)
        {
            Name = name;
            Mode = mode;
            BossCount = bossCount;
            Enter = enter;
            InRaid = inRaid;
            Targets = Array.AsReadOnly(targets);
        }
    }

    internal sealed class Target
    {
        internal readonly string Name;
        internal readonly int PriorVictories;
        internal readonly FightBoss Fight;

        internal Target(string name, int priorVictories, FightBoss fight)
        {
            Name = name;
            PriorVictories = priorVictories;
            Fight = fight;
        }
    }

    internal static readonly Raid Leiyu = new Raid("雷域大泽", "10 人普通单人模式", 6, EnterLeiyu, frame => frame.LeiyuArea,
        new Target("巨型尖吻凤", 0, FollowLeiyuRoute));
    private static readonly Raid[] VerifiedRaids = { Leiyu };
    private static readonly Raid[] PilotRaids = { Leiyu };

    private static BjxTenSoloFrame EnterLeiyu(IBjxTenSoloUi ui, string character)
    {
        return EnterNamedRaid(ui, character, "雷域大泽", 6, f => f.LeiyuArea, true);
    }

    private static BjxTenSoloFrame EnterNamedRaid(IBjxTenSoloUi ui, string character, string dungeon, int total,
        Func<BjxTenSoloFrame, bool> inRaid, bool verifyLeiyuRecord)
    {
        BjxTenSoloFrame world = WaitFor(ui, frame => character != null && IsMain(frame) && frame.MainMenu != null && frame.Character == character);
        if (world == null) throw new InvalidOperationException("入本前无法确认秘境外主界面和当前角色");
        ui.Click(world.MainMenu);
        ClickRaidStep(ui, frame => frame.DungeonMenu, "菜单中的秘境入口");
        ClickRaidStep(ui, frame => frame.Directory, "大侠之路的秘境大全");
        BjxTenSoloFrame directory = WaitFor(ui, frame => frame.TeamTab != null);
        if (directory == null) throw new InvalidOperationException("无法确认秘境大全中的团队秘境选项");
        if (directory.SearchField == null) ui.Click(directory.TeamTab);
        BjxTenSoloFrame team = WaitFor(ui, frame => frame.SearchField != null);
        if (team == null) throw new InvalidOperationException("无法确认已切换至团队秘境与秘境名称输入框");
        ui.Fill(team.SearchField, BjxTenSoloVision.DirectoryQuery(dungeon));
        ClickRaidStep(ui, frame => frame.SearchSubmit, dungeon + "搜索框和放大镜");
        ClickRaidStep(ui, frame => frame.NormalMode, "搜索结果中的" + dungeon + " 10 人普通选项");
        if (verifyLeiyuRecord)
        {
            ClickRaidStep(ui, frame => frame.RewardRecord, "雷域大泽 10 人普通的领奖记录");
            ClickRaidStep(ui, frame => frame.CloseProgress, "首领击伤进度的老一巨型尖吻凤");
        }
        ClickRaidStep(ui, frame => frame.SoloEntry, dungeon + " 10 人普通的单人前往");
        BjxTenSoloFrame confirmation = WaitFor(ui, frame => frame.EnterConfirm != null || frame.MissingMapCancel != null ||
            frame.CancelTravelItem != null);
        if (confirmation != null && confirmation.CancelTravelItem != null)
        {
            ui.Click(confirmation.CancelTravelItem);
            ui.Log("BJX 副本脚本保留除滞散，等待神行冷却 " + confirmation.TravelCooldownSeconds + " 秒后重试");
            ui.Delay((confirmation.TravelCooldownSeconds + 2) * 1000);
            ClickRaidStep(ui, frame => frame.SoloEntry, dungeon + "冷却结束后的单人前往");
            confirmation = WaitFor(ui, frame => frame.EnterConfirm != null || frame.MissingMapCancel != null);
        }
        if (confirmation == null) throw new InvalidOperationException("无法确认" + dungeon + " 10 人普通单人入本对话");
        if (confirmation.MissingMapCancel != null)
        {
            ui.Click(confirmation.MissingMapCancel);
            throw new InvalidOperationException(dungeon + "的地图资源尚待在游戏内下载");
        }
        ui.Click(confirmation.EnterConfirm);

        BjxTenSoloFrame lastEntry = null;
        Func<BjxTenSoloFrame, bool> entered = frame => {
            lastEntry = frame;
            return inRaid(frame) && frame.BossesDefeated.HasValue && frame.Character == character && frame.PlayerHealth > 0 && !frame.PlayerDead &&
                (verifyLeiyuRecord ? frame.Summon != null || frame.ShortcutPanelEntry != null :
                    frame.DungeonExit != null && (frame.RaidProgressVisible || frame.PathToNext != null || frame.Summon != null || frame.ShortcutSwitch != null));
        };
        BjxTenSoloFrame instance = WaitFor(ui, frame => entered(frame) || frame.KeepCurrentRoster != null, 90);
        if (instance != null && instance.KeepCurrentRoster != null)
        {
            ui.Log("BJX 十人单刷已核对自动配置询问，保留当前助战阵容");
            ui.Click(instance.KeepCurrentRoster);
            instance = WaitFor(ui, entered, 30);
        }
        if (instance == null) throw new InvalidOperationException("无法确认同一角色已进" + dungeon + "或退本，停止整条队列" + DungeonHudEvidence(lastEntry));
        ui.Log("BJX 十人单刷已核对" + dungeon + " 10 人普通单人模式，通关进度 " + instance.BossesDefeated + "/" + total);
        return instance;
    }

    private static string DungeonHudEvidence(BjxTenSoloFrame f)
    {
        if (f == null) return "（未取得画面）";
        string area = String.Join("、",f.MinimapLabels ?? new string[0]);
        return "（角色 " + (f.Character ?? "未读到") + "，气血 " + (f.PlayerHealth.HasValue ? f.PlayerHealth.ToString() : "未读到") +
            "，小地图 " + (area.Length>0 ? area : "未读到") + "，退出 " + (f.DungeonExit!=null ? "已识别" : "未识别") +
            "，进度 " + (f.BossesDefeated.HasValue ? f.BossesDefeated.ToString() : "未读到") +
            "，寻路 " + (f.PathToNext!=null ? "已识别" : "未识别") + "，召请 " + (f.Summon!=null ? "已识别" : "未识别") + "）";
    }

    private static string FollowLeiyuRoute(IBjxTenSoloUi ui, string character, string[] companions, out BattleFailure failure)
    {
        failure = BattleFailure.None;
        BjxTenSoloFrame start = WaitFor(ui, frame => frame.PathToNext != null && frame.BossesDefeated == 0 && frame.Character == character);
        if (start == null) return "无法确认巨型尖吻凤前的游戏寻路入口";
        ui.Click(start.PathToNext);
        BjxTenSoloFrame npc = WaitFor(ui, frame => frame.NpcTalk != null && frame.Character == character, 60);
        if (npc == null) return "寻路后未确认衣旎的互动入口";
        ui.Log("BJX 十人单刷已沿游戏内寻路到达衣旎");
        BjxTenSoloFrame dialog = AwaitLeiyuTeleport(ui, npc, character);
        if (dialog == null) return "无法确认衣旎传送至巨型尖吻凤的对话选项";
        ui.Log("BJX 十人单刷已确认衣旎传送至巨型尖吻凤的选项");
        ui.Click(dialog.Teleport);
        return FightLeiyuBoss(ui, character, companions, out failure);
    }

    private static BjxTenSoloFrame AwaitLeiyuTeleport(IBjxTenSoloUi ui, BjxTenSoloFrame frame, string character)
    {
        DateTime deadline = ui.Now.AddSeconds(90);
        DateTime nextInteraction = ui.Now;
        int interactions = 0;
        do
        {
            if (frame.Teleport != null) return frame;
            if (frame.NpcTalk != null && frame.Character == character && ui.Now >= nextInteraction)
            {
                ui.Click(frame.NpcTalk);
                ui.Log("BJX 十人单刷已点击衣旎互动入口，第 " + ++interactions + " 次");
                nextInteraction = ui.Now.AddSeconds(12);
            }
            ui.Delay(250);
            frame = Capture(ui);
        } while (ui.Now < deadline);
        return null;
    }

    private static BattleFailure ExitRaid(IBjxTenSoloUi ui, string character, BattleFailure failure, Func<BjxTenSoloFrame, bool> inRaid,
        bool waitForTransition=false)
    {
        Func<BjxTenSoloFrame, bool> hasExit = frame => frame.PlayerHealth > 0 && inRaid(frame) && frame.DungeonExit != null;
        BjxTenSoloFrame instance;
        if (failure == BattleFailure.PlayerDeath) instance = RevivePlayer(ui, character, hasExit);
        else
        {
            CloseLeiyuShortcutPanel(ui, character);
            instance = WaitFor(ui, frame => frame.Character == character && (hasExit(frame) || frame.PlayerDead));
            if (instance != null && instance.PlayerDead)
            {
                failure = BattleFailure.PlayerDeath;
                instance = RevivePlayer(ui, character, hasExit);
            }
        }
        if (instance == null) throw new InvalidOperationException("无法确认当前秘境的退出入口，停止整条队列");
        if (IsMain(instance)) return failure;
        var stage = instance.BossesDefeated;
        var observed = instance;
        var deadline = ui.Now.AddSeconds(90);
        var nextAttempt = ui.Now;
        int attempts = 0;
        do
        {
            if (IsMain(observed) && observed.Character == character) return failure;
            if (attempts < 5 && ui.Now >= nextAttempt && (attempts == 0 ||
                (stage.HasValue && observed.BossesDefeated == stage && observed.Character == character && hasExit(observed))))
            {
                if (attempts > 0) ui.Log("BJX 仍在同一秘境进度 " + stage + "，重新点击退出并确认");
                ui.Click(observed.DungeonExit);
                var confirmation = WaitFor(ui, f => {
                    if (f.Character!=null && f.Character!=character) throw new InvalidOperationException("退本确认期间角色已改变");
                    return f.ExitConfirm!=null || waitForTransition && f.Character==character && IsMain(f);
                });
                if (confirmation!=null && confirmation.ExitConfirm!=null) ui.Click(confirmation.ExitConfirm);
                else if (confirmation!=null) return failure;
                else if (!waitForTransition) throw new InvalidOperationException("无法确认离开当前秘境对话，停止整条队列");
                attempts++;
                nextAttempt = ui.Now.AddSeconds(15);
            }
            ui.Delay(250);
            observed = Capture(ui);
        } while (ui.Now < deadline);
        throw new InvalidOperationException("无法确认同一角色已退本，停止整条队列");
    }

    private static BjxTenSoloFrame RevivePlayer(IBjxTenSoloUi ui, string character, Func<BjxTenSoloFrame, bool> hasExit)
    {
        BjxTenSoloFrame dead = WaitFor(ui, frame => frame.Character == character && frame.PlayerDead && frame.ReturnToCity != null, 15);
        if (dead == null) throw new InvalidOperationException("本人死亡后无法确认回城复活入口，停止整条队列");
        ui.Log("BJX 十人单刷已确认角色本人死亡，点击回城复活");
        ui.Click(dead.ReturnToCity);
        BjxTenSoloFrame alive = WaitFor(ui, frame => frame.Character == character && frame.PlayerHealth > 0 &&
            (IsMain(frame) || hasExit(frame)), 90);
        if (alive == null) throw new InvalidOperationException("无法确认同一角色已复活并退本，停止整条队列");
        return alive;
    }

    private static void ClickRaidStep(IBjxTenSoloUi ui, Func<BjxTenSoloFrame, BjxLoginText> target, string description)
    {
        BjxTenSoloFrame observed = WaitFor(ui, frame => target(frame) != null);
        if (observed == null) throw new InvalidOperationException("无法确认" + description);
        ui.Click(target(observed));
    }
}

internal static partial class BjxTenSoloVision
{
    private const string ProgressText = @"通关进度\s*([0-9]{1,2})\s*/\s*([1-9][0-9]?)\z";
    private static readonly Regex InstanceProgress = new Regex(@"\A" + ProgressText);
    private static readonly Regex ScriptProgress = new Regex(@"\A[￥¥]?\s*" + ProgressText);
    // Full-screen OCR sometimes merges the decorative icon immediately left of the text into this row.
    private static readonly Regex ScriptProgressIcon = new Regex(@"\A[^\s0-9/]{1,2}\s*" + ProgressText);
    private static readonly Regex JoinedScriptProgress = new Regex(@"\A[￥¥]?\s*通关进度\s*([0-9]{3,5})\z");
    private static readonly Regex ScriptProgressSuffix = new Regex(@"\A进度\s*[:：]?\s*([0-9]{1,2})\s*/\s*([1-9][0-9]?)\z");
    private static readonly Regex OwnHealth = new Regex(@"\A([0-9]{1,9})/[0-9]{1,9}\z");
    private static readonly Regex EnterSolo = new Regex(@"\A当前正在以单人模式进入\s*10\s*人普通雷域大泽\s*[,，]\s*是否立即传入[?？]\z");
    private static readonly Regex DownloadLeiyu = new Regex(@"\A前往[\[【]雷域大泽[\]】]需要下载地图资源文件");

    private static readonly Regex TeleportToLeiyuBoss = new Regex(@"\A衣旎\s*[,，]\s*送我到巨型尖吻凤面(?:前)?[.…。 ]*\z");

    internal static bool HasLeiyuArea(BjxLoginFrame frame)
    {
        return Find(frame, "迷雾沼泽", 1715, 147, 1841, 185) != null;
    }

    internal static bool HasCompleteScriptArea(BjxLoginFrame frame, string[] areas)
    {
        return frame.Texts.Any(t => Inside(frame,t,1705,147,1850,185) && areas.Contains(t.Text) &&
            !areas.Any(area => area.Length > t.Text.Length && area.StartsWith(t.Text, StringComparison.Ordinal)));
    }

    internal static void RecheckPaleMap(BjxLoginFrame frame,string[] areas,Func<int,int,IEnumerable<BjxLoginText>> read)
    {
        if (HasCompleteScriptArea(frame,areas)) return;
        Func<BjxLoginText,bool> allowed = t => Inside(frame,t,1705,147,1850,185) && areas.Contains(t.Text) &&
            !areas.Any(area => area.Length > t.Text.Length && area.StartsWith(t.Text,StringComparison.Ordinal));
        var first = read(2,2).Where(allowed).Take(2).ToArray();
        if (first.Length != 1) return;
        var second = read(3,4).Where(allowed).Take(2).ToArray();
        if (second.Length != 1) return;
        if (second[0].Text != first[0].Text)
        {
            if (!areas.Contains("涅槃窟") || first[0].Text != "湿樂窟" || second[0].Text != "涅樂窟") return;
            var confirm = read(3,3).Where(allowed).Take(2).ToArray();
            if (confirm.Length != 1 || (confirm[0].Text != first[0].Text && confirm[0].Text != second[0].Text) ||
                Math.Abs(confirm[0].X + confirm[0].Width/2 - first[0].X - first[0].Width/2) > 6 ||
                Math.Abs(confirm[0].Y + confirm[0].Height/2 - first[0].Y - first[0].Height/2) > 4) return;
            ReplaceNearbyReading(frame,confirm[0]);
            return;
        }
        ReplaceNearbyReading(frame,first[0]);
    }

    internal static void RecheckNirvanaMap(BjxLoginFrame frame,string[] areas,Func<int,int,IEnumerable<BjxLoginText>> read)
    {
        const string observed = "涅樂窟";
        if (!areas.Contains("涅槃窟") || !areas.Contains(observed) || HasCompleteScriptArea(frame,areas) ||
            Find(frame,"退出",1618,51,1704,100)==null) return;
        Func<int,int,BjxLoginText> label = (scale,radius) => {
            var words = read(scale,radius).Where(t => Inside(frame,t,1705,147,1850,185)).Take(2).ToArray();
            return words.Length == 1 ? words[0] : null;
        };
        var first=label(2,12);
        if (first==null || (first.Text!=observed && first.Text!="涅楽窟")) return;
        // In the combat HUD the 3x crop preserves 楽. Choose its second read from the
        // first spelling, and require agreement before mapping it to the declared area.
        bool variant=first.Text=="涅楽窟";
        var second=variant ? label(3,11) : label(4,6);
        if (second==null || second.Text!=first.Text || Math.Abs(first.X+first.Width/2-second.X-second.Width/2)>6 ||
            Math.Abs(first.Y+first.Height/2-second.Y-second.Height/2)>4) return;
        ReplaceNearbyReading(frame,variant ? new BjxLoginText {Text="涅槃窟",Window=first.Window,
            X=first.X,Y=first.Y,Width=first.Width,Height=first.Height} : first);
    }

    internal static Bitmap SharpenMapLabel(Bitmap source,int scale,int radius)
    {
        int w = 164*scale, h = 32*scale;
        using (var box = new Bitmap(w,h))
        using (var g = Graphics.FromImage(box))
        {
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(source,new Rectangle(0,0,w,h),1700,153,164,32,GraphicsUnit.Pixel);
            var padded = new Bitmap(w+24,h+24);
            for (int y=0; y<h; y++)
                for (int x=0; x<w; x++)
                {
                    Color center=box.GetPixel(x,y), east=box.GetPixel(Math.Min(w-1,x+radius),y), west=box.GetPixel(Math.Max(0,x-radius),y);
                    Color north=box.GetPixel(x,Math.Max(0,y-radius)), south=box.GetPixel(x,Math.Min(h-1,y+radius));
                    padded.SetPixel(x+12,y+12,Color.FromArgb(
                        SharpenChannel(center.R,east.R+west.R+north.R+south.R), SharpenChannel(center.G,east.G+west.G+north.G+south.G),
                        SharpenChannel(center.B,east.B+west.B+north.B+south.B)));
                }
            return padded;
        }
    }

    private static int SharpenChannel(int center,int neighbors)
    {
        return Math.Max(0,Math.Min(255,center+2*(center-neighbors/4)));
    }

    internal static BjxLoginText FindScriptProgressIcon(BjxLoginFrame frame)
    {
        return FindRaid(frame, ScriptProgressIcon, 73, 157, 337, 217);
    }

    internal static bool HasTrackingHud(BjxLoginFrame frame)
    {
        return DungeonExitLabel(frame)!=null && Find(frame,"寻路至下个目标点",77,203,361,265)!=null &&
            frame.Texts.Any(t=>Inside(frame,t,73,157,337,217) && t.Text.Contains("通关进度"));
    }

    internal static bool HasCaveEndingHud(BjxLoginFrame frame)
    {
        if (!HasTrackingHud(frame)) return false;
        var progress=FindRaid(frame,ScriptProgress,73,157,337,217);
        if (progress==null) return false;
        var match=ScriptProgress.Match(progress.Text);
        return match.Groups[1].Value=="9" && match.Groups[2].Value=="9";
    }

    internal static BjxLoginText DungeonExitLabel(BjxLoginFrame frame)
    {
        return Find(frame,"退出",1618,51,1704,100);
    }

    internal static void RecheckDungeonExit(BjxLoginFrame frame, Func<IEnumerable<BjxLoginText>> read, Action readWhite)
    {
        if (DungeonExitLabel(frame)!=null) return;
        var words=read().Where(t=>t.Text=="退出" && Inside(frame,t,1618,51,1704,100)).Take(2).ToArray();
        if (words.Length==1) ReplaceNearbyReading(frame,words[0]);
        else if (words.Length==0) readWhite();
    }

    internal static void RecheckFixedTracking(BjxLoginFrame frame,BjxLoginText hint,Func<IEnumerable<BjxLoginText>> readText,
        Func<IEnumerable<BjxLoginText>> readFraction)
    {
        if (frame.Texts.Any(t=>Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text))) return;
        var rows=readText().Where(t=>Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text)).Take(2).ToArray();
        if (rows.Length!=1) return;
        var row=ScriptProgress.Match(rows[0].Text);
        if (hint!=null)
        {
            var first=ScriptProgressIcon.Match(hint.Text);
            if (!first.Success || first.Groups[1].Value!=row.Groups[1].Value || first.Groups[2].Value!=row.Groups[2].Value) return;
        }
        var tails=readFraction().Where(t=>Inside(frame,t,215,172,270,207)).Select(t=>new{Word=t,
            Value=Regex.Match(t.Text.Trim(),@"\A([0-9]{1,2})\s*/\s*([1-9][0-9]?)\z")}).Where(a=>a.Value.Success).Take(2).ToArray();
        if (tails.Length!=1 || Math.Abs(tails[0].Word.Y+tails[0].Word.Height/2-rows[0].Y-rows[0].Height/2)>10 ||
            row.Groups[1].Value!=tails[0].Value.Groups[1].Value || row.Groups[2].Value!=tails[0].Value.Groups[2].Value) return;
        ReplaceNearbyReading(frame,rows[0]);
    }

    internal static void ReadScriptTracking(BjxLoginFrame frame, Action enlarge, Func<IEnumerable<BjxLoginText>> readRow)
    {
        Func<BjxLoginText,bool> valid = t => Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text);
        var before = frame.Texts.Where(valid).Take(2).ToArray();
        enlarge();
        if (before.Length != 1) return;
        var after = frame.Texts.Where(valid).ToArray();
        if (after.Length == 0) { frame.Texts.Add(before[0]); return; }
        Func<BjxLoginText,string> fraction = t => {
            var m = ScriptProgress.Match(t.Text);
            return m.Groups[1].Value + "/" + m.Groups[2].Value;
        };
        if (after.Length == 1 && fraction(after[0]) == fraction(before[0])) return;
        var independent = readRow().Where(valid).Take(2).ToArray();
        frame.Texts.RemoveAll(t => valid(t));
        if (independent.Length == 1 && (fraction(independent[0]) == fraction(before[0]) ||
            after.Any(t => fraction(t)==fraction(independent[0])))) frame.Texts.Add(independent[0]);
    }

    internal static void RecheckScriptProgressIcon(BjxLoginFrame frame, BjxLoginText hint, Func<IEnumerable<BjxLoginText>> read,
        Func<IEnumerable<BjxLoginText>> stopRow=null)
    {
        if (hint == null) return;
        var expected = ScriptProgressIcon.Match(hint.Text);
        var existing=frame.Texts.Where(t=>Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text)).ToArray();
        if (existing.Length==1)
        {
            var progress=ScriptProgress.Match(existing[0].Text);
            if (progress.Groups[1].Value==expected.Groups[1].Value && progress.Groups[2].Value==expected.Groups[2].Value) return;
        }
        foreach(var previous in existing) frame.Texts.Remove(previous);
        Func<BjxLoginText,bool> sameRow=t=>Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text) &&
            Math.Abs(t.Y+t.Height/2-hint.Y-hint.Height/2)<=10;
        var readings=read().Where(sameRow).Take(2).ToArray();
        if (readings.Length==0 && existing.Length==0 && stopRow!=null)
            readings=stopRow().Where(t=>Inside(frame,t,113,165,274,211) && sameRow(t)).Take(2).ToArray();
        if (readings.Length != 1) return;
        var actual = ScriptProgress.Match(readings[0].Text);
        if (actual.Groups[1].Value == expected.Groups[1].Value && actual.Groups[2].Value == expected.Groups[2].Value)
            frame.Texts.Add(readings[0]);
    }

    internal static void AddScriptProgressSuffix(BjxLoginFrame frame, Func<IEnumerable<BjxLoginText>> readSuffix)
    {
        var line = frame.Texts.Where(t => Inside(frame, t, 73, 157, 337, 217)).ToArray();
        if (line.Any(t => ScriptProgress.IsMatch(t.Text))) return;
        var joined = line.Where(t => JoinedScriptProgress.IsMatch(t.Text)).ToArray();
        if (joined.Length != 1) return;

        // At 甘露门 the full line can read 通关进度276 while its right half clearly reads 进度2/6.
        var label = joined[0];
        var parts = readSuffix().Where(t => Inside(frame, t, 175, 169, 277, 208) &&
            Math.Abs(t.Y + t.Height / 2 - label.Y - label.Height / 2) <= 10 && ScriptProgressSuffix.IsMatch(t.Text)).ToArray();
        if (parts.Length != 1) return;
        var fraction = ScriptProgressSuffix.Match(parts[0].Text);
        string cleared = fraction.Groups[1].Value, total = fraction.Groups[2].Value;
        if (JoinedScriptProgress.Match(label.Text).Groups[1].Value != cleared + "7" + total) return;
        frame.Texts.Add(new BjxLoginText {
            Window = label.Window, X = label.X, Y = label.Y, Width = label.Width, Height = label.Height,
            Text = "通关进度" + cleared + "/" + total
        });
    }

    internal static void RecheckCampProgress(BjxLoginFrame frame, Func<IEnumerable<BjxLoginText>> readRow,
        Func<IEnumerable<BjxLoginText>> readSuffix)
    {
        if (Find(frame,"梭梭林营地",1705,147,1850,185)==null) return;
        var labels=frame.Texts.Where(t=>Inside(frame,t,73,157,337,217)).ToArray();
        if (labels.Any(t=>ScriptProgress.IsMatch(t.Text)) || !labels.Any(t=>t.Text.Contains("通关进度"))) return;
        var rows=readRow().Where(t=>Inside(frame,t,73,157,337,217) && ScriptProgress.IsMatch(t.Text)).Take(2).ToArray();
        if (rows.Length!=1) return;
        var full=ScriptProgress.Match(rows[0].Text);
        var suffix=readSuffix().Where(t=>Inside(frame,t,175,169,277,208) && ScriptProgressSuffix.IsMatch(t.Text)).Take(2).ToArray();
        if (suffix.Length>1) return;
        if (suffix.Length==1)
        {
            var tail=ScriptProgressSuffix.Match(suffix[0].Text);
            if (Math.Abs(rows[0].Y+rows[0].Height/2-suffix[0].Y-suffix[0].Height/2)>10 ||
                full.Groups[1].Value!=tail.Groups[1].Value || full.Groups[2].Value!=tail.Groups[2].Value) return;
        }
        else
        {
            // In the camp the enlarged tracking line adds a dot before the fraction and the
            // right-hand crop can lose the slash. Only accept an independently visible slash.
            var enlarged=labels.Where(t=>Math.Abs(rows[0].Y+rows[0].Height/2-t.Y-t.Height/2)<=10)
                .Select(t=>Regex.Match(t.Text,@"\A&?通关进度\.\s*([0-9]{1,2})\s*/\s*([1-9][0-9]?)\z")).Where(m=>m.Success).Take(2).ToArray();
            if (enlarged.Length!=1 || enlarged[0].Groups[1].Value!=full.Groups[1].Value ||
                enlarged[0].Groups[2].Value!=full.Groups[2].Value) return;
        }
        frame.Texts.Add(rows[0]);
    }

    internal static bool NeedsLeiyuNpcCrop(BjxLoginFrame frame)
    {
        if (Find(frame, "[F]", 1242, 373, 1315, 434) != null) return true;
        // The interaction chip often drops the [F] text in full-frame OCR after the
        // NPC is selected. Nearby lookalikes only trigger the same-frame close read.
        return frame.Texts.Any(t => Inside(frame, t, 1344, 371, 1460, 434) &&
            (t.Text == "衣旎" || t.Text == "衣旅" || t.Text == "衣旋"));
    }

    internal static bool NeedsTenSoloWorldHudCrop(BjxLoginFrame frame)
    {
        return frame.TopLeftHudCandidate && !frame.GameMenu &&
            (Find(frame, "行记", 1375, 50, 1469, 105) == null || Find(frame, "外观", 1469, 50, 1548, 105) == null ||
             Find(frame, "背包", 1548, 50, 1610, 105) == null || Find(frame, "角色", 1610, 50, 1692, 105) == null);
    }

    internal static void RecheckWorldHudSlots(BjxLoginFrame frame, Action<string,Rectangle> read)
    {
        if (!NeedsTenSoloWorldHudCrop(frame)) return;
        if (Find(frame, "行记", 1375, 50, 1469, 105) == null) read("行记", new Rectangle(1394,63,65,29));
        if (Find(frame, "外观", 1469, 50, 1548, 105) == null) read("外观", new Rectangle(1469,58,69,38));
        if (Find(frame, "背包", 1548, 50, 1610, 105) == null) read("背包", new Rectangle(1548,56,62,42));
        if (Find(frame, "角色", 1610, 50, 1692, 105) == null) read("角色", new Rectangle(1616,58,70,38));
    }

    internal static void ReplaceNearbyReading(BjxLoginFrame frame, BjxLoginText word)
    {
        // A narrow OCR read can report the whole crop as its box. Prefer the
        // overlapping precise box so the HUD slot bounds can be checked correctly.
        frame.Texts.RemoveAll(t => t.Text == word.Text && Math.Abs(t.X - word.X) < 18 && Math.Abs(t.Y - word.Y) < 15);
        frame.Texts.Add(word);
    }

    internal static bool CheckScriptPortraitName(BjxLoginFrame frame, DungeonPortrait portrait, Func<IEnumerable<BjxLoginText>> readName,
        Func<IEnumerable<BjxLoginText>> confirmName, Func<BjxLoginText, IEnumerable<BjxLoginText>> readInitial = null)
    {
        Func<BjxLoginText, bool> onBar = t => Inside(frame, t, 120, 2, 397, 55) &&
            !String.IsNullOrEmpty(t.Text) && t.Text.Any(Char.IsLetter) && Math.Abs(t.X + t.Width / 2 - 247) <= 23;
        var current = frame.Texts.Where(onBar).ToArray();
        string previous = portrait.Pending;
        portrait.Pending = null;
        if (current.Length == 1 && current[0].Text == portrait.Bound) return true;
        if (!frame.TopLeftHudCandidate && FindRaid(frame, OwnHealth, 120, 40, 420, 85) == null)
            return true;
        if (portrait.Bound == null && current.Length == 1 && frame.TopLeftHudCandidate && readInitial != null)
        {
            var first = current[0];
            var candidate = readInitial(first).Where(onBar).ToArray();
            if (candidate.Length == 1 && candidate[0].Text == first.Text) return true;
        }
        var close = readName().Where(onBar).ToArray();
        if (close.Length != 1) return false;
        string name = close[0].Text;
        bool clipped = current.All(t => name.StartsWith(t.Text, StringComparison.Ordinal) || name.EndsWith(t.Text, StringComparison.Ordinal));
        if (portrait.Bound == null && current.Length > 0 && !current.All(t => t.Text == name))
        {
            var second = confirmName().Where(onBar).ToArray();
            if (!clipped || second.Length != 1 || second[0].Text != name) return false;
        }
        else if (portrait.Bound != null && name != portrait.Bound)
        {
            var second = confirmName().Where(onBar).ToArray();
            if (!clipped || second.Length != 1 || second[0].Text != name) return false;
            portrait.Pending = name;
            if (previous != name) return false;
        }
        else if (!clipped)
        {
            // Correct a one-glyph substitution only when two portrait crops agree on the already bound character.
            if (name != portrait.Bound || current.Length != 1 || current[0].Text.Length != name.Length ||
                current[0].Text.Where((c, i) => c != name[i]).Count() != 1) return false;
            var second = confirmName().Where(onBar).ToArray();
            if (second.Length != 1 || second[0].Text != name) return false;
        }
        frame.Texts.RemoveAll(t => current.Contains(t));
        frame.Texts.Add(close[0]);
        return true;
    }

    internal static bool HasInjuryBanner(Func<int,int,Color> pixel)
    {
        Func<Color,bool> dark=c=>c.R>48 && c.R<168 && c.R>2*c.G+6 && c.G<80 && c.B<72;
        int stroke=0;
        for (int y=669;y<737;y+=12)
            for (int x=1712;x<1800;x+=12)
                if (dark(pixel(x,y))) stroke++;
        if (stroke<26) return false;
        int background=0, lettering=0;
        for (int y=682;y<812;y+=12)
            for (int x=1536;x<1752;x+=12)
            {
                var p=pixel(x,y);
                if (dark(p)) background++;
                else if (p.R>150 && 100*p.R>135*p.G && 100*p.G>103*p.B && 10*p.R>18*p.B) lettering++;
            }
        return background>=65 && lettering>=16;
    }

    private static bool ReadInjuryMenu(BjxLoginFrame words,out BjxLoginText retreat)
    {
        bool heal = Find(words, "原地疗伤", 1510, 1008, 1697, 1072) != null;
        retreat = Find(words, "回营地休息", 1697, 1008, 1908, 1072);
        bool instruction = Find(words, "你可以原地疗伤或回营地休息", 1510, 808, 1920, 884) != null;
        return heal && retreat!=null || instruction && (heal || retreat!=null);
    }

    internal static bool AtInjuredDungeonPortrait(BjxLoginFrame f,string character)
    {
        BjxLoginText retreat;
        var bars=f.Texts.Where(t=>Inside(f,t,120,40,420,85) && Regex.IsMatch(t.Text,@"\A\d{1,9}/[1-9]\d{0,8}\z")).ToArray();
        return f.Window!=0 && !f.PasswordDialog && Find(f,character,120,0,420,55)!=null &&
            Find(f,"退出",1600,50,1710,105)!=null && bars.Length==1 &&
            (bars[0].Text.StartsWith("0/") || bars[0].Text.StartsWith("1/")) && ReadInjuryMenu(f,out retreat);
    }

    internal static bool RecheckCrowdedPortrait(BjxLoginFrame frame,string role,Func<int,int,int,int,IEnumerable<BjxLoginText>> read,
        bool lootList=false, Func<BjxLoginText> readBoundWhiteName=null)
    {
        if (String.IsNullOrEmpty(role) || !lootList && FindRaid(frame,OwnHealth,120,40,420,85)==null) return false;
        Func<BjxLoginText,bool> onBar=t=>Inside(frame,t,120,2,397,55) && t.Text.Any(Char.IsLetter);
        var wide=frame.Texts.Where(onBar).ToArray();
        if (wide.Any(t=>!t.Text.Contains(role) && !role.Contains(t.Text))) return false;
        int width=Math.Min(260,Math.Max(125,role.Length*27+34));
        var first=read(247-width/2,15,width,35).Where(onBar).ToArray();
        var second=read(247-width/2+5,18,width-10,31).Where(onBar).ToArray();
        if (first.Length!=1 || second.Length!=1 || first[0].Text!=role || second[0].Text!=role)
        {
            // A gold name behind the portrait can run into the white character name at the left.
            if (readBoundWhiteName==null || lootList || wide.Length!=1 || wide[0].Text==role ||
                !wide[0].Text.EndsWith(role,StringComparison.Ordinal) || !(frame.Main || BagLayout(frame))) return false;
            int labelWidth=Math.Min(250,role.Length*27+5);
            int left=247-labelWidth/2;
            first=read(left,14,labelWidth,39).Where(t=>Inside(frame,t,left,14,left+labelWidth,53) && t.Text.Any(Char.IsLetter)).ToArray();
            if (first.Length!=1 || first[0].Text!=role || Math.Abs(first[0].X+first[0].Width/2-247)>12) return false;
            var white=readBoundWhiteName();
            if (white==null || white.Text!=role || !onBar(white) || Math.Abs(white.X-first[0].X)>8 ||
                Math.Abs(white.X+white.Width-first[0].X-first[0].Width)>8) return false;
        }
        frame.Texts.RemoveAll(t=>wide.Contains(t));
        frame.Texts.Add(first[0]);
        return true;
    }

    internal static void RecheckWalkingHealth(BjxLoginFrame frame,string role,Func<IEnumerable<BjxLoginText>> read)
    {
        if (String.IsNullOrEmpty(role) || Find(frame,role,120,2,397,55)==null ||
            frame.Texts.Any(t=>Inside(frame,t,120,40,395,85) && OwnHealth.IsMatch(t.Text))) return;
        var matches=read().Where(t=>Inside(frame,t,155,40,338,85) && Math.Abs(t.X+t.Width/2-247)<=18 &&
            OwnHealth.IsMatch(t.Text)).Take(2).ToArray();
        if (matches.Length!=1) return;
        string[] hp=matches[0].Text.Split('/');
        int current=Int32.Parse(hp[0],CultureInfo.InvariantCulture), maximum=Int32.Parse(hp[1],CultureInfo.InvariantCulture);
        if (maximum>0 && current<=maximum) frame.Texts.Add(matches[0]);
    }

    private static void AnalyzeRaid(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result, string expectedBoss, int total, bool scripted, string dungeon)
    {
        if (words.TopLeftHudCandidate)
        {
            result.Character = words.Texts.Single(t => Inside(words, t, 120, 0, 420, 55) && t.Text.Any(Char.IsLetter)).Text;
            BjxLoginText health = FindRaid(words, OwnHealth, 120, 40, 420, 85);
            if (health != null)
                result.PlayerHealth = Int32.Parse(OwnHealth.Match(health.Text).Groups[1].Value, CultureInfo.InvariantCulture);
            if (result.PlayerDead) result.ReturnToCity = Find(words, "回城复活", 495, 332, 1425, 1030);
        }
        if (scripted && result.Character == null)
        {
            // Floating NPC names can overlap the wide HUD region. The character name and HP are centered on the portrait bar.
            var names = words.Texts.Where(t => Inside(words, t, 120, 7, 397, 55) && t.Text.Any(Char.IsLetter) &&
                Math.Abs(t.X + t.Width / 2 - 247) <= 23).Select(t => t.Text).Distinct().ToArray();
            var health = FindRaid(words, OwnHealth, 120, 40, 395, 85);
            if (names.Length == 1 && health != null)
            {
                var hp = health.Text.Split('/');
                int current = Int32.Parse(hp[0], CultureInfo.InvariantCulture), maximum = Int32.Parse(hp[1], CultureInfo.InvariantCulture);
                if (maximum > 0 && current <= maximum) { result.Character = names[0]; result.PlayerHealth = current; }
            }
        }
        if (scripted && result.Character != null && (result.PlayerHealth == 1 || result.PlayerHealth == 0))
        {
            BjxLoginText retreat;
            result.InjuryMenuVisible = ReadInjuryMenu(words,out retreat);
            if (result.InjuryMenuVisible) result.RestAtCamp = retreat;
        }
        if (result.BagEntry != null)
        {
            result.MainMenu = Point(words, "菜单", 1880, 72);
            if (scripted) result.ShortcutSwitch=ShortcutSwitchButton(words);
        }

        if (Find(words, "秘境", 1640, 600, 1760, 698) != null && Find(words, "武学", 1360, 310, 1470, 386) != null)
            result.DungeonMenu = Find(words, "秘境", 1640, 600, 1760, 698);
        if (Find(words, "大侠之路", 25, 0, 280, 87) != null && Find(words, "秘境", 45, 358, 166, 446) != null)
            result.Directory = Find(words, "秘境大全", 450, 959, 609, 1043);
        if (IsDungeonDirectory(words))
            AnalyzeDirectory(pixels, words, result, dungeon);

        result.KeepCurrentRoster = words.KeepCurrentRoster;
        var confirm = dungeon == null ? EnterSolo : new Regex(@"\A当前正在以单人模式进入\s*10\s*人普通" + Regex.Escape(dungeon) + @"\s*[,，]\s*是否立即传入[?？]\z");
        var missing = dungeon == null ? DownloadLeiyu : new Regex(@"\A前往[\[【]" + Regex.Escape(dungeon) + @"[\]】]需要下载地图资源文件");
        if (FindRaid(words, confirm, 500, 476, 1418, 542) != null)
            result.EnterConfirm = Find(words, "确认", 1040, 737, 1190, 836);
        if (FindRaid(words, missing, 437, 478, 1483, 576) != null)
            result.MissingMapCancel = Find(words, "取消", 741, 737, 895, 836);
        if (FindRaid(words, TravelItemQuestion, 575, 476, 1345, 553) != null)
        {
            var time = FindRaid(words, TravelTime, 786, 542, 1142, 601);
            if (time != null)
            {
                Match duration = TravelTime.Match(time.Text);
                result.TravelCooldownSeconds = 60 * Int32.Parse(duration.Groups[1].Value, CultureInfo.InvariantCulture) +
                    Int32.Parse(duration.Groups[2].Value, CultureInfo.InvariantCulture);
                result.CancelTravelItem = Find(words, "取消", 740, 804, 902, 894);
            }
        }
        if (Find(words, "你确定要离开当前秘境么？", 716, 468, 1196, 552) != null ||
            Find(words, "你确定要离开当前秘境么?", 716, 468, 1196, 552) != null)
            result.ExitConfirm = Find(words, "确定", 1040, 737, 1190, 836);

        result.Teleport = FindRaid(words, TeleportToLeiyuBoss, 1260, 650, 1735, 726);
        AnalyzeSummonRoster(pixels, words, result);
        AnalyzeLeiyuShortcutPanel(pixels,words,result);
        Regex progressPattern = scripted ? ScriptProgress : InstanceProgress;
        if (scripted && total==6 && expectedBoss=="侯青")
        {
            if (Find(words,"[F]",1240,370,1325,436)!=null) result.LiangTalk=Find(words,"梁天火",1344,370,1506,436);
            if (Find(words,"梁天火",860,753,1080,847)!=null)
                result.LiangStart=FindRaid(words,new Regex(@"^我们上吧[！!]$"),1280,545,1610,640);
            var liang=FindRaid(words,new Regex(@"^梁天火\s*([0-9]{1,2})\s*尺$"),700,2,1040,61);
            if (liang!=null) result.LiangDistance=Int32.Parse(Regex.Match(liang.Text,"[0-9]+").Value,CultureInfo.InvariantCulture);
            result.HouAhead=Find(words,"侯青",865,265,1100,405)!=null;
        }
        BjxLoginText progress = FindRaid(words, progressPattern, 73, 157, 337, 217);
        if (progress != null)
        {
            Match value = progressPattern.Match(progress.Text);
            int completed = Int32.Parse(value.Groups[1].Value, CultureInfo.InvariantCulture);
            if (value.Groups[2].Value != total.ToString(CultureInfo.InvariantCulture) || completed > total) progress = null;
        }
        result.MinimapLabels = words.Texts.Where(t => Inside(words, t, 1705, 147, 1850, 185)).Select(t => t.Text).Distinct().ToArray();
        if (scripted && total==6 && expectedBoss=="马英俊" && result.MinimapLabels.Any(s=>s=="太极宫" || s=="万春殿" || s=="两仪殿前"))
            result.TaijiMapOpen=Point(words,"太极宫小地图",1780,103);
        if (scripted && progress!=null)
            result.TrackingMenu=Find(words,"菜单",1830,50,1920,113);
        if (scripted && progress!=null && result.DungeonMenu!=null && Find(words,"背包",1800,174,1910,253)!=null)
        {
            result.MenuBag=Find(words,"背包",1800,174,1910,253);
            result.CombatMenuClose=Find(words,"X",1815,8,1915,85) ?? Find(words,"×",1815,8,1915,85);
            result.MenuProgress=Int32.Parse(progressPattern.Match(progress.Text).Groups[1].Value,CultureInfo.InvariantCulture);
        }
        result.LeiyuArea = HasLeiyuArea(words);
        result.RaidProgressVisible = progress != null;
        AnalyzeActualParty(pixels, words, result);
        if (scripted && progress==null && result.InjuryMenuVisible && Find(words,"退出",1618,51,1704,100)!=null)
            result.QuestTab=Point(words,"任务追踪",49,213);
        AnalyzeLeiyuBoss(pixels, words, result, expectedBoss, scripted);
        if (scripted && expectedBoss == "钟不归") AnalyzeScriptSword(pixels,words,result,progress != null);
        if (scripted) AnalyzeBossLock(pixels, words, result);
        if (result.ShortcutPanelVisible || result.ShortcutEditorVisible) return;
        if (progress == null && result.QuestTab == null && !(scripted && result.BossBar != null)) return;
        result.DungeonExit = DungeonExitLabel(words);
        if (result.DungeonExit == null) return;
        AnalyzeLeiyuHudShortcuts(words, result);
        if (progress != null)
        {
            result.BossesDefeated = Int32.Parse(progressPattern.Match(progress.Text).Groups[1].Value, CultureInfo.InvariantCulture);
            result.PathToNext = Find(words, "寻路至下个目标点", 77, 203, 361, 265);
            result.PartyTab = Point(words, "队伍面板", 49, 329);
            if (Find(words, "[F]", 1242, 373, 1315, 434) != null)
                result.NpcTalk = Find(words, "衣旎", 1344, 371, 1460, 434);
        }
        if (scripted && result.BossesDefeated==9 && (dungeon=="一之窟" || expectedBoss=="芭德"))
        {
            var battleEnd=Find(words,"离开战斗",650,180,1250,410);
            result.BadeLeftCombat=battleEnd!=null;
            var lines=words.Texts.Where(t=>t.Window==words.Window && !String.IsNullOrEmpty(t.Text));
            Func<string,bool> farewell=t=>t.Contains("迷途的孩子") || t.Contains("有缘再会");
            result.BadeDialogue=lines.Any(t=>t.X>=340 && t.X<1510 && t.Y>=330 && t.Y<730 &&
                (farewell(t.Text) || t.Text.Contains("我若是") || t.Text.Contains("回去转告")));
            result.BadeFarewell=result.BadeDialogue && lines.Any(t=>t.Y>=330 && t.Y<730 && farewell(t.Text)) ||
                lines.Any(t=>t.X>=730 && t.X<1150 && t.Y>=925 && t.Y<1062 && farewell(t.Text));
        }
    }

    static partial void AnalyzeScriptSword(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result, bool tracking);

    internal static string DirectoryQuery(string dungeon)
    {
        // The team's search box keeps six characters. A qualified name may use its
        // suffix here; both the result row and the entry dialog still use the full name.
        int separator = dungeon.LastIndexOf('·');
        if (dungeon.Length > 6 && separator > 0 && separator < dungeon.Length - 1 && dungeon.Length - separator - 1 <= 6)
            return dungeon.Substring(separator + 1);
        return dungeon;
    }

    internal static bool IsDungeonDirectory(BjxLoginFrame words)
    {
        return Find(words, "秘境大全", 23, 0, 280, 99) != null && Find(words, "小队秘境", 700, 983, 915, 1079) != null;
    }

    internal static int DirectorySearchLeft(Bitmap pixels)
    {
        if (pixels.Width != 1920 || pixels.Height != 1080) return 0;
        bool left = HasDirectoryMagnifier(pixels, 1186), right = HasDirectoryMagnifier(pixels, 1286);
        if (left == right) return 0;
        return left ? 1186 : 1286;
    }

    private static bool HasDirectoryMagnifier(Bitmap pixels, int x)
    {
        // Check both vertical borders, the lens around its dark centre, and its handle.
        int center = pixels.GetPixel(x + 27, 42).G;
        return pixels.GetPixel(x, 56).G - pixels.GetPixel(x - 2, 56).G > 25 &&
            pixels.GetPixel(x + 359, 56).G - pixels.GetPixel(x + 361, 56).G > 25 &&
            pixels.GetPixel(x + 27, 31).G - center > 25 && pixels.GetPixel(x + 16, 42).G - center > 25 &&
            pixels.GetPixel(x + 38, 42).G - center > 25 && pixels.GetPixel(x + 45, 61).G - center > 25;
    }

    internal static void RecheckDirectoryQuery(BjxLoginFrame words, string query, int controlLeft, Func<int,IEnumerable<BjxLoginText>> read)
    {
        int left = controlLeft + 59, right = left + 283;
        if (controlLeft == 0 || !IsDungeonDirectory(words) || Find(words, "团队秘境", 1001, 985, 1222, 1079) == null ||
            Find(words, query, left, 15, right, 78) != null) return;
        var matches = read(left).Where(t => t.Text == query && Inside(words,t,left,15,right,78)).Take(2).ToArray();
        if (matches.Length == 1) words.Texts.Add(matches[0]);
    }

    private static void AnalyzeDirectory(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result, string dungeon)
    {
        result.TeamTab = Find(words, "团队秘境", 1001, 985, 1222, 1079);
        if (result.TeamTab == null || !Bright(pixels, 1107, 980) || !Bright(pixels, 1107, 986)) return;
        // The tab glow proves that the team dungeon list is active. The text field is
        // separated from the magnifier, which submits an exact visible search term.
        int left = DirectorySearchLeft(pixels);
        if (left == 0) return;
        result.SearchField = Point(words, "秘境名称", left + 179, 48);
        // The OCR box can extend slightly left of the search text's visible glyphs.
        string name = dungeon ?? "雷域大泽";
        if (Find(words, DirectoryQuery(name), left + 59, 15, left + 342, 78) == null) return;
        result.SearchSubmit = Point(words, "搜索秘境", left + 31, 47);
        if (Find(words, name, 48, 185, 339, 370) == null ||
            dungeon == null && Find(words, name, 607, 125, 703, 342) == null) return;
        if (Find(words, "10人", 1737, 177, 1862, 237) == null ||
            Find(words, "普通", 1737, 212, 1862, 281) == null) return;
        result.NormalMode = Point(words, "10人普通", 1797, 232);
        if (!SelectedGold(pixels, 1797, 166) || !SelectedGold(pixels, 1731, 231) &&
            (dungeon == null || !SelectedGold(pixels, 1773, 186))) return;
        if (Find(words, "首领击伤进度", 1467, 420, 1748, 487) != null)
        {
            if (Find(words, "巨型尖吻凤", 1483, 488, 1730, 555) != null)
                result.CloseProgress = Point(words, "收起首领击伤进度", 1389, 470);
            return;
        }
        result.RewardRecord = Find(words, "领奖记录", 1307, 425, 1510, 500);
        if (result.RewardRecord == null)
            result.RewardRecord = FindRaid(words, RewardRecordWithArrow, 1307, 425, 1510, 500);
        if (result.RewardRecord != null) result.SoloEntry = Find(words, "单人前往", 1410, 863, 1606, 941);
    }

    private static readonly Regex RewardRecordWithArrow = new Regex(@"\A领奖记录\s*[>＞›]\z");
    private static readonly Regex TravelItemQuestion = new Regex(@"\A是否使用除滞散[，,]\s*消除【神行千里】并直接神行[？?]\z");
    private static readonly Regex TravelTime = new Regex(@"\A冷却时间\s*00:([0-5][0-9]):([0-5][0-9])\z");

    private static BjxLoginText FindRaid(BjxLoginFrame frame, Regex text, int left, int top, int right, int bottom)
    {
        var matches = frame.Texts.Where(t => Inside(frame, t, left, top, right, bottom) && text.IsMatch(t.Text)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool SelectedGold(Bitmap image, int x, int y)
    {
        Color color = image.GetPixel(x, y);
        return color.R >= 135 && color.G >= 135 && color.R - color.B >= 12 && color.G - color.B >= 14;
    }
}

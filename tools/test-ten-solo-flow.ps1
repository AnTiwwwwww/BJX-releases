# Replay the MXU task with a simulated game screen, controller and stop button.
# Optionally re-run the production recognition on private 1920x1080 captures.
param([string] $Frames = '', [switch] $RaidFrames)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$interface = Get-Content -LiteralPath (Join-Path $root 'interface.json') -Raw | ConvertFrom-Json -AsHashtable
$task = $interface.task | Where-Object { $_.name -eq '十人单刷' }
if (@($task).Count -ne 1) { throw 'MXU 未提供可单独勾选的十人单刷任务。' }
if ($task.default_check -ne $false) { throw '十人单刷应默认不勾选。' }
$pipeline = Get-Content -LiteralPath (Join-Path $root 'resource/pipeline/ten_solo.json') -Raw | ConvertFrom-Json -AsHashtable
if ($pipeline[$task.entry].custom_action -ne 'BJX_TEN_SOLO') { throw '十人单刷任务没有调用正式入口。' }
$retryOption = $interface.option['重跑上限']
if ($retryOption.default_case -ne '再跑2次' -or $pipeline[$task.entry].custom_action_param.retry_limit -ne 2) {
    throw 'MXU 与正式入口的重跑上限默认值应为再跑 2 次。'
}
$retryLimits = @{ '不重跑' = 0; '再跑1次' = 1; '再跑2次' = 2; '再跑3次' = 3 }
foreach ($case in $retryOption.cases) {
    $configuredLimit = $case.pipeline_override[$task.entry].custom_action_param.retry_limit
    if ($null -eq $configuredLimit -or $configuredLimit -ne $retryLimits[$case.name]) {
        throw "MXU 重跑上限选项 $($case.name) 没有传入十人单刷正式入口。"
    }
}

$sandbox = Join-Path $root ('debug/ten-solo-flow-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$testSource = Join-Path $sandbox 'TenSoloCases.cs'
Set-Content -LiteralPath $testSource -Encoding utf8BOM -Value @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

public static class TenSoloCases
{
    private sealed class FakeUi : IBjxTenSoloUi, IDisposable
    {
        private readonly int?[] readings;
        private readonly Bitmap pixels = new Bitmap(1920, 1080);
        private string page = "主界面";
        private int elapsed, opened;
        public DateTime Now { get { return new DateTime(2026, 11, 25).AddMilliseconds(elapsed); } }
        public bool Cancelled { get { return elapsed >= CancelAt || FightAge >= CancelDuringBattleAt; } }
        internal readonly List<string> Actions = new List<string>();
        internal readonly List<string> Messages = new List<string>();
        internal int CancelAt = Int32.MaxValue;
        internal int CancelDuringBattleAt = Int32.MaxValue;
        internal string StopOnMessage;
        internal bool CurrenciesExpanded, CannotClose, BottomHud;
        internal bool AlreadyDefeated, CannotExit, WrongInstanceConfirmation, TeamIncomplete, SavedRoster, BossAvailable, AssistantRecommendation, LateBattleRecommendation, MissingAtPull;
        internal int NpcInteractions { get { return npcClicks; } }
        private bool assistantEnabled, commanded, keptBattleSetup;
        internal bool Followed;
        internal bool UseRuntimeShortcuts, GearUnavailable, StopAtAssistant;
        internal bool MuExhausted, SameNameSummonIgnored;
        internal bool RightRosterConfirm;
        internal bool WideTeaRoster, AllyFallsAtPull, AllyFallsAfterVictory;
        internal bool DeadAtPull { get { return !refilled &&
            ((AllyFallsAtPull && Followed) || (AllyFallsAfterVictory && fixtureProgress == 1 && !FixtureRaidActive)); } }
        private bool refilled;
        internal int PlayerDeathAttempts, DeathAfter = 500, DeathOnRouteAttempts;
        internal bool UnknownHealthOnRoute;
        internal string RevivalLanding = "主界面";
        internal int VictoryAfter = 2500;
        internal bool ShowCompanionDeath;
        internal Func<int, string> BattleHealth, BattlePhase;
        internal int ClearedFromEntry = Int32.MaxValue, WrongAreaFromEntry = Int32.MaxValue;
        internal bool RaidAlreadyCleared { get { return AlreadyDefeated || entries >= ClearedFromEntry; } }
        internal bool QueueReplay, FollowOnBoss, HasExpiringBagItems;
        internal bool FixtureRaidActive { get; private set; }
        private int fixtureProgress;
        internal int RaidProgress { get { return FixtureRaidActive || fixtureProgress > 0
            ? fixtureProgress : RaidAlreadyCleared || BattleProgressed ? 1 : 0; } }
        internal string FixtureBoss { get { return FixtureRaidActive ? "回放首领" : "回放老二"; } }
        internal string RaidArea { get { return FixtureRaidActive ? "回放测试场" : entries >= WrongAreaFromEntry ? "其他秘境" : "迷雾沼泽"; } }
        private string shortcutReturn;
        internal bool PanelShowsParty { get { return shortcutReturn == "队伍与首领"; } }
        private string summonReturn;
        private int fightBegan, entries;
        internal int FightAge { get { return commanded ? elapsed - fightBegan : 0; } }
        internal bool PlayerDead { get { return page == "开怪前死亡" || (entries <= PlayerDeathAttempts && FightAge >= DeathAfter); } }
        internal bool BattleProgressed { get { return !PlayerDead && FightAge >= VictoryAfter; } }
        internal int StoryInteractionsRequired = 1;
        private int npcClicks;
        private readonly HashSet<string> selectedCards = new HashSet<string> {
            "茸茸90级", "X阮归云90级", "阮闲舟90级", "鲤素90级", "沈剑心90级", "温折枝90级", "温辞秋90级", "年小熊90级", "鹊羽90级"
        };
        private readonly HashSet<string> deployedCards;
        private string[] actualAllies;
        private static readonly string[] SavedCards = { "X阮归云90级", "阮闲舟90级", "鲤素90级", "温折枝90级", "鹊羽90级",
            "X年小鹿90级", "+沐晴柔79级", "沈剑心75级", "岳仲山69级" };
        private static readonly string[] FirstCards = { "茸茸90级", "X阮归云90级", "阮闲舟90级", "鲤素90级", "沈剑心90级", "温折枝90级", "温辞秋90级",
            "年小熊90级", "鹊羽90级", "X年小鹿90级", "X李萼81级", "+沐晴柔79级", "沈剑心75级", "景天75级" };
        private static readonly string[] LastCards = { "年小熊90级", "鹊羽90级", "X年小鹿90级", "X李萼81级", "+沐晴柔79级", "沈剑心75级", "景天75级",
            "年小熊72级", "岳仲山69级", "年小鹿69级", "阮闲舟69级", "温折枝62级", "茸茸62级" };
        private static readonly string[] WideTeaLastCards = { "年小熊90级", "鹊羽90级", "X年小鹿90级", "X李萼81级", "+沐晴柔79级", "沈剑心75级", "景天75级",
            "康宴别69级", "赵灵儿69级", "何其鲜69级", "姜棠69级", "李逍遥69级", "卫庄69级", "盖聂69级" };
        private string[] RosterCards(bool top) { return top ? FirstCards : WideTeaRoster ? WideTeaLastCards : LastCards; }
        internal Func<BjxLoginFrame, string, bool> ReplayRaid;
        internal Func<string, bool, BjxTenSoloFrame> Replay;

        internal FakeUi(params int?[] readings)
        {
            this.readings = readings;
            deployedCards = new HashSet<string>(selectedCards);
        }
        public BjxTenSoloFrame Capture()
        {
            if (FollowOnBoss && page == "作战中" && BattleProgressed)
            {
                fixtureProgress = 1;
                commanded = false;
                page = "副本内";
            }
            if (Replay != null)
            {
                BjxTenSoloFrame observed = Replay(page, CurrenciesExpanded);
                if (observed != null) return observed;
            }
            var frame = new BjxLoginFrame { Window = 7, PasswordDialog = false };
            if (page == "主界面" || page == "复活未知血量")
            {
                Add(frame, "行记", 1398, 61, 52, 34);
                Add(frame, "外观", 1476, 65, 52, 24);
                Add(frame, "背包", 1556, 65, 40, 24);
                Add(frame, "角色", 1630, 59, 48, 34);
                Add(frame, "测试侠客", BottomHud ? 942 : 193, BottomHud ? 1002 : 17, 107, 32);
                if (page == "主界面") Add(frame, "15000/15000", BottomHud ? 915 : 175, BottomHud ? 1027 : 48, 141, 25);
            }
            else if (page == "背包" || page == "侠行点详情")
            {
                Add(frame, "全部", 1828, 123, 68, 37);
                if (HasExpiringBagItems) Add(frame, "临期", 1826, 215, 70, 46);
                int offset = HasExpiringBagItems ? 96 : 0;
                Add(frame, "装备", 1826, 309 + offset, 70, 46);
                Add(frame, "货币", 1826, 502 + offset, 70, 45);
                if (CurrenciesExpanded)
                {
                    Add(frame, "我的货币", 944, 37, 128, 40);
                    Add(frame, "侠行点", 886, 619, 80, 36);
                }
                if (page == "侠行点详情")
                {
                    Add(frame, "侠行点", 228, 256, 98, 43);
                    Add(frame, "当前持有数额", 230, 353, 176, 36);
                    Add(frame, "18940", 228, 395, 124, 39);
                    Add(frame, "侠行点：18940/70000", 254, 559, 298, 34);
                    if (readings[opened - 1].HasValue)
                        Add(frame, "本周还可获得：" + readings[opened - 1], 252, 599, 270, 34);
                }
            }
            else if (ReplayRaid == null || !ReplayRaid(frame, page)) throw new InvalidOperationException("未知回放画面：" + page);
            Color chevron = page != "主界面" && !CurrenciesExpanded ? Color.FromArgb(215, 246, 255) : Color.Black;
            pixels.SetPixel(1223, 42, chevron);
            pixels.SetPixel(1233, 32, chevron);
            pixels.SetPixel(1233, 52, chevron);
            pixels.SetPixel(1239, 42, chevron);
            bool teamTab = page == "团队秘境" || page == "已输入秘境名" || page == "雷域大泽" ||
                page == "10人普通" || page == "首领击伤进度" || page == "已核对老一";
            bool normal = page == "10人普通" || page == "首领击伤进度" || page == "已核对老一";
            pixels.SetPixel(1107, 980, teamTab ? Color.White : Color.Black);
            pixels.SetPixel(1107, 986, teamTab ? Color.White : Color.Black);
            if (teamTab) using (var drawing = Graphics.FromImage(pixels))
            using (var pen = new Pen(Color.Gray, 3)) {
                drawing.DrawRectangle(pen,1286,17,359,59);
                pen.Width=6;
                drawing.DrawEllipse(pen,1300,30,26,24);
                drawing.DrawLine(pen,1322,51,1333,63);
            }
            pixels.SetPixel(1797, 166, normal ? Color.FromArgb(173, 177, 148) : Color.Black);
            pixels.SetPixel(1731, 231, normal ? Color.FromArgb(159, 163, 138) : Color.Black);
            BjxTenSoloFrame observedFrame = BjxTenSoloVision.Analyze(pixels, frame);
            if (QueueReplay && page == "菜单") observedFrame.SoloEntry = new BjxLoginText {
                Window = 7, Text = "回放秘境 10 人英雄单人模式", X = 1530, Y = 740, Width = 140, Height = 36
            };
            return observedFrame;
        }

        internal static void Add(BjxLoginFrame frame, string text, int x, int y, int width, int height)
        {
            frame.Texts.Add(new BjxLoginText { Text = text, X = x, Y = y, Width = width, Height = height, Window = frame.Window });
        }

        public void Click(BjxLoginText target)
        {
            Require(!Cancelled && target.Window == 7, "停止后或窗口不符时点击了目标");
            int x = target.X + target.Width / 2, y = target.Y + target.Height / 2;
            if (page == "主界面" && x >= 1550 && x <= 1600 && y >= 60 && y <= 90)
            {
                Actions.Add("打开背包");
                Require(opened < readings.Length, "打开背包超过允许的次数");
                opened++;
                page = "背包";
            }
            else if (page == "背包" && !CurrenciesExpanded && x >= 1218 && x <= 1245 && y >= 26 && y <= 58)
            {
                Actions.Add("展开我的货币");
                CurrenciesExpanded = true;
            }
            else if (page == "背包" && CurrenciesExpanded && x >= 883 && x <= 970 && y >= 619 && y <= 655)
            {
                Actions.Add("打开侠行点详情");
                page = "侠行点详情";
            }
            else if ((page == "背包" || page == "侠行点详情") && x >= 1840 && x <= 1884 && y >= 21 && y <= 69)
            {
                Actions.Add("关闭背包");
                if (!CannotClose) page = "主界面";
            }
            else if (RaidClick(x, y)) return;
            else throw new InvalidOperationException("从 " + page + " 点了未知位置 " + x + "," + y);
        }

        public void Fill(BjxLoginText target, string value)
        {
            Require(!Cancelled && target.Window == 7 && page == "团队秘境" &&
                target.X >= 1340 && target.X < 1620 && target.Y < 75 && value == "雷域大泽", "填入秘境名的画面或文本不正确");
            Actions.Add("输入雷域大泽");
            page = "已输入秘境名";
        }

        public void ScrollRoster(bool down)
        {
            Require(!Cancelled && (page == "召请上" || page == "召请下"), "只在召请列表内滚动");
            Transition(down ? "召请下" : "召请上", down ? "查看第二屏侠客" : "返回第一屏侠客");
        }

        internal void PaintRosterCard(int column, int row, bool loaned, bool selected, string name)
        {
            var red = loaned ? Color.FromArgb(190, 95, 96) : Color.Black;
            var green = selected ? Color.FromArgb(49, 109, 79) : Color.Black;
            int x = 250 * column, y = 334 * row;
            pixels.SetPixel(126 + x, 241 + y, red);
            pixels.SetPixel(126 + x, 248 + y, red);
            pixels.SetPixel(126 + x, 255 + y, red);
            for (int dx = 0; dx < 32; dx += 4)
                for (int dy = 0; dy < 24; dy += 4)
                    pixels.SetPixel(259 + dx + x, 198 + dy + y, green);
            if (MuExhausted && name.Contains("沐晴柔")) return;
            using (var graphics = Graphics.FromImage(pixels))
            using (var ink = new SolidBrush(Color.FromArgb(214, 243, 251)))
            {
                if (name.Contains("茸茸") || name.Contains("岳仲山") || name.Contains("康宴别"))
                {
                    graphics.FillRectangle(ink, x + 133, y + 204, 6, 4);
                    graphics.FillRectangle(ink, x + 133, y + 220, 6, 6);
                }
                else if (name.Contains("沐晴柔") || name.Contains("阮闲舟") || name.Contains("温辞秋") || name.Contains("年小熊") || name.Contains("赵灵儿"))
                {
                    graphics.FillEllipse(ink, x + 122, y + 205, 12, 14);
                    graphics.FillEllipse(ink, x + 139, y + 205, 12, 14);
                    graphics.FillRectangle(ink, x + 133, y + 220, 6, 4);
                }
                else
                {
                    if (!name.Contains("景天"))
                    {
                        graphics.FillRectangle(ink, x + 125, y + 202, 4, 3);
                        graphics.FillRectangle(ink, x + 142, y + 202, 4, 3);
                    }
                    graphics.FillEllipse(ink, x + 122, y + 215, 11, 11);
                    graphics.FillEllipse(ink, x + 139, y + 215, 11, 11);
                }
            }
        }

        internal void PaintAssistant()
        {
            Color glyph = assistantEnabled ? Color.FromArgb(235, 202, 64) : Color.FromArgb(219, 247, 255);
            for (int y = 502; y <= 532; y++)
                for (int x = 1698; x <= 1707; x++) pixels.SetPixel(x, y, glyph);
        }

        internal void PaintParty()
        {
            for (int row = 0; row < 5; row++)
            {
                pixels.SetPixel(102, 254 + 52 * row, Color.FromArgb(0, 153, 232));
                pixels.SetPixel(199, 254 + 52 * row, Color.FromArgb(0, 153, 232));
            }
            if (DeadAtPull) pixels.SetPixel(199, 462, Color.Gray);
        }

        internal void RosterScreen(BjxLoginFrame frame, bool top)
        {
            string[] cards = RosterCards(top);
            Add(frame, "请确认需要召请的侠客(" + selectedCards.Count + "/9)", 692, 107, 432, 40);
            Add(frame, "进入秘境时推荐配置", 1376, 23, 278, 34);
            Add(frame, "确认召请", RightRosterConfirm ? 1050 : 888, 964, 144, 42);
            using (var graphics = Graphics.FromImage(pixels)) graphics.Clear(Color.Black);
            int displayedSlot = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                int x = 118 + 250 * (i % 7), y = 196 + 334 * (i / 7);
                string name = cards[i];
                bool selected = selectedCards.Contains(name);
                string slot = selected ? (++displayedSlot).ToString() : "";
                // The Baidi roster OCR read the weapon pictogram as ￥ in front of 年小鹿.
                string displayName = name == "X年小鹿90级" ? "￥年小鹿90级" : name;
                Add(frame, displayName + slot, x, y, 170, 39);
                bool loaned = top ? i <= 9 : i <= 2;
                PaintRosterCard(i % 7, i / 7, loaned, selected, name);
                if (deployedCards.Contains(name)) Add(frame, "已出战", x + 80, y + 222, 102, 52);
                if (!loaned)
                    Add(frame, name.Contains("沐晴柔") && MuExhausted ? "体0/3000" : "体516/3000", x + 28, y + 255, 125, 34);
            }
        }

        internal string[] ActualParty()
        {
            return new[] { "测试侠客" }.Concat(actualAllies ?? new[] {
                "鹊羽", "阮归云", "沐晴柔", "阮闲舟", "沈剑心", "鲤素", "年小鹿", "温折枝", "岳仲山"
            }).ToArray();
        }

        private bool RaidClick(int x, int y)
        {
            if (PlayerDead)
            {
                Require(x >= 1000 && x <= 1180 && y >= 740 && y <= 830, "角色本人死亡时只能点击已识别的回城复活");
                commanded = false;
                return Transition(RevivalLanding, "回城复活");
            }
            if (page == "主界面" && x > 1830 && y < 110) return Transition("菜单", "打开菜单");
            if (QueueReplay && page == "菜单" && x == 1600 && y == 758)
            {
                FixtureRaidActive = true;
                fixtureProgress = 0;
                commanded = false;
                return Transition("副本内", "确认回放秘境 10 人英雄单人入本");
            }
            if (page == "菜单" && x >= 1650 && x <= 1750 && y >= 620 && y <= 679) return Transition("大侠之路", "打开秘境");
            if (page == "大侠之路" && x >= 477 && x <= 579 && y > 969) return Transition("秘境大全", "打开秘境大全");
            if (page == "秘境大全" && x >= 1030 && x <= 1200 && y >= 994) return Transition("团队秘境", "打开团队秘境");
            if (page == "已输入秘境名" && x >= 1290 && x <= 1335 && y <= 74) return Transition("雷域大泽", "搜索雷域大泽");
            if (page == "雷域大泽" && x >= 1750 && x <= 1840 && y >= 184 && y <= 274) return Transition("10人普通", "选择10人普通");
            if (page == "10人普通" && x >= 1320 && x <= 1455 && y >= 441 && y <= 493) return Transition("首领击伤进度", "打开首领击伤进度");
            if (page == "首领击伤进度" && x >= 1320 && x <= 1455 && y >= 441 && y <= 493) return Transition("已核对老一", "收起首领击伤进度");
            if (page == "已核对老一" && x >= 1418 && x <= 1580 && y >= 870 && y <= 940) return Transition("入本确认", "选择单人前往");
            if (page == "入本确认" && x >= 1050 && x <= 1170 && y >= 752 && y <= 826)
            {
                if (SavedRoster)
                {
                    selectedCards.Clear();
                    selectedCards.UnionWith(SavedCards);
                    if (SameNameSummonIgnored)
                    {
                        selectedCards.Remove("沈剑心75级");
                        selectedCards.Add("沈剑心90级");
                    }
                    deployedCards.Clear();
                    deployedCards.UnionWith(selectedCards);
                }
                entries++;
                FixtureRaidActive = false;
                fixtureProgress = 0;
                assistantEnabled = commanded = keptBattleSetup = Followed = refilled = false;
                npcClicks = 0;
                return Transition(SavedRoster ? "侠缘推荐" : "副本内", "确认单人入本");
            }
            if (page == "侠缘推荐" && x >= 755 && x <= 866 && y >= 754 && y <= 829)
                return Transition("副本内", "保留当前助战阵容");
            if (page == "副本内" && x >= 100 && x <= 333 && y >= 216 && y <= 265)
            {
                if (entries <= DeathOnRouteAttempts) return Transition("开怪前死亡", "游戏内寻路");
                if (UnknownHealthOnRoute) return Transition("寻路后血量不明", "游戏内寻路");
                return FixtureRaidActive || (FollowOnBoss && RaidProgress == 1)
                    ? Transition("回放首领面前", "前往" + FixtureBoss) : Transition("寻路后衣旎", "游戏内寻路");
            }
            if (page == "回放首领面前" && x < 80 && y >= 910 && y <= 964)
            {
                fixtureProgress = RaidProgress + 1;
                return Transition("副本内", "击败" + FixtureBoss);
            }
            if (page == "寻路后衣旎" && x >= 1353 && x <= 1450 && y >= 377 && y <= 422)
            {
                npcClicks++;
                return Transition(npcClicks < StoryInteractionsRequired ? "寻路后衣旎" : "衣旎对话", "与衣旎对话");
            }
            if (page == "衣旎对话" && x >= 1300 && x <= 1690 && y >= 665 && y <= 707)
                return Transition("传送后", "选择衣旎传送");
            if (page == "传送后" && x >= 1795 && x <= 1850 && y >= 495 && y <= 548)
                return Transition(BossAvailable ? "首领已选" : "传送后", "选择目标");
            if (page == "首领已选" && x < 80 && y >= 302 && y <= 363)
                return Transition("队伍与首领", "在老一前打开实际队伍");
            if (page == "队伍与首领" && !Followed && x >= 725 && x <= 1075 && y >= 38 && y <= 74)
                return Transition("首领菜单", "打开首领血条菜单");
            if (page == "首领菜单" && x >= 625 && x <= 845 && y >= 203 && y <= 280)
            {
                Followed = true;
                return Transition("队伍与首领", "跟随巨型尖吻凤");
            }
            if (page == "队伍与首领" && x >= 1667 && x <= 1729 && y >= 490 && y <= 548)
            {
                Require(Followed && !assistantEnabled && !TeamIncomplete, "跟随到位并确认实际满员后才启动助手，且只点击一次");
                if (StopAtAssistant) throw new OperationCanceledException();
                assistantEnabled = true;
                return Transition(AssistantRecommendation ? "武学推荐" : "队伍与首领", "启动武学助手");
            }
            if (page == "武学推荐" && x >= 755 && x <= 866 && y >= 754 && y <= 829)
            {
                Require(assistantEnabled && !commanded, "取消秘境推荐配置前不得误触开战");
                keptBattleSetup = true;
                return Transition("武学配置推荐", "保留当前武学配置");
            }
            if (page == "武学配置推荐" && x >= 1810 && x <= 1880 && y >= 20 && y <= 70)
                return Transition("队伍与首领", "退出武学配置推荐");
            if (page == "队伍与首领" && x < 80 && y >= 910 && y <= 964)
            {
                Require(!UseRuntimeShortcuts, "开战没有固定到 HUD 时应使用快捷操作面板");
                return StartAllyBattle();
            }
            if (page == "队伍与首领" && x < 80 && y >= 179 && y <= 230)
                return Transition(commanded ? "作战中" : "首领已选", "恢复战斗进度追踪");
            if ((page == "副本内" || page == "首领已选" || page == "队伍与首领") && x >= 1845 && x < 1915 && y >= 137 && y <= 195)
            {
                Require(UseRuntimeShortcuts, "动作快捷按钮已显示时直接使用 HUD");
                shortcutReturn = page;
                return Transition(GearUnavailable ? page : "快捷操作", "点击秘境快捷操作入口");
            }
            if ((page == "副本内" || page == "首领已选" || page == "队伍与首领") && x < 80 && y >= 845 && y <= 911)
            {
                Require(UseRuntimeShortcuts, "动作快捷按钮已显示时无须打开左下角切换");
                shortcutReturn = page;
                return Transition("侠客快捷", "打开切换快捷设置");
            }
            if (page == "侠客快捷" && x >= 1840 && x < 1900 && y >= 20 && y <= 68)
                return Transition("快捷操作", "从编辑返回快捷操作");
            if (page == "快捷操作")
            {
                if (x >= 1840 && x < 1900 && y >= 20 && y <= 68)
                    return Transition(shortcutReturn, "关闭快捷操作");
                if (x >= 1240 && x <= 1345 && y >= 741 && y <= 816)
                {
                    Require(shortcutReturn == "副本内" || shortcutReturn == "首领已选", "召请入口用于开怪前设置阵容");
                    summonReturn = page;
                    return Transition("召请上", "打开召请");
                }
                if (x >= 1510 && x <= 1615 && y >= 741 && y <= 816)
                {
                    Require(PanelShowsParty, "实际队伍与首领须在快捷面板后的画面上同时保留");
                    return StartAllyBattle();
                }
            }
            if ((page == "副本内" || page == "首领已选") && x < 80 && y >= 1024)
            {
                Require(!UseRuntimeShortcuts || Replay != null, "召请没在 HUD 上时应使用快捷操作面板");
                summonReturn = page;
                return Transition("召请上", "打开召请");
            }
            if (page == "召请上" || page == "召请下")
            {
                if (x >= 1810 && y < 90) return Transition(summonReturn, "关闭召请");
                int confirmLeft = RightRosterConfirm ? 1050 : 888;
                if (x >= confirmLeft && x < confirmLeft + 144 && y >= 964 && y < 1006)
                {
                    string[] expected = WideTeaRoster
                        ? new[] { "康宴别69级", "赵灵儿69级", "阮闲舟90级", "温辞秋90级", "何其鲜69级",
                            "姜棠69级", "李逍遥69级", "卫庄69级", "盖聂69级" }
                        : MuExhausted
                        ? new[] { "X阮归云90级", "阮闲舟90级", "鲤素90级", "温折枝90级", "鹊羽90级", "温辞秋90级",
                            "年小熊90级", "沈剑心75级", "岳仲山69级" }
                        : SavedCards;
                    Require(selectedCards.SetEquals(expected), "提交了不合规的召请卡片：" + String.Join("、", selectedCards));
                    if (!SameNameSummonIgnored)
                    {
                        deployedCards.Clear();
                        deployedCards.UnionWith(selectedCards);
                    }
                    actualAllies = deployedCards.Select(card => new String(card.TrimStart('X', '+').TakeWhile(c => !Char.IsDigit(c)).ToArray())).ToArray();
                    if (Followed) refilled = true;
                    return Transition(summonReturn, "确认召请");
                }
                int column = (x - 117) / 250, row = y < 500 ? 0 : 1;
                string[] cards = RosterCards(page == "召请上");
                int index = column + 7 * row;
                if (x >= 117 && column < 7 && index < cards.Length && y >= 241 && y <= 798)
                {
                    string card = cards[index];
                    if (selectedCards.Remove(card)) Actions.Add("撤下 " + card);
                    else
                    {
                        Require(selectedCards.Count < 9, "不得点击第十张助战卡");
                        selectedCards.Add(card);
                        Actions.Add("选中 " + card);
                    }
                    return true;
                }
            }
            if (page == "副本内" && x < 80 && y >= 302 && y <= 363) return Transition("实际队伍", "打开实际队伍");
            if (page == "实际队伍" && x < 80 && y >= 179 && y <= 230) return Transition("副本内", "恢复秘境追踪");
            if ((page == "副本内" || page == "传送后" || page == "寻路后衣旎" || page == "首领已选" || page == "作战中") && x >= 1620 && x <= 1690 && y >= 55 && y <= 98) return Transition("退本确认", "申请退本");
            if (page == "退本确认" && x >= 1050 && x <= 1170 && y >= 752 && y <= 826)
                return Transition(CannotExit ? "退本加载" : "主界面", "确定退本");
            return false;
        }

        private bool StartAllyBattle()
        {
            Require(assistantEnabled && !commanded && !TeamIncomplete && !MissingAtPull && !DeadAtPull, "武学助手已启用且实际队伍满员后才真正开战");
            if (LateBattleRecommendation && !keptBattleSetup) return Transition("武学推荐", "开战动作遇到推荐配置询问");
            commanded = true;
            fightBegan = elapsed;
            return Transition(page, "助战开战");
        }

        private bool Transition(string next, string action)
        {
            page = next;
            Actions.Add(action);
            return true;
        }
        public void Delay(int milliseconds) { elapsed += milliseconds; }
        public void Log(string message)
        {
            Messages.Add(message);
            if (StopOnMessage != null && message.StartsWith(StopOnMessage, StringComparison.Ordinal))
                CancelAt = elapsed;
        }
        internal bool InBag { get { return page != "主界面"; } }
        public void Dispose() { pixels.Dispose(); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Cases()
    {
        var ui = new FakeUi(0);
        Require(BjxTenSoloTask.Run(ui), "零额度应正常完成任务");
        Require(String.Join("、", ui.Actions) == "打开背包、展开我的货币、打开侠行点详情、关闭背包" && !ui.InBag,
            "零额度任务必须关闭背包并留在主界面");
        Require(ui.Messages.Exists(m => m.Contains("剩余量为 0") && m.Contains("完成")), "零额度结束原因缺失");
        Console.WriteLine("PASS: 零额度关闭背包并完成任务");

        ui = new FakeUi(0) { HasExpiringBagItems = true };
        Require(BjxTenSoloTask.Run(ui) && !ui.InBag && ui.Actions.Contains("打开侠行点详情"),
            "有临期物品的角色也应能打开侠行点详情并回到主界面");

        ui = new FakeUi(null, 0);
        Require(BjxTenSoloTask.Run(ui), "重开背包恢复读数后应正常结束");
        Require(String.Join("、", ui.Actions) ==
            "打开背包、展开我的货币、打开侠行点详情、关闭背包、打开背包、打开侠行点详情、关闭背包" && !ui.InBag,
            "首次无法读取时必须关闭并重开一次");
        Require(ui.Messages.Exists(m => m.Contains("剩余量为 0") && m.Contains("完成")), "重开后应按新读到的零余量正常结束");
        Console.WriteLine("PASS: 首次无法读数，重开一次并报告恢复的余量");

        ui = new FakeUi(null, null);
        Require(!BjxTenSoloTask.Run(ui), "两次无法读数应结束本项");
        Require(String.Join("、", ui.Actions) ==
            "打开背包、展开我的货币、打开侠行点详情、关闭背包、打开背包、打开侠行点详情、关闭背包" && !ui.InBag,
            "读数持续失败时最多重开一次，且应返回主界面");
        Require(ui.Messages.Exists(m => m.Contains("仍无法读取") && m.Contains("结束本项")), "重开失败后应报告结束原因");
        Console.WriteLine("PASS: 两次无法读数只结束本项并报告原因");

        ui = new FakeUi(null, 375) { CancelAt = 500 };
        Require(!BjxTenSoloTask.Run(ui), "在等待额度时停止应结束本项");
        Require(String.Join("、", ui.Actions) == "打开背包、展开我的货币、打开侠行点详情", "停止后不能关闭或重开背包");
        Require(ui.Messages.Exists(m => m.Contains("已停止")), "应报告已停止十人单刷");
        Console.WriteLine("PASS: 等待中停止，不再发送输入");

        ui = new FakeUi(0) { CannotClose = true };
        try { BjxTenSoloTask.Run(ui); throw new Exception("无法确认返回时不能正常结束"); }
        catch (InvalidOperationException error) { Require(error.Message.Contains("未能确认回到主界面"), error.Message); }
        Require(ui.Actions.FindAll(action => action == "关闭背包").Count == 1 && ui.InBag, "关闭失败后不能重复点击");
        Require(!ui.Messages.Exists(m => m.Contains("已完成")), "关闭失败后不能报告完成");
        Console.WriteLine("PASS: 无法确认返回主界面时停止，关闭按钮只点一次");

        using (var black = new Bitmap(1920, 1080))
        using (var blackScreen = new FakeUi(0))
        {
            blackScreen.Replay = (page, expanded) => BjxTenSoloVision.Analyze(black, new BjxLoginFrame { Window = 7 });
            try { BjxTenSoloTask.Run(blackScreen); throw new Exception("黑帧不能确认为主界面"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("需要已登录的无界主界面"), error.Message); }
            Require(blackScreen.Actions.Count == 0, "黑帧时不能发送输入");
            Console.WriteLine("PASS: 黑帧等待超时，背包入口没有被点击");
        }
        using (var bottomHud = new FakeUi(0) { BottomHud = true })
        {
            try { BjxTenSoloTask.Run(bottomHud); throw new Exception("头像在底部的主界面不能开始十人单刷"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("人物头像在左上角"), error.Message); }
            Require(bottomHud.Actions.Count == 0, "未确认左上角色信息时不得打开背包");
            Console.WriteLine("PASS: 人物头像在底部时明确报告左上角布局要求，未操作游戏");
        }
    }

    private static void RosterToggleCase()
    {
        using (var bitmap = new Bitmap(1920,1080))
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.Clear(Color.Black);
            graphics.FillRectangle(Brushes.White, 128, 355, 161, 12);
            graphics.FillRectangle(Brushes.Gray, 378, 358, 161, 10);
            graphics.FillRectangle(Brushes.Gray, 628, 358, 161, 10);
            Require(BjxTenSoloVision.RosterRoleRowOffset(bitmap,158,new[]{0,1,2}) == 160,
                "焦点白框不能偏移职责图标，应以同排普通边定位");
            Require(BjxTenSoloVision.RosterRoleRowOffset(bitmap,158,new[]{0}) == 158,
                "单张只有焦点白边时应沿用姓名行中心");
            Require(BjxTenSoloVision.RosterRoleRowOffset(bitmap,158,new[]{1}) == 160,
                "单张中性边也可定位");
            graphics.FillRectangle(Brushes.Gray, 878, 359, 161, 10);
            Require(BjxTenSoloVision.RosterRoleRowOffset(bitmap,158,new[]{1,3}) == 158,
                "两条中性边支持数相同应沿用姓名行中心");
        }
        var before = new BjxTenSoloFrame { RosterReadable = true, SelectionCount = 9 };
        var after = new BjxTenSoloFrame { RosterReadable = true, SelectionCount = 8 };
        string[] names = { "年小鹿", "鲤素", "沈剑心" };
        for (int i = 0; i < names.Length; i++)
        {
            before.RosterCards.Add(new BjxTenSoloCard { Name=names[i], Loaned=true, Role=BjxTenSoloRole.Damage,
                Selected=i<2, Target=new BjxLoginText { X=207+i*250, Y=504 } });
            after.RosterCards.Add(new BjxTenSoloCard { Name=names[i], Loaned=true, Role=BjxTenSoloRole.Damage,
                Selected=i==1, Target=new BjxLoginText { X=207+i*250, Y=513 } });
        }
        before.RosterAnchors.Add("4/归云/70",498);
        after.RosterAnchors.Add("4/阮归云/70",507);
        var target = before.RosterCards[0];
        Require(BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "云雪河取消年小鹿后完整卡同移9像素应通过");
        after.RosterReadable = false; after.RosterSlotsReadable = true;
        after.RosterCards[2].Role = BjxTenSoloRole.Unknown;
        Require(BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "其它已实名卡的职责或体力暂缺仍可核实目标单击");
        after.RosterCards[0].Role = BjxTenSoloRole.Unknown;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "所点卡自身职责不可读不得确认");
        after.RosterCards[0].Role = BjxTenSoloRole.Damage;
        after.RosterCards[2].Level = "75";
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "无关卡变成不同等级时也不得确认同页");
        after.RosterCards[2].Level = null;
        after.RosterCards[2].Role = BjxTenSoloRole.Damage;
        after.RosterSlotsReadable = false;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "无法绑定可见卡位时不得确认");
        after.RosterReadable = true;
        after.SelectionCount = 9;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "预选人数未变不得确认");
        after.SelectionCount = 8;
        after.RosterCards[1].Selected = false;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "有其他完整卡同时变更不得确认");
        after.RosterCards[1].Selected = true;
        after.RosterCards[2].Loaned = false;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "同名异卡不得确认");
        after.RosterCards[2].Loaned = true;
        after.RosterCards[1].Target.Y += 8;
        Require(!BjxTenSoloTask.ConfirmedRosterToggle(before,after,target,false), "不一致的行位移不得确认");
        Console.WriteLine("PASS: 云雪河召请中轻移页面仍只接受目标完整卡的一次选择变更");
    }

    private static void RosterConfirmCases()
    {
        var frame = new BjxLoginFrame();
        using (var pixels = new Bitmap(1920, 1080))
        {
            FakeUi.Add(frame, "确认召请", 1050, 964, 144, 42);
            Require(BjxTenSoloVision.Analyze(pixels, frame).ConfirmRoster == null, "没有召请面板标题时不得选择右侧按钮");
            FakeUi.Add(frame, "请确认需要召请的侠客(9/9)", 690, 105, 432, 43);
            var confirm = BjxTenSoloVision.Analyze(pixels, frame).ConfirmRoster;
            Require(confirm != null && confirm.X == 1050, "右侧确认按钮必须使用原文框的位置");
            FakeUi.Add(frame, "确认召请", 888, 964, 144, 42);
            Require(BjxTenSoloVision.Analyze(pixels, frame).ConfirmRoster == null, "同时出现两个确认按钮时不得选择");
            frame.Texts.RemoveAt(0);
            confirm = BjxTenSoloVision.Analyze(pixels, frame).ConfirmRoster;
            Require(confirm != null && confirm.X == 888, "居中确认按钮沿用原识别位置");
            frame.Texts.RemoveAt(1);
            FakeUi.Add(frame, "确认召请", 1050, 900, 144, 42);
            FakeUi.Add(frame, "取消召请", 1050, 964, 144, 42);
            Require(BjxTenSoloVision.Analyze(pixels, frame).ConfirmRoster == null, "按钮不在底部或名称不符时不得选择");
        }
        Console.WriteLine("PASS: 两种召请布局须有面板标题和唯一准确按钮");
        foreach (string variant in new[] { "一致", "次框同名带点", "首框带点", "次框错名带点", "次框多点", "姓名不同", "等级不同", "局部越界", "异窗", "重复" })
        {
            var page = new BjxLoginFrame { Window = 7 };
            FakeUi.Add(page, "请确认需要召请的侠客(9/9)", 690, 105, 432, 43);
            FakeUi.Add(page, "姜棠79级.", 120, 198, 173, 34);
            BjxTenSoloVision.RecheckRosterName(page, (x,y,w) =>
            {
                var word = new BjxLoginText { Text = "姜棠79级", Window = 7, X = x + 4, Y = y + 12, Width = 87, Height = 22 };
                if (x == 149 && variant == "首框带点") word.Text += ".";
                if (x == 146)
                {
                    if (variant == "次框同名带点") word.Text += ".";
                    if (variant == "次框错名带点") word.Text = "春棠79级.";
                    if (variant == "次框多点") word.Text += "..";
                    if (variant == "姓名不同") word.Text = "春棠79级";
                    if (variant == "等级不同") word.Text = "姜棠78级";
                    if (variant == "局部越界") word.X = x - 1;
                    if (variant == "异窗") word.Window = 8;
                    if (variant == "重复") return new[] { word, word };
                }
                return new[] { word };
            });
            Require(page.Texts.Last().Text == (variant == "一致" || variant == "次框同名带点" ? "姜棠79级" : "姜棠79级."),
                "预选号误读为点时须在同张卡上复核完整姓名和等级：" + variant);
        }
        {
            var page = new BjxLoginFrame { Window = 7 };
            FakeUi.Add(page, "请确认需要召请的侠客(8/9)", 690, 105, 432, 43);
            FakeUi.Add(page, "姜棠79级.", 864, 353, 136, 34);
            BjxTenSoloVision.RecheckRosterName(page, (x,y,w) =>
            {
                if (x == 899 && y == 344 && w == 148)
                    return new[] { new BjxLoginText { Text = "姜棠79级", Window = 7, X = 903, Y = 358, Width = 94, Height = 27 } };
                if (x == 896 && y == 343 && w == 142)
                    return new[] { new BjxLoginText { Text = "姜棠79级", Window = 7, X = 901, Y = 360, Width = 97, Height = 24 } };
                return new[] { new BjxLoginText { Text = "79级", Window = 7, X = 954, Y = 365, Width = 38, Height = 16 } };
            });
            Require(page.Texts.Last().Text == "姜棠79级", "滚动换卡后两次读全姓名和等级，避开预选号并保留首字");
        }
        foreach(var variant in new[]{"缺末括号","人数缺失","满额变10","分母改变","错误分隔","缺少召回","按钮错位","异窗确认","标题重复"})
        {
            using(var pixels=new Bitmap(1920,1080))
            {
                var clippedPage=new BjxLoginFrame{Window=7};
                string label=variant=="人数缺失"?"请确认需要召请的侠客（/9":variant=="满额变10"?"请确认需要召请的侠客（10/9":
                    variant=="分母改变"?"请确认需要召请的侠客（7/8":variant=="错误分隔"?"请确认需要召请的侠客（719":"请确认需要召请的侠客（7/9";
                FakeUi.Add(clippedPage,label,692,107,420,39);
                if(variant=="标题重复")FakeUi.Add(clippedPage,label,692,107,420,39);
                if(variant!="缺少召回")FakeUi.Add(clippedPage,"全部召回",720,958,148,52);
                FakeUi.Add(clippedPage,"确认召请",1050,variant=="按钮错位"?900:964,144,42);
                if(variant=="异窗确认")clippedPage.Texts.Last().Window=8;
                var roster=BjxTenSoloVision.Analyze(pixels,clippedPage);
                bool expected=variant=="缺末括号";
                Require(BjxTenSoloVision.IsRosterPage(clippedPage)==expected && (roster.SelectionCount==7)==expected &&
                    (roster.ConfirmRoster!=null)==expected,"滚动后缺右括号的7/9标题："+variant);
            }
        }
        Console.WriteLine("PASS: 滚动后缺右括号只接受同窗唯一标题、完整人数和底部召回及确认布局");
    }

    private static void PilotEntryCase()
    {
        using (var ui = new FakeUi(1670, 1410) { MuExhausted = true, BossAvailable = true, RightRosterConfirm = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui), "沐晴柔体力为零时应召请三位可用治疗，并以五位输出满员开战");
            Require(ui.Actions.Contains("确认召请") && ui.Actions.Contains("助战开战") &&
                !ui.Actions.Contains("选中 +沐晴柔79级"), "三奶阵容需要提交并由实际队伍确认：" + String.Join("、", ui.Actions));
            Console.WriteLine("PASS: 九位预选时从右侧确认召请，按三治疗五输出核队后开战");
        }
        using (var ui = new FakeUi(1670, 1410) { SavedRoster = true, SameNameSummonIgnored = true, BossAvailable = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui), "同名借用卡无法换成已结交卡时，应安全退本再结束本轮清单");
            Require(ui.Actions.Contains("确认召请") && !ui.Actions.Contains("启动武学助手") &&
                ui.Actions.Contains("确定退本"), "同名卡换人未生效时应退本：" + String.Join("、", ui.Actions));
            Console.WriteLine("PASS: 同名借用卡留在实际队伍中时不启动战斗");
        }
        using (var ui = new FakeUi(1670, 1410) { WideTeaRoster = true, MuExhausted = true, BossAvailable = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui), "缺岳时按顺位选康，沐体力归零时选赵、阮、温，输出按茶饼末尾取五位");
            Require(ui.Actions.Contains("选中 康宴别69级") && ui.Actions.Contains("选中 何其鲜69级") &&
                !ui.Actions.Contains("选中 沈剑心75级") && ui.Actions.Contains("助战开战"),
                "茶饼优先须按末尾顺位挤掉沈剑心和普通输出：" + String.Join("、", ui.Actions));
            Console.WriteLine("PASS: 实际候选改变时按坦克和治疗顺位，五个输出席位选取茶饼末尾");
        }
        using (var ui = new FakeUi(1670, 1670) { AlreadyDefeated = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, true), "进度已推进的老一不能通过首验");
            Require(String.Join("、", ui.Actions) ==
                "打开背包、展开我的货币、打开侠行点详情、关闭背包、打开菜单、打开秘境、打开秘境大全、打开团队秘境、输入雷域大泽、搜索雷域大泽、选择10人普通、打开首领击伤进度、收起首领击伤进度、选择单人前往、确认单人入本、申请退本、确定退本、打开背包、打开侠行点详情、关闭背包",
                "已推进的进度应从正确模式入本、跳过开怪、确认退本并复查额度：" + String.Join("、", ui.Actions));
            Require(ui.Messages.Exists(m => m.Contains("巨型尖吻凤无法挑战")), "应报告老一不可挑战");
            Console.WriteLine("PASS: 核对 10 人普通单人模式，进度已推进时退本并复查额度");
        }
        using (var ui = new FakeUi(1670) { WrongInstanceConfirmation = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui, true); throw new Exception("组队入本不能正常结束"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("单人入本对话"), error.Message); }
            Require(ui.Actions[ui.Actions.Count - 1] == "选择单人前往", "组队确认框不得点击确认");
            Console.WriteLine("PASS: 组队入本对话出现时停止，无确认输入");
        }
        using (var ui = new FakeUi(1670) { AlreadyDefeated = true, CannotExit = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui, true); throw new Exception("无法确认退本不能正常结束"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认同一角色已退本"), error.Message); }
            Require(ui.Actions[ui.Actions.Count - 1] == "确定退本" && !ui.Messages.Exists(m => m.Contains("已确认同一角色退本")),
                "黑帧退本不得查背包或报告成功");
            Console.WriteLine("PASS: 退本未确认，停止整条队列且不复查额度");
        }
        using (var ui = new FakeUi(1670, 1670) { TeamIncomplete = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, true), "实际队伍缺员不能通过首验");
            Require(ui.Actions.Contains("确认召请") && ui.Actions.Contains("打开实际队伍") && ui.Actions.Contains("确定退本"),
                "9/9 的预选阵容不能代替实际队伍，缺员应安全退本：" + String.Join("、", ui.Actions));
            Require(ui.Messages.Exists(m => m.Contains("实际出战") && m.Contains("无法确认满员")), "应报告无法确认实际出战满员");
            Require(ui.Actions.Contains("撤下 沈剑心90级") && ui.Actions.Contains("选中 沈剑心75级"), "应召请已结交的沈剑心");
            int confirmAt=ui.Actions.IndexOf("确认召请");
            Require(confirmAt>0 && ui.Actions[confirmAt-1].StartsWith("选中 "),
                "第九张实名卡及9/9已核实后直接提交，不再滚动遮掉刚核实的绿角");
            Console.WriteLine("PASS: 重配合规阵容，预选 9/9 而实际队伍缺员时退本");
        }
        using (var ui = new FakeUi(1670, 1670) { StoryInteractionsRequired = 5, SavedRoster = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, true), "缺少传送后的首领证据不能通过首验");
            Require(ui.Actions.FindAll(action => action == "游戏内寻路").Count == 1 &&
                ui.Actions.FindAll(action => action == "与衣旎对话").Count == 5 && ui.Actions.Contains("选择衣旎传送"),
                "通过衣旎传送，等待较长剧情并重新互动，不重复寻路：" + String.Join("、", ui.Actions));
            Require(ui.Actions.Contains("保留当前助战阵容") && ui.Actions.Contains("打开实际队伍") && !ui.Actions.Contains("确认召请"),
                "保留现有合规阵容时应核对实际出战，无需重新召请");
            Require(ui.Actions.Contains("确定退本"), "缺少首领证据应安全退本");
            Console.WriteLine("PASS: 游戏内寻路到衣旎并传送，等待较长剧情期间有间隔地重新互动");
        }
    }

    private static void PilotVictoryCase()
    {
        foreach (int after in new[] { 1410, 1670 })
        using (var ui = new FakeUi(1670, after) { BossAvailable = true, AssistantRecommendation = after < 1670,
            LateBattleRecommendation = after == 1670, UseRuntimeShortcuts = after == 1670, GearUnavailable = after == 1670 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            bool result = BjxTenSoloTask.Run(ui);
            Require(result && ui.Messages.Exists(m => m.Contains("清单已结束") && m.EndsWith(after.ToString())),
                "确认退本后，正式清单应按所读额度报告清单结束，奖点未下降时也应报告剩余量");
            int party = ui.Actions.IndexOf("在老一前打开实际队伍"), assistant = ui.Actions.IndexOf("启动武学助手");
            int pull = ui.Actions.IndexOf("助战开战"), exit = ui.Actions.IndexOf("确定退本");
            int follow = ui.Actions.IndexOf("跟随巨型尖吻凤"), keep = ui.Actions.IndexOf("保留当前武学配置");
            int back = ui.Actions.IndexOf("退出武学配置推荐");
            Require(party >= 0 && party < follow && follow < assistant && assistant < keep && keep < back && back < pull && pull < exit && ui.Actions.LastIndexOf("打开背包") > exit,
                "首验必须在实际满员后开怪，退本后再读背包：" + String.Join("、", ui.Actions));
            Require(ui.Messages.Exists(m => m.Contains("首验通过")) == (after < 1670), "应据周额度变化显式记录首验结果");
            if (after == 1670) Require(ui.Actions.IndexOf("从编辑返回快捷操作") >= 0 &&
                ui.Actions.IndexOf("从编辑返回快捷操作") < ui.Actions.IndexOf("打开召请") &&
                ui.Actions.FindAll(action => action == "关闭快捷操作").Count >= 2,
                "切换进入编辑页时只返回快捷操作面板，召请和开战都必须用真正的操作按钮");
            Console.WriteLine("PASS: 同入口回放满员开战、武学助手、首领击败及退本后额度 " + after);
        }
        using (var ui = new FakeUi(1670, 1670) { BossAvailable = true, MissingAtPull = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, true), "到达老一时少一位助战侠客不能开怪");
            Require(ui.Actions.Contains("打开实际队伍") && ui.Actions.Contains("在老一前打开实际队伍") &&
                !ui.Actions.Contains("启动武学助手") && !ui.Actions.Contains("助战开战") && ui.Actions.Contains("确定退本"),
                "初次召请满员后，开怪前仍须再次核对实际出战并在缺员时退出");
            Console.WriteLine("PASS: 初次召请满员，老一前复查缺员时不开战并退本");
        }
        using (var ui = new FakeUi(1670, 1410) { BossAvailable = true, AllyFallsAtPull = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui), "实际队伍仍显示十人、但有侠客失去生命时，应按同一规则重新召请后开怪");
            Require(ui.Actions.FindAll(action => action == "确认召请").Count == 2 &&
                ui.Actions.IndexOf("跟随巨型尖吻凤") < ui.Actions.LastIndexOf("确认召请") &&
                ui.Actions.LastIndexOf("确认召请") < ui.Actions.IndexOf("助战开战"),
                "复查可补满的死亡侠客须在开战前补齐：" + String.Join("、", ui.Actions));
            Console.WriteLine("PASS: 实际队伍人数不变但失去生命时重新召请，复核后开战");
        }
    }

    private static void BattleRecoveryCases()
    {
        using (var ui = new FakeUi(1670, 1410) {
            BossAvailable = true, VictoryAfter = 450000, ShowCompanionDeath = true,
            BattleHealth = age => age < 100000 ? "1830.60万" : (age < 200000 ? "1615.24万" : "603.02万"),
            BattlePhase = age => age < 320000 ? "阶段 1/3" : "阶段 2/3"
        })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui) && ui.FightAge >= 450000 &&
                ui.Messages.Exists(message => message.Contains("已确认击败巨型尖吻凤")) &&
                ui.Actions.FindAll(action => action == "助战开战").Count == 1 && !ui.Actions.Contains("回城复活"),
                "侠客阵亡后，已核对的首领血量新低与阶段推进均应延长等待，直到 1/6");
            Console.WriteLine("PASS: 战中侠客阵亡，首领血量和阶段有效推进，持续等待直到确认击败");
        }
        using (var ui = new FakeUi(1670, 1670, 1410) { BossAvailable = true, PlayerDeathAttempts = 1, DeathAfter = 12000, VictoryAfter = 16000 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui), "本人死亡回城后应重进同一副本并完成仍可挑战的老一");
            int revive = ui.Actions.IndexOf("回城复活");
            int firstBagAfterRevive = ui.Actions.IndexOf("打开背包", revive + 1);
            int retryEntry = ui.Actions.LastIndexOf("确认单人入本");
            Require(ui.Actions.FindAll(action => action == "助战开战").Count == 2 &&
                ui.Actions.FindAll(action => action == "在老一前打开实际队伍").Count == 2 &&
                revive > ui.Actions.IndexOf("助战开战") && revive < firstBagAfterRevive && firstBagAfterRevive < retryEntry,
                "本人复活并确认退出后核对额度、重进、重新核对实际队伍，再次开怪");
            Console.WriteLine("PASS: 本人战中死亡，回城确认同一角色和额度，重新进本与满员开怪");
        }
    }

    private static void PrePullDeathCases()
    {
        using (var ui = new FakeUi(1670, 1670, 1410) { BossAvailable = true, DeathOnRouteAttempts = 1, RevivalLanding = "副本内" })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            bool completed = BjxTenSoloTask.Run(ui, retryLimit: 1);
            int revive = ui.Actions.IndexOf("回城复活");
            int firstExit = ui.Actions.IndexOf("确定退本");
            int bag = ui.Actions.IndexOf("打开背包", firstExit + 1);
            int reentry = ui.Actions.LastIndexOf("确认单人入本");
            Require(completed && revive > ui.Actions.IndexOf("游戏内寻路") && revive < firstExit && firstExit < bag && bag < reentry &&
                reentry < ui.Actions.IndexOf("助战开战") && ui.Actions.FindAll(action => action == "助战开战").Count == 1 &&
                ui.Messages.Exists(message => message.Contains("清单已结束") && message.EndsWith("1410")),
                "开怪前死亡须在同一角色复活、确认退本并读到正额度后重进当前秘境，再核对满员并开战：" + String.Join("、", ui.Actions));
            Console.WriteLine("PASS: 开怪前死亡，复活和退本后复查正额度，重进当前秘境再开怪");
        }
        foreach (int remaining in new[] { 0, 1670 })
        using (var ui = new FakeUi(1670, remaining) { DeathOnRouteAttempts = 1 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            bool completed = BjxTenSoloTask.Run(ui, retryLimit: remaining == 0 ? 2 : 0);
            int revive = ui.Actions.IndexOf("回城复活");
            Require(completed && revive >= 0 && revive < ui.Actions.LastIndexOf("打开背包") &&
                ui.Actions.FindAll(action => action == "确认单人入本").Count == 1 && !ui.Actions.Contains("助战开战") &&
                ui.Messages.Exists(message => message.Contains(remaining == 0 ? "剩余量为 0" : "已用完重跑次数")),
                "开怪前死亡，回城后额度归零或已无重跑次数时不得重进当前秘境");
        }
        Console.WriteLine("PASS: 开怪前死亡后归零或重跑次数耗尽，确认退本并查额度后结束");
        using (var ui = new FakeUi(1670) { UnknownHealthOnRoute = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui); throw new Exception("血量不明时不能确认本人死亡或安全退本"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认当前秘境的退出入口"), error.Message); }
            Require(ui.Actions.Last() == "游戏内寻路", "血量不明时不得点击复活、退本、背包或再次入本");
            Console.WriteLine("PASS: 开怪前血量不明，不推断死亡，无法确认退出入口时停止整条队列");
        }
    }

    private static void BattleStallCases()
    {
        foreach (int retries in new[] { 0, 1, 2, 3 })
        {
            var readings = new int?[retries + 2];
            for (int i = 0; i < readings.Length; i++) readings[i] = 1670;
            using (var ui = new FakeUi(readings) {
                BossAvailable = true, VictoryAfter = Int32.MaxValue,
                BattleHealth = age => age / 1000 % 2 == 0 ? "1830.60万" : "1615.24万"
            })
            {
                ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
                bool result = retries == 2 ? BjxTenSoloTask.Run(ui) : BjxTenSoloTask.Run(ui, retryLimit: retries);
                Require(result && ui.Actions.FindAll(action => action == "确定退本").Count == retries + 1 &&
                    ui.Actions.FindAll(action => action == "打开背包").Count == retries + 2 &&
                    ui.Messages.Exists(message => message.Contains("已用完重跑次数")) &&
                    ui.FightAge >= 180000 && ui.FightAge < 185000 && !ui.Actions.Contains("回城复活"),
                    "战斗反复回到同一血量时按三分钟卡住处理，次数用完后确认退本并复查额度：" + retries);
            }
        }
        Console.WriteLine("PASS: 卡住后三分钟退本，重跑上限 0、1、默认 2 和 3 均按当前副本执行");
    }

    private static void ReentryCases()
    {
        using (var ui = new FakeUi(1670, 1670, 1410) { BossAvailable = true, PlayerDeathAttempts = 1, ClearedFromEntry = 2 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui) && ui.Actions.FindAll(action => action == "确认单人入本").Count == 2 &&
                ui.Messages.Exists(message => message.Contains("巨型尖吻凤无法挑战")) &&
                ui.Actions.FindAll(action => action == "助战开战").Count == 1 && ui.Actions.Contains("确定退本"),
                "重进后以游戏 1/6 进度为准，已击败首领直接退本");
            Console.WriteLine("PASS: 重进读取游戏进度 1/6，已击败的老一跳过");
        }
        using (var ui = new FakeUi(1670, 1670, 1410) { BossAvailable = true, PlayerDeathAttempts = 1, WrongAreaFromEntry = 2 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui); throw new Exception("重进后其他秘境的同样进度不能证明进了雷域大泽"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认同一角色已进雷域大泽"), error.Message); }
            Require(ui.Actions[ui.Actions.Count - 1] == "确认单人入本" &&
                ui.Actions.FindAll(action => action == "助战开战").Count == 1,
                "实测区域未确认时停止整条队列，不在错误副本内召请、寻路或开战");
            Console.WriteLine("PASS: 重进仍严格核对实际秘境区域，拒绝相同进度的其他秘境");
        }
    }

    private static void InterruptedBattleCases()
    {
        using (var ui = new FakeUi(1670) { BossAvailable = true, PlayerDeathAttempts = 1, RevivalLanding = "复活未知血量" })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui); throw new Exception("回城后无本人正血量不能确认已复活"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认同一角色已复活并退本"), error.Message); }
            Require(ui.Actions[ui.Actions.Count - 1] == "回城复活", "未确认复活时不查背包或重进");
            Console.WriteLine("PASS: 复活后主界面仍未确认本人正血量，停止整条队列");
        }
        using (var ui = new FakeUi(1670) { BossAvailable = true, VictoryAfter = Int32.MaxValue, CannotExit = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui); throw new Exception("卡住后退本失败不能重跑本副本"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认同一角色已退本"), error.Message); }
            Require(ui.Actions[ui.Actions.Count - 1] == "确定退本" && ui.Actions.FindAll(action => action == "确认单人入本").Count == 1,
                "卡住后无法确认退本时不打开背包或重跑");
            Console.WriteLine("PASS: 卡住后退本加载无法确认，停止整条队列");
        }
        using (var ui = new FakeUi(1670, 0) { BossAvailable = true, PlayerDeathAttempts = 1, RevivalLanding = "副本内" })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui) && ui.Actions.IndexOf("回城复活") < ui.Actions.IndexOf("确定退本") &&
                ui.Actions.Contains("确定退本") && ui.Actions.FindAll(action => action == "确认单人入本").Count == 1 &&
                ui.Messages.Exists(message => message.Contains("剩余量为 0")),
                "本人在秘境复活时必须先确认退本，额度归零结束");
            Console.WriteLine("PASS: 复活后仍在秘境，确认退本后读取零额度并结束");
        }
        using (var ui = new FakeUi(1670, null, null) { BossAvailable = true, PlayerDeathAttempts = 1 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui) && ui.Actions.FindAll(action => action == "打开背包").Count == 3 &&
                ui.Actions.FindAll(action => action == "确认单人入本").Count == 1 &&
                ui.Messages.Exists(message => message.Contains("确认退本后重开背包仍无法读取")),
                "重开背包后额度仍未知时结束本项，不重跑");
            Console.WriteLine("PASS: 恢复后额度重读两次仍失败，结束本项");
        }
        using (var ui = new FakeUi(1670) { BossAvailable = true, VictoryAfter = Int32.MaxValue, CancelDuringBattleAt = 15000 })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui) && ui.Actions.Contains("助战开战") && !ui.Actions.Contains("申请退本") &&
                ui.Messages.Exists(message => message.Contains("已停止")), "战斗等待中停止后不能发送复活、退本或背包输入");
            Console.WriteLine("PASS: 战斗观察中使用现有停止，停止后不发送输入");
        }
    }

    private static BjxTenSoloFrame EnterFixtureRaid(IBjxTenSoloUi ui, string character)
    {
        ui.Click(ui.Capture().MainMenu);
        BjxLoginText entry = ui.Capture().SoloEntry;
        Require(entry != null && entry.Text == "回放秘境 10 人英雄单人模式", "夹具须识别精确秘境与模式");
        ui.Click(entry);
        BjxTenSoloFrame inside = ui.Capture();
        Require(inside.Character == character && inside.RaidProgressVisible && !inside.LeiyuArea, "实际入本画面须属于回放秘境和同一角色");
        return inside;
    }

    private static string FightFixtureBoss(IBjxTenSoloUi ui, string character, string[] companions, out BjxTenSoloTask.BattleFailure failure)
    {
        failure = BjxTenSoloTask.BattleFailure.None;
        BjxTenSoloFrame before = ui.Capture();
        ui.Click(before.PathToNext);
        BjxTenSoloFrame ready = ui.Capture();
        Require(ready.Character == character && ready.ActiveParty != null && companions.Length == 9 &&
            new HashSet<string>(ready.ActiveParty.Skip(1)).SetEquals(companions), "回放首领前须有刚核对的出战阵容");
        ui.Click(ready.Engage);
        BjxTenSoloFrame after = ui.Capture();
        return after.Character == character && after.BossesDefeated == before.BossesDefeated + 1 ? null : "回放首领进度未推进";
    }

    private static readonly BjxTenSoloTask.Raid FixtureRaid = new BjxTenSoloTask.Raid("回放秘境", "10 人英雄单人模式", 6,
        EnterFixtureRaid, frame => frame.RaidProgressVisible && !frame.LeiyuArea,
        new BjxTenSoloTask.Target("回放首领", 0, FightFixtureBoss));
    private static readonly BjxTenSoloTask.Raid[] ReplayRaids = { BjxTenSoloTask.Leiyu, FixtureRaid };
    private const string FixtureEntered = "确认回放秘境 10 人英雄单人入本";

    private static void FixedRaidOrderCase()
    {
        using (var ui = new FakeUi(1670, 1670, 0) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, raids: ReplayRaids), "应执行清单中的两个副本并在额度归零时完成");
            int exit = ui.Actions.IndexOf("确定退本");
            int bag = ui.Actions.IndexOf("关闭背包", exit + 1);
            int second = ui.Actions.IndexOf(FixtureEntered);
            Require(exit >= 0 && exit < bag && bag < second && second < ui.Actions.IndexOf("击败回放首领") &&
                ui.Actions.LastIndexOf("确定退本") < ui.Actions.LastIndexOf("打开背包") &&
                ui.Messages.Exists(m => m.Contains("剩余量为 0")) && !ui.Messages.Exists(m => m.Contains("清单已结束")),
                "第二本只能在第一本确认退本并读正额度后开跑，并在归零后停止");
            Console.WriteLine("PASS: 退本后仍有正额度，按顺序进入第二本，额度归零完成");
        }
    }

    private static void SameRaidTargetsCases()
    {
        BjxTenSoloTask.Raid leiyu = BjxTenSoloTask.Leiyu;
        var grouped = new BjxTenSoloTask.Raid(leiyu.Name, leiyu.Mode, leiyu.BossCount, leiyu.Enter, leiyu.InRaid,
            leiyu.Targets[0], new BjxTenSoloTask.Target("回放老二", 1, FightFixtureBoss));
        foreach (bool alreadyCleared in new[] { false, true })
        using (var ui = new FakeUi(1670, 1150) {
            BossAvailable = true, FollowOnBoss = true, AlreadyDefeated = alreadyCleared, AllyFallsAfterVictory = !alreadyCleared
        })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, raids: new[] { grouped }), "同秘境同模式的清单目标应在一次进本中处理");
            int firstFight = ui.Actions.IndexOf("助战开战"), second = ui.Actions.IndexOf("击败回放老二");
            int verifiedParty = ui.Actions.LastIndexOf("打开实际队伍");
            Require(ui.Actions.Count(action => action == "确认单人入本") == 1 &&
                ui.Actions.Count(action => action == "确定退本") == 1 && ui.Actions.Count(action => action == "打开背包") == 2 &&
                verifiedParty >= 0 && verifiedParty < second && second < ui.Actions.IndexOf("确定退本") &&
                ui.Messages.Exists(m => m.Contains("回放老二，通关进度 2/6")),
                "同本下一个目标依据新进度选取，开战前复查阵容，两场之间不能退本或打开背包");
            if (alreadyCleared) Require(firstFight < 0 && ui.Messages.Exists(m => m.Contains("巨型尖吻凤无法挑战")),
                "开始时进度已为 1/6，跳过老一并直接挑战同本老二");
            else Require(firstFight >= 0 && firstFight < ui.Actions.LastIndexOf("确认召请") && ui.Actions.LastIndexOf("确认召请") < verifiedParty,
                "第一场结束后发现实际出战减员，须补齐并复核后才挑战下一个目标");
        }
        Console.WriteLine("PASS: 同本同模式复用一次入场，按游戏进度续打，战间减员补齐后才开怪");
    }

    private static void InterruptedRaidOrderCases()
    {
        using (var ui = new FakeUi(1670, 1410) {
            BossAvailable = true, QueueReplay = true, StopOnMessage = "BJX 十人单刷已确认同一角色退本"
        })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, raids: ReplayRaids) && ui.Actions.Last() == "关闭背包" &&
                !ui.Messages.Exists(m => m.Contains("开始「回放秘境")) && ui.Messages.Exists(m => m.Contains("已停止")),
                "退本后即使知道尚有额度，触发停止也不得宣布或进入下一本");
        }
        using (var ui = new FakeUi(1670, null, null) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, raids: ReplayRaids) && !ui.Actions.Contains(FixtureEntered) &&
                ui.Actions.Count(action => action == "打开背包") == 3 &&
                ui.Messages.Exists(m => m.Contains("重开背包仍无法读取") && m.Contains("结束本项")),
                "退本后两次都读不到额度，应于秘境外结束当前任务，不得选择下一本");
        }
        using (var ui = new FakeUi(1670) { BossAvailable = true, QueueReplay = true, CannotExit = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            try { BjxTenSoloTask.Run(ui, raids: ReplayRaids); throw new Exception("无法确认退本必须停止整条队列"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("无法确认同一角色已退本"), error.Message); }
            Require(ui.Actions.Last() == "确定退本" && ui.Actions.Count(action => action == "打开背包") == 1 && !ui.Actions.Contains(FixtureEntered),
                "未确认退出时不得重开背包或进入下一本");
        }
        Console.WriteLine("PASS: 停止、额度重读失败或退本未确认时，均不选择下一本");
    }

    private static void ContinueAfterSkippedRaidCases()
    {
        foreach (int postExit in new[] { 0, 1670 })
        using (var ui = new FakeUi(1670, postExit, 930) { BossAvailable = true, QueueReplay = true, TeamIncomplete = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, raids: ReplayRaids) && !ui.Actions.Contains("助战开战") &&
                ui.Messages.Exists(m => m.Contains("无法确认满员")), "阵容无法补齐后应安全退本并记录缺位");
            if (postExit > 0)
            {
                Require(ui.Actions.IndexOf("确定退本") < ui.Actions.IndexOf(FixtureEntered) && ui.Actions.Contains("击败回放首领") &&
                    ui.Messages.Exists(m => m.Contains("清单已结束，本周侠行点剩余量为 930")), "阵容缺位但已退本且额度为正，应完成下一本并报告剩余量");
            }
            else Require(!ui.Actions.Contains(FixtureEntered) && ui.Messages.Exists(m => m.Contains("已完成，本周侠行点剩余量为 0")),
                "阵容缺位退本后额度归零，应结束清单");
        }
        using (var ui = new FakeUi(1670, 1670, 1670, 1210) { BossAvailable = true, QueueReplay = true, VictoryAfter = Int32.MaxValue })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, retryLimit: 1, raids: ReplayRaids), "当前副本用完重跑次数后允许顺延");
            int firstExit = ui.Actions.IndexOf("确定退本");
            int secondExit = ui.Actions.IndexOf("确定退本", firstExit + 1);
            Require(firstExit >= 0 && ui.Actions.Count(action => action == "确认单人入本") == 2 &&
                ui.Actions.LastIndexOf("确认单人入本") < secondExit && secondExit < ui.Actions.IndexOf("打开背包", secondExit + 1) &&
                ui.Actions.IndexOf("打开背包", secondExit + 1) < ui.Actions.IndexOf(FixtureEntered) &&
                ui.Messages.Exists(m => m.Contains("已用完重跑次数")) && ui.Messages.Exists(m => m.Contains("清单已结束，本周侠行点剩余量为 1210")),
                "卡住只重跑当前本，耗尽后须再次确认退本并实读正额度，才可选择下一本");
        }
        Console.WriteLine("PASS: 阵容缺位和重跑耗尽按退本后所得额度结束或顺延，清单耗尽报告余量");
    }

    private static void RaidQuotaAndWhitelistCases()
    {
        using (var ui = new FakeUi(0) { QueueReplay = true })
        {
            Require(BjxTenSoloTask.Run(ui, raids: ReplayRaids) && !ui.Actions.Contains("打开菜单") &&
                ui.Messages.Exists(m => m.Contains("已完成，本周侠行点剩余量为 0")), "开跑时额度归零，清单中有目标也应留在主界面");
        }
        using (var ui = new FakeUi(1670, 0) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, raids: ReplayRaids) && !ui.Actions.Contains(FixtureEntered) &&
                ui.Messages.Exists(m => m.Contains("已完成，本周侠行点剩余量为 0")), "第一本正常退本后额度归零，应结束清单");
        }
        using (var ui = new FakeUi(1670, null, 1410, 1180) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui, raids: ReplayRaids) && ui.Actions.Contains("击败回放首领") &&
                ui.Actions.Count(action => action == "打开背包") == 4 &&
                ui.Messages.Exists(m => m.Contains("重开背包一次")) &&
                ui.Messages.Exists(m => m.Contains("1670 → 1410")) && ui.Messages.Exists(m => m.Contains("清单已结束，本周侠行点剩余量为 1180")),
                "第一次退本后的额度空读可重开一次，恢复正额度后允许顺延");
        }
        using (var ui = new FakeUi(1670, 1410) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(BjxTenSoloTask.Run(ui) && !ui.Actions.Contains(FixtureEntered) &&
                ui.Messages.Exists(m => m.Contains("开始「雷域大泽 10 人普通单人模式 · 巨型尖吻凤」")) &&
                ui.Messages.Count(m => m.Contains("，开始「")) == 1 && ui.Messages.Exists(m => m.Contains("首验通过")),
                "正式入口只使用精确的已验收目标，且保留实机验收日志");
        }
        using (var ui = new FakeUi(1670, 1670) { BossAvailable = true, QueueReplay = true })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            Require(!BjxTenSoloTask.Run(ui, pilot: true, raids: ReplayRaids) && !ui.Actions.Contains(FixtureEntered) &&
                ui.Messages.Exists(m => m.Contains("首验未通过")), "独立首验只验证雷域大泽老一，且必须实际观察到额度下降");
        }
        Console.WriteLine("PASS: 初始和退本归零停止，重开背包恢复正额度后顺延，正式入口只执行已验收目标");
    }

    private static bool RaidScreen(FakeUi ui, BjxLoginFrame frame, string page)
    {
        if (page == "菜单")
        {
            FakeUi.Add(frame, "武学", 1378, 327, 70, 46);
            FakeUi.Add(frame, "秘境", 1672, 629, 66, 40);
            return true;
        }
        if (page == "大侠之路")
        {
            FakeUi.Add(frame, "大侠之路", 46, 13, 188, 56);
            FakeUi.Add(frame, "秘境", 66, 377, 72, 49);
            FakeUi.Add(frame, "秘境大全", 478, 994, 100, 28);
            return true;
        }
        if (page == "入本确认")
        {
            FakeUi.Add(frame, ui.WrongInstanceConfirmation ? "当前正在以组队模式进入10人普通雷域大泽，是否立即传入？" :
                "当前正在以单人模式进入10人普通雷域大泽，是否立即传入？", 554, 502, 800, 34);
            FakeUi.Add(frame, "确认", 1070, 768, 78, 45);
            FakeUi.Add(frame, "取消", 770, 768, 80, 43);
            return true;
        }
        if (page == "侠缘推荐" || page == "武学推荐")
        {
            if (page == "侠缘推荐")
                FakeUi.Add(frame, "当前侠缘配置可能不是最佳配置，是否自动配置为最佳配置？", 556, 502, 796, 34);
            else FakeUi.Add(frame, "是否要应用秘境推荐配置？", 780, 524, 348, 33);
            FakeUi.Add(frame, "确认", 1074, 770, 72, 40);
            FakeUi.Add(frame, "取消", 770, 768, 80, 43);
            return true;
        }
        if (page == "侠客快捷")
        {
            FakeUi.Add(frame, "侠客快捷（应对侠客玩法）", 1262, 19, 392, 40);
            FakeUi.Add(frame, "点击可配置快捷或取消快捷，最多配置3个。", 1286, 1008, 550, 36);
            FakeUi.Add(frame, "测试侠客", 193, 17, 107, 32);
            FakeUi.Add(frame, "15000/15000", 175, 48, 141, 25);
            return true;
        }
        if (page == "武学配置推荐")
        {
            FakeUi.Add(frame, "武学配置推荐", 46, 21, 276, 48);
            FakeUi.Add(frame, "秘境推荐", 396, 166, 262, 102);
            FakeUi.Add(frame, "竞技推荐", 1250, 158, 262, 112);
            FakeUi.Add(frame, "已装配", 460, 899, 142, 57);
            FakeUi.Add(frame, "应用配置", 1308, 907, 144, 41);
            return true;
        }
        if (page == "召请上" || page == "召请下")
        {
            ui.RosterScreen(frame, page == "召请上");
            return true;
        }
        if (page == "衣旎对话")
        {
            FakeUi.Add(frame, "衣旎，送我到巨型尖吻凤面...", 1310, 674, 364, 30);
            return true;
        }
        if (page == "副本内" || page == "实际队伍" || page == "回放首领面前" || page == "寻路后衣旎" || page == "传送后" ||
            page == "开怪前死亡" || page == "寻路后血量不明" ||
            page == "首领已选" || page == "队伍与首领" || page == "首领菜单" || page == "作战中" || page == "快捷操作")
        {
            if (page == "快捷操作")
            {
                FakeUi.Add(frame, "快捷操作", 1236, 19, 142, 42);
                FakeUi.Add(frame, "编辑快捷指令", 1306, 998, 214, 46);
                FakeUi.Add(frame, "主界面设置", 1626, 1000, 178, 42);
                FakeUi.Add(frame, "召请侠客 侠客跟随 侠客开战 侠客攻击 侠客停留", 1240, 815, 646, 34);
            }
            bool teamPage = page == "实际队伍" || page == "回放首领面前" || page == "队伍与首领" || page == "首领菜单" ||
                (page == "快捷操作" && ui.PanelShowsParty);
            if (teamPage)
            {
                bool incomplete = (ui.TeamIncomplete && !ui.FixtureRaidActive) || (ui.MissingAtPull && page == "队伍与首领" && ui.Followed);
                FakeUi.Add(frame, incomplete ? "9/25" : "10/25", 27, 333, 47, 18);
                FakeUi.Add(frame, "1~3", 121, 175, 38, 24);
                FakeUi.Add(frame, "全部", 303, 175, 50, 26);
                string[] names = ui.ActualParty();
                for (int i = 0; i < (incomplete ? 9 : 10); i++)
                    FakeUi.Add(frame, names[i], 96 + 94 * (i % 2), 238 + 52 * (i / 2), 58, 16);
                ui.PaintParty();
            }
            else FakeUi.Add(frame, "通关进度" + ui.RaidProgress + "/6", 92, 172, 178, 32);
            FakeUi.Add(frame, "寻路至下个目标点", 100, 222, 232, 36);
            FakeUi.Add(frame, "退出", 1634, 65, 46, 24);
            if (!ui.UseRuntimeShortcuts) FakeUi.Add(frame, "召请", 20, 1050, 42, 23);
            FakeUi.Add(frame, "切换", 24, 878, 37, 22);
            if (!ui.UseRuntimeShortcuts) FakeUi.Add(frame, "开战", 23, 935, 35, 21);
            FakeUi.Add(frame, ui.RaidArea, 1740, 162, 76, 22);
            if (page == "传送后") FakeUi.Add(frame, "[Tab]", 1790, 536, 64, 23);
            if (page == "首领已选" || page == "队伍与首领" || page == "首领菜单" || page == "作战中" ||
                (page == "快捷操作" && ui.PanelShowsParty))
            {
                FakeUi.Add(frame, ui.Followed ? "巨型尖吻凤2尺" : "巨型尖吻凤19尺", 712, 13, 162, 34);
                if (page == "首领菜单")
                {
                    FakeUi.Add(frame, "巨型尖吻凤", 784, 146, 176, 32);
                    FakeUi.Add(frame, "跟随", 702, 220, 68, 33);
                    FakeUi.Add(frame, "顶部锁定焦点", 902, 220, 208, 34);
                }
                ui.PaintAssistant();
                string health = ui.BattleHealth != null ? ui.BattleHealth(ui.FightAge) : (page == "作战中" ? "1203.00万" : "1830.60万");
                FakeUi.Add(frame, health + "/1830.60万", 792, 47, 205, 18);
                if (ui.BattlePhase != null) FakeUi.Add(frame, ui.BattlePhase(ui.FightAge), 830, 84, 160, 21);
                FakeUi.Add(frame, "助手[~]", 1675, 537, 67, 25);
            }
            if (page == "作战中" && ui.ShowCompanionDeath && ui.FightAge >= 10000)
            {
                FakeUi.Add(frame, "侠客阵亡", 142, 303, 70, 23);
                FakeUi.Add(frame, "0/19000", 142, 327, 72, 20);
            }
            if (page == "寻路后衣旎")
            {
                FakeUi.Add(frame, "[F]", 1265, 392, 35, 26);
                FakeUi.Add(frame, "衣旎", 1370, 388, 54, 27);
            }
            FakeUi.Add(frame, "测试侠客", 193, 17, 107, 32);
            if (page != "寻路后血量不明") FakeUi.Add(frame, ui.PlayerDead ? "0/15000" : "15000/15000", 175, 48, 141, 25);
            if (ui.PlayerDead) FakeUi.Add(frame, "回城复活", 1040, 765, 115, 40);
            return true;
        }
        if (page == "退本确认")
        {
            FakeUi.Add(frame, "你确定要离开当前秘境么？", 780, 500, 348, 34);
            FakeUi.Add(frame, "确定", 1070, 768, 80, 43);
            return true;
        }
        if (page == "退本加载") return true;
        FakeUi.Add(frame, "秘境大全", 44, 15, 188, 56);
        FakeUi.Add(frame, "小队秘境", 738, 1008, 144, 42);
        FakeUi.Add(frame, "团队秘境", 1040, 1006, 144, 42);
        FakeUi.Add(frame, page == "秘境大全" || page == "团队秘境" ? "秘境名称" : "雷域大泽", 1362, 29, 126, 36);
        if (page == "秘境大全" || page == "团队秘境" || page == "已输入秘境名") return true;
        FakeUi.Add(frame, "雷域大泽", 96, 240, 144, 41);
        FakeUi.Add(frame, "雷域大泽", 632, 156, 42, 155);
        FakeUi.Add(frame, "10人", 1762, 194, 68, 42);
        FakeUi.Add(frame, "普通", 1764, 224, 72, 46);
        FakeUi.Add(frame, "单人前往", 1428, 881, 144, 42);
        if (page == "首领击伤进度")
        {
            FakeUi.Add(frame, "首领击伤进度", 1498, 436, 184, 40);
            FakeUi.Add(frame, "巨型尖吻凤", 1514, 508, 154, 35);
        }
        else FakeUi.Add(frame, "领奖记录", 1324, 452, 130, 36);
        return true;
    }

    private sealed class TextBox
    {
        public string text { get; set; }
        public int[] box { get; set; }
    }

    private static void ReplayCapture(string images, string results, string collapsed, string currencies, string details,
        string hud = "01-hud", int transitionOcrMs = 0)
    {
        var json = new JavaScriptSerializer();
        using (var ui = new FakeUi(1670) { StopOnMessage = "BJX 十人单刷本周侠行点剩余量为" })
        {
            bool detailWasOpening = false, bagWasClosing = false;
            ui.Replay = delegate(string page, bool expanded) {
                if (transitionOcrMs > 0 && page == "侠行点详情" && !detailWasOpening)
                {
                    detailWasOpening = true;
                    ui.Delay(transitionOcrMs);
                    return ReadCapture(json, images, results, currencies);
                }
                if (transitionOcrMs > 0 && page == "主界面" && ui.Actions.Contains("关闭背包") && !bagWasClosing)
                {
                    bagWasClosing = true;
                    ui.Delay(transitionOcrMs);
                    return ReadCapture(json, images, results, details);
                }
                string name = page == "主界面" ? hud : page == "侠行点详情" ? details : expanded ? currencies : collapsed;
                return ReadCapture(json, images, results, name);
            };
            Require(!BjxTenSoloTask.Run(ui), "实机额度回放应在开始目标时停止");
            Require(!ui.InBag && String.Join("、", ui.Actions) == "打开背包、展开我的货币、打开侠行点详情、关闭背包",
                "实机画面回放使用了错误的点击位置或未返回主界面");
            Require(ui.Messages.Exists(m => m.Contains("剩余量为 1670") && m.Contains("巨型尖吻凤")) &&
                ui.Messages.Exists(m => m.Contains("已停止")), "实机画面读取 1670 之后应选中老一，并接受开跑前的停止");
            Console.WriteLine("PASS: 实机背包画面回放 " + details + "，本周还可获得 1670");
        }
    }

    private static BjxTenSoloFrame ReadCapture(JavaScriptSerializer json, string images, string results, string name)
    {
        var frame = new BjxLoginFrame { Window = 7 };
        ReadWords(json, frame, Path.Combine(results, name + ".json"));
        string supplemented = Path.Combine(results, name + ".supplemented.json");
        if (File.Exists(supplemented) && BjxTenSoloVision.NeedsLeiyuNpcCrop(frame))
        {
            frame.Texts.Clear();
            ReadWords(json, frame, supplemented);
        }
        string worldCrop = Path.Combine(results, name + ".world-crop.json");
        if (File.Exists(worldCrop) && BjxTenSoloVision.NeedsTenSoloWorldHudCrop(frame))
        {
            var additional = new BjxLoginFrame { Window = frame.Window };
            ReadWords(json, additional, worldCrop);
            foreach (BjxLoginText word in additional.Texts) BjxTenSoloVision.ReplaceNearbyReading(frame, word);
        }
        using (var bitmap = new Bitmap(Path.Combine(images, name + ".png")))
            return BjxTenSoloVision.Analyze(bitmap, frame);
    }

    private static void ReadWords(JavaScriptSerializer json, BjxLoginFrame frame, string result)
    {
        foreach (TextBox word in json.Deserialize<TextBox[]>(File.ReadAllText(result)))
            frame.Texts.Add(new BjxLoginText { Text = word.text.Trim(), X = word.box[0], Y = word.box[1],
                Width = word.box[2], Height = word.box[3], Window = frame.Window });
    }

    private static void ReplayRaidCapture(string images, string results, bool followTarget = false, bool expectVictory = false)
    {
        var json = new JavaScriptSerializer();
        var captures = new Dictionary<string, BjxTenSoloFrame>();
        bool replayHealthProgress = expectVictory && File.Exists(Path.Combine(results, "pilot-run-7/12h01-battle-sample.json")) &&
            File.Exists(Path.Combine(results, "pilot-run-7/12h03-battle-sample.json"));
        var states = new Dictionary<string, string> {
            { "主界面", "21-i3-live-return" }, { "侠行点详情", "07-all-quota-1670" }, { "菜单", "08-game-menu" },
            { "大侠之路", "10-dungeon-dashboard" }, { "秘境大全", "11-dungeon-directory" },
            { "团队秘境", "12-leiyu-10-directory" }, { "已输入秘境名", "12-leiyu-10-directory" }, { "雷域大泽", "12-leiyu-10-directory" },
            { "10人普通", "12-leiyu-10-directory" }, { "首领击伤进度", "13-leiyu-progress" }, { "已核对老一", "12-leiyu-10-directory" },
            { "入本确认", "15-leiyu-confirm-solo" }, { "侠缘推荐", "31-pilot-recommendation" }, { "副本内", "16-leiyu-initial-hud" },
            { "实际队伍", "27-pilot-team" }, { "寻路后衣旎", "28-pilot-autopath-npc" }, { "衣旎对话", "29-pilot-npc-transport" },
            { "传送后", "30-pilot-transport-arrival" }, { "首领已选", "32-pilot-boss-target" }, { "队伍与首领", "33-pilot-boss-full-party" },
            { "首领菜单", "43-pilot-boss-follow-menu" }, { "退本确认", "18-leiyu-exit-confirm" }
        };
        if (File.Exists(Path.Combine(results, "pilot-run-5/lookup-stopped.json")))
            states["已输入秘境名"] = "pilot-run-5/lookup-stopped";
        if (File.Exists(Path.Combine(results, "pilot-run-4/interrupted-last-frame.json")))
            states["侠缘推荐"] = "pilot-run-4/interrupted-last-frame";
        using (var ui = new FakeUi(1670, expectVictory ? 1410 : 1670) { SavedRoster = true, StoryInteractionsRequired = 5,
            BossAvailable = followTarget || expectVictory, StopAtAssistant = followTarget, UseRuntimeShortcuts = expectVictory })
        {
            ui.ReplayRaid = (frame, page) => RaidScreen(ui, frame, page);
            ui.Replay = (page, expanded) => {
                string image;
                if (page == "背包") image = expanded ? "06-all-my-currencies" : "02-bag";
                else if (page == "召请上" || page == "召请下") return null;
                else if (expectVictory && page == "侠行点详情" && ui.Actions.Contains("确定退本")) return null;
                else if (expectVictory && page == "快捷操作") image = "pilot-run-7/16";
                else if (expectVictory && page == "作战中")
                {
                    image = "pilot-run-7/18";
                    if (replayHealthProgress && ui.FightAge < 240000)
                        image = ui.FightAge < 126000 ? "pilot-run-7/12h01-battle-sample" : "pilot-run-7/12h03-battle-sample";
                }
                else if (expectVictory && page == "队伍与首领" && ui.Actions.Contains("启动武学助手")) image = "pilot-run-7/15";
                else if (page == "队伍与首领" && ui.Followed) image = "44-pilot-boss-range-two";
                else if (page == "寻路后衣旎" && ui.NpcInteractions > 0 && File.Exists(Path.Combine(results, "pilot-run-1/06.json")))
                    image = "pilot-run-1/06";
                else if (page == "主界面" && ui.Actions.Contains("确定退本") && File.Exists(Path.Combine(results, "pilot-run-1/07.json")))
                    image = "pilot-run-1/07";
                else if (page == "主界面" && !ui.Actions.Contains("确定退本") && File.Exists(Path.Combine(results, "pilot-run-2/01.json")))
                    image = "pilot-run-2/01";
                else if (!states.TryGetValue(page, out image)) throw new InvalidOperationException("没有该实机回放页：" + page);
                BjxTenSoloFrame observed;
                if (!captures.TryGetValue(image, out observed))
                {
                    observed = ReadCapture(json, images, results, image);
                    captures.Add(image, observed);
                }
                return observed;
            };
            if (expectVictory)
            {
                Require(BjxTenSoloTask.Run(ui), "正式入口应识别实机开战与 1/6 进度，并在退本后按回放额度完成");
                Require(ui.Actions.Contains("助战开战") && ui.Actions.Contains("确定退本") &&
                    ui.Messages.Exists(message => message.Contains("通关进度 1/6")) &&
                    ui.Messages.Exists(message => message.Contains("1670 → 1410")), "应核对实机助手、开战、击败与退本后额度");
                if (replayHealthProgress) Require(ui.FightAge >= 240000 &&
                    ui.Messages.Exists(message => message.Contains("血量下降")), "实机首领两次血量证明战斗可以持续超过三分钟");
                Console.WriteLine(replayHealthProgress
                    ? "PASS: 正式入口回放实机两次首领血量、1/6 击败帧和退本，战斗超过三分钟"
                    : "PASS: 正式入口回放实机武学助手、快捷开战、1/6 击败帧和退本");
                return;
            }
            Require(!BjxTenSoloTask.Run(ui, true), "没有老一击杀画面的路线回放不能通过首验");
            if (followTarget)
            {
                Require(ui.Actions.Contains("打开首领血条菜单") && ui.Actions.Contains("跟随巨型尖吻凤") &&
                    ui.Messages.Exists(message => message.Contains("目标距离 2 尺") && message.Contains("已跟随到")) &&
                    ui.Messages.Exists(message => message.Contains("已停止")) && !ui.Actions.Contains("助战开战"),
                    "实机首领菜单及跟随须在停止前确认两尺和近距队伍：" + String.Join("、", ui.Actions));
                Console.WriteLine("PASS: 实机首领血条菜单跟随到 2 尺，开战前同一入口支持停止");
                return;
            }
            Require(ui.Actions.Contains("选择10人普通") && ui.Actions.Contains("保留当前助战阵容") &&
                ui.Actions.Contains("选择衣旎传送") && ui.Actions.Contains("选择目标") && ui.Actions.Contains("确定退本"),
                "实机截图未能通过选模式、保留队伍、衣旎传送、寻敌与退本步骤：" + String.Join("、", ui.Actions));
            Require(ui.Messages.Exists(m => m.Contains("九位所选侠客实际出战")) &&
                ui.Messages.Exists(m => m.Contains("已确认同一角色退本")), "实机截图应核实实际队伍和同一角色退本");
            Console.WriteLine("PASS: 实机截帧经同一任务回放入场、实际队伍、寻路、传送、寻敌及退本");
        }
        using (var inside = new FakeUi(0))
        {
            BjxTenSoloFrame instance = ReadCapture(json, images, results, "16-leiyu-initial-hud");
            inside.Replay = (page, expanded) => instance;
            try { BjxTenSoloTask.Run(inside, true); throw new Exception("秘境 HUD 不能作为任务入口"); }
            catch (InvalidOperationException error) { Require(error.Message.Contains("需要已登录的无界主界面"), error.Message); }
            Require(inside.Actions.Count == 0, "已经在秘境的角色启动时不得点击背包或其他按钮");
            Console.WriteLine("PASS: 实机秘境 HUD 不能用作十人单刷的初始主界面");
        }
    }

    private static void ReplaySummonCaptures(string images, string results)
    {
        var json = new JavaScriptSerializer();
        BjxTenSoloFrame initial = ReadCapture(json, images, results, "17-leiyu-summon-roster");
        BjxTenSoloFrame edited = ReadCapture(json, images, results, "25-pilot-selection-eight");
        BjxTenSoloFrame bottom = ReadCapture(json, images, results, "26-pilot-selection-nine");
        Require(initial.RosterReadable && initial.SelectionCount == 9 && initial.RosterCards.Count == 14 &&
            edited.RosterReadable && edited.SelectionCount == 8 && bottom.RosterReadable && bottom.SelectionCount == 9 &&
            bottom.RosterCards.Count == 13, "召请原图须读出两屏卡片和变化的预选人数");
        BjxTenSoloCard loan = edited.RosterCards.Single(card => card.Name == "沈剑心" && card.Loaned);
        BjxTenSoloCard owned = edited.RosterCards.Single(card => card.Name == "沈剑心" && !card.Loaned);
        Require(loan.Deployed && !loan.Selected && owned.Selected && !owned.Deployed &&
            owned.Role == BjxTenSoloRole.Damage && owned.Stamina == 3000 &&
            bottom.RosterCards.Any(card => card.Name == "岳仲山" && card.Role == BjxTenSoloRole.Tank && card.Available) &&
            initial.RosterCards.Any(card => card.Name == "沐晴柔" && card.Role == BjxTenSoloRole.Heal && card.Available) &&
            initial.RosterCards.Any(card => card.Name == "景天" && card.Role == BjxTenSoloRole.Other),
            "原图须区分同名借用卡实际出战、已结交卡预选，以及坦克、治疗和其他职责");
        Console.WriteLine("PASS: 召请原图确认双屏、职责、体力、绿色预选与同名卡已出战");
    }

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        try
        {
            Cases();
            RosterConfirmCases();
            RosterToggleCase();
            PilotEntryCase();
            PilotVictoryCase();
            BattleRecoveryCases();
            PrePullDeathCases();
            BattleStallCases();
            ReentryCases();
            InterruptedBattleCases();
            FixedRaidOrderCase();
            SameRaidTargetsCases();
            InterruptedRaidOrderCases();
            ContinueAfterSkippedRaidCases();
            RaidQuotaAndWhitelistCases();
            if (args.Length != 0)
            {
                ReplayCapture(args[0], args[1], "02-bag", "06-all-my-currencies", "07-all-quota-1670");
                ReplayCapture(args[0], args[1], "03-bag-currency-items", "04-my-currencies", "05-variant-quota-1670");
                if (File.Exists(Path.Combine(args[1], "pilot-run-6/quota-stopped.json")) &&
                    File.Exists(Path.Combine(args[1], "pilot-run-6/01.json")))
                    ReplayCapture(args[0], args[1], "02-bag", "06-all-my-currencies", "pilot-run-6/quota-stopped",
                        "pilot-run-6/01", transitionOcrMs: 8000);
                if (args.Length == 3)
                {
                    ReplaySummonCaptures(args[0], args[1]);
                    ReplayRaidCapture(args[0], args[1]);
                    if (File.Exists(Path.Combine(args[1], "43-pilot-boss-follow-menu.json")) &&
                        File.Exists(Path.Combine(args[1], "44-pilot-boss-range-two.json")))
                    {
                        ReplayRaidCapture(args[0], args[1], true);
                        if (File.Exists(Path.Combine(args[1], "pilot-run-7/15.json")) &&
                            File.Exists(Path.Combine(args[1], "pilot-run-7/16.json")) &&
                            File.Exists(Path.Combine(args[1], "pilot-run-7/18.json")))
                            ReplayRaidCapture(args[0], args[1], expectVictory: true);
                    }
                }
            }
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}
'@
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$binary = Join-Path $sandbox 'TenSoloCases.exe'
& $compiler /nologo /target:exe /platform:x64 /codepage:65001 /reference:System.Drawing.dll /reference:System.Web.Extensions.dll ("/out:" + $binary) `
    (Join-Path $PSScriptRoot 'bjx-accounts.cs') (Join-Path $PSScriptRoot 'bjx-login-flow.cs') `
    (Join-Path $PSScriptRoot 'bjx-dungeon-card.cs') (Join-Path $PSScriptRoot 'bjx-ten-solo.cs') (Join-Path $PSScriptRoot 'bjx-ten-solo-raid.cs') `
    (Join-Path $PSScriptRoot 'bjx-ten-solo-roster.cs') (Join-Path $PSScriptRoot 'bjx-ten-solo-boss.cs') `
    (Join-Path $PSScriptRoot 'bjx-ten-solo-shortcuts.cs') $testSource
if ($LASTEXITCODE -ne 0) { throw '十人单刷回放编译失败。' }
$caseArguments = @()
if ($RaidFrames -and -not $Frames) { throw '-RaidFrames 需要 -Frames 指向实机截图目录。' }
if ($Frames) {
    $framesPath = (Resolve-Path -LiteralPath $Frames).Path
    $ocrReplay = @'
import json
from pathlib import Path
import runpy
import sys
from PIL import Image

root, captures, output = map(Path, sys.argv[1:4])
names = ["01-hud", "02-bag", "03-bag-currency-items", "04-my-currencies",
         "05-variant-quota-1670", "06-all-my-currencies", "07-all-quota-1670"]
names += [name for name in ("pilot-run-6/01", "pilot-run-6/quota-stopped")
          if (captures / (name + ".png")).is_file()]
if len(sys.argv) == 5:
    names += ["08-game-menu", "10-dungeon-dashboard", "11-dungeon-directory", "12-leiyu-10-directory", "13-leiyu-progress",
              "15-leiyu-confirm-solo", "16-leiyu-initial-hud", "17-leiyu-summon-roster", "18-leiyu-exit-confirm", "21-i3-live-return",
              "25-pilot-selection-eight", "26-pilot-selection-nine", "27-pilot-team",
              "28-pilot-autopath-npc", "29-pilot-npc-transport", "30-pilot-transport-arrival", "31-pilot-recommendation",
              "32-pilot-boss-target", "33-pilot-boss-full-party"]
scaled = {"27-pilot-team": [(23, 157, 345, 312)], "28-pilot-autopath-npc": [(1260, 364, 272, 73)],
          "29-pilot-npc-transport": [(1290, 657, 420, 82)], "32-pilot-boss-target": [(766, 42, 300, 25)],
          "33-pilot-boss-full-party": [(23, 157, 345, 312), (766, 42, 300, 25), (1648, 529, 108, 38)],
          "43-pilot-boss-follow-menu": [(23, 157, 345, 312), (766, 42, 300, 25)],
          "44-pilot-boss-range-two": [(23, 157, 345, 312), (766, 42, 300, 25), (1648, 529, 108, 38)],
          "pilot-run-7/15": [(23, 157, 345, 312), (766, 42, 300, 25), (1648, 529, 108, 38)],
          "pilot-run-7/16": [(23, 157, 345, 312), (766, 42, 300, 25)],
          "pilot-run-7/12h01-battle-sample": [(766, 42, 300, 25)],
          "pilot-run-7/12h03-battle-sample": [(766, 42, 300, 25)]}
regressions = {"pilot-run-1/06": [(1260, 364, 272, 73)]}
hud_regressions = {"pilot-run-1/07": (1388, 54, 305, 49), "pilot-run-2/01": (1388, 54, 305, 49)}
if len(sys.argv) == 5:
    names += [name for name in (*regressions, *hud_regressions, "43-pilot-boss-follow-menu", "44-pilot-boss-range-two",
                               "pilot-run-4/interrupted-last-frame", "pilot-run-5/lookup-stopped",
                               "pilot-run-7/15", "pilot-run-7/16", "pilot-run-7/18",
                               "pilot-run-7/12h01-battle-sample", "pilot-run-7/12h03-battle-sample")
              if (captures / (name + ".png")).is_file()]


def read_enlarged(image, bounds):
    x, y, w, h = bounds
    enlarged = image.crop((x, y, x + w, y + h)).resize((w * 2, h * 2), Image.Resampling.BICUBIC)
    result = []
    for item in ocr.read(enlarged, [0, 0, w * 2, h * 2]):
        if item["score"] >= 0.65:
            lx, ly, lw, lh = item["box"]
            item["box"] = [x + lx // 2, y + ly // 2, (lw + 1) // 2, (lh + 1) // 2]
            result.append(item)
    return result
ocr = runpy.run_path(str(root / "tools/test-signin-vision.py"))["OfflineOcr"](output)
try:
    for name in names:
        with Image.open(captures / (name + ".png")) as native:
            if native.size != (1920, 1080):
                raise ValueError(f"Expected 1920x1080 pixels in {name}")
            image = native.convert("RGB")
        words = [item for item in ocr.read(image) if item["score"] >= 0.65]
        if name in ("16-leiyu-initial-hud", "27-pilot-team", "28-pilot-autopath-npc", "30-pilot-transport-arrival",
                    "32-pilot-boss-target", "33-pilot-boss-full-party", "43-pilot-boss-follow-menu", "44-pilot-boss-range-two",
                    "pilot-run-7/15", "pilot-run-7/18", "pilot-run-7/12h01-battle-sample",
                    "pilot-run-7/12h03-battle-sample", *regressions):
            if all(w["text"] != "迷雾沼泽" or not (1715 <= w["box"][0] < 1841 and 147 <= w["box"][1] < 185) for w in words):
                words.extend(w for w in read_enlarged(image, (1715, 147, 126, 38)) if w["text"] == "迷雾沼泽")
            for label, roi in (("退出", [1620, 50, 77, 58]), ("召请", [8, 1024, 70, 56]), ("开战", [8, 912, 70, 56])):
                if all(w["text"] != label or not (roi[0] <= w["box"][0] < roi[0] + roi[2] and
                                                  roi[1] <= w["box"][1] < roi[1] + roi[3]) for w in words):
                    words.extend(w for w in ocr.read(image, roi) if w["text"] == label and w["score"] >= 0.65)
        path = output / (name + ".json")
        path.parent.mkdir(parents=True, exist_ok=True)
        if name in regressions:
            path.write_text(json.dumps(words, ensure_ascii=False), encoding="utf-8")
            path = output / (name + ".supplemented.json")
        if name in hud_regressions:
            for label, roi in (("行记", [1390, 60, 80, 40]), ("背包", [1550, 60, 85, 40]), ("菜单", [1835, 55, 85, 45])):
                if not any(word["text"] == label for word in words):
                    words.extend(word for word in ocr.read(image, roi) if word["text"] == label and word["score"] >= 0.65)
            (output / (name + ".world-crop.json")).write_text(
                json.dumps(read_enlarged(image, hud_regressions[name]), ensure_ascii=False), encoding="utf-8")
        for bounds in scaled.get(name, regressions.get(name, [])):
            x, y, w, h = bounds
            words = [item for item in words if not (x <= item["box"][0] and y <= item["box"][1] and
                                                   item["box"][0] + item["box"][2] <= x + w and
                                                   item["box"][1] + item["box"][3] <= y + h)]
            words.extend(read_enlarged(image, bounds))
        path.write_text(json.dumps(words, ensure_ascii=False), encoding="utf-8")
finally:
    ocr.close()
'@
    $caseArguments = @($framesPath, $sandbox)
    if ($RaidFrames) { $caseArguments += 'raid' }
    $ocrReplay | python -X utf8 - $root @caseArguments
    if ($LASTEXITCODE -ne 0) { throw '实机回放画面 OCR 失败。' }
}
& $binary @caseArguments
if ($LASTEXITCODE -ne 0) { throw '十人单刷回放失败。' }

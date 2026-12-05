using System;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class BjxTenSoloFrame
{
    internal BjxLoginText SelectTarget, BossBar, BossFollow, Assistant, Engage, LockBoss;
    internal bool BossLocked, DifferentBossSelected;
    internal bool? Mounted;
    internal bool MountCast, CombatSkillBar;
    internal BjxLoginText BattleRecommendationCancel, BattleRecommendationBack;
    internal BjxLoginText ReturnToCity, RestAtCamp;
    internal bool BossMenuVisible, BattleRecommendationVisible, AssistantActive, AssistantOff, AssistantStoppedToast;
    internal string BossTargetName;
    internal int? PlayerHealth, BossPhase, BossPhaseCount;
    internal bool InjuryMenuVisible;
    internal bool PlayerDead { get { return PlayerHealth == 0 || InjuryMenuVisible; } }
    internal decimal? BossDistance, BossHealth, BossMaximum;
}

internal static partial class BjxTenSoloTask
{
    internal enum BattleFailure { None, PlayerDeath, Stalled }
    private const string LeiyuPlayerDied = "老一战斗中确认角色本人死亡";

    private static string FightLeiyuBoss(IBjxTenSoloUi ui, string character, string[] companions, out BattleFailure failure)
    {
        failure = BattleFailure.None;
        // After the dialog closes, the instance briefly still shows the NPC's clearing.
        ui.Delay(16000);
        BjxTenSoloFrame landing = WaitFor(ui, frame => frame.BossesDefeated == 0 && frame.Character == character &&
            frame.PartyTab != null && frame.NpcTalk == null && (frame.SelectTarget != null || LeiyuBossInReach(frame, 20)), 30);
        if (landing == null) return "传送后无法确认老一前的目标选择入口";
        if (!LeiyuBossInReach(landing, 20)) ui.Click(landing.SelectTarget);
        BjxTenSoloFrame boss = WaitFor(ui, frame => frame.BossesDefeated == 0 && frame.Character == character &&
            frame.PartyTab != null && LeiyuBossInReach(frame, 20));
        if (boss == null) return "传送后无法确认巨型尖吻凤的目标和距离";
        ui.Log("BJX 十人单刷已确认巨型尖吻凤，目标距离 " + boss.BossDistance + " 尺");
        ui.Click(boss.PartyTab);
        Func<BjxTenSoloFrame, bool> facingBoss = frame => frame.Character == character && frame.QuestTab != null &&
            LeiyuBossInReach(frame, 20) && frame.BossBar != null && !frame.BossMenuVisible;
        BjxTenSoloFrame facing = WaitFor(ui, facingBoss);
        if (facing == null) return LeaveLeiyuFight(ui, character, "跟随巨型尖吻凤前无法确认队伍面板与首领");
        if (!IsLeiyuParty(facing, character, companions))
        {
            string rosterProblem = RefillLeiyuParty(ui, facing, character, out companions);
            if (rosterProblem != null) return LeaveLeiyuFight(ui, character, rosterProblem);
            facing = WaitFor(ui, frame => facingBoss(frame) && IsLeiyuParty(frame, character, companions));
            if (facing == null) return LeaveLeiyuFight(ui, character, LeiyuPartyMissing);
        }
        ui.Click(facing.BossBar);
        BjxTenSoloFrame menu = WaitFor(ui, frame => frame.Character == character && IsLeiyuParty(frame, character, companions) &&
            frame.BossFollow != null && LeiyuBossInReach(frame, 20));
        if (menu == null) return LeaveLeiyuFight(ui, character, "无法确认巨型尖吻凤菜单中的跟随入口");
        ui.Log("BJX 十人单刷点击巨型尖吻凤菜单中的跟随，交由游戏内寻路");
        ui.Click(menu.BossFollow);
        Func<BjxTenSoloFrame, bool> nearBoss = frame => frame.Character == character && frame.PlayerHealth > 0 && frame.QuestTab != null &&
            !frame.BattleRecommendationVisible && !frame.BossMenuVisible &&
            LeiyuBossInReach(frame, 4) && (frame.AssistantActive || frame.AssistantOff);
        BjxTenSoloFrame ready = WaitFor(ui, nearBoss, 45);
        if (ready == null) return LeaveLeiyuFight(ui, character, "跟随后无法确认近距巨型尖吻凤、队伍面板和武学助手入口");
        if (!IsLeiyuParty(ready, character, companions))
        {
            string rosterProblem = RefillLeiyuParty(ui, ready, character, out companions);
            if (rosterProblem != null) return LeaveLeiyuFight(ui, character, rosterProblem);
            ready = WaitFor(ui, frame => nearBoss(frame) && IsLeiyuParty(frame, character, companions));
            if (ready == null) return LeaveLeiyuFight(ui, character, LeiyuPartyMissing);
        }
        ui.Log("BJX 十人单刷已跟随到巨型尖吻凤面前，目标距离 " + ready.BossDistance + " 尺");
        if (ready.AssistantOff)
        {
            ui.Log("BJX 十人单刷老一开战前核对本人及九位助战侠客，点击武学助手");
            ui.Click(ready.Assistant);
        }
        BjxTenSoloFrame engage = WaitFor(ui, frame => CanCommandLeiyuParty(frame, character, companions) ||
            frame.BattleRecommendationCancel != null, 15);
        if (engage != null && engage.BattleRecommendationCancel != null)
            engage = KeepLeiyuBattleSetup(ui, engage, character, companions);
        if (engage == null) return LeaveLeiyuFight(ui, character, "无法确认武学助手金色启用、近距目标和满员队伍");
        ui.Log("BJX 十人单刷已确认武学助手金色启用，老一面前实际满员");
        if (!CommandLeiyuParty(ui, engage, character, companions))
            return LeaveLeiyuFight(ui, character, "无法确认快捷操作中的近距首领、实际满员和开战入口");
        ui.Delay(1600);
        BjxTenSoloFrame afterCommand = Capture(ui);
        if (afterCommand.Character == character && afterCommand.PlayerDead)
        {
            failure = BattleFailure.PlayerDeath;
            return LeiyuPlayerDied;
        }
        if (afterCommand.BattleRecommendationVisible)
        {
            if (afterCommand.BattleRecommendationCancel == null)
                return "助战开战后无法确认秘境推荐配置的取消按钮";
            engage = KeepLeiyuBattleSetup(ui, afterCommand, character, companions);
            if (engage == null) return LeaveLeiyuFight(ui, character, "保留武学配置后无法确认实际队伍、首领和开战状态");
            if (!BossMadeProgress(engage, ready.BossMaximum, ready.BossHealth.Value) && !CommandLeiyuParty(ui, engage, character, companions))
                return LeaveLeiyuFight(ui, character, "保留武学配置后无法确认助战开战入口");
        }
        CloseLeiyuShortcutPanel(ui, character);
        RestoreLeiyuTracking(ui, character);
        return AwaitLeiyuVictory(ui, character, ready, out failure);
    }

    private static string RefillLeiyuParty(IBjxTenSoloUi ui, BjxTenSoloFrame party, string character, out string[] companions)
    {
        companions = null;
        ui.Log("BJX 十人单刷开怪前复查发现队伍缺位或失去生命，按同一顺位重新召请");
        ui.Click(party.QuestTab);
        BjxTenSoloFrame hud = WaitFor(ui, frame => frame.Character == character && frame.PartyTab != null);
        if (hud == null) return "无法从队伍面板回到召请入口";
        string failure = PrepareLeiyuRoster(ui, hud, character, true, out companions);
        if (failure != null) return failure;
        hud = WaitFor(ui, frame => frame.Character == character && frame.PartyTab != null);
        if (hud == null) return "重新召请后无法打开队伍面板";
        ui.Click(hud.PartyTab);
        return null;
    }

    private static bool CommandLeiyuParty(IBjxTenSoloUi ui, BjxTenSoloFrame current, string character, string[] companions, int range = 4,
        Func<BjxTenSoloFrame,bool> confirmPanel = null)
    {
        BjxLoginText command = current.Engage;
        if (command == null)
        {
            BjxTenSoloFrame panel = OpenLeiyuShortcutPanel(ui, current, character);
            // The drawer covers the gold icon. Recheck the still-visible boss and
            // party, using the assistant activation just confirmed before opening it.
            if (panel == null) return false;
            if (panel.PanelEngage == null || !ReadyAtLeiyuBoss(panel, character, companions, range) ||
                confirmPanel!=null && (!panel.BossMaximum.HasValue || !confirmPanel(panel)))
            {
                CloseLeiyuShortcutPanel(ui, character);
                return false;
            }
            command = panel.PanelEngage;
        }
        ui.Log("BJX 十人单刷已确认开战入口与满员队伍，令助战开战");
        ui.Click(command);
        return true;
    }

    private static BjxTenSoloFrame KeepLeiyuBattleSetup(IBjxTenSoloUi ui, BjxTenSoloFrame prompt, string character, string[] companions)
    {
        ui.Log("BJX 十人单刷取消应用秘境推荐配置，保留当前武学");
        ui.Click(prompt.BattleRecommendationCancel);
        BjxTenSoloFrame recommendation = WaitFor(ui, frame => frame.BattleRecommendationBack != null, 15);
        if (recommendation == null) return null;
        ui.Log("BJX 十人单刷已核对武学配置推荐和已装配方案，返回秘境");
        ui.Click(recommendation.BattleRecommendationBack);
        return WaitFor(ui, frame => CanCommandLeiyuParty(frame, character, companions), 15);
    }

    private static string LeaveLeiyuFight(IBjxTenSoloUi ui, string character, string reason)
    {
        RestoreLeiyuTracking(ui, character);
        return reason;
    }

    private static bool CanCommandLeiyuParty(BjxTenSoloFrame frame, string character, string[] companions)
    {
        return ReadyAtLeiyuBoss(frame, character, companions) && frame.AssistantActive;
    }

    private static bool ReadyAtLeiyuBoss(BjxTenSoloFrame frame, string character, string[] companions, int range = 4)
    {
        return frame.Character == character && frame.PlayerHealth > 0 && !frame.BattleRecommendationVisible && !frame.BossMenuVisible &&
            LeiyuBossInReach(frame, range) && IsLeiyuParty(frame, character, companions);
    }

    private static bool LeiyuBossInReach(BjxTenSoloFrame frame, int distance)
    {
        return frame.BossDistance.HasValue && frame.BossDistance.Value <= distance && frame.BossHealth > 0;
    }

    private static void RestoreLeiyuTracking(IBjxTenSoloUi ui, string character)
    {
        BjxTenSoloFrame page = WaitFor(ui, frame => frame.Character == character &&
            (frame.PlayerDead || frame.QuestTab != null || frame.BossesDefeated.HasValue));
        if (page != null && !page.PlayerDead && page.QuestTab != null) ui.Click(page.QuestTab);
    }

    private static string AwaitLeiyuVictory(IBjxTenSoloUi ui, string character, BjxTenSoloFrame started, out BattleFailure failure)
    {
        failure = BattleFailure.None;
        DateTime lastProgress = ui.Now;
        decimal? maximum = started.BossMaximum, lowest = started.BossHealth;
        int highestPhase = started.BossPhase ?? 1;
        int? phaseCount = started.BossPhaseCount;
        bool reportedHealthProgress = false;
        do
        {
            BjxTenSoloFrame frame = Capture(ui);
            if (frame.Character == character)
            {
                if (frame.PlayerDead)
                {
                    failure = BattleFailure.PlayerDeath;
                    return LeiyuPlayerDied;
                }
                if (frame.BossesDefeated == 1) return null;
                if (!phaseCount.HasValue) phaseCount = frame.BossPhaseCount;
                if (frame.BossPhaseCount == phaseCount && frame.BossPhase > highestPhase)
                {
                    highestPhase = frame.BossPhase.Value;
                    maximum = frame.BossMaximum;
                    lowest = frame.BossHealth;
                    lastProgress = ui.Now;
                    ui.Log("BJX 十人单刷观察到巨型尖吻凤战斗阶段推进至 " + highestPhase + "/" + phaseCount);
                }
                else if (!lowest.HasValue && frame.BossHealth.HasValue)
                {
                    maximum = frame.BossMaximum;
                    lowest = frame.BossHealth;
                }
                else if (lowest.HasValue && BossMadeProgress(frame, maximum, lowest.Value))
                {
                    lowest = frame.BossHealth.Value;
                    lastProgress = ui.Now;
                    if (!reportedHealthProgress) ui.Log("BJX 十人单刷观察到巨型尖吻凤血量下降");
                    reportedHealthProgress = true;
                }
            }
            ui.Delay(250);
        } while (ui.Now - lastProgress < TimeSpan.FromMinutes(3));
        failure = BattleFailure.Stalled;
        return "老一连续三分钟没有可确认的战斗进展";
    }

    private static bool BossMadeProgress(BjxTenSoloFrame frame, decimal? maximum, decimal lowest)
    {
        return frame.BossHealth.HasValue && frame.BossMaximum == maximum && frame.BossHealth.Value < lowest;
    }
}

internal static partial class BjxTenSoloVision
{
    private static readonly Regex OnFootSkill = new Regex(@"\A[\u3400-\u9fff]{1,5}\s*[\[【［]Q[\]】］]\z");
    private static readonly Regex DismountSkill = new Regex(@"\A下马\s*[\[【［]T[\]】］]\z");
    private static readonly Regex PrimarySkill = new Regex(@"\A[\u3400-\u9fff]{1,6}\s*\[1\]\z");
    private static readonly Regex MountCastTitle = new Regex(@"\A骑乘\s*[(（]\s*(\d{1,2}(?:\.\d{1,2})?)\s*/\s*(\d{1,2}(?:\.\d{1,2})?)\s*[)）]\z");
    private static readonly Lazy<Bitmap> MountedHudIcon = new Lazy<Bitmap>(() => {
        using (var stream = typeof(BjxTenSoloVision).Assembly.GetManifestResourceStream("BJX.MountedHud.png"))
        using (var image = new Bitmap(stream)) return new Bitmap(image);
    });

    internal static bool CombatSkillBarVisible(BjxLoginFrame words)
    {
        return Find(words,"生存[3]",1650,743,1755,807)!=null &&
            Find(words,"伤害[4]",1766,743,1880,807)!=null &&
            Find(words,"增益[2]",1560,830,1680,901)!=null;
    }

    internal static bool? PrimarySkillEnabled(Bitmap image,BjxLoginFrame words)
    {
        if (LowerTargetButton(words))
        {
            if (UpperBattleControls(words) || FindRaid(words,PrimarySkill,1680,917,1830,970)==null ||
                Find(words,"跳跃[空格]",1775,989,1910,1064)==null) return null;
        }
        else if (FindRaid(words,TargetButton,1773,526,1885,573)==null ||
            Find(words,"伤害[1]",1680,917,1830,970)==null || Find(words,"位移[2]",1560,830,1680,901)==null ||
            Find(words,"伤害[3]",1650,743,1755,807)==null || Find(words,"伤害[4]",1766,743,1880,807)==null ||
            Find(words,"跳跃[空格]",1430,948,1585,1012)==null) return null;
        // The mounted HUD retains slot 1, but the same textured icon is grey until dismount.
        int grey=0,light=0,dark=0,vivid=0;
        for (int y=874;y<=906;y+=8)
            for (int x=1738;x<=1770;x+=8)
            {
                var color=image.GetPixel(x,y);
                int range=Math.Max(color.R,Math.Max(color.G,color.B))-Math.Min(color.R,Math.Min(color.G,color.B));
                if (range<=7) grey++;
                if (range>=45) vivid++;
                if (color.R<75) dark++;
                if (color.R>=106) light++;
            }
        if (grey>=23 && dark>=3 && light>=3) return false;
        return vivid>=18 ? (bool?)true : null;
    }

    internal static bool OnFootSkillVisible(BjxLoginFrame words)
    {
        return FindRaid(words,OnFootSkill,1610,625,1805,700) != null ||
            Find(words,"骑御[T]",1635,790,1733,830)!=null && Find(words,"轻功[Shift]",1715,754,1830,798)!=null ||
            Find(words,"穹隆化生[1]",1680,917,1830,970)!=null && Find(words,"后撤[C]",1680,1009,1805,1058)!=null;
    }

    internal static bool DismountSkillVisible(BjxLoginFrame words)
    {
        return FindRaid(words,DismountSkill,1620,738,1780,805)!=null || FindRaid(words,DismountSkill,1635,790,1733,834)!=null;
    }

    internal static bool HasMountCastTitle(BjxLoginFrame words)
    {
        var text=FindRaid(words,MountCastTitle,820,766,1100,814);
        if (text==null) return false;
        var match=MountCastTitle.Match(text.Text);
        decimal elapsed=Decimal.Parse(match.Groups[1].Value,CultureInfo.InvariantCulture);
        decimal total=Decimal.Parse(match.Groups[2].Value,CultureInfo.InvariantCulture);
        return elapsed>0 && elapsed<total;
    }

    internal static bool ReadMountCast(Bitmap pixels,BjxLoginFrame words)
    {
        if (pixels.Width!=1920 || pixels.Height!=1080 || !HasMountCastTitle(words)) return false;
        int filled=0, empty=0;
        for(int x=780;x<=1150;x+=10)
        {
            var c=pixels.GetPixel(x,820);
            if (c.R>=130 && c.G>=190 && c.B>=225 && c.B>c.R+45 && empty==0) filled++;
            else if (c.R>=28 && c.R<=64 && c.G>=55 && c.G<=92 && c.B>=60 && c.B<=102 && c.G>=c.R+12) empty++;
        }
        return filled>0 && empty>0 && filled+empty>=33;
    }

    private static bool MountIconBorder(Color pixel)
    {
        return pixel.R >= 200 && pixel.G >= 65 && pixel.G < 175 && pixel.B < 60;
    }

    internal static bool? ReadMountHud(Bitmap bitmap, BjxLoginFrame words, bool requireDismountControl = false)
    {
        if (bitmap.Width != 1920 || bitmap.Height != 1080) return null;
        bool onFoot = OnFootSkillVisible(words);
        if (DismountSkillVisible(words)) return onFoot ? (bool?)null : true;
        Bitmap icon = MountedHudIcon.Value;
        for (int left = 30; left <= 405; left++)
        {
            if (!MountIconBorder(bitmap.GetPixel(left,112)) || !MountIconBorder(bitmap.GetPixel(left,128)) ||
                !MountIconBorder(bitmap.GetPixel(left,143)) || !MountIconBorder(bitmap.GetPixel(left + 33,128))) continue;
            int difference = 0, samples = 0;
            for (int y = 0; y < icon.Height; y += 3)
                for (int x = 0; x < icon.Width; x += 3)
                {
                    Color pixel = bitmap.GetPixel(left + 2 + x,114 + y), expected = icon.GetPixel(x,y);
                    difference += Math.Abs(pixel.R - expected.R) + Math.Abs(pixel.G - expected.G) + Math.Abs(pixel.B - expected.B);
                    samples += 3;
                }
            // At 6/9 a horse-head buff can coexist with the combat bar and no dismount action.
            if (difference <= 15 * samples)
            {
                if (onFoot) return null;
                if (!requireDismountControl || PrimarySkillEnabled(bitmap,words)==false) return true;
                return null;
            }
        }
        return onFoot ? (bool?)false : null;
    }

    private static readonly Regex BossName = new Regex(@"\A([\u3400-\u9fff·]{1,24})\s*([0-9]{1,3}(?:\.[0-9])?)\s*尺\z");
    private static readonly Regex BossHp = new Regex(@"\A([0-9]{1,8}(?:\.[0-9]{1,2})?)\s*(万)?\s*/\s*([0-9]{1,8}(?:\.[0-9]{1,2})?)\s*(万)?\z");
    private static readonly Regex LeiyuBossPhase = new Regex(@"\A(?:战斗)?阶段\s*([1-9])\s*/\s*([1-9])\z");
    private static readonly Regex TargetButton = new Regex(@"\A(?:Tab|\[Tab\])\z");
    internal static bool UpperBattleControls(BjxLoginFrame words)
    {
        return FindRaid(words,TargetButton,1773,526,1885,573)!=null || FindRaid(words,AssistantButton,1643,524,1768,573)!=null;
    }
    internal static bool LowerTargetButton(BjxLoginFrame words) { return FindRaid(words,TargetButton,1830,584,1901,621)!=null; }
    internal static bool LowerAssistantButton(BjxLoginFrame words) { return FindRaid(words,AssistantButton,1733,580,1820,625)!=null; }

    internal static void RecheckBossTitle(BjxLoginFrame frame,string expected,Action zoom)
    {
        var original=FindRaid(frame,BossName,687,2,1115,53);
        zoom();
        if (original==null || BossName.Match(original.Text).Groups[1].Value!=expected) return;
        // The right border around the distance is occasionally read as ']' only in the enlargement.
        var sameBox=frame.Texts.Where(t=>Inside(frame,t,687,2,1115,53) &&
            Math.Abs(t.X-original.X)<=16 && Math.Abs(t.Y-original.Y)<=6 &&
            Math.Abs(t.X+t.Width-original.X-original.Width)<=16).Take(2).ToArray();
        if (sameBox.Length==1 && sameBox[0].Text==original.Text+"]")
        {
            frame.Texts.Remove(sameBox[0]);
            frame.Texts.Add(original);
        }
    }

    internal static void RecheckTargetButton(BjxLoginFrame words, Func<System.Collections.Generic.IEnumerable<BjxLoginText>> read,
        Func<System.Collections.Generic.IEnumerable<BjxLoginText>> zoom = null,
        Func<System.Collections.Generic.IEnumerable<BjxLoginText>> readKey = null)
    {
        if (FindRaid(words,TargetButton,1773,526,1885,573) != null) return;
        Func<BjxLoginText,bool> onButton = t => Inside(words,t,1773,526,1885,573) && TargetButton.IsMatch(t.Text);
        var labels = read().Where(t => Inside(words,t,1773,526,1885,573)).ToArray();
        var matches = labels.Where(onButton).Take(2).ToArray();
        if (matches.Length == 0 && zoom != null)
        {
            BjxLoginText original = null;
            if (labels.Length == 1 && labels[0].Text == "[Tab") original = labels[0];
            else if (labels.Length == 0 && readKey != null)
            {
                var key = readKey().Where(t => Inside(words,t,1792,537,1856,563)).Take(2).ToArray();
                if (key.Length == 1 && key[0].Text == "[Tab]") original = key[0];
            }
            if (original == null) return;
            var close = zoom();
            if (close == null) return;
            var narrow = close.Where(t => Inside(words,t,1792,537,1856,563)).Take(2).ToArray();
            if (narrow.Length != 1 || narrow[0].Text != "[Tab]" ||
                Math.Abs(narrow[0].X+narrow[0].Width/2-original.X-original.Width/2)>6 ||
                Math.Abs(narrow[0].Y+narrow[0].Height/2-original.Y-original.Height/2)>4) return;
            matches = narrow;
        }
        if (matches.Length == 1) words.Texts.Add(matches[0]);
    }
    private static readonly Regex AssistantButton = new Regex(@"\A助手\s*[\[【][~～\-][\]】]\z");
    private static readonly Regex AssistantLabelHint = new Regex(@"\A助手(?:\s*[\[【［][A-Za-z0-9~～\-]{0,2}[\]】］])?\z");

    internal static void RecheckBadeAssistantLabel(BjxLoginFrame frame, Func<System.Collections.Generic.IEnumerable<BjxLoginText>> read)
    {
        var empty = Find(frame,"助手[]",1643,524,1768,573);
        if (empty == null || FindRaid(frame,AssistantButton,1643,524,1768,573) != null) return;
        var reread = read();
        if (reread == null) return;
        var hits = reread.Where(t => Inside(frame,t,1643,524,1768,573)).Take(2).ToArray();
        if (hits.Length != 1 || !AssistantButton.IsMatch(hits[0].Text) ||
            Math.Abs((hits[0].X + hits[0].Width/2) - (empty.X + empty.Width/2)) > 8 ||
            Math.Abs((hits[0].Y + hits[0].Height/2) - (empty.Y + empty.Height/2)) > 5) return;
        frame.Texts.Remove(empty);
        frame.Texts.Add(hits[0]);
    }

    private static void AnalyzeLeiyuBoss(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result, string expectedBoss, bool scripted)
    {
        result.BattleRecommendationVisible = Find(words, "是否要应用秘境推荐配置？", 728, 487, 1190, 579) != null ||
            Find(words, "是否要应用秘境推荐配置?", 728, 487, 1190, 579) != null;
        if (result.BattleRecommendationVisible)
        {
            result.BattleRecommendationCancel = Find(words, "取消", 741, 737, 895, 836);
            return;
        }
        if (Find(words, "武学配置推荐", 25, 0, 350, 99) != null)
        {
            result.BattleRecommendationVisible = true;
            if (Find(words, "秘境推荐", 340, 125, 713, 305) != null && Find(words, "竞技推荐", 1195, 125, 1570, 305) != null &&
                Find(words, "已装配", 409, 868, 653, 987) != null && Find(words, "应用配置", 1256, 873, 1511, 987) != null)
                result.BattleRecommendationBack = Point(words, "返回秘境", 1846, 42);
            return;
        }
        bool bade = scripted && expectedBoss == "芭德";
        if (bade)
        {
            ReadAssistantState(pixels,words,result);
            result.AssistantStoppedToast = Find(words,"退出武学助手状态",810,200,1110,275) != null;
        }
        if (FindRaid(words, TargetButton, 1773, 526, 1885, 573) != null)
            result.SelectTarget = Point(words, "选择目标", 1822, 522);
        else if (LowerTargetButton(words))
            result.SelectTarget = Point(words, "选择目标", 1864, 577);
        BjxLoginText target = FindRaid(words, BossName, 687, 2, 1115, 53);
        if (target != null)
        {
            Match boss = BossName.Match(target.Text);
            if (boss.Groups[1].Value != expectedBoss) { result.DifferentBossSelected=true; return; }
            result.BossDistance = Decimal.Parse(boss.Groups[2].Value, CultureInfo.InvariantCulture);
        }
        else if (scripted && !String.IsNullOrEmpty(expectedBoss))
        {
            var name = Find(words, expectedBoss, 687, 2, 1115, 53);
            if (name == null) return;
            int right = name.X + name.Width;
            var adjacent = words.Texts.Where(t => Inside(words, t, right - 16, 2, Math.Min(1115, right + 150), 53) &&
                t.X <= right + 65 && (t.X>=right-10 || t.X>name.X+name.Width/2 && t.X+t.Width/2>right) &&
                Math.Abs(name.Y - t.Y) <= 8 && SeparateBossDistance.IsMatch(t.Text)).ToArray();
            if (adjacent.Length != 1) return;
            if (words.Texts.Any(t => t != name && t != adjacent[0] && t.Window == name.Window && t.X >= right &&
                t.X + t.Width <= adjacent[0].X && Math.Abs(t.Y - name.Y) <= 12)) return;
            result.BossDistance = Decimal.Parse(SeparateBossDistance.Match(adjacent[0].Text).Groups[1].Value, CultureInfo.InvariantCulture);
        }
        else return;
        BjxLoginText phase = FindRaid(words, LeiyuBossPhase, 687, 77, 1115, 130);
        if (phase != null)
        {
            Match stage = LeiyuBossPhase.Match(phase.Text);
            int current = stage.Groups[1].Value[0] - '0', count = stage.Groups[2].Value[0] - '0';
            if (current <= count)
            {
                result.BossPhase = current;
                result.BossPhaseCount = count;
            }
        }
        BjxLoginText health = FindLeiyuBossHealth(words);
        if (health != null)
        {
            decimal current, max;
            ReadBossHealth(health.Text,out current,out max);
            result.BossHealth = current;
            result.BossMaximum = max;
            result.BossBar = Point(words, expectedBoss + "血条", health.X + health.Width / 2, 56);
        }
        result.BossMenuVisible = Find(words, expectedBoss, 705, 130, 1039, 205) != null;
        if (result.BossMenuVisible && Find(words, "顶部锁定焦点", 862, 197, 1151, 277) != null)
            result.BossFollow = Find(words, "跟随", 611, 197, 852, 277);
        if (bade && result.BossBar != null)
        {
            var names = words.Texts.Where(t => Inside(words,t,958,0,1103,47) &&
                Regex.IsMatch(t.Text,@"\A[\u3400-\u9fff]{2,8}\z")).Select(t => t.Text).Distinct().Take(2).ToArray();
            if (names.Length == 1) result.BossTargetName = names[0];
        }
        if (scripted && expectedBoss=="宋泉" && result.BossBar!=null)
        {
            var targets=words.Texts.Where(t=>Inside(words,t,914,2,1080,47) &&
                Regex.IsMatch(t.Text,@"\A[\u3400-\u9fff]{2,8}\z")).Select(t=>t.Text).Distinct().Take(2).ToArray();
            if (targets.Length==1) result.BossTargetName=targets[0];
        }
        if (!bade) ReadAssistantState(pixels,words,result);
    }

    private static void ReadAssistantState(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result)
    {
        bool lower=LowerAssistantButton(words);
        bool upper=FindRaid(words,AssistantButton,1643,524,1768,573)!=null;
        if (upper && lower) return;
        bool misread=!lower && !upper;
        if (misread)
        {
            // The shortcut caption can lose its tilde. Bind the semantic label to its
            // adjacent target key in exactly one layout, then verify the sword there.
            bool upperLabel=FindRaid(words,AssistantLabelHint,1666,531,1738,564)!=null;
            bool lowerLabel=FindRaid(words,AssistantLabelHint,1742,586,1814,619)!=null;
            bool upperTarget=FindRaid(words,TargetButton,1773,526,1885,573)!=null;
            bool lowerTarget=LowerTargetButton(words);
            if (upperLabel==lowerLabel || upperTarget==lowerTarget || upperLabel!=upperTarget) return;
            lower=lowerLabel;
        }
        int dx=lower?76:0, dy=lower?55:0;
        if (misread && pixels.GetPixel(1702+dx,503+dy).G-pixels.GetPixel(1705+dx,503+dy).G<=65) return;
        bool active=GoldAssistantGlyph(pixels,dx,dy);
        bool off=!active && (GreyAssistantGlyph(pixels,dx,dy) || !misread &&
            Bright(pixels,1702+dx,503+dy) && Bright(pixels,1703+dx,516+dy) && Bright(pixels,1703+dx,525+dy));
        if (misread && !active && !off) return;
        result.Assistant=Point(words,"武学助手",1702+dx,522+dy);
        result.AssistantActive=active;
        result.AssistantOff=off;
    }

    internal static bool HasBossHealth(BjxLoginFrame words) { return FindLeiyuBossHealth(words) != null; }

    internal static void RecheckBossHealth(BjxLoginFrame frame, Func<System.Collections.Generic.IEnumerable<BjxLoginText>> read)
    {
        if (HasBossHealth(frame)) return;
        frame.Texts.AddRange(read().Where(t => IsBossHealthReading(frame,t)));
    }

    private static bool ReadBossHealth(string text, out decimal current, out decimal maximum)
    {
        current = maximum = 0;
        var match = BossHp.Match(text);
        if (!match.Success) return false;
        if (!match.Groups[2].Success && match.Groups[1].Value.Contains(".") ||
            !match.Groups[4].Success && match.Groups[3].Value.Contains(".")) return false;
        current = Decimal.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) * (match.Groups[2].Success ? 10000 : 1);
        maximum = Decimal.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture) * (match.Groups[4].Success ? 10000 : 1);
        return maximum > 0 && current <= maximum;
    }

    private static bool IsBossHealthReading(BjxLoginFrame frame, BjxLoginText text)
    {
        decimal current, maximum;
        // The entire fraction is centred on the 714–1072 target bar, even at one HP.
        // A detached right-hand fragment can itself look like "1/3471.36万".
        return Inside(frame,text,759,41,1081,73) && Math.Abs(text.X+text.Width/2 - 893) <= 23 &&
            ReadBossHealth(text.Text,out current,out maximum);
    }

    private static void AnalyzeBossLock(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result)
    {
        if (result.BossBar == null || pixels == null || pixels.Width != 1920 || pixels.Height != 1080) return;
        // The shackle, left body and target reticle change together; the cursor can cover the right body.
        int white = 0, gold = 0;
        bool lower=LowerTargetButton(words) || LowerAssistantButton(words);
        int dx=lower?42:0, dy=lower?55:0;
        foreach (var point in BossLockPixels)
        {
            Color color = pixels.GetPixel(point.X+dx, point.Y+dy);
            if (color.R > 175 && color.G > 175 && color.B > 175 && Math.Abs(color.R - color.B) < 55) white++;
            if (color.R > 130 && color.G > 130 && color.R - color.B > 20 && color.G - color.B > 30) gold++;
        }
        if (gold == BossLockPixels.Length) result.BossLocked = true;
        else if (white == BossLockPixels.Length) result.LockBoss = Point(words, "锁定首领",1853+dx,503+dy);
    }

    private static readonly Point[] BossLockPixels = { new Point(1845, 493), new Point(1850, 490),
        new Point(1845, 503), new Point(1844, 507), new Point(1811, 512), new Point(1822, 525) };

    private static readonly Regex SeparateBossDistance = new Regex(@"\A([0-9]{1,3}(?:\.[0-9])?)\s*尺\z");

    private static BjxLoginText FindLeiyuBossHealth(BjxLoginFrame words)
    {
        BjxLoginText[] matches = words.Texts.Where(t => IsBossHealthReading(words,t)).ToArray();
        BjxLoginText first = matches.FirstOrDefault();
        if (first == null) return null;
        // The full-frame box can extend below the close-up crop. Both reads can
        // describe the one visible bar; conflicting values still make it unreadable.
        return matches.All(t => t.Text == first.Text && Math.Abs(t.X - first.X) <= 18 && Math.Abs(t.Y - first.Y) <= 12)
            ? first : null;
    }

    private static bool GoldAssistantGlyph(Bitmap pixels,int dx,int dy)
    {
        // The active control has a gold upright sword. Sample its blade at three
        // heights, so unrelated gold marks in the background cannot prove activation.
        foreach (int y in new[] { 506, 516, 527 })
        {
            int gold = 0;
            int edge = y == 506 ? pixels.GetPixel(1706+dx,y+dy).R : 255;
            for (int x = 1698; x <= 1707; x++)
            {
                Color color = pixels.GetPixel(x+dx,y+dy);
                bool hoveredTip = y == 506 && color.R >= 180 && color.R - edge >= 100;
                if ((color.R > 190 || hoveredTip) && color.G > 145 && color.R - color.B > 50 && color.G - color.B > 25) gold++;
            }
            if (gold < 2) return false;
        }
        return true;
    }

    private static bool GreyAssistantGlyph(Bitmap pixels,int dx,int dy)
    {
        // The off-state blade darkens in combat. Check its cyan center at three heights and the dark edge at its tip.
        foreach (var p in new[] { new Point(1702, 503), new Point(1703, 516), new Point(1703, 525) })
        {
            Color blade = pixels.GetPixel(p.X+dx,p.Y+dy);
            if (blade.R < 140 || blade.G < 175 || blade.G - blade.R < 12 || blade.G - blade.B > 3 || blade.B - blade.G > 23) return false;
        }
        Color edge = pixels.GetPixel(1705+dx,503+dy), tip = pixels.GetPixel(1702+dx,503+dy);
        return tip.G - edge.G > 65;
    }
}

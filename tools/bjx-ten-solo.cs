using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal interface IBjxTenSoloUi
{
    DateTime Now { get; }
    bool Cancelled { get; }
    BjxTenSoloFrame Capture();
    void Click(BjxLoginText target);
    void Fill(BjxLoginText target, string value);
    void ScrollRoster(bool down);
    void Delay(int milliseconds);
    void Log(string message);
}

internal sealed partial class BjxTenSoloFrame
{
    internal BjxLoginText BagEntry, BagClose, CurrencyToggle, CurrencyEntry;
    internal bool DetailVisible;
    internal int? WeeklyRemaining;
    internal int? HeldPoints;
}

internal static partial class BjxTenSoloTask
{
    private const int BagWaitSeconds = 15;
    private const int DefaultRetryLimit = 2;

    internal static bool Run(IBjxTenSoloUi ui, bool pilot = false, int retryLimit = DefaultRetryLimit, IReadOnlyList<Raid> raids = null,
        Action<string, string, string> onVictory = null, Action<string, int> onQuotaRead = null, Action<int> onExitQuota = null,
        Action<string,string> onEnter = null, Action<bool> onEnd = null)
    {
        try
        {
            string character;
            int? remaining = ReadWeeklyRemaining(ui, out character);
            if (ui.Cancelled) throw new OperationCanceledException();
            if (!remaining.HasValue)
            {
                ui.Log("BJX 十人单刷重开背包后仍无法读取本周侠行点剩余量，结束本项");
                return false;
            }
            if (onQuotaRead != null) onQuotaRead(character, remaining.Value);
            return RunRaids(ui, character, remaining.Value, pilot, retryLimit, pilot ? PilotRaids : raids ?? VerifiedRaids, onVictory, onExitQuota,onEnter,onEnd);
        }
        catch (OperationCanceledException)
        {
            ui.Log("BJX 十人单刷已停止");
            return false;
        }
    }

    private static bool RunRaids(IBjxTenSoloUi ui, string character, int remaining, bool pilot, int retryLimit, IReadOnlyList<Raid> raids,
        Action<string, string, string> onVictory, Action<int> onExitQuota, Action<string,string> onEnter, Action<bool> onEnd)
    {
        bool pilotPassed = false;
        foreach (Raid raid in raids)
        {
            if (remaining == 0) break;
            ui.CardStep(DungeonActivity.Enter, "", raid.Name);
            ui.Log("BJX 十人单刷本周侠行点剩余量为 " + remaining + "，开始「" + raid.Name + " " + raid.Mode + " · " +
                String.Join("、", raid.Targets.Select(target => target.Name)) + "」");
            for (int attempt = 0; ; attempt++)
            {
                BjxTenSoloFrame instance = raid.Enter(ui, character);
                if (onEnter!=null && instance!=null) onEnter(character,raid.Name);
                var victories = new List<string>();
                BattleFailure failure = RunRaidTargets(ui, raid, character, instance, victories, onVictory);
                failure = ExitRaid(ui, character, failure, raid.InRaid);

                string returnedCharacter;
                int? after = ReadWeeklyRemaining(ui, out returnedCharacter, character);
                if (!after.HasValue)
                {
                    ui.Log("BJX 十人单刷确认退本后重开背包仍无法读取本周侠行点剩余量，结束本项");
                    return false;
                }
                ui.Log("BJX 十人单刷已确认同一角色退本，本周侠行点剩余量 " + remaining + " → " + after.Value);
                if (ui.Cancelled) throw new OperationCanceledException();
                if (victories.Count > 0)
                {
                    string names = String.Join("、", victories);
                    if (after.Value < remaining)
                    {
                        ui.Log("BJX 十人单刷首验通过：已击败" + names + "并确认退本，侠行点剩余量 " + remaining + " → " + after.Value);
                        pilotPassed = true;
                    }
                    else ui.Log("BJX 十人单刷已击败" + names + "，退本后本周侠行点剩余量未下降，首验未通过");
                }
                remaining = after.Value;
                if (onExitQuota != null) onExitQuota(remaining);
                if (onEnd!=null && (failure==BattleFailure.None || attempt>=retryLimit || remaining==0))
                    onEnd(failure==BattleFailure.None);

                if (failure == BattleFailure.None) break;
                if (attempt >= retryLimit)
                {
                    ui.Log("BJX 十人单刷当前副本已用完重跑次数");
                    break;
                }
                if (remaining == 0) break;
                ui.CardStep(DungeonActivity.Enter, retry: failure == BattleFailure.PlayerDeath ? "playerDown" : "combatStalled");
                ui.Log("BJX 十人单刷重跑当前副本，第 " + (attempt + 1) + "/" + retryLimit + " 次，从游戏进度继续");
            }
        }
        ui.Log(remaining == 0
            ? "BJX 十人单刷已完成，本周侠行点剩余量为 0"
            : "BJX 十人单刷清单已结束，本周侠行点剩余量为 " + remaining);
        return !pilot || pilotPassed;
    }

    private static BattleFailure RunRaidTargets(IBjxTenSoloUi ui, Raid raid, string character, BjxTenSoloFrame instance, List<string> victories,
        Action<string, string, string> onVictory)
    {
        for (int index = 0; index < raid.Targets.Count; index++)
        {
            Target target = raid.Targets[index];
            if (instance.BossesDefeated != target.PriorVictories)
            {
                ui.Log("BJX 十人单刷当前通关进度下" + target.Name + "无法挑战，跳过该首领");
                continue;
            }
            ui.CardStep(DungeonActivity.Roster, target.Name);
            BattleFailure failure = BattleFailure.None;
            string[] companions;
            string blocked = PrepareLeiyuRoster(ui, instance, character, false, out companions) ??
                target.Fight(ui, character, companions, out failure);
            if (blocked != null)
            {
                ui.Log("BJX 十人单刷" + blocked + "，准备退本");
                return failure;
            }

            victories.Add(target.Name);
            ui.Log("BJX 十人单刷已确认击败" + target.Name + "，通关进度 " + (target.PriorVictories + 1) + "/" + raid.BossCount);
            if (onVictory != null) onVictory(character, raid.Name, target.Name);
            if (index + 1 == raid.Targets.Count) break;

            instance = WaitFor(ui, frame => frame.Character == character && (frame.PlayerDead ||
                (raid.InRaid(frame) && frame.PlayerHealth > 0 && frame.BossesDefeated > target.PriorVictories)));
            if (instance == null)
            {
                ui.Log("BJX 十人单刷无法确认击败后的当前副本进度，准备退本");
                break;
            }
            if (instance.PlayerDead) return BattleFailure.PlayerDeath;
        }
        return BattleFailure.None;
    }

    private static int? ReadWeeklyRemaining(IBjxTenSoloUi ui, out string character, string expectedCharacter = null)
    {
        int? held;
        return ReadWeeklyRemaining(ui, out character, out held, expectedCharacter);
    }

    private static int? ReadWeeklyRemaining(IBjxTenSoloUi ui, out string character, out int? held, string expectedCharacter)
    {
        ui.CardStep(DungeonActivity.Quota);
        held = null;
        Func<BjxTenSoloFrame, bool> outside = frame => IsMain(frame) &&
            (expectedCharacter == null || frame.Character == expectedCharacter);
        BjxTenSoloFrame main = WaitFor(ui, outside);
        if (main == null) throw new InvalidOperationException(expectedCharacter == null
            ? "十人单刷需要已登录的无界主界面，人物头像在左上角且能核对角色名和血量"
            : "读背包前无法核对同一角色和秘境外主界面，停止整条队列");
        character = main.Character;
        expectedCharacter = character;
        for (int attempt = 0; attempt < 2; attempt++)
        {
            ui.Click(main.BagEntry);
            BjxTenSoloFrame page = ReadOpenBag(ui) ??
                WaitFor(ui, frame => frame.BagClose != null || IsMain(frame), BagWaitSeconds);
            if (page != null && page.BagClose != null) ui.Click(page.BagClose);
            main = WaitFor(ui, outside, BagWaitSeconds);
            if (main == null) throw new InvalidOperationException("读取侠行点后未能确认回到主界面");
            if (page != null && page.WeeklyRemaining.HasValue) { held = page.HeldPoints; return page.WeeklyRemaining; }
            if (attempt == 0) ui.Log("BJX 十人单刷暂未读到本周侠行点剩余量，重开背包一次");
        }
        return null;
    }

    private static BjxTenSoloFrame ReadOpenBag(IBjxTenSoloUi ui)
    {
        // Give both the transition frame and the loaded screen time for OCR.
        BjxTenSoloFrame page = WaitFor(ui, frame => frame.CurrencyToggle != null || HasQuotaEntry(frame), BagWaitSeconds);
        if (page != null && page.CurrencyToggle != null)
        {
            ui.Click(page.CurrencyToggle);
            page = WaitFor(ui, HasQuotaEntry, BagWaitSeconds);
        }
        if (page == null || page.WeeklyRemaining.HasValue) return page;

        if (page.CurrencyEntry != null) ui.Click(page.CurrencyEntry);
        return WaitFor(ui, frame => frame.WeeklyRemaining.HasValue, BagWaitSeconds);
    }

    private static bool HasQuotaEntry(BjxTenSoloFrame frame)
    {
        return frame.DetailVisible || frame.CurrencyEntry != null;
    }

    internal static bool IsMain(BjxTenSoloFrame frame)
    {
        return frame.Character != null && frame.PlayerHealth > 0 && frame.BagEntry != null &&
            frame.DungeonExit == null && !frame.RaidProgressVisible && !frame.LeiyuArea;
    }

    private static BjxTenSoloFrame WaitFor(IBjxTenSoloUi ui, Func<BjxTenSoloFrame, bool> condition, int seconds = 6)
    {
        DateTime until = ui.Now.AddSeconds(seconds);
        do
        {
            BjxTenSoloFrame frame = Capture(ui);
            if (condition(frame)) return frame;
            ui.Delay(250);
        } while (ui.Now < until);
        return null;
    }

    private static BjxTenSoloFrame Capture(IBjxTenSoloUi ui)
    {
        if (ui.Cancelled) throw new OperationCanceledException();
        BjxTenSoloFrame frame = ui.Capture();
        if (ui.Cancelled) throw new OperationCanceledException();
        return frame;
    }
}

internal static partial class BjxTenSoloVision
{
    private static readonly Regex Quota = new Regex(@"\A本周还可获得\s*[:：]\s*(0|[1-9][0-9]*)\z");
    private static readonly Regex HeldPoints = new Regex(@"\A侠行点\s*[:：]\s*([0-9]{1,8})\s*/\s*([0-9]{1,8})\z");

    private static bool BagLayout(BjxLoginFrame frame)
    {
        // Fixed anchors from the stable bag layout, after its opening animation.
        bool expiringTab = Find(frame, "临期", 1805, 194, 1918, 279) != null;
        int tabOffset = expiringTab ? 96 : 0;
        return Find(frame, "全部", 1805, 105, 1918, 181) != null &&
            Find(frame, "装备", 1805, 291 + tabOffset, 1918, 373 + tabOffset) != null &&
            Find(frame, "货币", 1805, 482 + tabOffset, 1918, 565 + tabOffset) != null;
    }

    internal static BjxTenSoloFrame Analyze(Bitmap bitmap, BjxLoginFrame frame, string expectedBoss = "巨型尖吻凤",
        int total = 6, bool scripted = false, string dungeon = null)
    {
        var result = new BjxTenSoloFrame();
        if (frame.PasswordDialog) return result;

        if (!BagLayout(frame))
        {
            if (!frame.GameMenu && Find(frame, "行记", 1375, 50, 1469, 105) != null &&
                Find(frame, "外观", 1469, 50, 1548, 105) != null &&
                Find(frame, "角色", 1610, 50, 1692, 105) != null)
                result.BagEntry = Find(frame, "背包", 1548, 50, 1610, 105);
            AnalyzeRaid(bitmap, frame, result, expectedBoss, total, scripted, dungeon);
            return result;
        }

        result.BagClose = Point(frame, "关闭背包", 1864, 44);
        if (Find(frame, "我的货币", 900, 21, 1105, 89) == null)
        {
            // The collapsed chevron has a bright left tip, both arms, and a right dot.
            // The expanded icon is mirrored and does not match these same positions.
            if (Bright(bitmap, 1223, 42) && Bright(bitmap, 1233, 32) &&
                Bright(bitmap, 1233, 52) && Bright(bitmap, 1239, 42))
                result.CurrencyToggle = Point(frame, "展开我的货币", 1232, 42);
            return result;
        }

        result.DetailVisible = Find(frame, "侠行点", 210, 228, 380, 318) != null &&
            Find(frame, "当前持有数额", 210, 333, 452, 404) != null;
        if (!result.DetailVisible)
        {
            result.CurrencyEntry = Find(frame, "侠行点", 840, 96, 1187, 1055);
            return result;
        }

        var quota = frame.Texts.Where(t => Inside(frame, t, 230, 575, 750, 651))
            .Select(t => Quota.Match(t.Text)).Where(m => m.Success).Take(2).ToArray();
        int remaining;
        if (quota.Length == 1 && Int32.TryParse(quota[0].Groups[1].Value, NumberStyles.None,
            CultureInfo.InvariantCulture, out remaining)) result.WeeklyRemaining = remaining;
        var held = FindRaid(frame, HeldPoints, 230, 540, 750, 600);
        if (held != null)
        {
            var amount = HeldPoints.Match(held.Text);
            int value = Int32.Parse(amount.Groups[1].Value, CultureInfo.InvariantCulture);
            if (value <= Int32.Parse(amount.Groups[2].Value, CultureInfo.InvariantCulture)) result.HeldPoints = value;
        }
        return result;
    }

    private static BjxLoginText Find(BjxLoginFrame frame, string text, int left, int top, int right, int bottom)
    {
        var matches = frame.Texts.Where(t => t.Text == text && Inside(frame, t, left, top, right, bottom)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool Inside(BjxLoginFrame frame, BjxLoginText text, int left, int top, int right, int bottom)
    {
        return text.Window == frame.Window && text.Width > 0 && text.Height > 0 &&
            text.X >= left && text.Y >= top && text.X + text.Width <= right && text.Y + text.Height <= bottom;
    }

    private static BjxLoginText Point(BjxLoginFrame frame, string text, int x, int y)
    {
        return new BjxLoginText { Window = frame.Window, Text = text, X = x, Y = y, Width = 1, Height = 1 };
    }

    private static bool Bright(Bitmap bitmap, int x, int y)
    {
        Color color = bitmap.GetPixel(x, y);
        return color.R >= 180 && color.G >= 215 && color.B >= 230;
    }
}

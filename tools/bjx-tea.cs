using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class BjxTeaAction
{
    internal static byte Run(IntPtr context, IntPtr parameter)
    {
        string phase = "";
        try
        {
            if (BjxMaaLoginUi.MaaTaskerStopping(BjxMaaLoginUi.MaaContextGetTasker(context)) != 0)
                throw new OperationCanceledException();
            var options = BjxSessionActions.Parse(BjxMaaLoginUi.ReadUtf8(parameter));
            phase = options["phase"] as string;
            string priority = options.ContainsKey("priority") ? options["priority"] as string : "";
            if (priority == null || priority.Length > 256)
                throw new BjxTeaStateException("侠客优先顺序格式不正确");
            using (var lease = new BjxSessionActions.WindowLease(BjxMaaLoginUi.BoundWindow(context)))
            using (var ui = new BjxMaaTeaUi(context))
            {
                switch (phase)
                {
                    case "open": BjxTeaFlow.Open(ui); break;
                    case "claim": BjxTeaFlow.Claim(ui); break;
                    case "drink": BjxTeaFlow.Drink(ui, priority, false); break;
                    case "scan": BjxTeaFlow.Drink(ui, "", true); break;
                    case "return": BjxTeaFlow.Exit(ui); break;
                    case "recover": BjxTeaFlow.Exit(ui); return 0;
                    default: throw new InvalidOperationException("茶饼任务阶段无效");
                }
            }
            return 1;
        }
        catch (OperationCanceledException) { return 0; }
        catch (BjxTeaStateException error)
        {
            if (phase == "return" || phase == "recover")
                return BjxSessionActions.Fail(context, "茶饼返回主界面", error);
            Console.Error.WriteLine("BJX 茶饼识别失败：" + error.Message);
            return 0;
        }
        catch (Exception error) { return BjxSessionActions.Fail(context, "茶饼任务", error); }
    }
}

internal interface IBjxTeaUi
{
    bool Cancelled { get; }
    DateTime Now { get; }
    BjxTeaView Capture();
    void Click(BjxLoginText target);
    void Swipe(bool towardsRight);
    void Delay(int milliseconds);
    void Log(string message);
}

internal sealed class BjxTeaCard
{
    internal string Name;
    internal BjxLoginText Target;
    internal bool Event;
    internal bool Available;
}

internal sealed class BjxTeaView
{
    internal readonly BjxLoginFrame Page;
    internal readonly BjxLoginText Claim, Read;
    internal readonly bool ReadEnabled, PaidTeaEmpty, TeaChecked, ActivityChecked;
    internal readonly int? FreeTea, Visits;
    internal readonly List<BjxTeaCard> Cards;

    internal BjxTeaView(BjxLoginFrame page, Bitmap pixels)
    {
        Page = page;
        if (Roster) Claim = Find("^(?:点击领取|今日已领(?:取)?)$", 1370, 880, 1920, 1080);
        if (Filter)
        {
            TeaChecked = CountBrightPixels(pixels, 1457, 111, 19, 19, false) >= 15;
            ActivityChecked = CountBrightPixels(pixels, 1240, 181, 19, 19, false) >= 15;
        }
        Visits = ReadNumber(Find(@"^喝茶次数\s*[:：]?\s*[0-9]{1,3}次$", 770, 855, 1140, 972));
        if (Visits.HasValue)
        {
            Read = Find("^开始翻阅$", 1420, 860, 1810, 965);
            ReadEnabled = Read != null && CountBrightPixels(pixels, 1463, 903, 33, 26, true) >= 130;
            FreeTea = ReadNumber(Find(@"^[0-9]{1,4}$", 1531, 12, 1572, 72));
            PaidTeaEmpty = Page.Texts.Count(t => In(t, 1630, 20, 1696, 75)) == 1 &&
                Find("^0$", 1630, 20, 1696, 75) != null;
        }
        Cards = Roster && !Filter ? ReadCards() : new List<BjxTeaCard>();
    }

    internal bool Roster { get { return Find("^红尘侠影$", 0, 0, 530, 95) != null &&
        Find("^江湖侠客$", 0, 965, 330, 1080) != null; } }
    internal bool Filter { get { return Find("^重置$", 1050, 465, 1450, 640) != null &&
        Find("^确认$", 1360, 465, 1730, 640) != null; } }
    internal bool Detail { get { return Find("^侠客详情$", 0, 0, 540, 110) != null; } }
    internal BjxLoginText MenuEntry { get { return Find("^侠影$", 1610, 420, 1790, 530); } }
    internal BjxLoginText Visit { get { return Detail ? Find("^前往寻访$", 1120, 825, 1810, 1080) : null; } }
    internal BjxLoginText Popup { get { return Find("点击空白(?:区域|处)?关闭[。！!]?$", 450, 945, 1500, 1080); } }
    internal bool DetailName(string name) { return Detail && Find("^" + Regex.Escape(name) + "$", 1030, 38, 1810, 260) != null; }
    internal bool VisitName(string name) { return Visits.HasValue && Find("^" + Regex.Escape(name) + "$", 1430, 310, 1715, 410) != null; }
    internal bool EventPage { get { return (Detail || Visits.HasValue) && Find("活动", 1050, 35, 1860, 414) != null; } }

    internal BjxLoginText Find(string pattern, int x1, int y1, int x2, int y2)
    {
        return Page.Texts.FirstOrDefault(t => In(t, x1, y1, x2, y2) && Regex.IsMatch(t.Text, pattern));
    }

    internal BjxLoginText Point(int x, int y)
    {
        return new BjxLoginText { X = x, Y = y, Width = 1, Height = 1, Window = Page.Window };
    }

    internal static int X(BjxLoginText t) { return t.X + t.Width / 2; }
    internal static int Y(BjxLoginText t) { return t.Y + t.Height / 2; }
    private static bool In(BjxLoginText t, int x1, int y1, int x2, int y2)
    {
        return X(t) >= x1 && X(t) < x2 && Y(t) >= y1 && Y(t) < y2;
    }

    private List<BjxTeaCard> ReadCards()
    {
        var names = Page.Texts.Where(t => In(t, 8, 194, 1912, 329) && t.Height > t.Width);
        var tags = Page.Texts.Where(t => In(t, 0, 154, 1920, 930) && t.Text.Contains("活动")).ToArray();
        var status = Page.Texts.Where(t => In(t, 44, 738, 1890, 884) &&
            Regex.IsMatch(t.Text, @"^(未获得|未结识|活动|[1-9]\d{0,2}级)$"));
        var seen = new List<BjxTeaCard>();
        foreach (BjxLoginText label in status.OrderBy(X))
        {
            int center = X(label);
            if (seen.Any(card => Math.Abs(X(card.Target) - center) < 36)) continue;
            string[] matching = names.Where(t => center - X(t) >= 17 && center - X(t) <= 103)
                .Select(t => Regex.Replace(t.Text, @"(?:^活动|活动$)", ""))
                .Where(name => Regex.IsMatch(name, @"^\p{IsCJKUnifiedIdeographs}{2,7}$")).Distinct().ToArray();
            bool eventCard = tags.Any(t => Math.Abs(X(t) - center) <= 117);
            seen.Add(new BjxTeaCard {
                Name = matching.Length == 1 ? matching[0] : "",
                Event = eventCard,
                Available = !eventCard && (label.Text == "未获得" || label.Text == "未结识"),
                Target = Point(center, 530)
            });
        }
        return seen;
    }

    private static int? ReadNumber(BjxLoginText text)
    {
        int value;
        return text != null && Int32.TryParse(Regex.Match(text.Text, "[0-9]+").Value, out value) ? (int?)value : null;
    }

    private static int CountBrightPixels(Bitmap pixels, int x, int y, int width, int height, bool gold)
    {
        if (pixels == null) return 0;
        int samples = 0;
        for (int dy = y; dy < y + height; dy++)
            for (int dx = x; dx < x + width; dx++)
            {
                Color pixel = pixels.GetPixel(dx, dy);
                if (gold ? pixel.R >= 170 && pixel.R - pixel.B >= 25 && pixel.G - pixel.B >= 18
                         : pixel.R >= 150 && pixel.G >= 155 && pixel.B >= 160) samples++;
            }
        return samples;
    }
}

internal sealed class BjxMaaTeaUi : IBjxTeaUi, IDisposable
{
    private readonly BjxMaaLoginUi ui;
    internal BjxMaaTeaUi(IntPtr context) { ui = new BjxMaaLoginUi(context); }
    public DateTime Now { get { return ui.Now; } }
    public bool Cancelled { get { return ui.Cancelled; } }
    public void Click(BjxLoginText target) { ui.Click(target); }
    public void Swipe(bool towardsRight) { ui.SwipeTeaCards(towardsRight); }
    public void Delay(int milliseconds) { ui.Delay(milliseconds); }
    public void Log(string message) { ui.Log(message); }
    public BjxTeaView Capture()
    {
        byte[] png;
        BjxLoginFrame page = ui.CaptureForTea(out png);
        if (page.PasswordDialog || page.Title || png == null || png.Length == 0)
            throw new BjxTeaStateException("当前画面需要先登录无界角色");
        using (var stream = new MemoryStream(png, false))
        using (var bitmap = new Bitmap(stream))
            return new BjxTeaView(page, bitmap);
    }
    public void Dispose() { ui.Dispose(); }
}

internal sealed class BjxTeaStateException : InvalidOperationException
{
    internal BjxTeaStateException(string message) : base(message) { }
}

internal static class BjxTeaFlow
{
    private const int MaxScrolls = 12;
    private const int MaxReads = 120;

    internal static void Open(IBjxTeaUi ui)
    {
        BjxTeaView page = Wait(ui, p => p.Roster || p.MenuEntry != null || p.Page.Main, "没有识别到主界面或红尘侠影");
        if (page.Roster) return;
        if (page.MenuEntry == null)
        {
            var menu = page.Find("^菜单$", 1800, 38, 1920, 120);
            if (menu == null) throw new BjxTeaStateException("主界面的菜单入口未识别");
            ui.Click(menu);
            page = Wait(ui, p => p.MenuEntry != null, "菜单内未识别到侠影");
        }
        ui.Click(page.MenuEntry);
        Wait(ui, p => p.Roster, "未确认红尘侠影打开");
    }

    internal static void Claim(IBjxTeaUi ui)
    {
        BjxTeaView page = Wait(ui, p => p.Claim != null && !p.Filter, "未识别到当天茶饼的领取状态");
        if (page.Claim.Text.StartsWith("今日已领", StringComparison.Ordinal))
        {
            ui.Log("BJX 今日免费茶饼已领取");
            return;
        }
        ui.Click(page.Claim);
        page = Wait(ui, p => p.Popup != null || p.Claim != null && p.Claim.Text.StartsWith("今日已领", StringComparison.Ordinal),
            "点击免费茶饼后未确认今日已领");
        if (page.Popup != null)
        {
            ui.Click(page.Point(70, 450));
            Wait(ui, p => p.Claim != null && p.Claim.Text.StartsWith("今日已领", StringComparison.Ordinal),
                "关闭领取结果后未确认今日已领");
        }
        ui.Log("BJX 已确认领取当天免费茶饼");
    }

    internal static void Drink(IBjxTeaUi ui, string priority, bool scanOnly)
    {
        BjxTeaView page = FilterRoster(ui, true);
        var events = new HashSet<string>(Scan(ui, GoToLeft(ui, page), null)
            .Where(c => c.Name.Length != 0).Select(c => c.Name), StringComparer.Ordinal);
        page = FilterRoster(ui, false);
        var roster = Scan(ui, GoToLeft(ui, page), null);
        events.UnionWith(roster.Where(c => c.Event && c.Name.Length != 0).Select(c => c.Name));
        var available = roster.Where(c => c.Available && c.Name.Length != 0 && !events.Contains(c.Name))
            .Select(c => c.Name).Distinct(StringComparer.Ordinal).Reverse().ToArray();
        ui.Log("BJX 可饮茶侠客：" + (available.Length == 0 ? "无已识别名字" : String.Join("、", available)));
        if (events.Count > 0) ui.Log("BJX 活动侠客已跳过：" + String.Join("、", events.OrderBy(name => name, StringComparer.Ordinal)));
        if (roster.Any(c => c.Available && c.Name.Length == 0)) ui.Log("BJX 跳过了无法核实名字的侠客卡片");
        if (scanOnly) return;

        var names = priority.Split(new[] { '、', ',', '，' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(name => name.Trim()).Where(name => name.Length != 0).Distinct(StringComparer.Ordinal).ToArray();
        var eligible = new HashSet<string>(available, StringComparer.Ordinal);
        var plan = names.Length == 0 ? available : names.Where(eligible.Contains).ToArray();
        if (names.Length != 0)
        {
            string[] skipped = names.Where(name => !eligible.Contains(name)).ToArray();
            if (skipped.Length != 0) ui.Log("BJX 优先名单中未找到可饮茶卡片：" + String.Join("、", skipped));
        }
        int reads = 0;
        foreach (string name in plan)
        {
            page = Wait(ui, p => p.Roster && !p.Filter, "未确认侠客列表");
            BjxTeaCard target = Scan(ui, GoToLeft(ui, page), name).FirstOrDefault();
            if (target == null) continue;
            ui.Click(target.Target);
            page = Wait(ui, p => p.Detail, "点击侠客后未确认侠客详情");
            if (page.EventPage || !page.DetailName(name) || page.Visit == null)
            {
                ui.Log("BJX 已跳过无法确认可寻访的侠客：" + name);
                LeaveDetail(ui, page);
                continue;
            }
            ui.Click(page.Visit);
            ui.Delay(700);
            if (ReadTea(ui, name, ref reads) || reads >= MaxReads) return;
            Exit(ui);
            Open(ui);
            FilterRoster(ui, false);
        }
        if (reads == 0) ui.Log("BJX 当前没有可安全寻访的优先侠客");
    }

    private static BjxTeaView FilterRoster(IBjxTeaUi ui, bool activities)
    {
        var page = Wait(ui, p => p.Roster, "未识别到红尘侠影侠客列表");
        if (!page.Filter)
        {
            ui.Click(page.Point(1720, 46));
            page = Wait(ui, p => p.Filter, "未识别到侠客筛选");
        }
        ui.Click(page.Find("^重置$", 1050, 465, 1450, 640));
        ui.Delay(250);
        page = Wait(ui, p => p.Filter && !p.TeaChecked && !p.ActivityChecked &&
            p.Find("^喝茶结交$", 1480, 88, 1620, 147) != null &&
            p.Find("^活动$", 1270, 158, 1350, 211) != null, "未确认筛选重置或选项位置");
        ui.Click(activities ? page.Point(1250, 191) : page.Point(1466, 120));
        ui.Delay(250);
        page = Wait(ui, p => p.Filter && p.ActivityChecked == activities && p.TeaChecked != activities,
            "未确认侠客筛选已正确勾选");
        ui.Click(page.Find("^确认$", 1360, 465, 1730, 640));
        ui.Delay(500);
        return Wait(ui, p => p.Roster && !p.Filter, "筛选后未确认侠客列表");
    }

    private static BjxTeaView GoToLeft(IBjxTeaUi ui, BjxTeaView page)
    {
        for (int n = 0; n < MaxScrolls; n++)
        {
            BjxTeaView next = Scroll(ui, false);
            if (SameCards(next, page)) return next;
            page = next;
        }
        throw new BjxTeaStateException("侠客列表移动后未能确认边界");
    }

    private static List<BjxTeaCard> Scan(IBjxTeaUi ui, BjxTeaView page, string needle)
    {
        var roster = new List<BjxTeaCard>();
        for (int n = 0; n < MaxScrolls; n++)
        {
            if (!page.Roster || page.Filter) throw new BjxTeaStateException("侠客列表被遮挡");
            if (needle != null)
            {
                var matches = page.Cards.Where(c => c.Name == needle && c.Available && !c.Event).ToList();
                if (matches.Count == 1) return matches;
            }
            else roster.AddRange(page.Cards);
            BjxTeaView next = Scroll(ui, true);
            if (SameCards(next, page)) return roster;
            page = next;
        }
        throw new BjxTeaStateException("侠客列表未能完整扫描");
    }

    private static bool SameCards(BjxTeaView current, BjxTeaView previous)
    {
        return current.Cards.Count == previous.Cards.Count && current.Cards.Zip(previous.Cards,
            (a, b) => a.Event == b.Event && a.Available == b.Available &&
                Math.Abs(BjxTeaView.X(a.Target) - BjxTeaView.X(b.Target)) <= 6 &&
                (a.Name == b.Name || a.Name.Length == 0 || b.Name.Length == 0)).All(same => same);
    }

    private static BjxTeaView Scroll(IBjxTeaUi ui, bool towardsRight)
    {
        ui.Swipe(towardsRight);
        ui.Delay(650);
        return Wait(ui, p => p.Roster && !p.Filter, "滚动后未确认侠客列表");
    }

    private static BjxTeaView WaitForReadyRead(IBjxTeaUi ui, string name)
    {
        BjxTeaView previous = null;
        return Wait(ui, page => {
            if (page.EventPage) throw new BjxTeaStateException("寻访画面出现活动标记");
            if (page.Popup != null || !page.VisitName(name) || !page.FreeTea.HasValue ||
                (page.FreeTea > 0 && !page.ReadEnabled))
            {
                previous = null;
                return false;
            }
            bool stable = previous != null && previous.Page.Window == page.Page.Window &&
                previous.Visits == page.Visits && previous.FreeTea == page.FreeTea;
            previous = page;
            return stable;
        }, "未连续确认指定侠客、免费茶饼余额和翻阅按钮");
    }

    private static BjxTeaView WaitForReadResult(IBjxTeaUi ui, BjxTeaView before, string name,
        out BjxTeaView retry)
    {
        retry = null;
        bool canRetry = before.PaidTeaEmpty;
        int unchanged = 0;
        DateTime until = ui.Now.AddSeconds(12);
        do
        {
            if (ui.Cancelled) throw new OperationCanceledException();
            BjxTeaView page = ui.Capture();
            if (page.Popup != null) return page;
            bool sameVisit = page.Page.Window == before.Page.Window && !page.EventPage && page.VisitName(name);
            if (sameVisit && page.FreeTea == before.FreeTea - 1 &&
                (page.Visits > before.Visits || page.FreeTea == 0)) return page;

            // A retry must not follow any evidence that the first click may have taken effect.
            if (!sameVisit || page.Visits != before.Visits || page.FreeTea != before.FreeTea || !page.PaidTeaEmpty)
                canRetry = false;
            unchanged = canRetry && page.ReadEnabled ? unchanged + 1 : 0;
            retry = unchanged >= 2 ? page : null;
            if (ui.Now >= until) break;
            ui.Delay(220);
        } while (ui.Now < until);
        return null;
    }

    private static bool ReadTea(IBjxTeaUi ui, string name, ref int reads)
    {
        BjxTeaView page = WaitForReadyRead(ui, name);
        ui.Log("BJX 饮茶目标：" + name);
        while (reads < MaxReads)
        {
            if (page.FreeTea == 0)
            {
                ui.Log("BJX 免费茶饼余额为 0，已停止翻阅");
                return true;
            }
            BjxTeaView before = page;
            ui.Click(page.Read);
            reads++;
            ui.Delay(1200);
            BjxTeaView retry;
            page = WaitForReadResult(ui, before, name, out retry);
            if (page == null && retry != null && reads < MaxReads)
            {
                ui.Log("BJX 翻阅按钮仍可用、喝茶次数和免费余额未变且紫色茶饼为 0，重试一次");
                ui.Click(retry.Read);
                reads++;
                ui.Delay(1200);
                page = WaitForReadResult(ui, retry, name, out retry);
            }
            if (page == null)
                throw new BjxTeaStateException("翻阅后未确认茶饼扣减或结果（点击前免费茶饼 " + before.FreeTea +
                    "，喝茶 " + before.Visits + " 次）");
            bool acquired = false;
            if (page.Popup != null)
            {
                acquired = page.Find("结识成功|结交成功", 260, 55, 1660, 920) != null;
                page = CloseReadResult(ui, page, name, acquired);
                if (!acquired || page.Visits.HasValue)
                    page = Wait(ui, p => p.VisitName(name) && p.FreeTea == before.FreeTea - 1,
                        "关闭翻阅结果后未确认免费茶饼扣减");
            }
            ui.Log("BJX 已确认翻阅 " + name + "，免费茶饼 " + before.FreeTea + " → " + (before.FreeTea - 1));
            if (acquired)
            {
                ui.Log("BJX 结识成功，检查下一位优先侠客");
                return page.FreeTea == 0;
            }
            if (reads < MaxReads) page = WaitForReadyRead(ui, name);
        }
        ui.Log("BJX 本次达到翻阅次数上限");
        return true;
    }

    private static BjxTeaView CloseReadResult(IBjxTeaUi ui, BjxTeaView page, string name, bool acquired)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            // The text appears before the result animation accepts a click.
            ui.Delay(850);
            ui.Click(page.Point(70, 450));
            ui.Delay(1000);
            page = Wait(ui, p => p.Popup != null || p.VisitName(name) ||
                acquired && (p.Detail || p.Roster || p.MenuEntry != null || p.Page.Main),
                "未确认结果弹窗是否关闭");
            if (page.Popup == null) return page;
        }
        throw new BjxTeaStateException("翻阅结果弹窗仍未关闭");
    }

    internal static void Exit(IBjxTeaUi ui)
    {
        for (int n = 0; n < 5; n++)
        {
            var page = Wait(ui, p => p.Popup != null || p.Visits.HasValue || p.Detail || p.Filter ||
                p.Roster || p.MenuEntry != null || p.Page.Main, "未能确认茶饼界面或主界面");
            if (page.Popup != null) ui.Click(page.Point(70, 450));
            else if (page.Filter || page.Visits.HasValue || page.Detail || page.Roster || page.MenuEntry != null)
                ui.Click(page.Point(page.MenuEntry != null ? 1862 : 1846, 46));
            else
            {
                ui.Log("BJX 已确认结束茶饼并回到主界面");
                return;
            }
            ui.Delay(650);
        }
        throw new BjxTeaStateException("未能返回主界面");
    }

    private static void LeaveDetail(IBjxTeaUi ui, BjxTeaView page)
    {
        ui.Click(page.Point(1846, 46));
        Wait(ui, p => p.Roster, "未从侠客详情返回列表");
    }

    private static BjxTeaView Wait(IBjxTeaUi ui, Func<BjxTeaView, bool> valid, string failure)
    {
        DateTime until = ui.Now.AddSeconds(7);
        do
        {
            if (ui.Cancelled) throw new OperationCanceledException();
            var page = ui.Capture();
            if (valid(page)) return page;
            ui.Delay(220);
        } while (ui.Now < until);
        throw new BjxTeaStateException(failure);
    }
}

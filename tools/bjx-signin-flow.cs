using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

// Visual evidence is supplied by the adapter. No native handles, input API or account data here.
internal sealed class BjxSignInFrame
{
    internal BjxLoginFrame Page;
    internal List<BjxLoginText> RedDots = new List<BjxLoginText>();
    internal List<BjxLoginText> NewBadges = new List<BjxLoginText>();
    internal HashSet<BjxLoginText> GoldButtons = new HashSet<BjxLoginText>();
    // Positive disabled-button evidence, never inferred solely from absence in GoldButtons.
    internal HashSet<BjxLoginText> DisabledButtons = new HashSet<BjxLoginText>();
    internal HashSet<BjxLoginText> SelectedMenus = new HashSet<BjxLoginText>();
    internal bool DailyReady;
    internal bool DailyDone;
    // A positive daily-sign fixture must supply this target; readiness never invents coordinates.
    internal BjxLoginText DailyTarget;
}

internal interface IBjxSignInUi
{
    DateTime Now { get; }
    bool Cancelled { get; }
    BjxSignInFrame Capture();
    void Click(BjxLoginText target);
    void Escape();
    void ScrollMenu(bool down);
    void Delay(int milliseconds);
    void Log(string message);
}

internal static class BjxSignInFlow
{
    internal static void Run(IBjxSignInUi ui, int timeoutSeconds)
    {
        if (ui == null) throw new ArgumentNullException("ui");
        if (timeoutSeconds < 30 || timeoutSeconds > 600)
            throw new InvalidOperationException("签到等待时间必须为 30 至 600 秒");
        new Runner(ui, timeoutSeconds).Run();
    }

    private sealed class Runner
    {
        private static readonly string[] Categories = { "运营活动", "新内容", "江湖锦囊" };
        private const string ClaimPattern = "^(点击领取|签到领取|一?键签到)$";
        private const string DismissPattern = "^点击空白区域(?:以)?(?:关闭|继续)$";
        private const string RewardPattern = "^(恭喜获得|获得奖励|获得物品|领取成功|已经放入少侠背包|奖励已放入背包|添加到包裹)[！!。]?$";
        private const int PageWaitSeconds = 8;
        private const int HallTransitionWaitSeconds = 20;
        private const int InformationSettleMilliseconds = 1200;
        // The observed daily animation removes its dot before a reward popup arrives about five seconds later.
        private const int DailyAnimationSeconds = 6;
        private const int DailyResultSeconds = 20;
        private const int MaxScrolls = 24;
        private readonly IBjxSignInUi ui;
        private readonly DateTime deadline;
        private readonly HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> unresolved = new HashSet<string>(StringComparer.Ordinal);
        private sealed class MenuNotice
        {
            internal string Category, Name;
            internal bool BadgeSuffix;
        }
        private readonly List<MenuNotice> notices = new List<MenuNotice>();
        private long window;
        private bool dailyVerified;
        private int claims;

        internal Runner(IBjxSignInUi ui, int timeoutSeconds)
        {
            this.ui = ui;
            deadline = ui.Now.AddSeconds(timeoutSeconds);
        }

        internal void Run()
        {
            BjxSignInFrame frame = WaitFor(delegate(BjxSignInFrame f) { return Hall(f) || f.Page.Main; }, "未识别到主界面或花萼楼");
            if (!Hall(frame))
            {
                BjxLoginText entry = Unique(frame.Page.Texts.Where(t => t.Text == "花萼楼" && t.X >= 1250 && t.Y < 120));
                if (entry == null) throw new InvalidOperationException("主界面缺少唯一花萼楼入口");
                Click(frame, entry);
                Delay(600);
                frame = WaitFor(Hall, "打开花萼楼后未确认页面", waitSeconds: HallTransitionWaitSeconds);
            }

            string previousMenu = null;
            for (int categoryIndex = 0; categoryIndex < Categories.Length; categoryIndex++)
            {
                string category = Categories[categoryIndex];
                frame = WaitFor(delegate(BjxSignInFrame f) { return Hall(f) && Category(f, category) != null; }, "未识别到签到分类入口");
                previousMenu = MenuSignature(frame);
                Click(frame, Category(frame, category));
                Delay(600);
                // The first tab can already be selected. Later tabs must change their menu.
                frame = WaitFor(delegate(BjxSignInFrame f) {
                    return Hall(f) && Menu(f).Count > 0 && (categoryIndex == 0 || MenuSignature(f) != previousMenu);
                }, "分类切换后菜单未变化，无法确认当前分类");
                ScrollToTop(category, ref frame);
                ScanCategory(category, ref frame);
            }

            if (!dailyVerified) MarkUnresolved("daily", "每日签到状态尚未确认");
            frame = WaitFor(Hall, "结束签到前未确认花萼楼页面");
            Check();
            ui.Escape();
            Delay(500);
            WaitFor(delegate(BjxSignInFrame f) { return f.Page.Main && !Hall(f); }, "关闭花萼楼后未回到主界面");
            if (unresolved.Count != 0)
                throw new InvalidOperationException("签到有 " + unresolved.Count + " 个未识别或未确认项目，已返回主界面并停止后续任务");
            ui.Log("BJX 签到已完成页面核实并返回主界面，本次确认领取 " + claims + " 项");
        }

        private void ScanCategory(string category, ref BjxSignInFrame frame)
        {
            int stable = 0;
            for (int scroll = 0; scroll <= MaxScrolls; scroll++)
            {
                // Consume the stable frame returned by scrolling. An extra capture here used to
                // discard an intermediate notification before it could be remembered or viewed.
                if (category == Categories[0] && !dailyVerified && !visited.Contains(category + "/每日签到"))
                {
                    BjxLoginText daily = Unique(Menu(frame).Where(t => Normalize(t.Text) == "每日签到"));
                    if (daily != null || frame.DailyReady || frame.DailyDone)
                    {
                        visited.Add(category + "/每日签到");
                        if (!DailyPage(frame)) { Click(frame, daily); Delay(500); }
                        ProcessDaily();
                        frame = WaitFor(Hall, "每日签到后页面无法确认");
                    }
                }

                ProcessMarkedMenus(category, ref frame, false);

                if (scroll == MaxScrolls) throw new InvalidOperationException("签到菜单滚动超过安全上限，无法确认已遍历完整菜单");
                BjxSignInFrame before = frame;
                ScrollAndSettle(category, true, ref frame);
                stable = MenuFramesStable(before, frame) ? stable + 1 : 0;
                if (stable >= 2)
                {
                    ProcessMarkedMenus(category, ref frame, true);
                    if (notices.Any(n => n.Category == category && !NoticeVisited(n)))
                        throw new InvalidOperationException("签到分类仍有已观察但未查看的菜单通知，属于未识别或未确认项目，无法确认遍历完成");
                    return;
                }
            }
        }

        private void ProcessMarkedMenus(string category, ref BjxSignInFrame frame, bool finalBoundary)
        {
            while (true)
            {
                RememberNotices(frame, category, null);
                List<BjxLoginText> candidates = ResolveMarkedMenus(ref frame, category, finalBoundary);
                RememberNotices(frame, category, null);
                BjxSignInFrame currentFrame = frame;
                foreach (MenuNotice notice in notices.Where(n => n.Category == category && !NoticeVisited(n)))
                {
                    List<BjxLoginText> current = Menu(currentFrame).Where(t => NoticeMatches(currentFrame, t, notice)).ToList();
                    if (current.Count > 1) throw new InvalidOperationException("待查看通知对应多个菜单，已停止");
                    if (current.Count == 1 && !candidates.Contains(current[0])) candidates.Add(current[0]);
                }
                candidates = candidates.OrderBy(t => t.Y).ToList();
                BjxLoginText item = candidates.FirstOrDefault(t => !WasVisited(currentFrame, category, t));
                if (item == null) return;
                string name = NoticeLabel(frame, category, item);
                string key = category + "/" + name;
                visited.Add(key); // A persistent notification can never cause a second visit.
                bool badgeMerged = BadgeMergedIntoText(frame, item) || notices.Any(n => n.Category == category && n.Name == name && n.BadgeSuffix);
                ui.Log("BJX 签到查看栏目：" + category + " / " + PublicLabel(name));
                Click(frame, item);
                Delay(600);
                string confirmedName = ProcessActivity(name, key, badgeMerged, category, item);
                visited.Add(category + "/" + confirmedName);
                frame = WaitFor(Hall, "活动处理后页面无法确认");
            }
        }

        private void ScrollToTop(string category, ref BjxSignInFrame frame)
        {
            int stable = 0;
            for (int attempt = 0; attempt < MaxScrolls; attempt++)
            {
                BjxSignInFrame before = frame;
                ScrollAndSettle(category, false, ref frame);
                stable = MenuFramesStable(before, frame) ? stable + 1 : 0;
                if (stable >= 2) return;
            }
            throw new InvalidOperationException("签到菜单无法确认已回到顶部");
        }

        private void ScrollAndSettle(string category, bool down, ref BjxSignInFrame frame)
        {
            BjxSignInFrame before = frame, previous = null;
            var observed = new HashSet<MenuNotice>();
            RememberNotices(frame, category, observed);
            Scroll(down);
            // 首帧可能仍在滚动，CPU 识别需要为后续两帧留出观察时间。
            DateTime until = ui.Now.AddSeconds(HallTransitionWaitSeconds);
            const string failure = "签到菜单滚动后未在 20 秒内稳定，未点击移动中的菜单";
            while (ui.Now < until)
            {
                frame = WaitFor(Hall, failure, until, HallTransitionWaitSeconds);
                RememberNotices(frame, category, observed);
                if (previous != null && MenuFramesStable(previous, frame))
                {
                    // 移动中的标记可能与文字暂时分离。仅在两帧位置稳定后核实其归属。
                    PreserveMarkers(frame.RedDots, previous.RedDots);
                    PreserveMarkers(frame.NewBadges, previous.NewBadges);
                    ResolveMarkedMenus(ref frame, category, false);
                    BjxSignInFrame settled = frame;
                    if (down && observed.Any(n => !NoticeVisited(n) && !Menu(settled).Any(t => NoticeMatches(settled, t, n))))
                        throw new InvalidOperationException("滚动期间观察到的未查看栏目已移出稳定视野，已停止；不会使用旧坐标点击或报告全部完成");
                    if (!Menu(before).Any(a => Menu(settled).Any(b => SameMenuLabel(before, a, settled, b))))
                        throw new InvalidOperationException("滚动前后菜单没有重叠，无法排除遗漏栏目，已停止");
                    return;
                }
                previous = frame;
                DelayWithin(300, until);
            }
            throw new InvalidOperationException(failure);
        }

        private void RememberNotices(BjxSignInFrame frame, string category, HashSet<MenuNotice> observed)
        {
            List<BjxLoginText> menu = Menu(frame);
            foreach (BjxLoginText marker in frame.RedDots.Concat(frame.NewBadges).Where(m => m.X >= 180 && m.X < 480 && m.Y >= 120 && m.Y < 1030))
            {
                List<BjxLoginText> matches = menu.Where(t => MarkerMatches(t, marker)).ToList();
                if (matches.Count != 1) continue;
                BjxLoginText item = matches[0];
                if (WasVisited(frame, category, item)) continue;
                MenuNotice notice = notices.FirstOrDefault(n => n.Category == category && NoticeMatches(frame, item, n));
                if (notice == null)
                {
                    notice = new MenuNotice { Category = category, Name = NoticeLabel(frame, category, item), BadgeSuffix = BadgeMergedIntoText(frame, item) };
                    notices.Add(notice);
                }
                if (observed != null) observed.Add(notice);
            }
        }

        private bool NoticeVisited(MenuNotice notice)
        {
            return visited.Contains(notice.Category + "/" + notice.Name) ||
                (notice.BadgeSuffix && notice.Name.Length > 2 && visited.Contains(notice.Category + "/" + notice.Name.Substring(0, notice.Name.Length - 1)));
        }
        private static bool NoticeMatches(BjxSignInFrame frame, BjxLoginText item, MenuNotice notice)
        {
            string name = NoticeLabel(frame, notice.Category, item);
            return name == notice.Name ||
                (notice.BadgeSuffix && notice.Name.Length == name.Length + 1 && notice.Name.StartsWith(name, StringComparison.Ordinal)) ||
                (BadgeMergedIntoText(frame, item) && name.Length == notice.Name.Length + 1 && name.StartsWith(notice.Name, StringComparison.Ordinal));
        }
        private static bool SameMenuLabel(BjxSignInFrame firstFrame, BjxLoginText first, BjxSignInFrame secondFrame, BjxLoginText second)
        {
            string a = Normalize(first.Text), b = Normalize(second.Text);
            return a == b || (BadgeMergedIntoText(firstFrame, first) && a.Length == b.Length + 1 && a.StartsWith(b, StringComparison.Ordinal)) ||
                (BadgeMergedIntoText(secondFrame, second) && b.Length == a.Length + 1 && b.StartsWith(a, StringComparison.Ordinal));
        }
        private static bool MenuFramesStable(BjxSignInFrame first, BjxSignInFrame second)
        {
            List<BjxLoginText> a = Menu(first), b = Menu(second);
            if (a.Count == 0 || b.Count == 0) return false;
            if (a.Count == b.Count && a.Zip(b, (left, right) =>
                SameMenuLabel(first, left, second, right) && SameMenuPosition(left, right)).All(same => same)) return true;

            // A badge or selection highlight can disrupt OCR for one row without moving the list.
            // An observed row that moves or changes order still prevents a stable comparison.
            int matched = 0, previousIndex = -1;
            foreach (BjxLoginText left in a)
            {
                Predicate<BjxLoginText> sameLabel = right => SameMenuLabel(first, left, second, right);
                int index = b.FindIndex(sameLabel);
                if (index < 0) continue;
                if (index <= previousIndex || b.FindIndex(index + 1, sameLabel) >= 0 || !SameMenuPosition(left, b[index])) return false;
                previousIndex = index;
                matched++;
            }
            return matched >= 3 && a.Count - matched <= 1 && b.Count - matched <= 1;
        }

        private static bool SameMenuPosition(BjxLoginText left, BjxLoginText right)
        {
            return Math.Abs(left.Y + left.Height / 2.0 - right.Y - right.Height / 2.0) <= 8;
        }

        private void ProcessDaily()
        {
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds);
            bool clicked = false, missingTarget = false;
            int stableDone = 0;
            DateTime animationUntil = DateTime.MinValue;
            while (ui.Now < until)
            {
                BjxSignInFrame frame = Capture();
                if (Reward(frame) || DismissTarget(frame) != null)
                {
                    Dismiss(frame); stableDone = 0;
                    continue;
                }
                bool done = !frame.DailyReady && DailyPage(frame) && DailyMenuVisible(frame) && !DailyRed(frame);
                stableDone = done ? stableDone + 1 : 0;
                if (stableDone >= 2 && ui.Now >= animationUntil)
                {
                    dailyVerified = true;
                    if (clicked) { claims++; ui.Log("BJX 已连续两帧确认每日签到红点消失或已签结果"); }
                    else ui.Log("BJX 当前页面连续两帧确认每日已签到；同账号同服共享状态以本次画面为准");
                    return;
                }
                if (done) { Delay(300); continue; }
                if (!clicked && Hall(frame) && frame.DailyReady)
                {
                    if (frame.DailyTarget == null) { missingTarget = true; Delay(300); continue; }
                    if (frame.DailyTarget.X < 480 || frame.DailyTarget.Y < 120)
                        throw new InvalidOperationException("每日签到目标不在已确认内容区域");
                    Click(frame, frame.DailyTarget);
                    clicked = true;
                    animationUntil = ui.Now.AddSeconds(DailyAnimationSeconds);
                    until = ui.Now.AddSeconds(DailyResultSeconds);
                    Delay(600);
                    continue;
                }
                Delay(300);
            }
            throw new InvalidOperationException(clicked ? "每日签到点击后未确认结果，不重复抽签" :
                missingTarget ? "每日签到可抽，但缺少已验证的签筒目标" : "每日签到页面状态未识别，已停止");
        }

        private string ProcessActivity(string name, string key, bool badgeMerged, string category, BjxLoginText clickedMenu)
        {
            Func<BjxSignInFrame, bool> shopOffer = f => category == "运营活动" &&
                SelectedMenuName(f, name, badgeMerged, clickedMenu, category) == "商城特惠" && ShopOfferVisible(f);
            BjxSignInFrame frame = WaitFor(delegate(BjxSignInFrame f) {
                return Hall(f) && (ActivityTitle(f, name, badgeMerged) != null || shopOffer(f) ||
                    (InformationCategory(category) && SelectedMenuName(f, name, badgeMerged, clickedMenu, category) != null));
            }, "点击菜单后未确认目标活动页面");
            string title = ActivityTitle(frame, name, badgeMerged);
            if (title == null)
            {
                if (!shopOffer(frame)) return VerifySelectedInformation(frame, name, key, badgeMerged, clickedMenu, category);
                title = "商城特惠";
            }
            if (title == "感恩回馈" || title == "月度充消")
            {
                RememberNotices(frame, category, null);
                ui.Log("BJX " + title + "：按要求跳过领取，仅查看；残留通知不重试，不计入本次领取");
                return title;
            }
            Func<BjxSignInFrame, bool> showsActivity = f => Hall(f) &&
                (ActivityTitle(f, title, false) != null || (title == "商城特惠" && shopOffer(f)));
            var attempted = new HashSet<string>(StringComparer.Ordinal);
            bool confirmedClaim = false;
            int attempts = 0;
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds), informationSince = DateTime.MinValue;
            string previousInformation = null;
            while (ui.Now < until)
            {
                RememberNotices(frame, category, null);
                if (!showsActivity(frame))
                {
                    previousInformation = null; informationSince = DateTime.MinValue;
                    DelayWithin(300, until);
                    if (ui.Now >= until) break;
                    frame = Capture();
                    if (ui.Now >= until) break;
                    continue;
                }
                List<BjxLoginText> buttons = ClaimButtons(frame).Where(t => frame.GoldButtons.Contains(t)).OrderBy(t => t.Y).ThenBy(t => t.X).ToList();
                if (buttons.Any(a => buttons.Any(b => !Object.ReferenceEquals(a, b) && Math.Abs(a.X - b.X) < 100 && Math.Abs(a.Y - b.Y) < 80)))
                    throw new InvalidOperationException("签到页面有重叠的领取目标，已停止");
                BjxLoginText button = buttons.FirstOrDefault(t => !attempted.Contains(ButtonKey(t)));
                if (button == null)
                {
                    // Viewing can clear a menu badge. Only the content proves claim completion.
                    if (buttons.Count > 0) MarkUnresolved(key, "领取后亮金按钮仍未消失，不重复点击");
                    else if (UnknownClaimControl(frame))
                        MarkUnresolved(key, "活动仍有未支持的领取控件，查看通知或其他领取反馈不能确认该项目完成");
                    else if (ExplicitDone(frame)) ui.Log("BJX 活动页面确认已领取或已完成签到");
                    else if (confirmedClaim) ui.Log("BJX 已有本次领取确认，残留活动提示不重复领取");
                    else if (ClaimButtons(frame).Count > 0 && KnownLevelGate(frame))
                        ui.Log("BJX 活动显示等级条件且领取按钮未亮，当前不可领取，已跳过");
                    else if (ClaimButtons(frame).Count > 0)
                    {
                        ui.Log("BJX 领取按钮未呈亮金色，本次不点击");
                        MarkUnresolved(key, "活动领取状态缺少完成或不可领取依据，通知消失不代表领取完成");
                    }
                    else
                    {
                        // A title can precede its asynchronous body and claim controls. Require
                        // positive, unchanged body evidence for a real observation interval.
                        string information = ClaimButtons(frame).Count == 0 ? ActivityInformationIdentity(frame, title) : null;
                        if (information == null || information != previousInformation) informationSince = ui.Now;
                        previousInformation = information;
                        if (information != null && (ui.Now - informationSince).TotalMilliseconds >= InformationSettleMilliseconds)
                        {
                            ui.Log("BJX 已查看活动资讯，正文连续稳定至少 1.2 秒且没有免费领取控件，残留通知不重复打开");
                            return title;
                        }
                        DelayWithin(300, until);
                        if (ui.Now >= until) break;
                        frame = Capture();
                        if (ui.Now >= until) break;
                        continue;
                    }
                    return title;
                }
                if (attempts++ >= 12) throw new InvalidOperationException("单页签到领取次数超过安全上限");
                attempted.Add(ButtonKey(button));
                Click(frame, button);
                Delay(600);
                ConfirmClaim(showsActivity, button);
                claims++; confirmedClaim = true;
                ui.Log("BJX 已确认本次活动领取反馈");
                frame = WaitFor(showsActivity, "领取后目标活动页面未恢复");
                until = ui.Now.AddSeconds(PageWaitSeconds);
                previousInformation = null; informationSince = DateTime.MinValue;
            }
            throw new InvalidOperationException("活动正文或领取状态在八秒内仍未识别或未确认，已停止；仅标题、灰按钮或通知消失不能确认完成");
        }

        private static bool ShopOfferVisible(BjxSignInFrame frame)
        {
            var panel = frame.Page.Texts.Where(t => t.X >= 1320 && t.X + t.Width <= 1900);
            return panel.Count(t => t.Y >= 100 && t.Y + t.Height <= 198 && t.Text == "发型九折") == 1 &&
                panel.Any(t => t.Y >= 235 && t.Y < 360 && t.Text.Contains("商城发型")) &&
                panel.Count(t => t.Y >= 610 && t.Y + t.Height <= 714 && t.Text == "前往商城") == 1;
        }

        private static string ActivityInformationIdentity(BjxSignInFrame frame, string name)
        {
            if (name == "萌新教学团")
            {
                // The contact illustration animates over its caption while these tabs and instructions stay in place.
                var tabs = frame.Page.Texts.Where(t => t.X >= 1200 && t.Y >= 370 && t.Y + t.Height <= 455).ToList();
                var bodyText = frame.Page.Texts.Where(t => t.X >= 1190 && t.Y >= 520 && t.Y + t.Height <= 735).ToList();
                if (tabs.Count(t => t.Text == "萌新如何参团") == 1 && tabs.Count(t => t.Text == "教学团长招募") == 1 &&
                    bodyText.Count(t => t.Text.TrimEnd('。') == "申请入团，无需提前预约") == 1 &&
                    bodyText.Count(t => t.Text.TrimEnd('。') == "获取更多活动信息") == 1)
                    return "萌新教学团|萌新如何参团|教学团长招募|申请入团无需提前预约|获取更多活动信息";
            }
            // Known read-only pages contain reward names and explanatory text (e.g. Tongbao's
            // bottom description). A title alone or isolated payment controls are not a loaded body.
            var body = frame.Page.Texts.Where(t => t.X >= 480 && t.Y >= 180 && t.Y < 1030 &&
                t.Width >= 80 && t.Height >= 20 && Normalize(t.Text) != name && Normalize(t.Text).Length >= 4 &&
                Regex.IsMatch(t.Text, "[\\u4e00-\\u9fff]") &&
                !Regex.IsMatch(t.Text, "^(购买|补签|充值|立即支付|抽一次|抽十次)$"))
                .OrderBy(t => t.Y + t.Height / 2.0).ThenBy(t => t.X).ToList();
            // Luoyang's unchanged paragraph alternates a trailing comma and one/two OCR
            // boxes on the same line. Compare reading-order rows, not OCR segmentation.
            // This normalization is only a loaded-body fingerprint; claim labels remain exact
            // and are checked across the complete content area before each observation.
            var rows = new List<List<BjxLoginText>>();
            foreach (var word in body)
            {
                double center = word.Y + word.Height / 2.0;
                if (rows.Count == 0 || Math.Abs(rows[rows.Count - 1].Average(t => t.Y + t.Height / 2.0) - center) > 12)
                    rows.Add(new List<BjxLoginText>());
                rows[rows.Count - 1].Add(word);
            }
            string[] descriptions = rows.Select(row => String.Concat(row.OrderBy(t => t.X)
                .Select(t => Regex.Replace(t.Text, "[\\p{P}\\p{S}\\s]", "")))).Where(t => t.Length >= 4).Distinct().ToArray();
            return descriptions.Length >= 2 && descriptions.Any(t => t.Length >= 8) ? String.Join("|", descriptions) : null;
        }

        private string VerifySelectedInformation(BjxSignInFrame frame, string name, string key, bool badgeMerged, BjxLoginText clickedMenu, string category)
        {
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds);
            string previous = null, previousTitle = null;
            int stable = 0, ready = 0;
            bool claimEvidence = false;
            while (ui.Now < until)
            {
                string selected = Hall(frame) ? SelectedMenuName(frame, name, badgeMerged, clickedMenu, category) : null;
                if (selected == null) { stable = 0; ready = 0; previous = null; previousTitle = null; }
                else
                {
                    string contentTitle = InformationContentIdentity(frame, category, selected);
                    ready = contentTitle != null ? (selected == previous && contentTitle == previousTitle ? ready + 1 : 1) : 0;
                    previousTitle = contentTitle;
                    stable = selected == previous ? stable + 1 : 1;
                    previous = selected;
                    // This fallback authorizes viewing only. Even a gray/unknown claim in this
                    // differently titled content must be resolved by its own activity implementation.
                    claimEvidence |= frame.Page.Texts.Any(t => t.X + t.Width / 2.0 >= 480 && t.Y >= 120 && Regex.IsMatch(t.Text, "领取|签到|抽签"));
                    if (stable >= 2 && (claimEvidence || ready >= 2))
                    {
                        if (claimEvidence) MarkUnresolved(key, category + "选中状态已确认，但正文有领取或签到信息，资讯确认不能授权领取或忽略该控件");
                        else ui.Log("BJX " + category + "资讯已连续两帧确认选中栏目：" + PublicLabel(selected) + "，正文标题与描述已就绪，仅查看完成");
                        return selected;
                    }
                }
                DelayWithin(300, until);
                if (ui.Now >= until) break;
                frame = WaitFor(Hall, "资讯栏目选中状态未连续确认或正文尚未稳定就绪", until);
            }
            throw new InvalidOperationException("资讯栏目选中状态未连续确认或正文尚未稳定就绪，已停止");
        }

        private static bool InformationCategory(string category) { return category == "新内容" || category == "江湖锦囊"; }
        private static string InformationContentIdentity(BjxSignInFrame frame, string category, string selectedName)
        {
            // The observed progression article has one content heading above multiple descriptive
            // lines. A selected sidebar item with a blank or still-loading panel is insufficient.
            List<BjxLoginText> headings = frame.Page.Texts.Where(t => t.X + t.Width / 2.0 >= 480 &&
                t.Y >= 90 && t.Y < 200 && t.Width >= 80 && t.Height >= 35 &&
                Normalize(t.Text).Length >= 2 && Normalize(t.Text).Length <= 24 && Regex.IsMatch(t.Text, "[\\u4e00-\\u9fff]")).ToList();
            bool securityCenter = category == "江湖锦囊" && selectedName == "安全中心";
            string identity;
            if (securityCenter)
            {
                // This observed page uses two tabs instead of repeating its sidebar title.
                // Neither tab is clicked; the exact pair is only read-only content evidence.
                string[] names = headings.Select(t => Normalize(t.Text)).OrderBy(t => t, StringComparer.Ordinal).ToArray();
                if (names.Length != 2 || !names.Contains("安全") || !names.Contains("绑定社交平台")) return null;
                identity = String.Join("|", names);
            }
            else
            {
                if (headings.Count != 1) return null;
                identity = Normalize(headings[0].Text);
            }
            BjxLoginText heading = headings.OrderBy(t => t.X).First();
            int descriptions = frame.Page.Texts.Where(t => t.X >= Math.Max(480, heading.X - 30) &&
                t.Y >= heading.Y + heading.Height + 20 && t.Y < heading.Y + 500 &&
                t.Width >= 150 && t.Height >= 20 && Normalize(t.Text).Length >= 8 &&
                Regex.IsMatch(t.Text, "[\\u4e00-\\u9fff]")).Select(t => Normalize(t.Text)).Distinct().Count();
            return descriptions >= 2 ? identity : null;
        }

        private void ConfirmClaim(Func<BjxSignInFrame, bool> showsActivity, BjxLoginText clicked)
        {
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds);
            int stable = 0;
            while (ui.Now < until)
            {
                BjxSignInFrame frame = Capture();
                if (ui.Now >= until) break;
                if (Reward(frame)) { Dismiss(frame); return; }
                if (DismissTarget(frame) != null) { Dismiss(frame); stable = 0; continue; }
                if (showsActivity(frame))
                {
                    List<BjxLoginText> same = ClaimButtons(frame).Where(t => Math.Abs(t.X - clicked.X) < 100 && Math.Abs(t.Y - clicked.Y) < 80).ToList();
                    if (same.Count > 1) throw new InvalidOperationException("领取后出现多个相同区域按钮，无法确认结果");
                    stable = same.Count == 0 || !frame.GoldButtons.Contains(same[0]) ? stable + 1 : 0;
                    if (stable >= 2) return;
                }
                else stable = 0;
                DelayWithin(300, until);
            }
            throw new InvalidOperationException("领取点击后没有确认反馈，不重复提交");
        }

        private BjxSignInFrame WaitFor(Func<BjxSignInFrame, bool> predicate, string failure,
            DateTime? outerDeadline = null, int waitSeconds = PageWaitSeconds)
        {
            DateTime until = ui.Now.AddSeconds(waitSeconds);
            if (outerDeadline.HasValue && outerDeadline.Value < until) until = outerDeadline.Value;
            while (ui.Now < until)
            {
                BjxSignInFrame frame = Capture();
                // Capture can block in the adapter. Its late result must never authorize input.
                if (ui.Now >= until) break;
                if (DismissTarget(frame) != null) { Dismiss(frame, until); continue; }
                if (predicate(frame)) return frame;
                DelayWithin(300, until);
            }
            throw new InvalidOperationException(failure + "，已停止");
        }

        private BjxSignInFrame Capture()
        {
            Check();
            BjxSignInFrame frame = ui.Capture();
            Check();
            if (frame == null || frame.Page == null || frame.Page.Window == 0)
                throw new InvalidOperationException("签到截图缺少有效窗口信息");
            if (window == 0) window = frame.Page.Window;
            if (frame.Page.Window != window) throw new InvalidOperationException("签到期间窗口发生变化，已停止");
            if (frame.RedDots == null || frame.NewBadges == null || frame.GoldButtons == null || frame.DisabledButtons == null || frame.SelectedMenus == null)
                throw new InvalidOperationException("签到视觉结果不完整");
            if (frame.DailyReady && frame.DailyDone)
                throw new InvalidOperationException("每日签到状态冲突，已停止");
            if (frame.Page.Has("安全验证|登录验证|请输入验证码|拖动滑块|扫码验证"))
                throw new InvalidOperationException("签到遇到登录验证，已停止后续任务");
            if (frame.Page.Texts.Any(t => t.X >= 480 && Regex.IsMatch(t.Text, "(?:是否|确定|确认).*(?:购买|消费|补签|充值|支付)|(?:购买|消费|补签|充值|支付).*(?:确认|确定)")))
                throw new InvalidOperationException("签到遇到消费确认页面，已停止且未确认");
            return frame;
        }

        private void Dismiss(BjxSignInFrame frame, DateTime? outerDeadline = null)
        {
            BjxLoginText target = DismissTarget(frame);
            DateTime targetDeadline = ui.Now.AddSeconds(PageWaitSeconds);
            if (outerDeadline.HasValue && outerDeadline.Value < targetDeadline) targetDeadline = outerDeadline.Value;
            while (target == null && ui.Now < targetDeadline)
            {
                DelayWithin(300, targetDeadline);
                if (ui.Now >= targetDeadline) break;
                frame = Capture();
                if (ui.Now >= targetDeadline) throw new InvalidOperationException("奖励弹窗截图已超过关闭等待时限，已停止且未点击");
                target = DismissTarget(frame);
            }
            if (target == null) throw new InvalidOperationException("奖励弹窗缺少明确的空白关闭提示，已停止");
            bool promotion = frame.Page.PromotionContinue != null;
            string reward = promotion ? null : RewardIdentity(frame);
            BjxLoginText stableTarget = target;
            DateTime stableSince = ui.Now, lastClick = DateTime.MinValue;
            int stable = 1, closed = 0, attempts = 0;
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds);
            if (outerDeadline.HasValue && outerDeadline.Value < until) until = outerDeadline.Value;
            while (ui.Now < until)
            {
                target = promotion ? frame.Page.PromotionContinue : DismissTarget(frame);
                string currentReward = promotion ? null : RewardIdentity(frame);
                bool samePrompt = SameTarget(stableTarget, target);
                bool sameReward = reward != null && currentReward == reward;
                if (target == null && currentReward == null && !(promotion && frame.Page.PromotionVisible))
                {
                    if (++closed >= 2) return;
                    stable = 0;
                }
                else
                {
                    closed = 0;
                    // A newly opened reward can move as it animates into place.
                    // Start its stability check again before the first dismissal.
                    if (!samePrompt && attempts == 0 && sameReward && target != null && target.Text == stableTarget.Text)
                        stableTarget = target;
                    if (!samePrompt || (reward != null && !sameReward)) { stable = 0; stableSince = ui.Now; }
                    else stable++;
                    bool canRetry = attempts == 0 || (attempts < 3 && sameReward && ui.Now >= lastClick.AddSeconds(1));
                    if (samePrompt && stable >= 2 && ui.Now >= stableSince.AddSeconds(1) && canRetry)
                    {
                        Click(frame, target);
                        attempts++; lastClick = ui.Now;
                        ui.Log("BJX 已点击明确空白关闭提示，第 " + attempts + " 次" + (reward != null ? "（奖励弹窗）" : ""));
                        stable = 0; stableSince = ui.Now;
                    }
                }
                DelayWithin(300, until);
                if (ui.Now >= until) break;
                frame = Capture();
                if (ui.Now >= until) break;
            }
            throw new InvalidOperationException("弹窗关闭后仍未消失，已达到安全关闭等待或重试上限");
        }

        private void Check()
        {
            if (ui.Cancelled) throw new OperationCanceledException("签到已取消");
            if (ui.Now >= deadline) throw new InvalidOperationException("签到整体等待超时，已停止");
        }
        private void Delay(int milliseconds) { Check(); ui.Delay(milliseconds); Check(); }
        private void DelayWithin(int milliseconds, DateTime until)
        {
            double remaining = (until - ui.Now).TotalMilliseconds;
            if (remaining > 0) Delay(Math.Min(milliseconds, (int)Math.Ceiling(remaining)));
        }
        private void Scroll(bool down) { Check(); ui.ScrollMenu(down); Delay(400); }
        private void Click(BjxSignInFrame frame, BjxLoginText target)
        {
            Check();
            if (target == null || target.Width <= 0 || target.Height <= 0 || target.X < 0 || target.Y < 0 || target.X + target.Width > 1920 || target.Y + target.Height > 1080)
                throw new InvalidOperationException("签到目标区域不合法");
            if (target.Window != 0 && target.Window != frame.Page.Window)
                throw new InvalidOperationException("签到目标不属于当前窗口");
            if (target.Window == 0) target = new BjxLoginText { Text = target.Text, X = target.X, Y = target.Y, Width = target.Width, Height = target.Height, Window = frame.Page.Window };
            ui.Click(target);
        }
        private void MarkUnresolved(string key, string reason)
        {
            if (unresolved.Add(key)) ui.Log("BJX 签到未识别／未确认：" + reason);
        }

        private static bool Hall(BjxSignInFrame frame)
        {
            return frame.Page.Texts.Any(t => t.Text == "花萼楼" && t.X < 480 && t.Y < 120) &&
                Categories.Count(c => Category(frame, c) != null) >= 2;
        }
        private static BjxLoginText Category(BjxSignInFrame frame, string name)
        {
            return Unique(frame.Page.Texts.Where(t => t.Text == name && t.X < 180 && t.Y >= 120 && t.Y < 1000));
        }
        private static string Normalize(string name)
        {
            string first = (name ?? "").Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
            return Regex.Replace(first.Trim(), "^[^\\p{L}\\p{N}]+", "").TrimEnd('!', '！');
        }
        private static string PublicLabel(string name)
        {
            string label = Regex.Replace(Normalize(name), "[\\p{C}]", "");
            return label.Length <= 40 ? label : label.Substring(0, 40);
        }
        private static List<BjxLoginText> Menu(BjxSignInFrame frame)
        {
            return frame.Page.Texts.Where(t => t.X >= 170 && t.X < 480 && t.X + t.Width <= 480 && t.Y >= 120 && t.Y < 1030 && t.Width > 0 && t.Width <= 300 &&
                Normalize(t.Text).Length >= 2 && Regex.IsMatch(t.Text, "[\\u4e00-\\u9fff]")).OrderBy(t => t.Y).ToList();
        }
        private static string MenuSignature(BjxSignInFrame frame)
        {
            return String.Join("|", Menu(frame).Select(t => Normalize(t.Text) + ":" + Math.Round((t.Y + t.Height / 2.0) / 32.0)).ToArray());
        }
        private List<BjxLoginText> MarkedMenus(BjxSignInFrame frame, string scope, bool finalBoundary)
        {
            var result = new List<BjxLoginText>();
            List<BjxLoginText> menu = Menu(frame);
            foreach (BjxLoginText dot in frame.RedDots.Concat(frame.NewBadges).Where(d => d.X >= 180 && d.X < 480 && d.Y >= 120 && d.Y < 1030))
            {
                double y = dot.Y + dot.Height / 2.0;
                List<BjxLoginText> matches = menu.Where(t => MarkerMatches(t, dot)).ToList();
                if (matches.Count != 1)
                {
                    // A clipped edge label can become readable after scrolling. Resolve it at the bottom.
                    if (finalBoundary || (y >= 155 && y < 930))
                        MarkUnresolved(MarkerKey(scope, dot), "菜单红点或新徽标未能唯一对应活动文字；标记[" +
                            dot.X + "," + dot.Y + "," + dot.Width + "," + dot.Height + "]；候选=" +
                            String.Join("、", matches.Select(t => PublicLabel(t.Text)).ToArray()) + "；可见菜单=" +
                            String.Join("、", menu.Take(10).Select(t => PublicLabel(t.Text)).ToArray()));
                    continue;
                }
                BjxLoginText item = matches[0];
                if (menu.Count(t => Normalize(t.Text) == Normalize(item.Text)) != 1)
                    throw new InvalidOperationException("签到菜单有重复名称，无法唯一选择");
                if (!result.Contains(item)) result.Add(item);
            }
            return result.OrderBy(t => t.Y).ToList();
        }
        private List<BjxLoginText> ResolveMarkedMenus(ref BjxSignInFrame frame, string scope, bool finalBoundary)
        {
            DateTime until = ui.Now.AddSeconds(PageWaitSeconds);
            bool waitingLogged = false;
            BjxSignInFrame previousReady = null;
            while (true)
            {
                // Preserve semantic notifications from every observation, including ones that are
                // already mapped while a different label is occluded. Never retain click coordinates.
                RememberNotices(frame, scope, null);
                List<BjxLoginText> menu = Menu(frame);
                Func<BjxLoginText, bool> pending = delegate(BjxLoginText marker) {
                    double y = marker.Y + marker.Height / 2.0;
                    return marker.X >= 180 && marker.X < 480 && marker.Y >= 120 && marker.Y < 1030 &&
                        (finalBoundary || (y >= 155 && y < 930)) && !unresolved.Contains(MarkerKey(scope, marker)) &&
                        menu.Count(t => MarkerMatches(t, marker)) != 1;
                };
                List<BjxLoginText> heldRed = frame.RedDots.Where(pending).ToList();
                List<BjxLoginText> heldNew = frame.NewBadges.Where(pending).ToList();
                bool recovered = heldRed.Count + heldNew.Count == 0;
                if ((!waitingLogged && recovered) || (recovered && previousReady != null && MenuFramesStable(previousReady, frame)))
                    return MarkedMenus(frame, scope, finalBoundary);
                if (ui.Now >= until)
                {
                    if (!recovered) return MarkedMenus(frame, scope, finalBoundary);
                    throw new InvalidOperationException("菜单文字恢复后仍未确认稳定坐标，已停止且未点击");
                }
                if (!waitingLogged)
                {
                    ui.Log("BJX 签到等待被遮挡的菜单文字恢复：" + PublicLabel(scope) + "，待确认标记 " + (heldRed.Count + heldNew.Count));
                    waitingLogged = true;
                }
                previousReady = recovered ? frame : null;
                DelayWithin(300, until);
                if (ui.Now >= until)
                {
                    if (!recovered) return MarkedMenus(frame, scope, finalBoundary);
                    throw new InvalidOperationException("菜单文字恢复后仍未确认稳定坐标，已停止且未点击");
                }
                frame = WaitFor(Hall, "等待菜单文字恢复时花萼楼页面无法确认", until);
                // No menu input or scroll occurs during this wait. Keep an observed notification until
                // its label is recovered, even if the icon itself blinks under the transient toast.
                PreserveMarkers(frame.RedDots, heldRed);
                PreserveMarkers(frame.NewBadges, heldNew);
            }
        }
        private static void PreserveMarkers(List<BjxLoginText> current, List<BjxLoginText> held)
        {
            foreach (BjxLoginText marker in held)
                if (!current.Any(m => Math.Abs(m.X - marker.X) <= 4 && Math.Abs(m.Y - marker.Y) <= 4 &&
                    Math.Abs(m.Width - marker.Width) <= 6 && Math.Abs(m.Height - marker.Height) <= 6)) current.Add(marker);
        }
        private static string MarkerKey(string scope, BjxLoginText marker)
        {
            return scope + "/unmapped:" + Math.Round((marker.Y + marker.Height / 2.0) / 32.0);
        }
        private static string ActivityTitle(BjxSignInFrame frame, string name, bool badgeMerged)
        {
            // The captured Tongbao heading starts at x478 but its center and right edge are in the
            // content area. A whole label inside the sidebar can never confirm the opened activity.
            List<string> titles = frame.Page.Texts.Where(t => t.Width > 0 && t.X + t.Width / 2.0 >= 480 && t.X + t.Width > 480 &&
                t.Y >= 90 && t.Y < 450).Select(t => Normalize(t.Text)).Where(t =>
                t == name || (badgeMerged && t.Length >= 2 && name.Length == t.Length + 1 && name.StartsWith(t, StringComparison.Ordinal))).Distinct().ToList();
            if (titles.Count > 1) throw new InvalidOperationException("活动标题对应多个目标，已停止");
            return titles.Count == 1 ? titles[0] : null;
        }
        private bool WasVisited(BjxSignInFrame frame, string category, BjxLoginText item)
        {
            string name = NoticeLabel(frame, category, item);
            return visited.Contains(category + "/" + name) ||
                (BadgeMergedIntoText(frame, item) && name.Length > 2 && visited.Contains(category + "/" + name.Substring(0, name.Length - 1)));
        }
        private static string NoticeLabel(BjxSignInFrame frame, string category, BjxLoginText item)
        {
            string name = Normalize(item.Text);
            // On this option OCR can merge the left ornament and the right yellow badge with its label.
            if (category == "运营活动" && name == "十感恩回馈新" &&
                item.X >= 170 && item.X <= 205 && item.X + item.Width >= 365 && item.X + item.Width <= 420 &&
                BadgeMergedIntoText(frame, item)) return "感恩回馈新";
            return name;
        }
        private static bool MarkerMatches(BjxLoginText item, BjxLoginText marker)
        {
            double x = marker.X + marker.Width / 2.0, y = marker.Y + marker.Height / 2.0;
            // Captured 31px badges have half-pixel centers 25.5px (Jianghu) and 27.5px (monthly)
            // inside their merged OCR labels. Keep the smallest whole-pixel tolerance covering both.
            return x >= item.X + item.Width - 28 && x <= item.X + item.Width + 80 &&
                Math.Abs(y - item.Y - item.Height / 2.0) <= Math.Max(32, item.Height / 2.0 + 18);
        }
        private static bool BadgeMergedIntoText(BjxSignInFrame frame, BjxLoginText item)
        {
            return frame.NewBadges.Any(b => MarkerMatches(item, b) && item.X + item.Width >= b.X + b.Width * 0.6);
        }
        private static bool DailyMenuVisible(BjxSignInFrame frame) { return Menu(frame).Count(t => Normalize(t.Text) == "每日签到") == 1; }
        private static bool DailyRed(BjxSignInFrame frame)
        {
            BjxLoginText item = Unique(Menu(frame).Where(t => Normalize(t.Text) == "每日签到"));
            return item != null && frame.RedDots.Any(d => d.X >= 180 && MarkerMatches(item, d));
        }
        private static bool DailyPage(BjxSignInFrame frame)
        {
            return Hall(frame) && (frame.DailyReady || frame.DailyDone ||
                (frame.Page.Texts.Any(t => t.X >= 700 && t.X < 1250 && t.Y >= 650 && t.Y < 900 && t.Text.StartsWith("气运值", StringComparison.Ordinal)) &&
                 frame.Page.Texts.Any(t => t.X >= 1400 && t.Y >= 500 && t.Y < 750 && Regex.IsMatch(t.Text, "^已累签\\d+次$"))));
        }
        private static bool KnownLevelGate(BjxSignInFrame frame)
        {
            return frame.Page.Texts.Any(t => t.X >= 480 && t.Y >= 120 && Regex.IsMatch(t.Text,
                "等级不足|未达到.*(?:等级|级)|(?:达到|达|满|需|需要).*\\d+级|\\d+级(?:及以上|以上|的侠士|侠士)"));
        }
        private static bool UnknownClaimControl(BjxSignInFrame frame)
        {
            return frame.Page.Texts.Any(t => t.X >= 480 && t.Y >= 120 &&
                ((t.Y >= 850 && Regex.IsMatch(t.Text, "领取|签到|抽签")) || Regex.IsMatch(t.Text, "^(立即领取|领取奖励|一?键领取)$")) &&
                !Regex.IsMatch(t.Text, ClaimPattern));
        }
        private static string SelectedMenuName(BjxSignInFrame frame, string name, bool badgeMerged, BjxLoginText clickedMenu, string category)
        {
            List<BjxLoginText> selected = Menu(frame).Where(t => frame.SelectedMenus.Contains(t)).ToList();
            if (selected.Count != 1) return null;
            BjxLoginText current = selected[0];
            if (clickedMenu == null || clickedMenu.Width <= 0 || clickedMenu.Height <= 0 ||
                Math.Abs(current.Y + current.Height / 2.0 - clickedMenu.Y - clickedMenu.Height / 2.0) > 20) return null;
            int overlap = Math.Min(current.X + current.Width, clickedMenu.X + clickedMenu.Width) - Math.Max(current.X, clickedMenu.X);
            if (overlap < Math.Min(current.Width, clickedMenu.Width) * 0.60) return null;
            string label = Normalize(selected[0].Text);
            bool sampledMissingSuffix = category == "江湖锦囊" && name == "安全中" && label == "安全中心";
            return label == name || sampledMissingSuffix ||
                (badgeMerged && label.Length >= 2 && name.Length == label.Length + 1 && name.StartsWith(label, StringComparison.Ordinal)) ? label : null;
        }
        private static List<BjxLoginText> ClaimButtons(BjxSignInFrame frame)
        {
            return frame.Page.Texts.Where(t => t.X >= 480 && t.Y >= 120 && Regex.IsMatch(t.Text, ClaimPattern)).ToList();
        }
        private static string ButtonKey(BjxLoginText text) { return text.Text + ":" + Math.Round(text.X / 80.0) + ":" + Math.Round(text.Y / 80.0); }
        private static BjxLoginText DismissTarget(BjxSignInFrame frame)
        {
            var promotion = frame.Page.PromotionContinue;
            if (promotion != null) return promotion;
            var prompt = Unique(frame.Page.Texts.Where(t => t.X >= 480 && t.Y >= 120 && Regex.IsMatch(t.Text, DismissPattern)));
            if (prompt != null && frame.Page.IsPromotionFooter(prompt) && RewardIdentity(frame) == null) return null;
            return prompt;
        }
        private static bool Reward(BjxSignInFrame frame)
        {
            return RewardIdentity(frame) != null && frame.Page.PromotionContinue == null;
        }
        private static string RewardIdentity(BjxSignInFrame frame)
        {
            string[] titles = frame.Page.Texts.Where(t => t.X >= 480 && t.Y >= 120 && Regex.IsMatch(t.Text, RewardPattern))
                .Select(t => t.Text).Distinct().ToArray();
            return titles.Length == 1 ? titles[0] : null;
        }
        private static bool SameTarget(BjxLoginText first, BjxLoginText current)
        {
            return first != null && current != null && first.Text == current.Text &&
                Math.Abs(first.X - current.X) <= 20 && Math.Abs(first.Y - current.Y) <= 20 &&
                Math.Abs(first.Width - current.Width) <= 30 && Math.Abs(first.Height - current.Height) <= 20;
        }
        private static bool ExplicitDone(BjxSignInFrame frame)
        {
            foreach (BjxLoginText text in frame.Page.Texts.Where(t => t.X >= 480 && t.Y >= 120))
            {
                if (Regex.IsMatch(text.Text, "^(今日)?(已领取|已签到|签到完成)[！!。]?$")) return true;
                Match count = Regex.Match(text.Text, "^已签到次数[：:]\\s*(\\d+)\\s*/\\s*(\\d+)$");
                int claimed, total;
                if (count.Success && Int32.TryParse(count.Groups[1].Value, out claimed) && Int32.TryParse(count.Groups[2].Value, out total) && total > 0 && claimed == total) return true;
            }
            return false;
        }
        private static BjxLoginText Unique(IEnumerable<BjxLoginText> matches)
        {
            List<BjxLoginText> values = matches.ToList();
            if (values.Count > 1) throw new InvalidOperationException("签到页面有多个相同目标，已停止");
            return values.Count == 1 ? values[0] : null;
        }
    }
}

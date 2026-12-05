# Synthetic state-machine tests only: no screenshots, native UI, CSV, processes or keyboard.
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $projectRoot ('debug/signin-flow-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$sourcePath = Join-Path $sandbox 'SignInFlowCases.cs'
$source = @'
using System;
using System.Collections.Generic;
using System.Linq;

public static class SignInFlowCases
{
    private sealed class Activity
    {
        internal string Name;
        internal string Button = "签到领取", MenuLabel, MenuLabelAfterOpen, ContentTitle, InformationSecondHeading, LevelRule, ButtonAfterClaim, AdditionalUnknown, RewardTitle = "获得奖励";
        internal bool Gold, Red, Done, NoFeedback, Disappear, Popup, NoDismiss, PurchasePrompt, PersistentPopup, StillGoldAfterPopup;
        internal bool KeepRed, OpenFails, HideTitle, DuplicateButton, OrdinaryPopup, New, BadgeMerged, Subtitle, RedOnOpen, ClearMarkersOnOpen;
        internal bool HideRewardAfterClose, PurchaseAfterClose, ToastOccluded, HideMarkerAfterFirstOccludedFrame;
        internal bool DisabledBatch;
        internal bool SelectedEvidence, ExtraSelectedEvidence, InformationBody, SecurityInformationBody, ChangingInformationTitle, TongbaoBody, ShopOfferBody;
        internal int SelectedOnlyFrames, SelectedFrames, ControlOnlyFrames, ControlFrames, ButtonY = 988;
        internal int InformationCaptures;
        internal int Clicks, BlinkAfterClick, CloseAttempts, IgnoreCloseClicks;
        internal int MenuX = 220, MenuWidth = 176, MenuHeight = 36, NewX = 400, NewWidth = 24;
        internal int MenuY = -1, MenuXAfterOpen = -1, MenuWidthAfterOpen = -1, MenuYAfterOpen = -1;
        internal int ContentX = 1370, ContentY = 130, ContentWidth = 250, ContentHeight = 45;
        internal int HiddenMenuCaptures, OccludedFrames;
        internal Activity(string name, bool gold, bool red) { Name = name; Gold = gold; Red = red; }
    }
    private sealed class FakeUi : IBjxSignInUi
    {
        internal readonly List<string> Actions = new List<string>();
        internal readonly List<string> Messages = new List<string>();
        internal readonly List<Activity>[] Categories = new[] {
            new List<Activity> { new Activity("每日签到", false, false) },
            new List<Activity> { new Activity("新内容介绍", false, false) },
            new List<Activity> { new Activity("锦囊说明", false, false) }
        };
        private static readonly string[] Names = { "运营活动", "新内容", "江湖锦囊" };
        private readonly int[] offsets = new int[3];
        private int category, elapsed, captures, scrollVersion;
        private bool hall, popup, dailyPopupShown, dailyPopupClosed;
        private Activity selected, popupOwner;
        private int dailyClickedAt = -1;
        internal bool Advert, DailyDone = true, DailyTarget = true, DailyFeedback = true, DailyConflict;
        internal string AdvertFooter = "点击空白区域以继续";
        internal bool CategorySwitchFails, EndlessScroll, WindowChanges, CancelOnCapture, DuplicateEntry, CategoryDots = true, UnmappedDot, ForeignDailyTarget;
        internal bool CannotClose, UnknownPage, LoginVerification, StopBeforeRun, DailyWithoutDoneFlag, DailyWithoutAnchors, KeepDailyRed, DailyNoReady;
        internal bool UnmappedNew, ClippedNew, DailyDoneWithRed;
        internal bool DailySuccessBeforePopup, CancelAfterFirstDismiss;
        internal readonly List<int> DismissTimes = new List<int>();
        internal int DailyPopupDelayMs = -1;
        internal int MenuHideAfterDaily;
        internal readonly List<BjxSignInFrame> ScrollReplay = new List<BjxSignInFrame>();
        internal readonly List<int> MenuClickY = new List<int>();
        internal bool ReplayCycle, CancelDuringScrollCapture;
        private int replayIndex = -1;
        private bool replayStarted;
        internal int CancelAt = Int32.MaxValue, DelayFactor = 1, DailyClicks, DailyDoneFrames, DailyBlinkAfterClick;
        internal string MissingCategory;
        internal FakeUi() { selected = Categories[0][0]; }
        public DateTime Now { get { return new DateTime(2026, 11, 12, 15, 0, 0).AddMilliseconds(elapsed); } }
        public bool Cancelled { get { return StopBeforeRun || elapsed >= CancelAt || (CancelOnCapture && captures > 0); } }
        private BjxLoginText Add(BjxSignInFrame frame, string value, int x, int y, int width, int height)
        {
            var text = new BjxLoginText { Text = value, X = x, Y = y, Width = width, Height = height, Window = frame.Page.Window };
            frame.Page.Texts.Add(text); return text;
        }
        public BjxSignInFrame Capture()
        {
            captures++;
            var frame = new BjxSignInFrame { Page = new BjxLoginFrame { Window = WindowChanges && captures > 1 ? 8 : 7 } };
            if (UnknownPage) return frame;
            if (LoginVerification) { Add(frame, "安全验证", 800, 300, 120, 40); return frame; }
            if (Advert)
            {
                Add(frame, "热", 206, 73, 98, 77);
                Add(frame, "点推送", 262, 83, 238, 93);
                Add(frame, "查看详情", 468, 782, 180, 47);
                Add(frame, AdvertFooter, 828, 976, 266, 38);
                return frame;
            }
            if (!hall)
            {
                for (int i = 0; i < 4; i++) Add(frame, new[] { "花萼楼", "行记", "背包", "菜单" }[i], 1300 + 140 * i, 25, 100, 35);
                if (DuplicateEntry) Add(frame, "花萼楼", 1430, 25, 100, 35);
                return frame;
            }
            Add(frame, "花萼楼", 38, 10, 150, 58);
            for (int i = 0; i < Names.Length; i++)
            {
                if (Names[i] != MissingCategory) Add(frame, Names[i], 36, 230 + 155 * i, 130, 36);
                if (CategoryDots) frame.RedDots.Add(new BjxLoginText { Text = "红点", X = 125, Y = 150 + 155 * i, Width = 17, Height = 17, Window = 7 });
            }
            bool dailyBlink = DailyClicks > 0 && DailyBlinkAfterClick-- > 0;
            List<Activity> list = Categories[category];
            for (int i = offsets[category]; i < Math.Min(list.Count, offsets[category] + 3); i++)
            {
                Activity activity = list[i];
                int y = 180 + (i - offsets[category]) * 130;
                if (activity.MenuY >= 0) y = activity.MenuY;
                string name = activity.MenuLabel ?? activity.Name;
                if (EndlessScroll) name += scrollVersion;
                bool hiddenMenu = activity.HiddenMenuCaptures-- > 0;
                if (hiddenMenu)
                {
                    activity.OccludedFrames++;
                    if (activity.HideMarkerAfterFirstOccludedFrame && activity.OccludedFrames > 1) activity.New = false;
                }
                else
                {
                    BjxLoginText menuText = Add(frame, name, activity.MenuX, y, activity.BadgeMerged ? 205 : activity.MenuWidth, activity.MenuHeight);
                    if (Object.ReferenceEquals(activity, selected) && activity.SelectedEvidence &&
                        (activity.SelectedOnlyFrames == 0 || activity.SelectedFrames++ < activity.SelectedOnlyFrames)) frame.SelectedMenus.Add(menuText);
                    if (selected.ExtraSelectedEvidence && i == offsets[category] && !Object.ReferenceEquals(activity, selected)) frame.SelectedMenus.Add(menuText);
                }
                if (activity.Subtitle && !hiddenMenu) Add(frame, "限时签到活动", 226, y + 56, 176, 34);
                bool dailyRed = activity.Name == "每日签到" && ((!DailyDone && !dailyBlink) || KeepDailyRed || DailyDoneWithRed);
                if (activity.Red || dailyRed) frame.RedDots.Add(new BjxLoginText { Text = "红点", X = 400, Y = y - 3, Width = 17, Height = 17, Window = 7 });
                if (activity.New) frame.NewBadges.Add(new BjxLoginText { Text = "新", X = activity.NewX, Y = y - 3, Width = activity.NewWidth, Height = 24, Window = 7 });
            }
            if (category == 0 && replayIndex >= 0)
            {
                BjxSignInFrame replay = ScrollReplay[ReplayCycle ? replayIndex % ScrollReplay.Count : Math.Min(replayIndex, ScrollReplay.Count - 1)];
                frame.Page.Texts.RemoveAll(t => t.X >= 170 && t.X < 480 && t.Y >= 120);
                frame.RedDots.RemoveAll(t => t.X >= 180); frame.NewBadges.Clear();
                foreach (BjxLoginText t in replay.Page.Texts) Add(frame, t.Text, t.X, t.Y, t.Width, t.Height);
                frame.RedDots.AddRange(replay.RedDots); frame.NewBadges.AddRange(replay.NewBadges);
                replayIndex++;
                if (CancelDuringScrollCapture) StopBeforeRun = true;
            }
            if (UnmappedDot) frame.RedDots.Add(new BjxLoginText { Text = "红点", X = 440, Y = 955, Width = 17, Height = 17, Window = 7 });
            if (UnmappedNew || (ClippedNew && offsets[category] == 0 && category == 0))
                frame.NewBadges.Add(new BjxLoginText { Text = "新", X = 440, Y = 975, Width = 24, Height = 24, Window = 7 });
            if (dailyClickedAt >= 0 && DailyPopupDelayMs >= 0 && !dailyPopupShown && elapsed - dailyClickedAt >= DailyPopupDelayMs)
            {
                popup = true; dailyPopupShown = true; popupOwner = Categories[0][0];
            }
            if (popup)
            {
                Activity owner = popupOwner ?? selected;
                if (!owner.HideRewardAfterClose || owner.CloseAttempts == 0)
                    Add(frame, owner.OrdinaryPopup ? "活动提示" : owner.RewardTitle, 864, 313, 188, 50);
                if (owner.PurchasePrompt || (owner.PurchaseAfterClose && owner.CloseAttempts > 0)) Add(frame, "是否确认购买", 850, 500, 180, 40);
                if (!owner.NoDismiss) Add(frame, "点击空白区域关闭", 838, 776, 246, 43);
                return frame;
            }
            if (selected.Name == "每日签到")
            {
                frame.DailyDone = !DailyWithoutDoneFlag && (DailyDone || dailyBlink);
                frame.DailyReady = (!DailyDone && !dailyBlink && !DailyNoReady) || DailyConflict;
                if (DailyTarget) frame.DailyTarget = new BjxLoginText { Text = "签筒", X = 900, Y = 450, Width = 160, Height = 210, Window = ForeignDailyTarget ? 8 : 7 };
                if (!DailyWithoutAnchors)
                {
                    Add(frame, "气运值？", 902, 740, 128, 36);
                    Add(frame, "已累签311次", 1562, 597, 164, 34);
                }
                if (!DailyWithoutDoneFlag) Add(frame, DailyDone ? "上吉签" : "可抽签", 920, 488, 54, 99);
                if (DailyDone || dailyBlink) DailyDoneFrames++;
            }
            else
            {
                string contentTitle = selected.ContentTitle ?? selected.Name;
                if (selected.ChangingInformationTitle) contentTitle += (++selected.InformationCaptures % 2 == 0 ? "甲" : "乙");
                if (!selected.HideTitle) Add(frame, contentTitle, selected.ContentX, selected.ContentY, selected.ContentWidth, selected.ContentHeight);
                if (selected.InformationSecondHeading != null) Add(frame, selected.InformationSecondHeading, 1602, 123, 214, 47);
                if (selected.InformationBody)
                {
                    Add(frame, "宝应元年，史朝义大造攻城器械，意欲", 1366, 216, 494, 36);
                    Add(frame, "沿陕州一路进逼长安。为解苍生危难，", 1366, 250, 474, 36);
                    Add(frame, "推荐等级：1-8", 1364, 418, 192, 34);
                }
                if (selected.TongbaoBody)
                {
                    // Public body OCR from the same captured 0017 Tongbao fixture as its title.
                    Add(frame, "遗失的尊敬", 706, 559, 132, 34);
                    Add(frame, "我的奖励", 1688, 377, 122, 33);
                    Add(frame, "通宝全部发放后，可用10连抽", 860, 1028, 376, 34);
                }
                if (selected.ShopOfferBody)
                {
                    // Public OCR boxes from the 2026-12-03 shop promotion capture.
                    Add(frame, "活动期间，商城发型（包含沈剑心白发", 1378, 258, 492, 27);
                    Add(frame, "【酷白发】、不包含特惠发型）限时9", 1384, 289, 466, 34);
                    Add(frame, "前往商城", 1390, 647, 126, 35);
                    Add(frame, "发型九折", 512, 1000, 124, 36);
                }
                if (selected.SecurityInformationBody)
                {
                    Add(frame, "操作完成后，重新登录游戏，奖励将自动发放", 1226, 190, 574, 28);
                    Add(frame, "基础安全奖励高级安全奖励", 1340, 337, 410, 34);
                    Add(frame, "验证绑定邮箱后可获得", 1350, 436, 304, 34);
                    Add(frame, "轻功气力值上限+100", 1352, 484, 266, 28);
                    Add(frame, "验证绑定手机后可获得", 1352, 571, 300, 28);
                    Add(frame, "设置安全锁后可获得", 1348, 694, 276, 44);
                }
                if (selected.Done) Add(frame, "已签到次数：14/14", 1618, 321, 264, 34);
                if (selected.LevelRule != null) Add(frame, selected.LevelRule, 900, 680, 380, 36);
                if (selected.AdditionalUnknown != null) Add(frame, selected.AdditionalUnknown, 1450, 900, 180, 40);
                bool blink = selected.Clicks > 0 && selected.BlinkAfterClick-- > 0;
                bool hideControl = selected.ControlOnlyFrames > 0 && selected.ControlFrames++ >= selected.ControlOnlyFrames;
                if (selected.Button != null && !(selected.Clicks > 0 && selected.Disappear) && !blink && !hideControl)
                {
                    BjxLoginText button = Add(frame, selected.Button, 1552, selected.ButtonY, 142, 42);
                    if (selected.Gold) frame.GoldButtons.Add(button);
                    if (selected.DisabledBatch)
                    {
                        button.X = 1700; button.Width = 114;
                        frame.DisabledButtons.Add(button);
                    }
                    if (selected.DuplicateButton)
                    {
                        BjxLoginText duplicate = Add(frame, selected.Button, 1560, 995, 140, 40);
                        if (selected.Gold) frame.GoldButtons.Add(duplicate);
                    }
                }
            }
            return frame;
        }
        public void Click(BjxLoginText target)
        {
            if (Cancelled) throw new InvalidOperationException("Input after cancellation");
            Actions.Add("click:" + target.Text);
            if (Advert && target.Text == AdvertFooter) { Advert = false; return; }
            if (target.Text == "花萼楼") { hall = true; return; }
            if (target.Text == "点击空白区域关闭")
            {
                Activity owner = popupOwner ?? selected;
                owner.CloseAttempts++; DismissTimes.Add(elapsed);
                if (!owner.PersistentPopup && owner.CloseAttempts > owner.IgnoreCloseClicks)
                {
                    popup = false;
                    if (Object.ReferenceEquals(owner, Categories[0][0])) dailyPopupClosed = true;
                }
                if (CancelAfterFirstDismiss) CancelAt = elapsed + 500;
                return;
            }
            int tab = Array.IndexOf(Names, target.Text);
            if (tab >= 0)
            {
                if (!CategorySwitchFails) { category = tab; selected = Categories[category][Math.Min(offsets[category], Categories[category].Count - 1)]; }
                return;
            }
            Activity menu = Categories[category].FirstOrDefault(a => (a.MenuLabel ?? a.Name) == target.Text);
            if (menu != null)
            {
                MenuClickY.Add(target.Y);
                if (category == 0 && replayIndex > 0)
                {
                    BjxSignInFrame latest = ScrollReplay[ReplayCycle ? (replayIndex - 1) % ScrollReplay.Count : Math.Min(replayIndex - 1, ScrollReplay.Count - 1)];
                    Require(latest.Page.Texts.Any(t => t.Text == target.Text && t.X == target.X && t.Y == target.Y), "Clicked a stale scrolling-menu coordinate");
                    replayIndex = -1;
                }
                if (!menu.OpenFails)
                {
                    selected = menu;
                    if (menu.MenuLabelAfterOpen != null) menu.MenuLabel = menu.MenuLabelAfterOpen;
                    if (menu.MenuXAfterOpen >= 0) menu.MenuX = menu.MenuXAfterOpen;
                    if (menu.MenuWidthAfterOpen >= 0) menu.MenuWidth = menu.MenuWidthAfterOpen;
                    if (menu.MenuYAfterOpen >= 0) menu.MenuY = menu.MenuYAfterOpen;
                    if (menu.RedOnOpen) menu.Red = true;
                    if (menu.ClearMarkersOnOpen) { menu.New = false; menu.Red = false; }
                }
                return;
            }
            if (target.Text == "签筒") { DailyClicks++; dailyClickedAt = elapsed; if (DailyFeedback) DailyDone = true; return; }
            if (target.Text == selected.Button)
            {
                selected.Clicks++;
                ApplyClaimFeedback();
                return;
            }
            throw new InvalidOperationException("Unexpected synthetic click");
        }
        private void ApplyClaimFeedback()
        {
            if (selected.NoFeedback) return;
            if (!selected.StillGoldAfterPopup) selected.Gold = false;
            if (!selected.KeepRed) selected.Red = false;
            if (selected.Popup) { popup = true; popupOwner = selected; }
            if (selected.ButtonAfterClaim != null) selected.Button = selected.ButtonAfterClaim;
        }
        public void Escape() { Actions.Add("escape"); if (!CannotClose) hall = false; }
        public void ScrollMenu(bool down)
        {
            Actions.Add(down ? "scroll:down" : "scroll:up");
            if (down && category == 0 && ScrollReplay.Count > 0 && !replayStarted) { replayStarted = true; replayIndex = 0; }
            if (EndlessScroll) { scrollVersion++; return; }
            offsets[category] = Math.Max(0, Math.Min(Math.Max(0, Categories[category].Count - 3), offsets[category] + (down ? 1 : -1)));
        }
        public void Delay(int milliseconds) { elapsed += milliseconds * DelayFactor; }
        public void Log(string message)
        {
            Messages.Add(message);
            if (message.Contains("确认每日签到") && DailyPopupDelayMs >= 0 && !dailyPopupClosed) DailySuccessBeforePopup = true;
            if (message.Contains("连续两帧确认每日") && MenuHideAfterDaily > 0)
                foreach (Activity item in Categories.SelectMany(c => c).Where(a => a.ToastOccluded)) item.HiddenMenuCaptures = MenuHideAfterDaily;
        }
    }

    // A wrapper exercises the complete Run entry while injecting only captured-frame timing/content.
    private sealed class ProbeUi : IBjxSignInUi
    {
        internal readonly FakeUi Inner;
        internal Func<BjxSignInFrame, BjxSignInFrame> Filter;
        internal Func<int> CaptureCost;
        internal Action<BjxLoginText> BeforeClick;
        internal BjxSignInFrame Latest;
        internal ProbeUi(FakeUi inner) { Inner = inner; }
        public DateTime Now { get { return Inner.Now; } }
        public bool Cancelled { get { return Inner.Cancelled; } }
        public BjxSignInFrame Capture()
        {
            BjxSignInFrame frame = Inner.Capture();
            if (CaptureCost != null) Inner.Delay(CaptureCost());
            Latest = Filter == null ? frame : Filter(frame);
            return Latest;
        }
        public void Click(BjxLoginText target) { if (BeforeClick != null) BeforeClick(target); Inner.Click(target); }
        public void Escape() { Inner.Escape(); }
        public void ScrollMenu(bool down) { Inner.ScrollMenu(down); }
        public void Delay(int milliseconds) { Inner.Delay(milliseconds); }
        public void Log(string message) { Inner.Log(message); }
    }

    private static int checks;
    private static readonly List<string> failures = new List<string>();
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Case(string label, Action action)
    {
        checks++;
        try { action(); }
        catch (Exception error) { failures.Add(label + ": " + error.Message); }
    }
    private static void Run(FakeUi ui) { BjxSignInFlow.Run(ui, 180); }
    private static string Reject(FakeUi ui, string contains)
    {
        try { Run(ui); }
        catch (Exception error)
        {
            Require(error.Message.Contains(contains), "Unexpected rejection: " + error.Message);
            Require(!ui.Messages.Any(m => m.Contains("签到已完成页面核实")), "Failure was logged as success");
            return error.Message;
        }
        throw new InvalidOperationException("Expected failure");
    }
    private static string Reject(ProbeUi ui, string contains)
    {
        try { BjxSignInFlow.Run(ui, 180); }
        catch (Exception error)
        {
            Require(error.Message.Contains(contains), "Unexpected rejection: " + error.Message);
            Require(!ui.Inner.Messages.Any(m => m.Contains("签到已完成页面核实")), "Failure was logged as success");
            return error.Message;
        }
        throw new InvalidOperationException("Expected failure");
    }
    private static Activity Add(FakeUi ui, string name, bool gold, bool red)
    {
        var activity = new Activity(name, gold, red); ui.Categories[0].Add(activity); return activity;
    }
    private static Activity AddShopOffer(FakeUi ui)
    {
        var item = new Activity("商城特惠", false, true) {
            MenuLabelAfterOpen = "?商城特惠", MenuXAfterOpen = 182, MenuWidthAfterOpen = 180, MenuY = 391,
            ClearMarkersOnOpen = true, SelectedEvidence = true, ShopOfferBody = true,
            ContentTitle = "发型九折", ContentX = 1370, ContentY = 133, ContentWidth = 186, ContentHeight = 49,
            Button = null
        };
        ui.Categories[0].Add(item); return item;
    }
    private static Activity AddSecurityInformation(FakeUi ui, int category)
    {
        var item = new Activity("安全中心", false, false) {
            New = true, MenuLabel = "安全中", MenuLabelAfterOpen = "安全中心", SelectedEvidence = true, ClearMarkersOnOpen = true,
            MenuX = 216, MenuY = 504, MenuWidth = 114, MenuHeight = 36, NewX = 362, NewWidth = 20,
            MenuXAfterOpen = 182, MenuWidthAfterOpen = 178,
            ContentTitle = "安全", ContentX = 1344, ContentY = 123, ContentWidth = 82, ContentHeight = 49,
            InformationSecondHeading = "绑定社交平台", SecurityInformationBody = true, Button = null
        };
        ui.Categories[category].Add(item); return item;
    }
    private static BjxSignInFrame ReplayMenu(bool notice, bool lost, int friendY)
    {
        var frame = new BjxSignInFrame { Page = new BjxLoginFrame { Window = 7 } };
        if (!lost) frame.Page.Texts.Add(new BjxLoginText { Text = "月度充消", X = 224, Y = 135, Width = 138, Height = 35, Window = 7 });
        if (!lost) frame.Page.Texts.Add(new BjxLoginText {
            Text = notice ? "好友同行邂" : "好友同行", X = notice ? 220 : 222, Y = friendY,
            Width = notice ? 182 : 156, Height = notice ? 57 : 47, Window = 7
        });
        frame.Page.Texts.Add(new BjxLoginText { Text = "邀约绑定送坐骑", X = 226, Y = lost ? 140 : friendY + 53, Width = 206, Height = 34, Window = 7 });
        frame.Page.Texts.Add(new BjxLoginText { Text = "精炼六折", X = 220, Y = lost ? 250 : 401, Width = 140, Height = 35, Window = 7 });
        frame.Page.Texts.Add(new BjxLoginText { Text = "今昔之感", X = 224, Y = lost ? 365 : 506, Width = 142, Height = 44, Window = 7 });
        if (notice) frame.NewBadges.Add(new BjxLoginText { Text = "新", X = 365, Y = friendY + 7, Width = 31, Height = 28, Window = 7 });
        return frame;
    }
    private static Activity PrepareScrollReplay(FakeUi ui)
    {
        Add(ui, "介绍一", false, false).Button = null;
        Add(ui, "月度充消", false, false).Button = null;
        Add(ui, "精炼六折", false, false).Button = null;
        Activity friend = Add(ui, "好友同行", true, false);
        Add(ui, "今昔之感", false, false).Button = null;
        return friend;
    }
    private static BjxLoginText PublicText(BjxSignInFrame frame, string text, int x, int y, int width, int height)
    {
        var word = new BjxLoginText { Text = text, X = x, Y = y, Width = width, Height = height, Window = frame.Page.Window };
        frame.Page.Texts.Add(word); return word;
    }
    public static string RunAll()
    {
        Case("shop promotion capture opens once and never enters the shop", delegate {
            var ui = new FakeUi(); AddShopOffer(ui);
            Run(ui);
            Require(ui.Actions.Count(a => a == "click:商城特惠") == 1 && !ui.Actions.Contains("click:前往商城") &&
                ui.Messages.Any(m => m.Contains("本次确认领取 0 项")), "Shop link was clicked or counted as a claim");
        });
        Case("verified promotion still processes a free claim with its normal feedback", delegate {
            var ui = new FakeUi(); var item = AddShopOffer(ui);
            item.Button = "点击领取"; item.Gold = true; item.Disappear = true;
            Run(ui);
            Require(item.Clicks == 1 && !ui.Actions.Contains("click:前往商城") &&
                ui.Messages.Any(m => m.Contains("本次确认领取 1 项")), "Free claim lost on shop promotion");
        });
        Case("unknown claim on shop promotion remains unresolved", delegate {
            var ui = new FakeUi(); var item = AddShopOffer(ui); item.AdditionalUnknown = "立即领取";
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Unknown shop claim was clicked");
        });
        Case("a bright paid action on the promotion stays untouched", delegate {
            var ui = new FakeUi(); var item = AddShopOffer(ui);
            item.Button = "购买"; item.Gold = true;
            Run(ui); Require(item.Clicks == 0 && !ui.Actions.Contains("click:前往商城") &&
                ui.Messages.Any(m => m.Contains("本次确认领取 0 项")), "A paid shop action became a free claim");
        });
        Case("losing the selected shop row cannot confirm a disappearing free button", delegate {
            var inner = new FakeUi(); var item = AddShopOffer(inner);
            item.Button = "点击领取"; item.Gold = true; item.Disappear = true;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (item.Clicks > 0) frame.SelectedMenus.Clear();
                return frame;
            }};
            Reject(ui, "没有确认反馈"); Require(item.Clicks == 1, "Unconfirmed reward was retried");
        });
        Case("wrong or unselected shop promotion cannot authorize a free click", delegate {
            for (int i = 0; i < 4; i++)
            {
                var ui = new FakeUi(); var item = AddShopOffer(ui);
                item.Button = "点击领取"; item.Gold = true; item.Disappear = true;
                if (i == 0) item.SelectedEvidence = false;
                if (i == 1) item.ContentTitle = "其他活动";
                if (i == 2) item.ShopOfferBody = false;
                if (i == 3) item.MenuYAfterOpen = 461;
                Reject(ui, "未确认目标活动页面"); Require(item.Clicks == 0, "Claim authorized by incomplete promotion evidence");
            }
        });
        Case("already-signed daily is verified from the current frame and all categories are scanned", delegate {
            var ui = new FakeUi(); Run(ui);
            Require(ui.DailyClicks == 0, "Already signed daily was clicked");
            Require(ui.Actions.Contains("click:新内容") && ui.Actions.Contains("click:江湖锦囊"), "Skipped a category");
            Require(ui.Messages.Any(m => m.Contains("共享状态以本次画面为准")), "Missing observed shared-state result");
            Require(ui.Actions.Last() == "escape", "Did not return to main UI");
        });
        Case("advertisement is dismissed only through its explicit continue text", delegate {
            var ui = new FakeUi { Advert = true }; Run(ui);
            Require(ui.Actions[0] == "click:点击空白区域以继续", "Unexpected advertisement input");
        });
        Case("direct sign-in clears the promotion's alternate footer before opening the Hall", delegate {
            var ui = new FakeUi { Advert = true, AdvertFooter = "点击空白处即可关闭" };
            Run(ui);
            Require(ui.Actions.Take(2).SequenceEqual(new[] { "click:" + ui.AdvertFooter, "click:花萼楼" }) &&
                ui.Actions.Count(a => a == "click:" + ui.AdvertFooter) == 1 && ui.Actions.Last() == "escape",
                "Did not clear the promotion and complete the ordinary sign-in path");
        });
        Case("direct sign-in clears the wide daily promotion when the footer overlaps chat", delegate {
            var inner = new FakeUi { Advert = true };
            var ui = new ProbeUi(inner) { Filter = f => {
                if (inner.Advert)
                {
                    f.Page.Texts.Clear();
                    PublicText(f, "热", 210, 75, 94, 75);
                    PublicText(f, "点推送5", 266, 87, 300, 77);
                    PublicText(f, inner.AdvertFooter, 830, 976, 262, 34);
                    f.Page.SeparateChatRows(true);
                }
                return f;
            }};
            BjxSignInFlow.Run(ui, 180);
            Require(inner.Actions.Take(2).SequenceEqual(new[] { "click:" + inner.AdvertFooter, "click:花萼楼" }) &&
                inner.Actions.Count(a => a == "click:" + inner.AdvertFooter) == 1 && inner.Actions.Last() == "escape",
                "Did not resume sign-in after the wide daily promotion");
        });
        Case("a promotion footer alone cannot authorize sign-in input", delegate {
            foreach (string footer in new[] { "点击空白处即可关闭", "点击空白区域以继续" })
            {
                var inner = new FakeUi { UnknownPage = true };
                var ui = new ProbeUi(inner) { Filter = f => {
                    PublicText(f, footer, 830, 976, 262, 34); return f;
                }};
                Reject(ui, "主界面");
                Require(inner.Actions.Count == 0, "Clicked a standalone footer without the promotion title");
            }
        });
        Case("reward wording on a promotion cannot confirm the preceding free claim", delegate {
            var inner = new FakeUi { AdvertFooter = "点击空白处即可关闭" };
            Activity item = Add(inner, "普通活动", true, true); item.NoFeedback = true;
            bool shown = false;
            var ui = new ProbeUi(inner) { Filter = f => {
                if (item.Clicks == 1 && !shown) { inner.Advert = true; shown = true; f = inner.Capture(); }
                if (inner.Advert) PublicText(f, "获得奖励", 864, 313, 188, 50);
                return f;
            }};
            Reject(ui, "没有确认反馈");
            Require(item.Clicks == 1 && inner.Actions.Count(a => a == "click:" + inner.AdvertFooter) == 1,
                "A promotion caused another claim click or repeated dismissal");
        });
        Case("ready daily uses the supplied target and confirms its changed result", delegate {
            var ui = new FakeUi { DailyDone = false }; Run(ui);
            Require(ui.DailyClicks == 1, "Daily target was not clicked exactly once");
        });
        Case("daily readiness without a sampled target never guesses a coordinate", delegate {
            var ui = new FakeUi { DailyDone = false, DailyTarget = false }; Reject(ui, "缺少已验证");
            Require(ui.DailyClicks == 0, "Invented daily coordinates");
        });
        Case("unchanged daily result fails without repeating the draw", delegate {
            var ui = new FakeUi { DailyDone = false, DailyFeedback = false }; Reject(ui, "不重复抽签");
            Require(ui.DailyClicks == 1, "Repeated daily draw");
        });
        Case("supplied daily target from another window is rejected", delegate {
            var ui = new FakeUi { DailyDone = false, ForeignDailyTarget = true }; Reject(ui, "不属于当前窗口");
            Require(ui.DailyClicks == 0, "Clicked a foreign target");
        });
        Case("conflicting daily evidence fails before input", delegate {
            var ui = new FakeUi { DailyConflict = true }; Reject(ui, "状态冲突");
            Require(ui.DailyClicks == 0, "Clicked conflicting state");
        });
        Case("gold claim changing to gray is a verified claim even with a residual dot", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.KeepRed = true;
            Run(ui); Require(item.Clicks == 1, "Gold claim repeated or ignored");
        });
        Case("claim disappearance on the same confirmed page is checked twice", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Disappear = true;
            Run(ui); Require(item.Clicks == 1, "Disappeared claim repeated");
        });
        Case("gray completed activity is not clicked", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", false, true); item.Done = true;
            Run(ui); Require(item.Clicks == 0, "Clicked gray reward");
        });
        Case("gray plus persistent dot without completion evidence is unresolved", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", false, true);
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked gray reward");
            Require(ui.Actions.Count(a => a == "click:活动一") == 1, "Revisited persistent red page");
            Require(ui.Actions.Last() == "escape", "Unresolved result did not return to main");
        });
        Case("unchanged gold button times out and is never submitted twice", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.NoFeedback = true;
            Reject(ui, "没有确认反馈"); Require(item.Clicks == 1, "Repeated unchanged gold claim");
        });
        Case("one missed OCR frame cannot confirm a still-gold button", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.NoFeedback = true; item.BlinkAfterClick = 1;
            Reject(ui, "没有确认反馈"); Require(item.Clicks == 1, "Transient OCR miss authorized another click");
        });
        Case("explicit reward popup is closed using its safe text then page verified", delegate {
            foreach (int y in new[] { 776, 976 })
            {
                var inner = new FakeUi(); Activity item = Add(inner, "活动一", true, true); item.Popup = true;
                var ui = new ProbeUi(inner) { Filter = frame => {
                    var prompt = frame.Page.Texts.SingleOrDefault(t => t.Text == "点击空白区域关闭");
                    if (prompt != null) prompt.Y = y;
                    return frame;
                }};
                BjxSignInFlow.Run(ui, 180);
                Require(item.Clicks == 1 && inner.Actions.Count(a => a == "click:点击空白区域关闭") == 1,
                    "Failed to close a verified reward at " + y);
            }
        });
        Case("ordinary safe popup is closed but success still requires the changed button", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.OrdinaryPopup = true;
            Run(ui); Require(item.Clicks == 1 && ui.Actions.Count(a => a == "click:点击空白区域关闭") == 1, "Safe popup path changed");
        });
        Case("ordinary safe popup without changed claim state cannot confirm success", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.OrdinaryPopup = true; item.StillGoldAfterPopup = true;
            Reject(ui, "没有确认反馈"); Require(item.Clicks == 1, "Ordinary popup caused a second claim");
        });
        Case("reward header without an explicit close target does not cause Escape or blind clicks", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.NoDismiss = true;
            Reject(ui, "缺少明确"); Require(!ui.Actions.Contains("escape"), "Blindly dismissed unknown reward popup");
        });
        Case("persistent reward popup is not clicked repeatedly", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.PersistentPopup = true;
            Reject(ui, "仍未消失"); Require(ui.Actions.Count(a => a == "click:点击空白区域关闭") == 3, "Reward dismissal did not stop at three safe attempts");
            Require(ui.DismissTimes.Zip(ui.DismissTimes.Skip(1), (a, b) => b - a).All(ms => ms >= 1000), "Reward close retries were too fast");
        });
        Case("reward popup does not justify repeatedly clicking a still-gold button", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.StillGoldAfterPopup = true; item.KeepRed = true;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 1, "Repeated claim after reward popup");
        });
        Case("observed truncated newbie button is accepted only when gold", delegate {
            var ui = new FakeUi(); var item = new Activity("新人签到", true, true) { Button = "键签到" }; ui.Categories[2].Add(item);
            Run(ui); Require(item.Clicks == 1, "Did not handle the observed truncated OCR");
        });
        Case("a non-excluded activity retains its normal eligible free claim", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "其他活动", true, true);
            Run(ui); Require(ui.Actions.Count(a => a == "click:其他活动") == 1 && item.Clicks == 1, "Normal free claim regressed");
        });
        Case("gold purchase button cannot pass the exact claim allowlist", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Button = "购买";
            item.InformationBody = true;
            Run(ui); Require(item.Clicks == 0, "Clicked purchase");
            Require(ui.Actions.Count(a => a == "click:活动一") == 1, "Did not view the marked page once");
        });
        Case("purchase confirmation stops before clicking even an explicit close target", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Popup = true; item.PurchasePrompt = true;
            Reject(ui, "消费确认"); Require(!ui.Actions.Contains("click:点击空白区域关闭"), "Input after consumption prompt");
        });
        Case("menu scanning discovers offscreen red pages and stops on stable boundaries", delegate {
            var ui = new FakeUi(); Add(ui, "介绍一", false, false); Add(ui, "介绍二", false, false); Add(ui, "介绍三", false, false);
            Activity item = Add(ui, "屏外活动", true, true); Run(ui);
            Require(item.Clicks == 1, "Offscreen reward was missed");
            Require(ui.Actions.Count(a => a == "scroll:down") < 20, "Stable bottom did not terminate");
        });
        Case("category red dots are not mistaken for child menu dots", delegate {
            var ui = new FakeUi { CategoryDots = true }; Run(ui);
            Require(!ui.Actions.Any(a => a == "click:红点"), "Clicked a raw category dot");
        });
        Case("unmapped red notification cannot silently count as complete", delegate {
            var ui = new FakeUi { UnmappedDot = true }; Reject(ui, "未识别或未确认");
            Require(!ui.Actions.Contains("click:红点"), "Clicked an unmapped notification");
        });
        Case("overlapping gold OCR targets fail before the first claim", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.DuplicateButton = true;
            Reject(ui, "重叠的领取目标"); Require(item.Clicks == 0, "Clicked ambiguous gold targets");
        });
        Case("failed category change cannot make old menus count as a new category", delegate {
            var ui = new FakeUi { CategorySwitchFails = true }; Reject(ui, "分类切换后菜单未变化");
        });
        Case("failed activity click cannot claim a different current page", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.OpenFails = true;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Claimed without target-page identity");
        });
        Case("unknown content title never authorizes a gold button", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.HideTitle = true;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Clicked unidentified content");
        });
        Case("a different content title cannot satisfy the clicked menu identity", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.ContentTitle = "活动二";
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Claimed on a different activity page");
        });
        Case("unknown page waits finitely and fails", delegate {
            var ui = new FakeUi { UnknownPage = true }; Reject(ui, "未识别到主界面"); Require(ui.Actions.Count == 0, "Input on unknown page");
        });
        Case("cancellation before start and immediately after capture permits no input", delegate {
            foreach (bool afterCapture in new[] { false, true })
            {
                var ui = new FakeUi { StopBeforeRun = !afterCapture, CancelOnCapture = afterCapture }; Reject(ui, "取消");
                Require(ui.Actions.Count == 0, "Input after cancellation");
            }
        });
        Case("cancel while confirming a claim prevents later categories", delegate {
            var ui = new FakeUi { CancelAt = 3400 }; Activity item = Add(ui, "活动一", true, true); item.NoFeedback = true;
            Reject(ui, "取消"); Require(!ui.Actions.Contains("click:新内容"), "Continued after cancellation");
        });
        Case("total timeout is separate from local page timeout", delegate {
            var ui = new FakeUi { DelayFactor = 400 }; Reject(ui, "整体等待超时");
        });
        Case("window change stops before further input", delegate {
            var ui = new FakeUi { WindowChanges = true }; Reject(ui, "窗口发生变化"); Require(ui.Actions.Count == 1, "Input to changed window");
        });
        Case("missing category and ambiguous home entry fail safely", delegate {
            Reject(new FakeUi { MissingCategory = "江湖锦囊" }, "分类入口");
            var ui = new FakeUi { DuplicateEntry = true }; Reject(ui, "多个相同目标"); Require(ui.Actions.Count == 0, "Clicked an ambiguous entry");
        });
        Case("login verification is not treated as a dismissible announcement", delegate {
            var ui = new FakeUi { LoginVerification = true }; Reject(ui, "登录验证"); Require(ui.Actions.Count == 0, "Input during login verification");
        });
        Case("escape alone is not successful completion without the main HUD", delegate {
            var ui = new FakeUi { CannotClose = true }; Reject(ui, "未回到主界面"); Require(ui.Actions.Count(a => a == "escape") == 1, "Repeated Escape on unchanged page");
        });
        Case("a scroll that changes every menu identity stops immediately on the continuity gap", delegate {
            var ui = new FakeUi { EndlessScroll = true }; Reject(ui, "重叠");
            Require(ui.Actions.Count(a => a == "scroll:up") == 1, "Continued scrolling after loss of menu continuity");
        });
        Case("every yellow new menu is opened once even without a red dot", delegate {
            var ui = new FakeUi(); Activity first = Add(ui, "同歌万重山", true, false); first.New = true;
            Activity second = Add(ui, "通宝回馈", true, false); second.New = true;
            Run(ui);
            Require(first.Clicks == 1 && second.Clicks == 1, "Yellow-only marked reward was missed");
            Require(ui.Actions.Count(a => a == "click:同歌万重山") == 1 && ui.Actions.Count(a => a == "click:通宝回馈") == 1, "Persistent new marker repeated the visit");
        });
        Case("an unmarked optional menu is not opened just because its unseen button is gold", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "可选活动", true, false);
            Run(ui); Require(item.Clicks == 0 && !ui.Actions.Contains("click:可选活动"), "Opened an unmarked optional menu");
        });
        Case("opening a new menu can reveal a red dot and claimable content", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "江湖启程", true, false); item.New = true; item.RedOnOpen = true;
            Run(ui); Require(item.Clicks == 1, "Did not inspect newly revealed claim");
        });
        Case("red and new markers on the same menu do not duplicate visits", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.New = true; item.KeepRed = true;
            Run(ui); Require(ui.Actions.Count(a => a == "click:活动一") == 1 && item.Clicks == 1, "Duplicated marked menu");
        });
        Case("pure information with permanent red and new markers completes after viewing", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "新版本介绍", false, true); item.New = true; item.Button = null;
            item.InformationBody = true;
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:新版本介绍") == 1, "Pure information was retried");
            Require(ui.Messages.Any(m => m.Contains("已查看活动资讯")), "Missing view-only result");
        });
        Case("known level rule plus a gray claim is explicitly skipped", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "江湖启程", false, true); item.New = true; item.LevelRule = "达到50级的侠士可领取奖励";
            Run(ui); Require(item.Clicks == 0, "Clicked level-locked gray claim");
            Require(ui.Messages.Any(m => m.Contains("等级条件且领取按钮未亮")), "Missing current ineligibility result");
        });
        Case("a generic level mention cannot silently complete an unresolved gray claim", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "江湖启程", false, true); item.LevelRule = "江湖等级：50";
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked unresolved gray claim");
        });
        Case("gold compensation purchase and top-up controls are never clicked", delegate {
            foreach (string control in new[] { "购买", "补签", "充值", "立即支付", "消费确认" })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "月度充消", true, false); item.New = true; item.Button = control;
                item.InformationBody = true;
                if (control == "消费确认") Reject(ui, "消费确认"); else Run(ui);
                Require(item.Clicks == 0, "Clicked a disallowed control");
            }
        });
        Case("unknown claim-like control remains unresolved instead of counting as information", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true); item.Button = "立即领取";
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked an unsupported claim control");
        });
        Case("viewing away the new badge cannot complete an unsupported claim control", delegate {
            foreach (string control in new[] { "一键领取", "领取奖励" })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, false);
                item.New = true; item.ClearMarkersOnOpen = true; item.Button = control;
                Reject(ui, "未识别或未确认");
                Require(item.Clicks == 0 && !item.New && !item.Red, "Test did not leave an unknown control after the marker cleared");
                Require(ui.Actions.Count(a => a == "click:活动一") == 1, "Unresolved activity was reopened");
            }
        });
        Case("viewing away the badge cannot complete a gray claim without supporting evidence", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", false, false); item.New = true; item.ClearMarkersOnOpen = true;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked unconfirmed gray claim");
        });
        Case("a cleared badge still permits observed completion or explicit level ineligibility", delegate {
            foreach (bool done in new[] { false, true })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "活动一", false, false); item.New = true; item.ClearMarkersOnOpen = true;
                item.Done = done; item.LevelRule = done ? null : "达到50级可领取";
                Run(ui); Require(item.Clicks == 0, "Clicked known completed or ineligible claim");
            }
        });
        Case("one verified claim cannot silently cover a newly exposed unknown claim control", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, false); item.New = true; item.ClearMarkersOnOpen = true;
            item.ButtonAfterClaim = "领取奖励";
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 1, "Unsupported follow-up claim was clicked");
        });
        Case("observed exclamation badge suffix does not change page identity", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "同歌万重山", true, false); item.MenuLabel = "同歌万重山!"; item.New = true;
            Run(ui); Require(item.Clicks == 1, "Exclamation OCR suffix blocked matching title");
        });
        Case("one CJK badge glyph is removed only with overlapping yellow badge evidence", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", true, false); item.MenuLabel = "通宝回馈邂"; item.New = true; item.BadgeMerged = true;
            Run(ui); Require(item.Clicks == 1 && ui.Actions.Count(a => a == "click:通宝回馈邂") == 1, "Merged badge caused missed or repeated claim");
        });
        Case("merged badge canonical name still leaves an unexplained gray reward unresolved", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", false, false); item.MenuLabel = "通宝回馈邂"; item.New = true; item.BadgeMerged = true;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Alias bypassed unresolved gray reward");
        });
        Case("similar page title cannot use a CJK suffix guess without a merged badge", delegate {
            foreach (bool yellow in new[] { false, true })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", true, true); item.MenuLabel = "通宝回馈邂"; item.New = yellow;
                Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Guessed a similar title");
            }
        });
        Case("multiline and separate subtitle text do not become additional marked menus", delegate {
            foreach (bool merged in new[] { false, true })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "江湖启程", true, true); item.New = true;
                item.MenuLabel = merged ? "江湖启程\n限时签到活动" : null; item.Subtitle = !merged;
                Run(ui); Require(item.Clicks == 1 && !ui.Actions.Contains("click:限时签到活动"), "Subtitle was treated as a separate menu");
            }
        });
        Case("offscreen yellow menu is discovered by the same bounded scroll scan", delegate {
            var ui = new FakeUi(); Add(ui, "介绍一", false, false); Add(ui, "介绍二", false, false); Add(ui, "介绍三", false, false);
            Activity item = Add(ui, "屏外新活动", true, false); item.New = true;
            Run(ui); Require(item.Clicks == 1, "Offscreen new-only reward was missed");
        });
        Case("unmapped yellow badge cannot silently count as complete", delegate {
            var ui = new FakeUi { UnmappedNew = true }; Reject(ui, "未识别或未确认");
            Require(!ui.Actions.Contains("click:新"), "Clicked a raw badge");
        });
        Case("a clipped bottom badge is deferred while scrolling reveals its page", delegate {
            var ui = new FakeUi { ClippedNew = true }; Add(ui, "介绍一", false, false); Add(ui, "介绍二", false, false);
            Activity item = Add(ui, "下方新活动", true, false); item.New = true;
            Run(ui); Require(item.Clicks == 1, "A temporary clipped edge badge poisoned completion");
        });
        Case("daily success uses two red-free context frames without fortune-slip OCR", delegate {
            var ui = new FakeUi { DailyDone = false, DailyWithoutDoneFlag = true }; Run(ui);
            Require(ui.DailyClicks == 1 && ui.DailyDoneFrames >= 2, "Daily red disappearance was not confirmed twice");
        });
        Case("one transient red-free daily frame cannot confirm an unchanged draw", delegate {
            var ui = new FakeUi { DailyDone = false, DailyFeedback = false, DailyWithoutDoneFlag = true, DailyBlinkAfterClick = 1 };
            Reject(ui, "不重复抽签"); Require(ui.DailyClicks == 1, "Transient red disappearance allowed repeated input");
        });
        Case("daily context cannot complete while its menu red dot persists", delegate {
            var ui = new FakeUi { DailyDone = false, DailyWithoutDoneFlag = true, KeepDailyRed = true };
            Reject(ui, "不重复抽签"); Require(ui.DailyClicks == 1, "Daily was redrawn");
        });
        Case("daily flag does not override a contradictory persistent menu red dot", delegate {
            var ui = new FakeUi { DailyDoneWithRed = true }; Reject(ui, "页面状态未识别");
            Require(ui.DailyClicks == 0, "Clicked contradictory done state");
        });
        Case("missing daily anchors cannot turn no red dot into success", delegate {
            var ui = new FakeUi { DailyWithoutDoneFlag = true, DailyWithoutAnchors = true };
            Reject(ui, "页面状态未识别"); Require(ui.DailyClicks == 0, "Guessed daily state without context");
        });
        Case("daily red with no positive cylinder target evidence does not permit a blind draw", delegate {
            var ui = new FakeUi { DailyDone = false, DailyNoReady = true, DailyWithoutDoneFlag = true };
            Reject(ui, "页面状态未识别"); Require(ui.DailyClicks == 0, "Clicked without positive readiness evidence");
        });
        Case("daily red disappearing before a delayed item reward does not advance completion", delegate {
            var ui = new FakeUi { DailyDone = false, DailyPopupDelayMs = 4500 };
            ui.Categories[0][0].RewardTitle = "获得物品";
            Run(ui);
            Require(ui.DailyClicks == 1 && ui.Categories[0][0].CloseAttempts == 1, "Daily draw or late reward handling changed");
            Require(!ui.DailySuccessBeforePopup, "Daily completion was logged before the delayed reward was closed");
        });
        Case("daily reward dismissal waits for the animated prompt to settle at its actual location", delegate {
            var inner = new FakeUi { DailyDone = false, DailyPopupDelayMs = 4500 };
            inner.Categories[0][0].RewardTitle = "获得物品";
            var ui = new ProbeUi(inner);
            int frames = 0;
            DateTime settled = DateTime.MaxValue;
            ui.Filter = frame => {
                var prompt = frame.Page.Texts.SingleOrDefault(t => t.Text == "点击空白区域关闭");
                if (prompt == null) return frame;
                // The first two OCR boxes in the 2026-11-27 daily reward trace.
                bool first = ++frames == 1;
                prompt.X = first ? 852 : 840; prompt.Y = first ? 750 : 780;
                prompt.Width = first ? 220 : 244; prompt.Height = first ? 40 : 39;
                if (frames == 2) settled = ui.Now;
                return frame;
            };
            ui.BeforeClick = target => {
                if (target.Text == "点击空白区域关闭")
                    Require(target.Y == 780 && ui.Now >= settled.AddSeconds(1), "Clicked before the reward finished moving");
            };
            BjxSignInFlow.Run(ui, 180);
            Require(inner.DailyClicks == 1 && inner.Categories[0][0].CloseAttempts == 1,
                "Did not dismiss the daily reward exactly once after one draw");
        });
        Case("a reward prompt that keeps moving times out without clicking", delegate {
            var inner = new FakeUi { DailyDone = false, DailyPopupDelayMs = 4500 };
            var ui = new ProbeUi(inner);
            int frames = 0;
            ui.Filter = frame => {
                var prompt = frame.Page.Texts.SingleOrDefault(t => t.Text == "点击空白区域关闭");
                if (prompt != null) prompt.Y = ++frames % 2 == 0 ? 780 : 750;
                return frame;
            };
            Reject(ui, "仍未消失");
            Require(inner.Categories[0][0].CloseAttempts == 0, "Clicked a moving reward prompt");
        });
        Case("a recognized stable reward permits a swallowed first blank-close click to retry", delegate {
            foreach (string title in new[] { "获得奖励", "获得物品" })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true);
                item.Popup = true; item.RewardTitle = title; item.IgnoreCloseClicks = 1;
                Run(ui); Require(item.Clicks == 1 && item.CloseAttempts == 2, "Retried a claim or failed safe reward dismissal");
                Require(ui.DismissTimes[1] - ui.DismissTimes[0] >= 1000, "Safe retry happened before one second");
            }
        });
        Case("a generic close prompt cannot authorize reward-only retries", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true);
            item.Popup = true; item.OrdinaryPopup = true; item.IgnoreCloseClicks = 1;
            Reject(ui, "仍未消失"); Require(item.CloseAttempts == 1, "Retried an unclassified popup");
        });
        Case("loss of the recognized reward header revokes close retry permission", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true);
            item.Popup = true; item.IgnoreCloseClicks = 1; item.HideRewardAfterClose = true;
            Reject(ui, "仍未消失"); Require(item.CloseAttempts == 1, "Retried without the same reward evidence");
        });
        Case("consumption confirmation appearing after a failed close prevents another input", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "活动一", true, true);
            item.Popup = true; item.IgnoreCloseClicks = 1; item.PurchaseAfterClose = true;
            Reject(ui, "消费确认"); Require(item.CloseAttempts == 1, "Retried after a consumption prompt appeared");
        });
        Case("cancelling while waiting for a close retry stops before the second click", delegate {
            var ui = new FakeUi { CancelAfterFirstDismiss = true }; Activity item = Add(ui, "活动一", true, true);
            item.Popup = true; item.IgnoreCloseClicks = 1;
            Reject(ui, "取消"); Require(item.CloseAttempts == 1, "Close retry happened after cancellation");
        });
        Case("observed half-pixel badge boundary still maps only the multiline title", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "江湖启程", true, false);
            item.New = true; item.Subtitle = true; item.MenuX = 218; item.MenuWidth = 188; item.MenuHeight = 64; item.NewX = 365; item.NewWidth = 31;
            Run(ui); Require(item.Clicks == 1 && !ui.Actions.Contains("click:限时签到活动"), "Real badge geometry was not uniquely mapped to its title");
        });
        Case("small badge boundary tolerance cannot authorize a farther unrelated label", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "其他活动", true, false);
            item.New = true; item.MenuX = 218; item.MenuWidth = 191; item.MenuHeight = 64; item.NewX = 365; item.NewWidth = 31;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Badge tolerance became broad title guessing");
        });
        Case("a toast hiding a marked menu is recaptured before recording permanent failure", delegate {
            var ui = new FakeUi { MenuHideAfterDaily = 4 }; Activity item = Add(ui, "遮挡活动", true, false);
            item.New = true; item.ToastOccluded = true;
            Run(ui); Require(item.Clicks == 1, "Recovered marked menu was not visited");
            Require(!ui.Messages.Any(m => m.Contains("未能唯一对应")), "Transient toast was cached as permanent failure");
        });
        Case("an observed marker is retained while its label recovers even if the marker then blinks away", delegate {
            var ui = new FakeUi { MenuHideAfterDaily = 4 }; Activity item = Add(ui, "遮挡活动", true, false);
            item.New = true; item.ToastOccluded = true; item.HideMarkerAfterFirstOccludedFrame = true;
            Run(ui); Require(item.Clicks == 1, "Lost a previously observed marked menu during recapture");
        });
        Case("a permanently unreadable marked menu still fails with diagnostic coordinates", delegate {
            var ui = new FakeUi { MenuHideAfterDaily = 1000 }; Activity item = Add(ui, "遮挡活动", true, false);
            item.New = true; item.ToastOccluded = true;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked a label that was never recovered");
            Require(ui.Messages.Any(m => m.Contains("标记[") && m.Contains("可见菜单=")), "Missing mapping diagnostic");
        });
        // Minimized from 20261113-040902-689 frames 0016 -> 0017. Only public UI labels and geometry.
        Case("observed Tongbao merged badge and content title starting at x478 confirm the opened page", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", false, false);
            item.MenuLabel = "通宝回馈邂"; item.MenuLabelAfterOpen = "通宝回馈"; item.New = true;
            item.MenuX = 212; item.MenuWidth = 192; item.MenuHeight = 64; item.NewX = 365; item.NewWidth = 31;
            item.ContentX = 478; item.ContentY = 111; item.ContentWidth = 190; item.ContentHeight = 49; item.Button = "抽一次";
            item.TongbaoBody = true;
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:通宝回馈邂") == 1, "Observed page was missed or a draw was clicked");
        });
        Case("an exact content heading crossing the sidebar boundary is not counted as a duplicate sidebar menu", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", false, false); item.New = true;
            item.ContentX = 478; item.ContentY = 130; item.ContentWidth = 190; item.ContentHeight = 49; item.Button = "抽十次";
            item.TongbaoBody = true;
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:通宝回馈") == 1, "A content heading contaminated sidebar identity");
        });
        Case("a matching label entirely inside the sidebar is insufficient page confirmation", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", true, false); item.New = true;
            item.ContentX = 226; item.ContentY = 130; item.ContentWidth = 138; item.ContentHeight = 34;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "A sidebar label was used as content confirmation");
        });
        Case("a merged badge cannot turn a different similarly named content page into the selected target", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "通宝回馈", true, false); item.New = true;
            item.MenuLabel = "通宝回馈邂"; item.MenuX = 212; item.MenuWidth = 192; item.MenuHeight = 64; item.NewX = 365; item.NewWidth = 31;
            item.ContentTitle = "通宝回馈二"; item.ContentX = 478; item.ContentY = 111; item.ContentWidth = 190; item.ContentHeight = 49;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Matched a different content title by fuzzy suffix");
        });
        Case("observed monthly menu with a merged badge glyph remains eligible for exact-title confirmation", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "月度充消", false, false); item.New = true; item.Button = "购买";
            item.InformationBody = true;
            item.MenuLabel = "·月度充消圃"; item.MenuX = 176; item.MenuWidth = 232; item.MenuHeight = 72; item.NewX = 365; item.NewWidth = 31;
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:·月度充消圃") == 1, "Merged monthly badge prevented a view-only visit");
        });
        Case("new-content progression can confirm two selected-menu frames despite a different article title", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", false, false) {
                New = true, ContentTitle = "过云岭", Button = null, SelectedEvidence = true, InformationBody = true
            }; ui.Categories[1].Add(item);
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:升级历程") == 1, "Information view caused further input");
            Require(ui.Messages.Any(m => m.Contains("资讯已连续两帧确认选中栏目：升级历程")), "Missing stable selected-menu confirmation");
        });
        Case("different article title without positive selected-menu evidence remains unconfirmed", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", false, false) { New = true, ContentTitle = "过云岭", Button = null };
            ui.Categories[1].Add(item); Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Accepted a click without selection evidence");
        });
        Case("one transient selected-menu frame cannot complete an information view", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", false, false) {
                New = true, ContentTitle = "过云岭", Button = null, SelectedEvidence = true, SelectedOnlyFrames = 1
            }; ui.Categories[1].Add(item);
            Reject(ui, "选中状态未连续确认"); Require(item.Clicks == 0, "Input from transient selection evidence");
        });
        Case("ambiguous selected-menu evidence cannot complete an information view", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", false, false) {
                New = true, ContentTitle = "过云岭", Button = null, SelectedEvidence = true, ExtraSelectedEvidence = true
            }; ui.Categories[1].Add(item);
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Accepted two selected menus");
        });
        Case("selected-menu information fallback cannot authorize gold gray or unknown claims anywhere in the content", delegate {
            foreach (string control in new[] { "签到领取", "点击领取", "一键领取", "领取奖励" })
            {
                var ui = new FakeUi(); var item = new Activity("升级历程", control == "点击领取", false) {
                    New = true, ContentTitle = "过云岭", SelectedEvidence = true, Button = control, ButtonY = 500
                }; ui.Categories[1].Add(item);
                Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Information fallback clicked or ignored a claim");
            }
        });
        Case("a claim seen on the first selected frame cannot be hidden by the next frame", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", true, false) {
                New = true, ContentTitle = "过云岭", SelectedEvidence = true, Button = "点击领取", ControlOnlyFrames = 1
            }; ui.Categories[1].Add(item);
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "A transient OCR miss masked a claim on information fallback");
        });
        Case("selected-menu fallback is limited to new-content category", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "升级历程", false, false);
            item.New = true; item.ContentTitle = "过云岭"; item.Button = null; item.SelectedEvidence = true;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Broadened information fallback to an operational activity");
        });
        Case("an exact activity title still follows the normal verified-claim path", delegate {
            var ui = new FakeUi(); var item = new Activity("正式活动", true, false) { New = true, SelectedEvidence = true };
            ui.Categories[1].Add(item); Run(ui); Require(item.Clicks == 1, "Selected-menu evidence replaced exact-title claim validation");
        });
        Case("selected-menu evidence cannot complete blank or title-only information content", delegate {
            foreach (bool hideTitle in new[] { false, true })
            {
                var ui = new FakeUi(); var item = new Activity("升级历程", false, false) {
                    New = true, ContentTitle = "过云岭", Button = null, SelectedEvidence = true, HideTitle = hideTitle
                }; ui.Categories[1].Add(item);
                Reject(ui, "正文"); Require(item.Clicks == 0, "Accepted an unloaded article");
            }
        });
        Case("changing information titles cannot satisfy stable article readiness", delegate {
            var ui = new FakeUi(); var item = new Activity("升级历程", false, false) {
                New = true, ContentTitle = "过云岭", Button = null, SelectedEvidence = true, InformationBody = true, ChangingInformationTitle = true
            }; ui.Categories[1].Add(item);
            Reject(ui, "正文"); Require(item.Clicks == 0, "Accepted content while its title was still changing");
        });
        // Minimized public OCR from 20261113-042804-585 frames 0053 -> 0054/0055.
        Case("observed security information restores its sampled final character on the same selected row", delegate {
            var ui = new FakeUi(); Activity item = AddSecurityInformation(ui, 2);
            Run(ui); Require(item.Clicks == 0 && ui.Actions.Count(a => a == "click:安全中") == 1, "Security information was reopened or acted on");
            Require(!ui.Actions.Any(a => a == "click:绑定社交平台" || a == "click:设置安全锁后可获得"), "Information view changed security settings");
            Require(ui.Messages.Any(m => m.Contains("江湖锦囊资讯") && m.Contains("安全中心")), "Missing observed security information result");
        });
        Case("security final-character restoration does not apply to a different selected row", delegate {
            var ui = new FakeUi(); Activity item = AddSecurityInformation(ui, 2); item.MenuYAfterOpen = 650;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Restored a name on a different row");
        });
        Case("security restoration requires substantial horizontal overlap with the clicked menu", delegate {
            var ui = new FakeUi(); Activity item = AddSecurityInformation(ui, 2); item.MenuXAfterOpen = 350; item.MenuWidthAfterOpen = 110;
            Reject(ui, "未确认目标活动"); Require(item.Clicks == 0, "Accepted a disjoint selected label");
        });
        Case("security typo rule cannot be generalized to another final character or category", delegate {
            var wrongName = new FakeUi(); Activity first = AddSecurityInformation(wrongName, 2); first.MenuLabelAfterOpen = "安全中控";
            Reject(wrongName, "未确认目标活动"); Require(first.Clicks == 0, "Guessed a different final character");
            var wrongCategory = new FakeUi(); Activity second = AddSecurityInformation(wrongCategory, 1);
            Reject(wrongCategory, "未确认目标活动"); Require(second.Clicks == 0, "Generalized the sampled typo to another category");
        });
        Case("security information requires both exact observed tab headings and descriptions", delegate {
            foreach (int missing in new[] { 0, 1, 2 })
            {
                var ui = new FakeUi(); Activity item = AddSecurityInformation(ui, 2);
                if (missing == 0) item.InformationSecondHeading = null;
                if (missing == 1) item.InformationSecondHeading = "其他社交平台";
                if (missing == 2) item.SecurityInformationBody = false;
                Reject(ui, "正文"); Require(item.Clicks == 0, "Accepted incomplete or different security content");
            }
        });
        Case("a claim on security information remains unresolved and is never clicked", delegate {
            var ui = new FakeUi(); Activity item = AddSecurityInformation(ui, 2); item.Button = "点击领取"; item.Gold = true; item.ButtonY = 500;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Information restoration authorized a claim");
        });
        Case("other tips information can use exact selected identity with one ready article heading", delegate {
            var ui = new FakeUi(); var item = new Activity("资讯说明", false, false) {
                New = true, ContentTitle = "详细介绍", Button = null, SelectedEvidence = true, InformationBody = true
            }; ui.Categories[2].Add(item);
            Run(ui); Require(item.Clicks == 0, "Tips information performed an action");
        });
        // Minimized from 20261113-044831-990 frames 0010 -> 0011 -> 0012: inertia hides a real new item.
        Case("a notified item seen during scroll then lost above the stable viewport cannot be skipped as success", delegate {
            var ui = new FakeUi(); Activity friend = PrepareScrollReplay(ui);
            ui.ScrollReplay.Add(ReplayMenu(true, false, 234));
            ui.ScrollReplay.Add(ReplayMenu(false, true, 0));
            Reject(ui, "移出"); Require(friend.Clicks == 0 && !ui.Actions.Any(a => a.StartsWith("click:好友同行")), "Clicked the disappeared menu at its stale location");
        });
        Case("a notice seen while moving is preserved and clicked at its stable current position", delegate {
            var ui = new FakeUi(); Activity friend = PrepareScrollReplay(ui);
            ui.ScrollReplay.Add(ReplayMenu(true, false, 234));
            ui.ScrollReplay.Add(ReplayMenu(false, false, 180));
            Run(ui); Require(friend.Clicks == 1, "The intermediate-frame notification was discarded");
            Require(ui.Actions.Count(a => a == "click:好友同行") == 1 && ui.MenuClickY.Contains(180), "Did not use the current stable menu coordinate");
        });
        Case("a marker without readable text while moving is resolved on the settled menu", delegate {
            var ui = new FakeUi(); Activity friend = PrepareScrollReplay(ui);
            BjxSignInFrame moving = ReplayMenu(true, false, 234);
            moving.Page.Texts.RemoveAll(t => t.Text == "好友同行邂");
            BjxSignInFrame settled = ReplayMenu(false, false, 180);
            settled.RedDots.Add(new BjxLoginText { Text = "红点", X = 376, Y = 193, Width = 17, Height = 17, Window = 7 });
            ui.ScrollReplay.Add(moving);
            ui.ScrollReplay.Add(settled);
            Run(ui);
            Require(friend.Clicks == 1 && ui.MenuClickY.Contains(180), "Did not recover the marked row at its settled position");
        });
        Case("a marker that is unreadable after the menu settles still stops the task", delegate {
            var ui = new FakeUi(); PrepareScrollReplay(ui);
            BjxSignInFrame settled = ReplayMenu(false, false, 180);
            settled.RedDots.Add(new BjxLoginText { Text = "红点", X = 440, Y = 700, Width = 17, Height = 17, Window = 7 });
            ui.ScrollReplay.Add(settled);
            Reject(ui, "未识别或未确认");
            Require(!ui.Actions.Contains("click:红点"), "Clicked a marker without a verified menu row");
        });
        Case("scrolling without any before-after menu overlap cannot claim full traversal", delegate {
            var ui = new FakeUi(); PrepareScrollReplay(ui);
            ui.ScrollReplay.Add(ReplayMenu(false, true, 0));
            Reject(ui, "重叠"); Require(!ui.Messages.Any(m => m.Contains("签到已完成页面核实")), "Skipped a gap in menu traversal");
        });
        Case("continually moving menu rows cannot pass a coarse unchanged-name boundary", delegate {
            var ui = new FakeUi { ReplayCycle = true }; PrepareScrollReplay(ui);
            ui.ScrollReplay.Add(ReplayMenu(false, false, 200));
            ui.ScrollReplay.Add(ReplayMenu(false, false, 216));
            Reject(ui, "稳定"); Require(!ui.Actions.Any(a => a.StartsWith("click:好友同行")), "Clicked while rows still moved");
        });
        Case("one unreadable OCR row does not keep an otherwise stationary menu scrolling", delegate {
            var ui = new FakeUi { ReplayCycle = true }; PrepareScrollReplay(ui);
            BjxSignInFrame partial = ReplayMenu(false, false, 180);
            partial.Page.Texts.RemoveAll(t => t.Text == "好友同行");
            ui.ScrollReplay.Add(partial);
            ui.ScrollReplay.Add(ReplayMenu(false, false, 180));
            Run(ui);
            Require(ui.Messages.Any(m => m.Contains("签到已完成页面核实")), "A fixed list failed to settle because one label flickered");
        });
        Case("cancellation during a scroll observation prevents all later clicks", delegate {
            var ui = new FakeUi { CancelDuringScrollCapture = true }; Activity friend = PrepareScrollReplay(ui);
            ui.ScrollReplay.Add(ReplayMenu(true, false, 234));
            Reject(ui, "取消"); Require(friend.Clicks == 0, "Clicked after cancellation in scroll capture");
        });
        Case("an exact title visible before six loading frames cannot hide a later free gold claim", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "延迟活动", true, false);
            item.New = true; item.ClearMarkersOnOpen = true; item.Button = "点击领取";
            int contentFrames = 0;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (frame.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480) && ++contentFrames <= 6)
                {
                    frame.Page.Texts.RemoveAll(t => t.Text == "点击领取" && t.X >= 480); frame.GoldButtons.Clear();
                }
                return frame;
            } };
            BjxSignInFlow.Run(ui, 180);
            Require(item.Clicks == 1 && contentFrames > 6, "Reported success before the delayed free claim loaded");
        });
        Case("a permanently title-only activity is bounded and unresolved even when viewing clears its badge", delegate {
            var ui = new FakeUi(); Activity item = Add(ui, "未加载活动", false, false);
            item.New = true; item.ClearMarkersOnOpen = true; item.Button = null;
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked an empty activity body");
        });
        Case("gratuity notification with an OCR ornament and a merged yellow badge is visited once", delegate {
            var ui = new FakeUi();
            Activity item = Add(ui, "感恩回馈", false, true);
            item.MenuLabel = "十感恩回馈新"; item.MenuLabelAfterOpen = "感恩回馈";
            item.MenuX = 182; item.NewX = 360; item.NewWidth = 31; item.New = true;
            item.BadgeMerged = true; item.ClearMarkersOnOpen = true;
            Run(ui);
            Require(item.Clicks == 0 && ui.Messages.Count(t => t.Contains("感恩回馈：按要求跳过领取")) == 1,
                "The observed gratuity notification was lost or counted twice");
        });
        Case("the teaching group keeps stable instructions while its contact illustration animates", delegate {
            var inner = new FakeUi();
            var item = new Activity("萌新教学团", false, false) { New = true, Button = null };
            inner.Categories[2].Add(item);
            int frames = 0;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (!frame.Page.Texts.Any(t => t.X >= 480 && t.Text == item.Name)) return frame;
                foreach (var t in new[] {
                    new BjxLoginText { Text="萌新如何参团", X=1278,Y=397,Width=212,Height=45 },
                    new BjxLoginText { Text="教学团长招募", X=1602,Y=399,Width=214,Height=45 },
                    new BjxLoginText { Text="申请入团，无需提前预约。", X=1220,Y=589,Width=336,Height=40 },
                    new BjxLoginText { Text="获取更多活动信息。", X=1550,Y=659,Width=248,Height=35 },
                    new BjxLoginText { Text="微信添加剑网接引人" + (++frames % 2 == 0 ? "家" : ""), X=1220,Y=661,Width=300,Height=35 }
                }) { t.Window=7; frame.Page.Texts.Add(t); }
                return frame;
            } };
            BjxSignInFlow.Run(ui, 180);
            Require(frames >= 2 && item.Clicks == 0, "The teaching group performed an action or accepted a single frame");
        });
        Case("loaded exact-title information needs a real stable observation interval", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "活动介绍", false, false);
            item.New = true; item.Button = null; item.InformationBody = true;
            DateTime firstContent = DateTime.MinValue, lastContent = DateTime.MinValue;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (frame.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480))
                {
                    if (firstContent == DateTime.MinValue) firstContent = inner.Now;
                    if (!inner.Messages.Any(m => m.Contains("已查看活动资讯"))) lastContent = inner.Now;
                }
                return frame;
            } };
            BjxSignInFlow.Run(ui, 180);
            Require((lastContent - firstContent).TotalMilliseconds >= 1200 && item.Clicks == 0, "Information was accepted before its body was stable");
        });
        Case("changing exact-title descriptions never satisfy loaded-body stability", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "变化活动", false, false);
            item.New = true; item.Button = null; item.InformationBody = true;
            int frameNumber = 0;
            var ui = new ProbeUi(inner) { Filter = frame => {
                foreach (BjxLoginText t in frame.Page.Texts.Where(t => t.X >= 480 && t.Y == 250)) t.Text += (++frameNumber % 2 == 0 ? "甲" : "乙");
                return frame;
            } };
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Changing content authorized an action");
        });
        Case("a missing exact title during body loading resets rather than carrying readiness across pages", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "异步活动", false, false);
            item.New = true; item.Button = null; item.InformationBody = true;
            int frameNumber = 0;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (frame.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480) && ++frameNumber % 3 == 0)
                    frame.Page.Texts.RemoveAll(t => t.Text == item.Name && t.X >= 480);
                return frame;
            } };
            Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Lost-title frames preserved previous readiness");
        });
        Case("an independent unsupported claim in the middle of the body cannot count as information", delegate {
            foreach (string label in new[] { "立即领取", "领取奖励", "一键领取", "键领取" })
            {
                var ui = new FakeUi(); Activity item = Add(ui, "中部活动", false, false);
                item.New = true; item.ClearMarkersOnOpen = true; item.Button = label; item.ButtonY = 500; item.InformationBody = true;
                Reject(ui, "未识别或未确认"); Require(item.Clicks == 0, "Clicked an unsupported middle-page control");
            }
        });
        Case("descriptive claim words and already-claimed status are not standalone unsupported buttons", delegate {
            foreach (string description in new[] { "50级侠士可直接领取可交互背部挂件", "50级的侠士可每日签到领奖，共14次。", "气运满时，抽签必得鸿运", "已领取" })
            {
                var inner = new FakeUi(); Activity item = Add(inner, "活动说明", false, false);
                item.New = true; item.Button = null; item.InformationBody = true;
                var ui = new ProbeUi(inner) { Filter = frame => {
                    if (frame.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480))
                        frame.Page.Texts.Add(new BjxLoginText { Text = description, X = 1394, Y = 321, Width = 470, Height = 34, Window = 7 });
                    return frame;
                } };
                BjxSignInFlow.Run(ui, 180); Require(item.Clicks == 0, "Read-only explanation performed input");
            }
        });
        Case("a uniquely mapped notification during another label's occlusion is remembered at its current coordinate", delegate {
            var inner = new FakeUi(); Activity a = Add(inner, "通知甲", true, false), b = Add(inner, "通知乙", true, false);
            a.New = true; a.ClearMarkersOnOpen = true;
            int recoveryFrames = 0;
            var ui = new ProbeUi(inner);
            ui.Filter = frame => {
                if (inner.Messages.Any(m => m.Contains("连续两帧确认每日")) && !inner.Actions.Contains("click:通知甲"))
                {
                    recoveryFrames++;
                    if (recoveryFrames <= 2) frame.Page.Texts.RemoveAll(t => t.Text == "通知甲" && t.X < 480);
                    if (recoveryFrames == 2) frame.NewBadges.Add(new BjxLoginText { Text = "新", X = 400, Y = 437, Width = 24, Height = 24, Window = 7 });
                    if (recoveryFrames >= 3)
                    {
                        b.MenuY = 480;
                        foreach (BjxLoginText t in frame.Page.Texts.Where(t => t.Text == "通知乙" && t.X < 480)) t.Y = 480;
                    }
                }
                return frame;
            };
            ui.BeforeClick = target => { if (target.Text == "通知乙") Require(target.Y == 480 && ui.Latest.Page.Texts.Contains(target), "Used a stale occlusion-frame coordinate"); };
            BjxSignInFlow.Run(ui, 180);
            Require(a.Clicks == 1 && b.Clicks == 1 && inner.Actions.Count(v => v == "click:通知乙") == 1, "Lost the mapped middle-frame notice while another label recovered");
        });
        Case("a notification seen during occlusion cannot vanish from the viewport and produce whole-run success", delegate {
            var inner = new FakeUi(); Activity a = Add(inner, "通知甲", true, false), b = Add(inner, "通知乙", true, false);
            a.New = true; a.ClearMarkersOnOpen = true;
            int recoveryFrames = 0;
            var ui = new ProbeUi(inner) { Filter = frame => {
                if (inner.Messages.Any(m => m.Contains("连续两帧确认每日")))
                {
                    recoveryFrames++;
                    if (recoveryFrames <= 2) frame.Page.Texts.RemoveAll(t => t.Text == "通知甲" && t.X < 480);
                    if (recoveryFrames == 2) frame.NewBadges.Add(new BjxLoginText { Text = "新", X = 400, Y = 437, Width = 24, Height = 24, Window = 7 });
                    if (recoveryFrames >= 3) frame.Page.Texts.RemoveAll(t => t.Text == "通知乙" && t.X < 480);
                }
                return frame;
            } };
            Reject(ui, "菜单通知"); Require(b.Clicks == 0, "Clicked a notification that no longer had a visible label");
        });
        Case("opening the Hall can wait for a slow capture that verifies the page", delegate {
            var inner = new FakeUi();
            bool delayed = false;
            var ui = new ProbeUi(inner) { CaptureCost = () => {
                if (delayed || !inner.Actions.Contains("click:花萼楼")) return 0;
                delayed = true;
                return 9500;
            }};
            BjxSignInFlow.Run(ui, 180);
            Require(delayed && inner.Actions.Contains("escape"), "Opening the Hall did not recover from the slow capture");
        });
        Case("a moving first scroll frame can settle on two slow matching frames", delegate {
            var inner = new FakeUi();
            int frames = 0;
            Func<bool> firstScroll = () => inner.Actions.Count(action => action.StartsWith("scroll:")) == 1;
            var ui = new ProbeUi(inner) {
                CaptureCost = () => firstScroll() ? 3400 : 0,
                Filter = frame => {
                    if (firstScroll() && ++frames == 1)
                        foreach (BjxLoginText label in frame.Page.Texts.Where(t => t.X >= 180 && t.X < 480 && t.Y >= 120))
                            label.Y += 42;
                    return frame;
                },
            };
            BjxSignInFlow.Run(ui, 180);
            Require(frames >= 3 && inner.Actions.Contains("escape"), "The moving frame was not replaced by two matching observations");
        });
        Case("slow capture cannot authorize a scroll result after its twenty-second deadline", delegate {
            var inner = new FakeUi();
            var ui = new ProbeUi(inner) { CaptureCost = () => inner.Actions.Contains("scroll:up") ? 10800 : 0 };
            Reject(ui, "20 秒");
            Require(inner.Actions.Last() == "scroll:up" && inner.Actions.Count(v => v.StartsWith("scroll:")) == 1,
                "A late stable frame authorized another action");
        });
        Case("waiting for Hall during scroll cannot refresh the outer twenty-second budget", delegate {
            var inner = new FakeUi(); int waitingFrames = 0;
            var ui = new ProbeUi(inner) {
                CaptureCost = () => inner.Actions.Contains("scroll:up") ? 5700 : 0,
                Filter = frame => {
                    if (inner.Actions.Contains("scroll:up") && ++waitingFrames <= 2) frame.Page.Texts.RemoveAll(t => t.Text == "花萼楼");
                    return frame;
                }
            };
            Reject(ui, "20 秒"); Require(inner.Actions.Count(v => v.StartsWith("scroll:")) == 1, "Nested Hall wait renewed the scroll deadline");
        });
        Case("observed Luoyang punctuation split rows and footer box jitter preserve the loaded body identity", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "洛阳之战", false, false); item.New = true; item.Button = null; int frames = 0;
            var ui = new ProbeUi(inner) { Filter = f => {
                if (!f.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480)) return f;
                int variant = frames++ % 3;
                if (variant == 1) { PublicText(f, "洛城烽火兵戈起，", 1366, 216, 228, 36); PublicText(f, "四门奇袭定乾坤", 1596, 212, 220, 36); }
                else PublicText(f, "洛城烽火兵戈起，四门奇袭定乾坤" + (variant == 2 ? "," : ""), 1366, 216, 438, 36);
                PublicText(f, "全新团队秘境震撼来袭，设10人普通、", 1366, 285, 470, 34);
                PublicText(f, "25人普通、25人英雄三重难度。五大首", 1364, 317, 502, 34);
                PublicText(f, "领坐镇，险象环生。", 1364, 347, 254, 44);
                PublicText(f, "跨服观战同步开放，邀侠士夜袭洛城" + (variant == 0 ? "" : "，"), 1366, 420, 468, 34);
                PublicText(f, "共挽社稷危局。", 1362, 450, 196, 40);
                PublicText(f, "大阳津", 846, variant == 0 ? 1002 : 998, 98, 36);
                PublicText(f, "昊渊极", 1182, variant == 0 ? 998 : 1002, 98, 38);
                PublicText(f, "南山马场", 1518, 1000, 126, 34);
                return f;
            }};
            BjxSignInFlow.Run(ui, 180); Require(item.Clicks == 0 && frames >= 5, "Loaded body was not observed over the stable interval");
        });
        Case("new claim controls appearing while a punctuation-normalized body settles still take precedence", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "活动说明", true, false); item.New = true; item.InformationBody = true; item.Button = "点击领取"; int frames = 0;
            var ui = new ProbeUi(inner) { Filter = f => {
                if (f.Page.Texts.Any(t => t.Text == item.Name && t.X >= 480) && ++frames < 4) { f.Page.Texts.RemoveAll(t => t.Text == "点击领取"); f.GoldButtons.Clear(); }
                return f;
            }};
            BjxSignInFlow.Run(ui, 180); Require(item.Clicks == 1, "Ready body hid a late free claim");
        });
        foreach (string excluded in new[] { "感恩回馈", "月度充消" })
            Case("user-excluded page is viewed once and never claims even its ordinary gold button: " + excluded, delegate {
                var ui = new FakeUi(); Activity item = Add(ui, excluded, true, true); item.New = true; item.KeepRed = true;
                Run(ui);
                Require(item.Clicks == 0 && ui.Actions.Count(t => t == "click:" + excluded) == 1, "Excluded reward was claimed or its residual notice reopened");
                Require(ui.Messages.Any(t => t.Contains(excluded) && t.Contains("按要求跳过领取")), "Excluded page was reported as claimed instead of user-skipped");
                Require(ui.Messages.Any(t => t.Contains("本次确认领取 0 项")), "Excluded page inflated the claim count");
            });
        foreach (string excluded in new[] { "感恩回馈", "月度充消" })
            foreach (string control in new[] { "点击领取", "签到领取", "一键签到", "一键领取", "键领取", "立即领取" })
                foreach (bool gold in new[] { false, true })
                    Case("excluded page ignores claim label and color: " + excluded + "/" + control + "/" + gold, delegate {
                        var ui = new FakeUi(); Activity item = Add(ui, excluded, gold, true);
                        item.Button = control; item.New = true; item.KeepRed = true; item.DisabledBatch = !gold;
                        Run(ui);
                        Require(item.Clicks == 0 && ui.Actions.Count(t => t == "click:" + excluded) == 1, "Excluded control was used or revisited");
                        Require(ui.Messages.Any(t => t.Contains("本次确认领取 0 项")), "Excluded control increased reward count");
                    });
        foreach (string excluded in new[] { "感恩回馈", "月度充消" })
        {
            Case("excluded page does not depend on consumption tier or completion state: " + excluded, delegate {
                var inner = new FakeUi(); Activity item = Add(inner, excluded, true, true);
                item.New = true; item.Button = "一键领取"; item.DisabledBatch = true; item.AdditionalUnknown = "领取奖励";
                var ui = new ProbeUi(inner) { Filter = f => {
                    if (f.Page.Texts.Any(t => t.Text == excluded && t.X >= 480))
                    {
                        PublicText(f, "充时消费314元", 1438, 268, 192, 33);
                        PublicText(f, "可领取", 724, 754, 100, 36);
                        PublicText(f, "已领取", 1060, 754, 100, 36);
                    }
                    return f;
                }};
                BjxSignInFlow.Run(ui, 180);
                Require(item.Clicks == 0 && inner.Messages.Any(t => t.Contains("按要求跳过领取")), "State or contradictory color bypassed exclusion");
            });
            foreach (bool absent in new[] { false, true })
                Case("excluded menu still requires its actual content title: " + excluded + "/" + absent, delegate {
                    var ui = new FakeUi(); Activity item = Add(ui, excluded, true, true);
                    item.HideTitle = absent; item.ContentTitle = absent ? null : "其他活动";
                    Reject(ui, "未确认目标活动");
                    Require(item.Clicks == 0 && !ui.Messages.Any(t => t.Contains("按要求跳过领取")), "Unconfirmed page was declared excluded successfully");
                });
            Case("an old free confirmation cannot override an already confirmed excluded title: " + excluded, delegate {
                var inner = new FakeUi(); Activity item = Add(inner, excluded, true, true);
                var ui = new ProbeUi(inner) { Filter = f => {
                    if (f.Page.Texts.Any(t => t.Text == excluded && t.X >= 480))
                    {
                        PublicText(f, "你确定立即领取奖励吗？", 796, 524, 316, 33);
                        PublicText(f, "取消", 772, 768, 78, 45); PublicText(f, "确认", 1072, 768, 76, 45);
                    }
                    return f;
                }};
                BjxSignInFlow.Run(ui, 180);
                Require(item.Clicks == 0 && !inner.Actions.Contains("click:确认"), "Old confirmation path survived exclusion");
            });
        }
        Case("excluded pages do not change normal reward handling or inflate its count", delegate {
            var ui = new FakeUi(); Activity first = Add(ui, "感恩回馈", true, true), second = Add(ui, "月度充消", true, true);
            Activity normal = Add(ui, "同歌万重山", true, true); normal.Popup = true;
            Run(ui);
            Require(first.Clicks == 0 && second.Clicks == 0 && normal.Clicks == 1 && normal.CloseAttempts > 0, "Exclusion affected ordinary rewards");
            Require(ui.Messages.Any(t => t.Contains("本次确认领取 1 项")), "Excluded views were counted as claims");
        });
        Case("an initial old free-confirmation dialog remains untrusted and receives no input", delegate {
            var inner = new FakeUi(); var ui = new ProbeUi(inner) { Filter = f => {
                f.Page.Texts.Clear(); PublicText(f, "你确定立即领取奖励吗？", 796, 524, 316, 33);
                PublicText(f, "取消", 772, 768, 78, 45); PublicText(f, "确认", 1072, 768, 76, 45);
                return f;
            }};
            Reject(ui, "主界面"); Require(inner.Actions.Count == 0, "Standalone old dialog was confirmed");
        });
        Case("an unsupported confirmation after an ordinary claim still waits finitely without confirmation", delegate {
            var inner = new FakeUi(); Activity item = Add(inner, "普通活动", true, true); item.NoFeedback = true;
            var ui = new ProbeUi(inner) { Filter = f => {
                if (item.Clicks > 0)
                {
                    f.Page.Texts.Clear(); PublicText(f, "你确定立即领取奖励吗？", 796, 524, 316, 33);
                    PublicText(f, "取消", 772, 768, 78, 45); PublicText(f, "确认", 1072, 768, 76, 45);
                }
                return f;
            }};
            Reject(ui, "没有确认反馈"); Require(item.Clicks == 1 && !inner.Actions.Contains("click:确认"), "Removed batch dialog behavior leaked into ordinary claims");
        });
        if (failures.Count > 0) throw new InvalidOperationException(String.Join("\n", failures.ToArray()));
        return "PASS: " + checks + " sign-in flow scenarios; synthetic frames only; no native UI or private data.";
    }
}
'@
Set-Content -LiteralPath $sourcePath -Value $source -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $sandbox 'signin-flow-test.dll'
$compilerArgs = @('/nologo', '/target:library', '/langversion:5', '/codepage:65001', ('/out:' + $output),
    (Join-Path $PSScriptRoot 'bjx-accounts.cs'), (Join-Path $PSScriptRoot 'bjx-login-flow.cs'),
    (Join-Path $PSScriptRoot 'bjx-signin-flow.cs'), $sourcePath)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw '签到状态机未通过 C# 5 编译。' }
$assembly = [Reflection.Assembly]::LoadFile($output)
$result = $assembly.GetType('SignInFlowCases', $true).GetMethod('RunAll').Invoke($null, @())
Write-Output $result

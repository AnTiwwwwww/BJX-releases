# Fast-forwarded, fabricated UI frames: no Maa, game process, keyboard or account file.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $project ('debug/login-flow-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox | Out-Null
$helperPath = Join-Path $sandbox 'LoginFlowCases.cs'
$helper = @'
using System;
using System.Collections.Generic;
using System.Linq;

public static class LoginFlowCases
{
    private static int checks;
    private static readonly List<string> failures = new List<string>();
    private static BjxAccount Account(string server)
    {
        return new BjxAccount("SENSITIVE_ACCOUNT", "SENSITIVE_PASSWORD", server, "测试角色", 2);
    }
    private sealed class Screen
    {
        internal BjxLoginFrame Frame = new BjxLoginFrame { PasswordDialog = false, Window = 7 };
        internal string NextClick;
        internal int NextAfterMilliseconds;
        internal int IgnoreClicks;
        internal bool MovingExitTarget;
        internal bool AdvanceAfterAccount;
        internal bool ManualConsent;
        internal bool ChangesWindowBeforeClick;
        internal Screen(string nextClick, params string[] text)
        {
            NextClick = nextClick;
            for (int i = 0; i < text.Length; i++)
            {
                var word = new BjxLoginText { Text = text[i], X = 10, Y = 20 + i * 40, Width = 120, Height = 30 };
                // Fabricated default HUD positions; negative cases move them explicitly.
                int marker = Array.IndexOf(new[] { "花萼楼", "行记", "背包", "菜单" }, text[i]);
                if (marker >= 0) { word.X = 1300 + marker * 140; word.Y = 25; }
                Frame.Texts.Add(word);
            }
        }
    }
    private sealed class FakeUi : IBjxLoginUi
    {
        private readonly Screen[] screens;
        private int index;
        private int elapsed;
        private int screenStarted;
        private bool cancelledAfterFill;
        internal int CancelAfterMilliseconds = int.MaxValue;
        internal bool CancelAfterAccountFill;
        internal bool CancelAfterFirstExit;
        internal int CancelOnCapture = int.MaxValue;
        internal readonly List<string> Actions = new List<string>();
        internal readonly List<int> ExitTimes = new List<int>();
        internal readonly List<int> ConnectTimes = new List<int>();
        internal readonly List<string> Messages = new List<string>();
        internal readonly List<string> FilledValues = new List<string>();
        internal int Captures;
        internal int VerificationCaptures;
        internal int ConsentCaptures;
        internal int CaptureCostAfterHallClose;
        internal FakeUi(params Screen[] values) { screens = values; }
        public DateTime Now { get { return new DateTime(2026, 11, 11, 12, 0, 0).AddMilliseconds(elapsed); } }
        public bool Cancelled { get { return cancelledAfterFill || elapsed >= CancelAfterMilliseconds || Captures >= CancelOnCapture; } }
        private Screen Current { get { return screens[index]; } }
        private void Advance()
        {
            if (index + 1 >= screens.Length) throw new InvalidOperationException("Fake UI has no next frame");
            index++;
            screenStarted = elapsed;
        }
        public BjxLoginFrame Capture()
        {
            if (Actions.Contains("click:花萼楼关闭")) elapsed += CaptureCostAfterHallClose;
            if (Current.NextAfterMilliseconds > 0 && elapsed - screenStarted >= Current.NextAfterMilliseconds) Advance();
            Captures++;
            if (Current.MovingExitTarget)
            {
                BjxLoginText exit = Current.Frame.Texts.Single(t => t.Text == "退出");
                exit.X = Captures % 2 == 0 ? 200 : 400;
            }
            if (Current.Frame.Has("安全验证|短信验证码|拖动滑块")) VerificationCaptures++;
            if (Current.ManualConsent) ConsentCaptures++;
            return Current.Frame;
        }
        public void Click(BjxLoginText target)
        {
            if (Current.ManualConsent) throw new InvalidOperationException("Clicked during manual agreement consent");
            if (Current.Frame.Has("安全验证|短信验证码|拖动滑块")) throw new InvalidOperationException("Clicked during manual verification");
            if (Current.ChangesWindowBeforeClick)
            {
                Advance();
                throw new BjxLoginWindowChangedException();
            }
            if (target.Text == "公告关闭" && (target.X != 1725 || target.Y != 95 || target.Width != 52 || target.Height != 55))
                throw new InvalidOperationException("Announcement close target differs from the captured X button");
            if (target.Text == "选服页关闭" && (target.X != 1817 || target.Y != 18 || target.Width != 60 || target.Height != 55))
                throw new InvalidOperationException("Server-page close target differs from the captured X button");
            if (target.Text == "返回登录页" && (target.X != 1817 || target.Y != 18 || target.Width != 65 || target.Height != 60))
                throw new InvalidOperationException("Character-page back target differs from the captured button");
            if (target.Text == "关闭游戏设置" && (target.X != 1817 || target.Y != 18 || target.Width != 60 || target.Height != 55))
                throw new InvalidOperationException("Settings-page close target differs from the captured X button");
            if (target.Text == "花萼楼关闭" && (target.X != 1817 || target.Y != 18 || target.Width != 56 || target.Height != 54 || target.Window != Current.Frame.Window))
                throw new InvalidOperationException("Activity Hall close target is outside the captured X or bound to another window");
            Actions.Add("click:" + target.Text);
            if (Current.NextClick != target.Text) throw new InvalidOperationException("Unexpected UI action: " + target.Text);
            if (target.Text == "登录游戏") ConnectTimes.Add(elapsed);
            if (target.Text == "退出")
            {
                ExitTimes.Add(elapsed);
                if (CancelAfterFirstExit) CancelAfterMilliseconds = elapsed + 500;
            }
            if (Current.IgnoreClicks > 0) { Current.IgnoreClicks--; return; }
            Advance();
        }
        public void Fill(BjxLoginText target, string value)
        {
            if (Current.ManualConsent) throw new InvalidOperationException("Filled during manual agreement consent");
            if (Current.Frame.Has("安全验证|短信验证码|拖动滑块")) throw new InvalidOperationException("Filled during manual verification");
            Actions.Add("fill:" + target.Text);
            FilledValues.Add(value);
            if (target.Text == "账号")
            {
                if (CancelAfterAccountFill) cancelledAfterFill = true;
                if (Current.AdvanceAfterAccount) Advance();
            }
        }
        public void Escape()
        {
            if (Current.ManualConsent) throw new InvalidOperationException("Pressed Escape during manual agreement consent");
            Actions.Add("escape");
            if (Current.NextClick != "<escape>") throw new InvalidOperationException("Unexpected Escape action");
            Advance();
        }
        public void Delay(int milliseconds) { elapsed += milliseconds; }
        public void Log(string message)
        {
            if (message.Contains("SENSITIVE_ACCOUNT") || message.Contains("SENSITIVE_PASSWORD"))
                throw new InvalidOperationException("Credential appeared in a log message");
            Messages.Add(message);
        }
    }
    private static Screen Login() { return new Screen("登录", "账号", "密码", "登录"); }
    // Public OCR from debug/login-consent/fixture.png, captured 2026-11-13; no account data.
    private static Screen Consent()
    {
        var page = new Screen(null) { ManualConsent = true };
        page.Frame.Texts.Add(new BjxLoginText { Text = "请您阅读并同意《金山网络用户协议》和《金山软件隐私政策》", X = 760, Y = 500, Width = 392, Height = 20, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "不同意", X = 812, Y = 565, Width = 74, Height = 30, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "同意", X = 1020, Y = 565, Width = 66, Height = 28, Window = 7 });
        return page;
    }
    private static Screen Server() { return new Screen("测试一区", "选择服务器", "测试一区"); }
    private static Screen RosterSuggestion()
    {
        var page = new Screen("取消");
        page.Frame.Texts.Add(new BjxLoginText { Text="当前侠缘配置可能不是最佳配置，是否自动配置为最佳配置？", X=556,Y=502,Width=796,Height=34,Window=7 });
        page.Frame.Texts.Add(new BjxLoginText { Text="取消",X=770,Y=768,Width=80,Height=45,Window=7 });
        page.Frame.Texts.Add(new BjxLoginText { Text="确认",X=1070,Y=768,Width=78,Height=45,Window=7 });
        return page;
    }
    private static Screen Promotion(string[] title, string footer = "点击空白区域以继续")
    {
        var page = new Screen(footer);
        // Public UI boxes from the 1920x1080 MAS log on 2026-11-30.
        foreach (string part in title)
        {
            int[] box;
            switch (part)
            {
                case "热点推送": box = new[] { 200, 65, 296, 113 }; break;
                case "热": box = new[] { 206, 73, 98, 77 }; break;
                case "点": box = new[] { 274, 103, 82, 53 }; break;
                case "点推送": box = new[] { 262, 83, 238, 93 }; break;
                case "热点": box = new[] { 202, 67, 154, 99 }; break;
                case "推送": box = new[] { 322, 83, 176, 89 }; break;
                default: throw new ArgumentException(part);
            }
            page.Frame.Texts.Add(new BjxLoginText { Text = part, X = box[0], Y = box[1], Width = box[2], Height = box[3], Window = 7 });
        }
        page.Frame.Texts.Add(new BjxLoginText { Text = "查看详情", X = 468, Y = 782, Width = 180, Height = 47, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = footer, X = 830, Y = 978, Width = 262, Height = 34, Window = 7 });
        return page;
    }
    private static Screen WidePromotion(bool split)
    {
        // Full-screen OCR from both failed daily logins on 2026-12-04.
        var page = new Screen("点击空白区域以继续");
        if (split)
        {
            page.Frame.Texts.Add(new BjxLoginText { Text = "热", X = 210, Y = 75, Width = 94, Height = 75, Window = 7 });
            page.Frame.Texts.Add(new BjxLoginText { Text = "点推送5", X = 266, Y = 87, Width = 300, Height = 77, Window = 7 });
        }
        else page.Frame.Texts.Add(new BjxLoginText { Text = "热点推送", X = 202, Y = 67, Width = 372, Height = 113, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = page.NextClick, X = 830, Y = 976, Width = 262, Height = 34, Window = 7 });
        return page;
    }
    // Public OCR from debug/login-first-activity/fixture.png, 1920x1080; no role or account identity.
    private static Screen ActivityHall()
    {
        var page = new Screen("花萼楼关闭");
        page.Frame.Texts.Add(new BjxLoginText { Text = "花萼楼", X = 42, Y = 7, Width = 148, Height = 62, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "运营活动", X = 40, Y = 232, Width = 126, Height = 36, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "新内容", X = 52, Y = 383, Width = 100, Height = 43, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "江湖锦囊", X = 40, Y = 543, Width = 126, Height = 36, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "苍生铸世", X = 180, Y = 178, Width = 188, Height = 40, Window = 7 });
        return page;
    }
    private static Screen Character() { return new Screen("测试角色", "测试角色", "进入游戏"); }
    private static Screen Enter() { return new Screen("进入游戏", "测试角色", "进入游戏"); }
    private static Screen GameMenu() { return new Screen("退出", "花萼楼", "行记", "退出", "设置", "背包", "角色"); }
    private static Screen ReturnLogin() { return new Screen("返回登录", "花萼楼", "行记", "背包", "可以返回角色界面或登录界面", "返回角色", "返回登录"); }
    private static Screen MainFrame()
    {
        var page = new Screen(null, "花萼楼", "行记", "背包", "菜单", "测试角色");
        var name = page.Frame.Texts.Single(v => v.Text == "测试角色");
        name.X = 930; name.Y = 1005;
        return page;
    }
    private static Screen TitleFrame()
    {
        var page = new Screen("登录游戏", "登录游戏", "测试一区");
        var badge = page.Frame.Texts.Single(v => v.Text == "测试一区");
        badge.X = 800; badge.Y = 570;
        var connect = page.Frame.Texts.Single(v => v.Text == "登录游戏");
        connect.X = 869; connect.Y = 723; connect.Width = 184;
        page.Frame.TitleAgreementChecked = true;
        page.Frame.Texts.Add(new BjxLoginText { Text = "切换账号", X = 1808, Y = 170, Width = 100, Height = 40, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "退出", X = 1832, Y = 804, Width = 50, Height = 31, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "我已详细阅读并同意《用户协议》", X = 604, Y = 921, Width = 372, Height = 27, Window = 7 });
        return page;
    }
    private static Screen AccountBusy()
    {
        var page = new Screen("确认");
        page.Frame.Texts.Add(new BjxLoginText { Text = "该账号正在游戏中，请稍后再试", X = 748, Y = 522, Width = 422, Height = 33, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "确认", X = 920, Y = 768, Width = 78, Height = 45, Window = 7 });
        return page;
    }
    private static Screen[] Tail() { return new[] { Server(), Character(), Enter(), MainFrame() }; }
    private static Screen TopLeftMainFrame()
    {
        var page = MainFrame();
        page.Frame.Texts.RemoveAll(t => t.Text == "测试角色");
        // Captured alternate own-character panel; identity is fabricated for this test.
        page.Frame.Texts.Add(new BjxLoginText { Text = "测试角色", X = 206, Y = 21, Width = 80, Height = 28, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "20308/20308", X = 178, Y = 51, Width = 146, Height = 22, Window = 7 });
        page.Frame.Texts.Add(new BjxLoginText { Text = "30", X = 136, Y = 75, Width = 22, Height = 16, Window = 7 });
        return page;
    }
    private static Screen[] WithTail(params Screen[] prefix) { return prefix.Concat(Tail()).ToArray(); }
    private static void Run(FakeUi ui, string server = "测试一区", int verify = 30)
    {
        BjxLoginFlow.Run(ui, Account(server), 30, verify);
    }
    private static void Require(bool result, string label)
    {
        if (!result) throw new InvalidOperationException(label);
    }
    private static void Reject(Action action, string text)
    {
        Exception caught = null;
        try { action(); } catch (Exception error) { caught = error; }
        Require(caught != null, "Expected flow to stop");
        Require(caught.Message.Contains(text) || (text == "取消" && caught is OperationCanceledException), "Wrong stop reason: " + caught.Message);
        Require(!caught.ToString().Contains("SENSITIVE_ACCOUNT") && !caught.ToString().Contains("SENSITIVE_PASSWORD"), "Failure leaked credentials");
    }
    private static void Case(string label, Action action)
    {
        try { action(); checks++; }
        catch (Exception error) { failures.Add(label + ": " + error.Message); }
    }
    public static string RunAll()
    {
        checks = 0; failures.Clear();
        Case("periodic task reuses its current portrait, including after a promotion", delegate {
            var ui = new FakeUi(Promotion(new[]{"热点推送"}), TopLeftMainFrame());
            BjxLoginFlow.Run(ui, Account("测试一区"), 30, 30, f => BjxRoleEntry.Inspect);
            Require(ui.Actions.SequenceEqual(new[]{"click:点击空白区域以继续"}) && ui.FilledValues.Count==0, "Reauthenticated the matching current role");
        });
        Case("periodic task reuses the bottom name paired with its health bar", delegate {
            var page = MainFrame();
            var name = new BjxLoginText{Text="测试角色", X=928,Y=998,Width=76,Height=24,Window=7};
            var bar = new BjxLoginText{Text="1200/1206", X=948,Y=1026,Width=68,Height=18,Window=7};
            page.Frame.AddBottomCharacterEvidence("测试角色",new[]{name},new[]{bar});
            var ui = new FakeUi(page);
            BjxLoginFlow.Run(ui, Account("测试一区"), 30, 30, f => BjxRoleEntry.Inspect);
            Require(ui.Actions.Count==0, "Matching bottom HUD opened the menu");
        });
        Case("periodic task switches a confirmed other character or ambiguous same name", delegate {
            foreach (bool sameName in new[]{false,true})
            {
                var old = TopLeftMainFrame(); old.NextClick = "菜单";
                if (!sameName) old.Frame.Texts.Single(t=>t.Text=="测试角色").Text="另一角色";
                var ui = new FakeUi(old,GameMenu(),ReturnLogin(),Login(),Server(),Character(),Enter(),TopLeftMainFrame());
                var a = new BjxAccount("SENSITIVE_ACCOUNT","SENSITIVE_PASSWORD","测试一区","测试角色",2,sameName);
                BjxLoginFlow.Run(ui,a,30,30,f=>BjxRoleEntry.Inspect);
                Require(ui.Actions.First()=="click:菜单" && ui.Actions.Count(v=>v=="click:登录")==1 &&
                    ui.Actions.Contains("click:测试一区"),"Did not select the specified account/server exactly once");
            }
        });
        Case("periodic signed-out entry authenticates and checks the visible portrait", delegate {
            var ui = new FakeUi(Login(),Server(),Character(),Enter(),TopLeftMainFrame());
            BjxLoginFlow.Run(ui,Account("测试一区"),30,30,f=>BjxRoleEntry.Inspect);
            Require(ui.Actions.Count(v=>v=="click:登录")==1 && !ui.Actions.Contains("click:菜单"),"Unnecessary logout for signed-out task");
        });
        Case("periodic unreadable role and unverified floating name cannot authorize the task", delegate {
            var ui = new FakeUi(MainFrame());
            Reject(delegate{ BjxLoginFlow.Run(ui,Account("测试一区"),30,30,f=>BjxRoleEntry.Inspect); },"未能在本人头像");
            Require(ui.Actions.Count==0, "Unknown HUD caused navigation");
            var wrong = TopLeftMainFrame();
            wrong.Frame.Texts.Single(t=>t.Text=="测试角色").Text="另一角色";
            wrong.Frame.Texts.Add(new BjxLoginText{Text="测试角色",Window=7,X=735,Y=974,Width=62,Height=22});
            var after = new FakeUi(Login(),Server(),Character(),Enter(),wrong);
            Reject(delegate{ BjxLoginFlow.Run(after,Account("测试一区"),30,30,f=>BjxRoleEntry.Inspect); },"等待超时");
            Require(after.Actions.Count(v=>v=="click:登录")==1, "Repeated a submitted login after mismatching portrait");
        });
        Case("periodic cave recovers before resuming an already verified character", delegate {
            var ui = new FakeUi(new Screen(null));
            int observations=0;
            BjxLoginFlow.Run(ui,Account("测试一区"),30,30,f=>++observations==1 ? BjxRoleEntry.Recovering : BjxRoleEntry.TargetReady);
            Require(observations==2 && ui.Actions.Count==0, "Dropped cave resume or initiated login");
        });
        Case("conflicting HUD names cannot confirm either identity", delegate {
            var page = TopLeftMainFrame();
            page.Frame.Texts.Single(t=>t.Text=="测试角色").Text="另一角色";
            page.Frame.BottomHudCharacter="测试角色";
            var ui = new FakeUi(page);
            Reject(delegate{BjxLoginFlow.Run(ui,Account("测试一区"),30,30,f=>BjxRoleEntry.Inspect);},"未能在本人头像");
            Require(ui.Actions.Count==0,"Conflicting layouts changed the active account");
        });
        Case("periodic task checks its role behind both levels of an open system menu", delegate {
            var submenu = ReturnLogin(); submenu.NextClick="<escape>";
            var menu = GameMenu(); menu.NextClick="<escape>";
            var ui = new FakeUi(submenu,menu,TopLeftMainFrame());
            BjxLoginFlow.Run(ui,Account("测试一区"),30,30,f=>BjxRoleEntry.Inspect);
            Require(ui.Actions.SequenceEqual(new[]{"escape","escape"}),"Did not return to the HUD before choosing an account");
        });
        Case("complete login in chosen server and character", delegate {
            var ui = new FakeUi(WithTail(Login()));
            Run(ui);
            Require(ui.Actions.SequenceEqual(new[] { "fill:账号", "fill:密码", "click:登录", "click:测试一区", "click:测试角色", "click:进入游戏" }), "Wrong action order");
            Require(ui.FilledValues.SequenceEqual(new[] { "SENSITIVE_ACCOUNT", "SENSITIVE_PASSWORD" }), "Wrong credentials supplied to UI");
        });
        Case("a cold-start login popup invalidates the title click and continues from a fresh frame", delegate {
            var title = TitleFrame();
            title.Frame.Texts.Add(new BjxLoginText { Text = "登录", X = 1834, Y = 184, Width = 48, Height = 34, Window = 7 });
            title.ChangesWindowBeforeClick = true;
            var ui = new FakeUi(WithTail(title, Login()));
            Run(ui);
            Require(ui.Actions.First() == "fill:账号" && ui.Actions.Count(action => action == "click:登录") == 1,
                "An action went to the stale title page or resubmitted the password");
            Require(ui.Messages.Any(message => message.Contains("重新截图")), "Title frame was not explicitly reacquired");
        });
        Case("merged flower and travel labels request re-reading the HUD without counting as separate markers", delegate {
            var frame = new BjxLoginFrame { Window = 7 };
            var merged = new BjxLoginText { Text = "（1/5）花萼楼行记", X = 1248, Y = 63, Width = 202, Height = 28, Window = 7 };
            frame.Texts.Add(merged);
            Require(frame.NeedsHudLabelRead && !frame.Main, "Merged line must trigger local OCR only");
            merged.Y = 255;
            Require(!frame.NeedsHudLabelRead, "Merged dialogue text elsewhere triggered HUD OCR");
        });
        Case("bottom HUD crop with exact role and health restores identity verification", delegate {
            var page = MainFrame();
            page.Frame.Texts.RemoveAll(t => t.Text == "测试角色");
            var name = new BjxLoginText { Text = "测试角色", X = 930, Y = 1000, Width = 88, Height = 24, Window = 7 };
            var bar = new BjxLoginText { Text = "1206/1206", X = 916, Y = 1027, Width = 118, Height = 15, Window = 7 };
            page.Frame.AddBottomCharacterEvidence("测试角色", new[] { name }, new[] { bar });
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
            Run(ui);
            Require(ui.Messages.Any(message => message.Contains("核对角色名称")), "Valid bottom name and health did not identify the selected role");
        });
        Case("bottom name supplement rejects conflicting geometry or incomplete evidence", delegate {
            foreach (string variant in new[] { "non-main", "wrong-name", "world-name", "other-window", "duplicate", "missing-health", "invalid-health" })
            {
                var frame = MainFrame().Frame;
                frame.Texts.RemoveAll(t => t.Text == "测试角色");
                var name = new BjxLoginText { Text = "测试角色", X = 930, Y = 1000, Width = 88, Height = 24, Window = 7 };
                var bar = new BjxLoginText { Text = "1206/1206", X = 916, Y = 1027, Width = 118, Height = 15, Window = 7 };
                if (variant == "non-main") frame.Texts.Clear();
                if (variant == "wrong-name") name.Text = "其他角色";
                if (variant == "world-name") name.Y = 478;
                if (variant == "other-window") bar.Window = 8;
                if (variant == "invalid-health") bar.Text = "1500/1206";
                frame.AddBottomCharacterEvidence("测试角色", variant == "duplicate" ? new[] { name, name } : new[] { name },
                    variant == "missing-health" ? new BjxLoginText[0] : new[] { bar });
                Require(!BjxLoginFlow.OwnCharacterMatches(frame, "测试角色"), "Supplement admitted unsafe evidence: " + variant);
            }
        });
        Case("dungeon resume verifies the camp HUD and exact portrait from bounded reads", delegate {
            foreach (string variant in new[] {"match","other role","foreign exit","duplicate progress","bad health","missing menu"})
            {
                var frame = new BjxLoginFrame { Window = 7 };
                Func<string,int,int,int,int,BjxLoginText> word = (label,x,y,w,h) =>
                    new BjxLoginText { Window = 7, Text = label, X = x, Y = y, Width = w, Height = h };
                frame.Texts.Add(word("寻路至下个目标点",100,220,230,38));
                if (variant != "missing menu") frame.Texts.Add(word("菜单",1856,63,50,30));
                frame.Texts.Add(word("x通关进度3/9",90,170,182,38));
                frame.Texts.Add(word(variant == "other role" ? "其他角色" : "测试角色",222,23,75,24));
                frame.Texts.Add(word("43049761256",180,51,136,22));
                frame.Texts.Add(word("50",134,75,24,16));
                frame.RecheckDungeonResume("测试角色", (x,y,w,h) => {
                    var hit = x == 1620 ? word("退出",1636,65,42,23) : x == 73 ? word("通关进度3/9",94,176,173,27) :
                        word(variant == "bad health" ? "71000/61256" : "43049/61256",183,52,131,17);
                    if (variant == "foreign exit" && x == 1620) hit.Window = 8;
                    return variant == "duplicate progress" && x == 73 ? new[] {hit,hit} : new[] {hit};
                });
                Require((frame.DungeonHud && BjxLoginFlow.OwnCharacterMatches(frame,"测试角色")) == (variant == "match"),
                    "Camp resume evidence: " + variant);
            }
        });
        Case("recover party tabs hidden by the camp landscape", delegate {
            foreach (var mode in new[]{"match","middle tab only","wrong window","wrong button","missing anchor"})
            {
                var f=new BjxLoginFrame{Window=7};
                f.Texts.Add(new BjxLoginText{Text="退出",X=1630,Y=63,Width=54,Height=30,Window=7});
                if(mode=="middle tab only") f.Texts.Add(new BjxLoginText{Text="4~5",X=220,Y=180,Width=32,Height=14,Window=7});
                else if(mode!="missing anchor") f.Texts.Add(new BjxLoginText{Text="1~3",X=122,Y=176,Width=36,Height=22,Window=7});
                f.RecheckDungeonPartyTabs((x,y,w,h)=>new[]{new BjxLoginText{Text=x==103?"1~3":x==195?"4~5":"全部",
                    X=mode=="wrong button"?400:x,Y=y,Width=w,Height=h,Window=mode=="wrong window"?8:7}});
                bool complete=f.Has("^1~3$") && f.Has("^4~5$") && f.Has("^全部$");
                Require(complete==(mode=="match" || mode=="middle tab only"),"Party tab crop: "+mode);
            }
        });
        Case("switch from a dungeon party with an open target menu", delegate {
            Func<bool,Screen> scene=popup=>{
                var page=new Screen(popup?"<escape>":"菜单");
                Action<string,int,int,int,int> add=(t,x,y,w,h)=>page.Frame.Texts.Add(new BjxLoginText {
                    Text=t,Window=7,X=x,Y=y,Width=w,Height=h });
                add("旧角色",197,22,73,26); add("59000/59000",176,52,145,22);
                add("退出",1641,63,48,28); add("菜单",1848,61,52,30);
                add("0/25",32,335,38,14); add("全部",294,165,58,33);
                add("1~3",119,176,41,24); add("4~5",211,173,45,26);
                if (popup) { add("跟随",696,212,80,44); add("顶部锁定焦点",888,204,220,56); }
                return page;
            };
            var wrong=scene(true);wrong.Frame.Texts.Last(t=>t.Text=="菜单").Window=8;
            Require(wrong.Frame.DungeonSystemMenu()==null,"Foreign menu must be ignored");
            var injury=scene(false).Frame;
            injury.Texts.RemoveAll(t=>t.Text=="全部" || t.Text=="1~3" || t.Text=="4~5");
            injury.Texts.First(t=>t.Text=="59000/59000").Text="1/57106";
            injury.Texts.Add(new BjxLoginText{Window=7,Text="你可以原地疗伤或回营地休息",X=1530,Y=830,Width=362,Height=30});
            injury.Texts.Add(new BjxLoginText{Window=7,Text="原地疗伤",X=1560,Y=1017,Width=113,Height=30});
            Require(injury.DungeonSystemMenu(true)!=null && injury.DungeonSystemMenu()==null,"Injury menu is only eligible for switching roles");
            injury.Texts.Last().Window=8;
            Require(injury.DungeonSystemMenu(true)==null,"Injury proof must belong to this window");
            var same=scene(false).Frame;
            same.AddTopLeftLevelEvidence(new[]{new BjxLoginText{Text="50",Window=7,X=135,Y=76,Width=25,Height=19}});
            Require(same.DungeonSystemMenu()!=null && BjxLoginFlow.OwnPortraitMatches(same,"旧角色") &&
                !BjxLoginFlow.OwnPortraitMatches(same,"测试角色"),"Dungeon party continuation must match the own portrait");
            var ui=new FakeUi(WithTail(scene(true),scene(false),GameMenu(),ReturnLogin(),Login()));
            Run(ui);
            Require(ui.Actions.Contains("escape") && ui.Actions.Contains("click:菜单"),"Return via the game menu");
        });
        Case("account busy notice permits one delayed reconnect to the same server without another password", delegate {
            var ui = new FakeUi(Login(), Server(), TitleFrame(), AccountBusy(), TitleFrame(), Character(), Enter(), MainFrame());
            Run(ui);
            Require(ui.ConnectTimes.Count == 2 && ui.ConnectTimes[1] - ui.ConnectTimes[0] >= 12000,
                "Server connect was not retried once after the wait");
            Require(ui.FilledValues.Count == 2 && ui.Actions.Count(t => t == "click:确认") == 1 &&
                ui.Messages.Any(t => t.Contains("核对角色名称")), "Retry repeated credentials or bypassed character verification");
        });
        Case("another account busy notice stops without a second retry", delegate {
            var ui = new FakeUi(Login(), Server(), TitleFrame(), AccountBusy(), TitleFrame(), AccountBusy());
            Reject(delegate { Run(ui); }, "仍提示该账号正在游戏中");
            Require(ui.ConnectTimes.Count == 2 && ui.FilledValues.Count == 2 && ui.Actions.Count(t => t == "click:确认") == 1,
                "Repeated account busy recovery");
        });
        Case("a stale account busy notice at startup is dismissed before fresh authentication", delegate {
            var ui = new FakeUi(WithTail(AccountBusy(), Login()));
            Run(ui);
            Require(ui.Actions.Take(2).SequenceEqual(new[] { "click:确认", "fill:账号" }) && ui.FilledValues.Count == 2,
                "The stale modal was not cleared before the fresh login");
        });
        Case("account busy recovery refuses retry if the server changes", delegate {
            var changedTitle = TitleFrame();
            changedTitle.Frame.Texts.Single(t => t.Text == "测试一区").Text = "其他区";
            var ui = new FakeUi(Login(), Server(), TitleFrame(), AccountBusy(), changedTitle);
            Reject(delegate { Run(ui); }, "无法确认原区服");
            Require(ui.ConnectTimes.Count == 1, "An unconfirmed server was connected after the busy notice");
        });
        Case("selected title requires exact server, checked agreement and recognized button before connecting", delegate {
            foreach (string variant in new[] { "unchecked", "wrong server", "foreign button", "unrelated button", "missing legal text" })
            {
                var title = TitleFrame();
                if (variant == "unchecked") title.Frame.TitleAgreementChecked = false;
                if (variant == "wrong server") title.Frame.Texts.Single(t => t.Text == "测试一区").Text = "其他区·甲测试一区";
                if (variant == "foreign button") title.Frame.Texts.Single(t => t.Text == "登录游戏").Window = 8;
                if (variant == "unrelated button") title.Frame.Texts.Single(t => t.Text == "登录游戏").Y = 1000;
                if (variant == "missing legal text") title.Frame.Texts.RemoveAll(t => t.Text.Contains("我已详细阅读"));
                var ui = new FakeUi(Login(), Server(), title);
                Reject(delegate { Run(ui); }, variant == "unchecked" ? "手动协议确认等待超时" :
                    variant == "wrong server" ? "区服与账号表不符" : "等待超时");
                Require(ui.ConnectTimes.Count == 0, "Connected on unverified " + variant);
            }
            var grouped = TitleFrame().Frame;
            grouped.Texts.Single(t => t.Text == "测试一区").Text = "电信区·测试一区";
            Require(grouped.SelectedTitleServer(new[] { "测试一区" }) && grouped.SelectedTitleServer(new[] { "电信区", "测试一区" }) &&
                !grouped.SelectedTitleServer(new[] { "双线区", "测试一区" }), "Title server path matched the wrong group");
        });
        Case("cross-server online toast after connect stops without retry or confirmation", delegate {
            var toast = TitleFrame();
            var word = new BjxLoginText { Text = "该账号已经在其他区服登录", X = 788, Y = 287, Width = 346, Height = 34, Window = 7 };
            toast.Frame.Texts.Add(word);
            var ui = new FakeUi(Login(), Server(), TitleFrame(), toast);
            Reject(delegate { Run(ui); }, "已经在其他区服登录");
            Require(ui.ConnectTimes.Count == 1 && !ui.Actions.Contains("click:确认"), "Attempted to displace an existing session");
            word.Y = 960;
            Require(!toast.Frame.CrossServerOnline, "Chat became a server toast");
            word.Y = 287; word.Window = 8;
            Require(!toast.Frame.CrossServerOnline, "Accepted a toast from a different window");
            word.Window = 7; toast.Frame.PasswordDialog = true;
            Require(!toast.Frame.CrossServerOnline, "Accepted a toast on the password dialog");
        });
        Case("account busy words or buttons outside the modal cannot trigger recovery", delegate {
            var notice = AccountBusy();
            notice.Frame.Texts.Single(t => t.Text == "确认").Y = 450;
            var ui = new FakeUi(Login(), Server(), TitleFrame(), notice);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Actions.Contains("click:确认"), "Clicked an unrelated confirmation outside the busy modal");
        });
        Case("same-image portrait crops recover the exact role and level only with matching HUD evidence", delegate {
            foreach (string variant in new[] { "valid", "other name", "world", "foreign", "no health", "no main", "duplicate", "zero level", "password" })
            {
                var frame = TopLeftMainFrame().Frame;
                frame.Texts.RemoveAll(t => t.Text == "测试角色" || t.Text == "30");
                if (variant == "no health") frame.Texts.RemoveAll(t => t.Text.Contains("/"));
                if (variant == "no main") frame.Texts.RemoveAll(t => t.X > 1250);
                frame.PasswordDialog = variant == "password";
                var name = new BjxLoginText { Text = variant == "other name" ? "其他角色" : "测试角色",
                    X = variant == "world" ? 925 : 175, Y = 12, Width = 150, Height = 40, Window = variant == "foreign" ? 8 : 7 };
                var level = new BjxLoginText { Text = variant == "zero level" ? "0" : "50", X = 110, Y = 68, Width = 80, Height = 42, Window = 7 };
                frame.AddPortraitEvidence("测试角色", variant == "duplicate" ? new[] { name, name } : new[] { name }, new[] { level });
                Require(BjxLoginFlow.OwnCharacterMatches(frame, "测试角色") == (variant == "valid"), "Portrait crop result: " + variant);
            }
        });
        Case("captured top-left own-character panel verifies exact name together with health and level", delegate {
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), TopLeftMainFrame());
            Run(ui);
            Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "Alternate own-character HUD was not accepted");
        });
        Case("top-left name without a complete matching own-character panel cannot authorize login", delegate {
            foreach (string variant in new[] { "wrong-name", "missing-health", "missing-level", "wrong-health-region", "wrong-level-region", "zero-level", "invalid-health", "duplicate-health", "duplicate-name", "foreign-window" })
            {
                var page = TopLeftMainFrame();
                var name = page.Frame.Texts.Single(t => t.Text == "测试角色");
                var health = page.Frame.Texts.Single(t => t.Text == "20308/20308");
                var level = page.Frame.Texts.Single(t => t.Text == "30");
                if (variant == "wrong-name") name.Text = "其他角色";
                if (variant == "missing-health") page.Frame.Texts.Remove(health);
                if (variant == "missing-level") page.Frame.Texts.Remove(level);
                if (variant == "wrong-health-region") health.Y = 250;
                if (variant == "wrong-level-region") level.X = 450;
                if (variant == "zero-level") level.Text = "0";
                if (variant == "invalid-health") health.Text = "20308/0";
                if (variant == "duplicate-health") page.Frame.Texts.Add(health);
                if (variant == "duplicate-name") page.Frame.Texts.Add(name);
                if (variant == "foreign-window") name.Window = 8;
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
                Reject(delegate { Run(ui); }, "等待超时");
                Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Incomplete or ambiguous top-left panel passed: " + variant);
            }
        });
        Case("an alternate own-character panel still cannot substitute for authentication server and role selection", delegate {
            var ui = new FakeUi(Login(), TopLeftMainFrame());
            Reject(delegate { Run(ui); }, "尚未核实");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Alternate HUD bypassed the login stages");
        });
        Case("name and health may request more OCR but cannot establish Main or identity", delegate {
            var page = TopLeftMainFrame();
            page.Frame.Texts.RemoveAll(t => t.X >= 1250 || t.Text == "30");
            Require(page.Frame.TopLeftHudCandidate && !page.Frame.Main && !page.Frame.NeedsTopLeftLevel,
                "A partial panel must only authorize bounded label recognition");
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
            Reject(delegate { Run(ui); }, "等待超时");
        });
        Case("incoherent or password-page panels cannot request top-left OCR supplementation", delegate {
            foreach (string variant in new[] { "password", "missing-health", "duplicate-name", "duplicate-health", "foreign", "world-name", "invalid-health" })
            {
                var frame = TopLeftMainFrame().Frame;
                var name = frame.Texts.Single(t => t.Text == "测试角色");
                var health = frame.Texts.Single(t => t.Text == "20308/20308");
                if (variant == "password") frame.PasswordDialog = true;
                if (variant == "missing-health") frame.Texts.Remove(health);
                if (variant == "duplicate-name") frame.Texts.Add(name);
                if (variant == "duplicate-health") frame.Texts.Add(health);
                if (variant == "foreign") health.Window = 8;
                if (variant == "world-name") name.Y = 400;
                if (variant == "invalid-health") health.Text = "20308/0";
                Require(!frame.TopLeftHudCandidate, "Invalid partial panel admitted: " + variant);
            }
        });
        Case("same-image unique bounded level completes a positively established HUD", delegate {
            var page = TopLeftMainFrame();
            var level = page.Frame.Texts.Single(t => t.Text == "30");
            page.Frame.Texts.Remove(level);
            page.Frame.Texts.Add(new BjxLoginText {Text="管",Window=7,X=149,Y=81,Width=5,Height=5});
            Require(page.Frame.NeedsTopLeftLevel, "Missing level did not request local recognition");
            page.Frame.AddTopLeftLevelEvidence(new[] { level });
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
            Run(ui);
            Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "Valid supplemental level did not restore identity verification");
        });
        Case("ambiguous invalid or foreign ROI levels never establish identity", delegate {
            foreach (string variant in new[] { "duplicate", "foreign", "outside", "zero", "decimal", "missing" })
            {
                var page = TopLeftMainFrame();
                var level = page.Frame.Texts.Single(t => t.Text == "30");
                page.Frame.Texts.Remove(level);
                if (variant == "foreign") level.Window = 8;
                if (variant == "outside") level.X = 180;
                if (variant == "zero") level.Text = "0";
                if (variant == "decimal") level.Text = "3.0";
                page.Frame.AddTopLeftLevelEvidence(variant == "missing" ? new BjxLoginText[0] :
                    variant == "duplicate" ? new[] { level, level } : new[] { level });
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
                Reject(delegate { Run(ui); }, "等待超时");
            }
        });
        Case("local level recognition never replaces conflicting existing full-frame evidence", delegate {
            var page = TopLeftMainFrame();
            page.Frame.Texts.Single(t => t.Text == "30").Text = "0";
            page.Frame.AddTopLeftLevelEvidence(new[] {
                new BjxLoginText { Text = "30", X = 133, Y = 74, Width = 24, Height = 18, Window = 7 }
            });
            Require(!page.Frame.Texts.Any(t => t.Text == "30"), "Supplement hid a conflicting full-frame result");
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
            Reject(delegate { Run(ui); }, "等待超时");
        });
        Case("supplemental level does not relax exact CSV character matching", delegate {
            var page = TopLeftMainFrame();
            page.Frame.Texts.Single(t => t.Text == "测试角色").Text = "其他角色";
            var level = page.Frame.Texts.Single(t => t.Text == "30");
            page.Frame.Texts.Remove(level);
            page.Frame.AddTopLeftLevelEvidence(new[] { level });
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page);
            Reject(delegate { Run(ui); }, "等待超时");
        });
        Case("crowded city keeps two HUD anchors and recovers the third from the same flower label", delegate {
            var frame = TopLeftMainFrame().Frame;
            frame.Texts.RemoveAll(t => t.Text == "花萼楼" || t.Text == "行记");
            var bag = frame.Texts.Single(t => t.Text == "背包");
            bag.X = 1570; bag.Y = 67; bag.Width = 43; bag.Height = 27;
            var menu = frame.Texts.Single(t => t.Text == "菜单");
            menu.X = 1850; menu.Y = 65; menu.Width = 52; menu.Height = 28;
            Require(!frame.Main, "Two ordinary labels alone passed Main");
            frame.AddEnlargedFlowerEvidence(new[] { new BjxLoginText {
                Text = "花萼楼", X = 69, Y = 36, Width = 210, Height = 76, Window = 7 } });
            Require(frame.Main && frame.Texts.Count(t => t.Text == "花萼楼") == 1,
                "Missed the exact flower entry on the crowded HUD");
        });
        Case("enlarged exact flower OCR maps its observed box back into the original frame", delegate {
            var frame = MainFrame().Frame;
            frame.Texts.RemoveAll(t => t.Text == "花萼楼");
            Require(frame.Main, "Fixture needs the three independent remaining HUD markers");
            frame.AddEnlargedFlowerEvidence(new[] {
                new BjxLoginText { Text = "花萼楼", X = 59, Y = 19, Width = 221, Height = 96, Window = 7 }
            });
            var word = frame.Texts.Single(t => t.Text == "花萼楼");
            Require(word.X == 1313 && word.Y == 60 && word.Width == 75 && word.Height == 33 && word.Window == 7,
                "Enlarged coordinates were used directly or mapped outside the original crop");
        });
        Case("enhanced flower OCR cannot establish Main or run on a password dialog", delegate {
            foreach (bool password in new[] { false, true })
            {
                var frame = MainFrame().Frame;
                frame.Texts.RemoveAll(t => t.Text == "花萼楼" || (!password && t.Text == "菜单"));
                frame.PasswordDialog = password;
                frame.AddEnlargedFlowerEvidence(new[] {
                    new BjxLoginText { Text = "花萼楼", X = 60, Y = 20, Width = 220, Height = 96, Window = 7 }
                });
                Require(!frame.Texts.Any(t => t.Text == "花萼楼"), "Enhanced OCR bypassed its HUD context guard");
            }
        });
        Case("enhanced OCR rejects wrong text foreign windows and padding-only or overflowing boxes", delegate {
            foreach (string variant in new[] { "wrong-text", "foreign", "padding", "overflow", "empty" })
            {
                var frame = MainFrame().Frame;
                frame.Texts.RemoveAll(t => t.Text == "花萼楼");
                var word = new BjxLoginText { Text = "花萼楼", X = 60, Y = 20, Width = 220, Height = 96, Window = 7 };
                if (variant == "wrong-text") word.Text = "花薯楼";
                if (variant == "foreign") word.Window = 8;
                if (variant == "padding") word.Y = 0;
                if (variant == "overflow") word.Width = 300;
                if (variant == "empty") word.Height = 0;
                frame.AddEnlargedFlowerEvidence(new[] { word });
                Require(!frame.Texts.Any(t => t.Text == "花萼楼"), "Unsafe enhanced result admitted: " + variant);
            }
        });
        Case("multiple exact enhanced flower matches are ambiguous and cannot supply an entry", delegate {
            var frame = MainFrame().Frame;
            frame.Texts.RemoveAll(t => t.Text == "花萼楼");
            var word = new BjxLoginText { Text = "花萼楼", X = 60, Y = 20, Width = 220, Height = 96, Window = 7 };
            frame.AddEnlargedFlowerEvidence(new[] { word, word });
            Require(!frame.Texts.Any(t => t.Text == "花萼楼"), "Ambiguous enhanced match supplied an input target");
        });
        Case("enhanced OCR never duplicates or replaces an existing full-frame flower entry", delegate {
            var frame = MainFrame().Frame;
            var original = frame.Texts.Single(t => t.Text == "花萼楼");
            frame.AddEnlargedFlowerEvidence(new[] {
                new BjxLoginText { Text = "花萼楼", X = 60, Y = 20, Width = 220, Height = 96, Window = 7 }
            });
            Require(Object.ReferenceEquals(frame.Texts.Single(t => t.Text == "花萼楼"), original), "Replaced original evidence");
        });
        Case("region/server path uses both exact names", delegate {
            var ui = new FakeUi(Login(), new Screen("测试大区", "测试大区"), Server(), Character(), Enter(), MainFrame());
            Run(ui, "测试大区/测试一区");
            Require(ui.Actions.IndexOf("click:测试大区") < ui.Actions.IndexOf("click:测试一区"), "Region was skipped");
        });
        Case("main city must switch account before login", delegate {
            var ui = new FakeUi(WithTail(new Screen("菜单", "花萼楼", "行记", "菜单"), new Screen("切换账号", "切换账号"), new Screen("确定", "确定切换账号", "确定"), Login()));
            Run(ui);
            Require(ui.Actions.Take(3).SequenceEqual(new[] { "click:菜单", "click:切换账号", "click:确定" }), "Skipped account switch");
        });
        Case("switch modal may retain main-city background", delegate {
            var ui = new FakeUi(WithTail(new Screen("菜单", "花萼楼", "行记", "菜单"), new Screen("切换账号", "花萼楼", "行记", "背包", "切换账号"), new Screen("确定", "花萼楼", "行记", "背包", "确定切换账号", "确定"), Login()));
            Run(ui);
            Require(ui.Actions.Contains("click:确定"), "Did not confirm account switch");
        });
        Case("wrong password is submitted once only", delegate {
            var ui = new FakeUi(Login(), new Screen("登录", "账号或密码错误", "账号", "密码", "登录"));
            Reject(delegate { Run(ui); }, "登录失败");
            Require(ui.Actions.Count(v => v == "click:登录") == 1 && ui.FilledValues.Count == 2, "Retried invalid credentials");
        });
        Case("manual verification pauses without clicking and resumes", delegate {
            var verification = new Screen(null, "安全验证", "短信验证码", "确定") { NextAfterMilliseconds = 4000 };
            var ui = new FakeUi(WithTail(Login(), verification));
            Run(ui);
            Require(ui.VerificationCaptures >= 2, "Did not wait for manual verification");
            Require(ui.Actions.Count(v => v == "click:登录") == 1, "Resubmitted credentials after verification");
        });
        Case("manual verification time does not consume ordinary timeout", delegate {
            var verification = new Screen(null, "安全验证") { NextAfterMilliseconds = 35000 };
            var ui = new FakeUi(WithTail(Login(), verification));
            Run(ui, "测试一区", 40);
        });
        Case("manual verification has a finite timeout", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "安全验证", "确定"));
            Reject(delegate { Run(ui); }, "手动验证等待超时");
            Require(ui.Actions.SequenceEqual(new[] { "fill:账号", "fill:密码", "click:登录" }), "Acted on the verification screen");
        });
        Case("owned SDK protocol window waits for a manual decision even when it supplies no OCR", delegate {
            var popup = new Screen(null) { ManualConsent = true, NextAfterMilliseconds = 34500 };
            popup.Frame.ProtocolDialog = true;
            var ui = new FakeUi(WithTail(popup, Login()));
            Run(ui, verify: 60);
            Require(ui.ConsentCaptures > 10 && ui.Messages.Count(v => v.Contains("等待手动确认用户协议")) == 1 &&
                ui.Messages.Any(v => v.Contains("核对角色名称")), "Owned protocol dialog did not pause and resume");
        });
        Case("captured agreement page waits for manual consent and preserves the ordinary login budget", delegate {
            var consent = Consent(); consent.NextAfterMilliseconds = 35000;
            var ui = new FakeUi(WithTail(Login(), consent));
            Run(ui, "测试一区", 40);
            Require(ui.ConsentCaptures >= 2 && ui.Messages.Any(v => v.Contains("等待手动确认用户协议")), "Did not identify the captured consent dialog");
            Require(ui.Actions.Count(v => v == "click:登录") == 1 && ui.FilledValues.Count == 2, "Manual consent repeated authentication");
            Require(ui.Messages.Any(v => v.Contains("协议确认页面已消失")), "Did not report consent-page disappearance");
        });
        Case("unhandled agreement consent has an explicit manual-wait timeout", delegate {
            var ui = new FakeUi(Login(), Consent());
            Reject(delegate { Run(ui); }, "手动协议确认等待超时");
            Require(ui.Actions.SequenceEqual(new[] { "fill:账号", "fill:密码", "click:登录" }), "Acted on an unconfirmed legal choice");
        });
        Case("cancelling agreement consent performs no further input", delegate {
            var ui = new FakeUi(Login(), Consent()) { CancelAfterMilliseconds = 2500 };
            Reject(delegate { Run(ui); }, "手动协议确认等待已取消");
            Require(ui.ConsentCaptures > 0 && ui.Actions.Count == 3, "Input occurred after cancelling consent");
            Require(ui.Messages.Any(v => v.Contains("等待手动确认用户协议")), "Cancellation happened in an unidentified screen loop");
        });
        Case("consent shown before authentication blocks background password fields until a person handles it", delegate {
            var consent = Consent(); consent.NextAfterMilliseconds = 35000;
            consent.Frame.Texts.AddRange(Login().Frame.Texts);
            var ui = new FakeUi(WithTail(consent, Login()));
            Run(ui, "测试一区", 40);
            Require(ui.ConsentCaptures > 0 && ui.FilledValues.Count == 2, "Did not wait before filling authentication");
        });
        Case("verification followed by consent resumes without spending either manual wait on page loading", delegate {
            var verification = new Screen(null, "安全验证") { NextAfterMilliseconds = 18000 };
            var consent = Consent(); consent.NextAfterMilliseconds = 18000;
            var ui = new FakeUi(WithTail(Login(), verification, consent));
            Run(ui, "测试一区", 40);
            Require(ui.VerificationCaptures > 0 && ui.ConsentCaptures > 0 && ui.Actions.Count(v => v == "click:登录") == 1,
                "Lost authentication state when the type of manual step changed");
        });
        Case("switching from verification to consent does not reset the continuous manual-wait limit", delegate {
            var verification = new Screen(null, "安全验证") { NextAfterMilliseconds = 21000 };
            var consent = Consent(); consent.NextAfterMilliseconds = 21000;
            var ui = new FakeUi(WithTail(Login(), verification, consent));
            Reject(delegate { Run(ui); }, "手动协议确认等待超时");
            Require(ui.Now < new DateTime(2026, 11, 11, 12, 0, 36), "Manual wait reset when its screen type changed");
        });
        Case("consent followed by verification also retains the same manual-wait limit", delegate {
            var consent = Consent(); consent.NextAfterMilliseconds = 21000;
            var verification = new Screen(null, "短信验证码") { NextAfterMilliseconds = 21000 };
            var ui = new FakeUi(WithTail(Login(), consent, verification));
            Reject(delegate { Run(ui); }, "手动验证等待超时");
            Require(ui.Now < new DateTime(2026, 11, 11, 12, 0, 36), "Consent time disappeared from the manual-wait bound");
        });
        Case("declining consent then returning to the password page never resubmits automatically", delegate {
            var consent = Consent(); consent.NextAfterMilliseconds = 2000;
            var ui = new FakeUi(Login(), consent, Login());
            Reject(delegate { Run(ui); }, "登录页面等待超时");
            Require(ui.Messages.Any(v => v.Contains("协议确认页面已消失")) && ui.FilledValues.Count == 2 &&
                ui.Actions.Count(v => v == "click:登录") == 1, "Interpreted a disappeared consent page as permission to resubmit");
        });
        Case("consent detection requires the exact complete two-agreement anchor and both unique choices", delegate {
            foreach (string missing in new[] { "同意", "不同意", "anchor", "wrong-agreement", "article-prefix", "duplicate" })
            {
                var consent = Consent();
                if (missing == "同意" || missing == "不同意") consent.Frame.Texts.RemoveAll(t => t.Text == missing);
                else if (missing == "anchor") consent.Frame.Texts.RemoveAt(0);
                else if (missing == "wrong-agreement") consent.Frame.Texts[0].Text = "请您阅读并同意《其他用户协议》和《金山软件隐私政策》";
                else if (missing == "article-prefix") consent.Frame.Texts[0].Text = "帮助说明：" + consent.Frame.Texts[0].Text;
                else consent.Frame.Texts.Add(new BjxLoginText { Text = "同意", X = 1100, Y = 565, Width = 66, Height = 28 });
                var ui = new FakeUi(consent);
                Reject(delegate { Run(ui, "测试一区", 40); }, "登录页面等待超时");
                Require(!ui.Messages.Any(v => v.Contains("等待手动确认用户协议")) && ui.Actions.Count == 0, "Partial or unrelated consent text opened a manual-consent gate");
            }
        });
        Case("article text outside the captured dialog layout cannot become a consent prompt", delegate {
            var article = Consent();
            foreach (var text in article.Frame.Texts) { text.X -= 600; text.Y -= 400; }
            var ui = new FakeUi(article);
            Reject(delegate { Run(ui, "测试一区", 40); }, "登录页面等待超时");
            Require(!ui.Messages.Any(v => v.Contains("等待手动确认用户协议")), "An article was treated as the central consent dialog");
        });
        Case("the full consent anchor cannot authorize wait when its choices are above it or reversed", delegate {
            foreach (bool reversed in new[] { false, true })
            {
                var consent = Consent();
                if (reversed) { consent.Frame.Texts[1].X = 1020; consent.Frame.Texts[2].X = 812; }
                else { consent.Frame.Texts[1].Y = 450; consent.Frame.Texts[2].Y = 450; }
                var ui = new FakeUi(consent);
                Reject(delegate { Run(ui, "测试一区", 40); }, "登录页面等待超时");
                Require(!ui.Messages.Any(v => v.Contains("等待手动确认用户协议")), "Unrelated same-word buttons matched the consent dialog");
            }
        });
        Case("cancel before first frame sends no input", delegate {
            var ui = new FakeUi(Login()) { CancelAfterMilliseconds = 0 };
            Reject(delegate { Run(ui); }, "取消");
            Require(ui.Captures == 0 && ui.Actions.Count == 0, "Acted after cancellation");
        });
        Case("cancel during manual verification sends no further input", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "拖动滑块", "确定")) { CancelAfterMilliseconds = 2000 };
            Reject(delegate { Run(ui); }, "取消");
            Require(ui.Actions.Count == 3, "Acted after cancellation");
        });
        Case("cancel during account fill must not fill password", delegate {
            var ui = new FakeUi(Login()) { CancelAfterAccountFill = true };
            Reject(delegate { Run(ui); }, "取消");
            Require(ui.Actions.SequenceEqual(new[] { "fill:账号" }), "Filled a password after cancellation");
        });
        Case("missing server never enters a character", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "其他区服", "测试角色", "进入游戏"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Actions.Contains("click:测试角色") && !ui.Actions.Contains("click:进入游戏"), "Bypassed server selection");
        });
        Case("duplicate server text blocks ambiguous click", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "测试一区", "测试一区"));
            Reject(delegate { Run(ui); }, "多个相同目标");
            Require(ui.Actions.Count == 3, "Clicked an ambiguous server");
        });
        Case("duplicate role text blocks ambiguous click", delegate {
            var ui = new FakeUi(Login(), Server(), new Screen(null, "测试角色", "测试角色", "进入游戏"));
            Reject(delegate { Run(ui); }, "多个相同目标");
            Require(!ui.Actions.Contains("click:进入游戏"), "Entered an ambiguous character");
        });
        Case("unknown screen times out without input", delegate {
            var ui = new FakeUi(new Screen(null, "陌生页面"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Clicked an unknown screen");
        });
        Case("password-mode link handles initial QR login", delegate {
            var ui = new FakeUi(WithTail(new Screen("密码登录", "扫码登录", "密码登录"), Login()));
            Run(ui);
            Require(ui.Actions[0] == "click:密码登录", "Did not switch from QR to password login");
        });
        Case("verified password form ignores repeated mode headings and account labels", delegate {
            var page = new Screen("登录", "密码登录", "账号登录", "账号", "账号", "忘记密码", "验证码登录", "密码", "登录");
            page.Frame.PasswordDialog = true;
            BjxLoginText button = page.Frame.Texts.Single(t => t.Text == "登录");
            button.X = 934; button.Y = 571; button.Width = 50; button.Height = 32;
            page.Frame.Texts.Add(new BjxLoginText { Text = "登录", X = 1834, Y = 184, Width = 48, Height = 34, Window = 7 });
            var ui = new FakeUi(WithTail(page));
            Run(ui);
            Require(ui.Actions.Take(3).SequenceEqual(new[] { "fill:账号输入框", "fill:密码", "click:登录" }),
                "Repeated labels overrode the verified password form");
        });
        Case("missing password field after account fill fails closed", delegate {
            var page = Login(); page.AdvanceAfterAccount = true;
            var ui = new FakeUi(page, new Screen(null, "账号", "登录"));
            Reject(delegate { Run(ui); }, "无法确认密码框");
            Require(ui.FilledValues.Count == 1 && !ui.Actions.Contains("click:登录"), "Submitted on a changed page");
        });
        Case("jump to main city cannot bypass server or role", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "花萼楼", "行记", "背包"));
            Reject(delegate { Run(ui); }, "尚未核实");
            Require(!ui.Messages.Any(v => v.Contains("已从指定区服")), "Reported success without confirming server/role");
        });
        Case("initial role page cannot enter before account is verified", delegate {
            var ui = new FakeUi(new Screen("进入游戏", "测试角色", "进入游戏"), MainFrame());
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Actions.Contains("click:进入游戏"), "Entered a role before confirming account/server");
        });
        Case("wrong character after entering world must not succeed", delegate {
            var main = MainFrame();
            main.Frame.Texts.Single(v => v.Text == "测试角色").Text = "另一个角色";
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Accepted the wrong in-world character");
        });
        Case("missing in-world character name must not succeed", delegate {
            var main = MainFrame();
            main.Frame.Texts.RemoveAll(v => v.Text == "测试角色");
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Accepted an unverified in-world character");
        });
        Case("character name outside bottom-center HUD cannot confirm identity", delegate {
            var main = MainFrame();
            var name = main.Frame.Texts.Single(v => v.Text == "测试角色");
            name.X = 10; name.Y = 140;
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Accepted a name outside the character panel");
        });
        Case("announcement needs both OCR labels then clicks the captured X", delegate {
            var ui = new FakeUi(WithTail(Login(), new Screen("公告关闭", "+ 游戏公告", "+更新日志")));
            Run(ui);
            Require(ui.Actions.Contains("click:公告关闭") && !ui.Actions.Contains("escape"), "Did not close announcement with its X button");
        });
        Case("one announcement label alone cannot trigger a fixed click", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "+ 游戏公告"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Actions.Contains("click:公告关闭"), "Clicked an unconfirmed announcement page");
        });
        Case("server ASCII role count then confirm selection and title connect", delegate {
            var ui = new FakeUi(Login(), new Screen("测试一区 (3)", "大区与服务器", "测试一区 (3)", "确认选择"),
                new Screen("确认选择", "大区与服务器", "确认选择"), TitleFrame(), Character(), Enter(), MainFrame());
            Run(ui);
            Require(ui.Actions.Contains("click:测试一区 (3)"), "Did not match the observed role-count suffix");
            Require(ui.Actions.IndexOf("click:测试一区 (3)") < ui.Actions.IndexOf("click:确认选择") &&
                ui.Actions.IndexOf("click:确认选择") < ui.Actions.IndexOf("click:登录游戏"), "Skipped server confirmation before connection");
        });
        Case("decorated server with Chinese role-count parentheses", delegate {
            var ui = new FakeUi(Login(), new Screen("+ *· 测试一区（12）", "大区与服务器", "+ *· 测试一区（12）", "确认选择"),
                new Screen("确认选择", "大区与服务器", "确认选择"), Character(), Enter(), MainFrame());
            Run(ui);
            Require(ui.Actions.Contains("click:+ *· 测试一区（12）"), "Did not accept only the observed decorations");
        });
        Case("decorated region and counted server are selected in order", delegate {
            var ui = new FakeUi(Login(), new Screen("+ 测试大区", "大区与服务器", "+ 测试大区", "确认选择"),
                new Screen("· 测试一区 (3)", "大区与服务器", "· 测试一区 (3)", "确认选择"),
                new Screen("确认选择", "大区与服务器", "确认选择"), Character(), Enter(), MainFrame());
            Run(ui, "测试大区/测试一区");
            Require(ui.Actions.IndexOf("click:+ 测试大区") < ui.Actions.IndexOf("click:· 测试一区 (3)") &&
                ui.Actions.IndexOf("click:· 测试一区 (3)") < ui.Actions.IndexOf("click:确认选择"), "Bypassed a server-path level");
        });
        Case("initial server page closes before entering account credentials", delegate {
            var initial = new Screen("选服页关闭", "大区与服务器", "测试一区 (3)", "确认选择");
            var ui = new FakeUi(WithTail(initial, Login()));
            Run(ui);
            Require(ui.Actions[0] == "click:选服页关闭" && ui.Actions[1] == "fill:账号", "Used an unverified saved session from server selection");
            Require(ui.Actions.Count(v => v == "click:测试一区") == 1, "Selected server before authentication");
        });
        Case("incomplete initial server signature cannot trigger fixed close", delegate {
            var ui = new FakeUi(new Screen(null, "大区与服务器", "测试一区 (3)"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Clicked a server-page close without both required labels");
        });
        Case("unchanged initial server page is not closed repeatedly", delegate {
            var ui = new FakeUi(new Screen("选服页关闭", "大区与服务器", "确认选择"), new Screen(null, "大区与服务器", "确认选择"));
            Reject(delegate { Run(ui); }, "无法返回账号登录页");
            Require(ui.Actions.SequenceEqual(new[] { "click:选服页关闭" }), "Retried an ineffective fixed close");
        });
        Case("near server names cannot match or authorize confirmation", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "大区与服务器", "测试一区新区 (3)", "旧测试一区（3）", "测试一区2", "确认选择"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 3 && !ui.Actions.Contains("click:确认选择"), "Clicked a near server name or skipped selection");
        });
        Case("nonnumeric server suffix is not treated as a role count", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "大区与服务器", "测试一区(联通)", "测试一区(3人)", "确认选择"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 3, "Broadened role-count matching to unrelated text");
        });
        Case("multiple same-name servers with different decorations are rejected", delegate {
            var ui = new FakeUi(Login(), new Screen(null, "大区与服务器", "测试一区", "* 测试一区 (3)", "确认选择"));
            Reject(delegate { Run(ui); }, "多个相同目标");
            Require(ui.Actions.Count == 3, "Clicked an ambiguous decorated server");
        });
        Case("initial character selection returns to login before authenticating", delegate {
            var initial = new Screen("返回登录页", "角色选择", "测试角色", "进入游戏");
            var ui = new FakeUi(WithTail(initial, Login()));
            Run(ui);
            Require(ui.Actions.Take(4).SequenceEqual(new[] { "click:返回登录页", "fill:账号", "fill:密码", "click:登录" }), "Reused the previous character session");
            Require(ui.Actions.Count(v => v == "click:进入游戏") == 1, "Entered before authenticating the requested account");
        });
        Case("unchanged initial character page stops after one back action", delegate {
            var ui = new FakeUi(new Screen("返回登录页", "角色选择", "测试角色", "进入游戏"),
                new Screen(null, "角色选择", "测试角色", "进入游戏"));
            Reject(delegate { Run(ui); }, "无法返回账号登录页");
            Require(ui.Actions.SequenceEqual(new[] { "click:返回登录页" }), "Repeated character-page navigation or entered an old character");
        });
        Case("unverified offline-scene prompt cancels before account authentication", delegate {
            var prompt = new Screen("取消", "离线场景需要下载资源", "返回默认场景", "下载资源前往", "取消");
            var initial = new Screen("返回登录页", "角色选择", "测试角色", "进入游戏");
            var ui = new FakeUi(WithTail(prompt, initial, Login()));
            Run(ui);
            Require(ui.Actions.Take(3).SequenceEqual(new[] { "click:取消", "click:返回登录页", "fill:账号" }), "Did not leave the previous account's scene prompt first");
            Require(!ui.Actions.Contains("click:返回默认场景") && !ui.Actions.Contains("click:下载资源前往"), "Entered a scene before account authentication");
        });
        Case("unverified offline-scene prompt without cancel does not enter a scene", delegate {
            var ui = new FakeUi(new Screen(null, "离线场景需要下载资源", "返回默认场景", "下载资源前往"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Accepted a default scene without a verified account");
        });
        Case("verified chosen character may return to default scene when resources are missing", delegate {
            var ui = new FakeUi(Login(), Server(), Character(), Enter(),
                new Screen("返回默认场景", "离线场景需要下载资源", "返回默认场景", "下载资源前往", "取消"), MainFrame());
            Run(ui);
            Require(ui.Actions.IndexOf("click:进入游戏") < ui.Actions.IndexOf("click:返回默认场景"), "Chose a scene before the requested character");
            Require(ui.Actions.Count(v => v == "click:返回默认场景") == 1 && !ui.Actions.Contains("click:下载资源前往"), "Retried scene selection or triggered a download");
        });
        Case("submitted credentials alone cannot authorize a default scene", delegate {
            var ui = new FakeUi(Login(), Server(), new Screen(null, "离线场景需要下载资源", "返回默认场景", "下载资源前往", "取消"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Actions.Contains("click:返回默认场景") && !ui.Actions.Contains("click:下载资源前往"), "Bypassed character verification via a scene prompt");
        });
        Case("unchanged default-scene prompt does not repeat entry", delegate {
            var ui = new FakeUi(Login(), Server(), Character(), Enter(),
                new Screen("返回默认场景", "离线场景需要下载资源", "返回默认场景", "下载资源前往"),
                new Screen(null, "离线场景需要下载资源", "返回默认场景", "下载资源前往"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count(v => v == "click:返回默认场景") == 1 && ui.Actions.Count(v => v == "click:进入游戏") == 1, "Repeated an ineffective scene-entry action");
        });
        Case("leave the chosen roster in place across login and verify the target character", delegate {
            var ui = new FakeUi(RosterSuggestion(), Login(), Server(), Character(), Enter(), RosterSuggestion(), MainFrame());
            Run(ui);
            Require(ui.Actions.Count(v => v=="click:取消")==2 && !ui.Actions.Contains("click:确认") &&
                ui.Messages.Any(v => v.Contains("核对角色名称")), "An action changed the roster or bypassed role verification");
        });
        Case("only the original game window and a unique left-hand cancel dismiss the roster suggestion", delegate {
            foreach (string issue in new[]{"window","moved","other prompt","duplicate","password"})
            {
                var page=RosterSuggestion();
                var cancel=page.Frame.Texts[1];
                if (issue=="window") cancel.Window++;
                if (issue=="moved") cancel.X+=300;
                if (issue=="other prompt") page.Frame.Texts[0].Text="是否应用其他设置？";
                if (issue=="duplicate") page.Frame.Texts.Add(cancel);
                if (issue=="password") page.Frame.PasswordDialog=true;
                Require(page.Frame.KeepCurrentRoster==null,"Unexpected click on "+issue);
            }
        });
        Case("promotion is dismissed before checking the in-world character name", delegate {
            var page = Promotion(new[] { "热点", "推送" });
            var lingering=new Screen(null) { NextAfterMilliseconds=1600 };
            lingering.Frame.Texts.AddRange(page.Frame.Texts);
            var ui = new FakeUi(Login(), Server(), Character(), Enter(),
                page, lingering, MainFrame());
            Run(ui);
            Require(ui.Actions.Last() == "click:点击空白区域以继续", "Did not dismiss the post-login promotion");
            Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "Promotion dismissal was accepted as login completion");
            Require(ui.Actions.Count(v => v == "click:点击空白区域以继续")==1 && ui.Messages.Count(v=>v.Contains("热点推送"))==1, "Repeated promotion action/log");
        });
        Case("late verified character entry leaves time to close the promotion and verify the same role", delegate {
            var beforeLogin = new Screen(null) { NextAfterMilliseconds = 19500 };
            var afterEntry = new Screen(null) { NextAfterMilliseconds = 14500 };
            var ui = new FakeUi(beforeLogin, Login(), Server(), Character(), Enter(), afterEntry,
                Promotion(new[] { "热点推送" }), MainFrame());
            Run(ui);
            Require(ui.Actions.Count(v => v == "click:进入游戏") == 1 && ui.Messages.Any(v => v.Contains("核对角色名称")),
                "Lost the confirmation budget after verified entry");
        });
        Case("MAS promotion title segmentations allow only the bottom blank-area click after entry", delegate {
            foreach (var title in new[] { new[] { "热点推送" }, new[] { "点推送", "热" }, new[] { "推送", "热", "点" } })
            {
                var page = Promotion(title);
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), page, MainFrame());
                Run(ui);
                Require(ui.Actions.Last() == "click:" + page.NextClick && ui.Messages.Any(m => m.Contains("核对角色名称")),
                    "Did not dismiss the MAS promotion and then verify the character");
            }
        });
        Case("a promotion inherited from a failed daily login is cleared before switching accounts", delegate {
            var oldHud = MainFrame(); oldHud.NextClick = "菜单";
            var ui = new FakeUi(Promotion(new[] { "热", "点推送" }), oldHud, GameMenu(), ReturnLogin(), Login(),
                Server(), Character(), Enter(), Promotion(new[] { "热点推送" }, "点击空白处即可关闭"), MainFrame());
            Run(ui);
            Require(ui.Actions.SequenceEqual(new[] { "click:点击空白区域以继续", "click:菜单", "click:退出", "click:返回登录",
                "fill:账号", "fill:密码", "click:登录", "click:测试一区", "click:测试角色", "click:进入游戏", "click:点击空白处即可关闭" }),
                "The inherited or newly entered promotion skipped an account or character check");
        });
        Case("wide daily promotions clear before switching and after entering the requested character", delegate {
            foreach (bool expanded in new[] { false, true })
            {
                var inherited = WidePromotion(false);
                var entered = WidePromotion(true);
                var oldHud = MainFrame(); oldHud.NextClick = "菜单";
                foreach (var page in new[] { inherited, entered })
                {
                    var footer = page.Frame.Texts.Last();
                    page.Frame.SeparateChatRows(expanded);
                    Require(Object.ReferenceEquals(page.Frame.PromotionContinue, footer), "Lost the recorded bottom prompt");
                }
                var ui = new FakeUi(inherited, oldHud, GameMenu(), ReturnLogin(), Login(), Server(), Character(), Enter(), entered, MainFrame());
                Run(ui);
                Require(ui.Actions.SequenceEqual(new[] { "click:" + inherited.NextClick, "click:菜单", "click:退出", "click:返回登录",
                    "fill:账号", "fill:密码", "click:登录", "click:测试一区", "click:测试角色", "click:进入游戏", "click:" + entered.NextClick }) &&
                    ui.Messages.Any(m => m.Contains("核对角色名称")), "Wide promotion bypassed login or character verification");
            }
        });
        Case("a wide promotion needs its complete title on one line and a unique footer", delegate {
            foreach (string issue in new[] { "missing prefix", "wrong suffix", "foreign title", "different lines", "shifted footer", "two footers" })
            {
                var page = WidePromotion(true);
                var first = page.Frame.Texts[0]; var tail = page.Frame.Texts[1]; var footer = page.Frame.Texts[2];
                if (issue == "missing prefix") page.Frame.Texts.Remove(first);
                if (issue == "wrong suffix") tail.Text = "点推送50";
                if (issue == "foreign title") first.Window = 9;
                if (issue == "different lines") { first.Height = 20; tail.Y = 115; }
                if (issue == "shifted footer") footer.Y = 795;
                if (issue == "two footers") page.Frame.Texts.Add(footer);
                page.Frame.SeparateChatRows(true);
                var ui = new FakeUi(page);
                Reject(delegate { Run(ui); }, issue == "two footers" ? "多个相同目标" : "等待超时");
                Require(ui.Actions.Count == 0, "Incomplete promotion allowed a click: " + issue);
            }
        });
        Case("a newly entered promotion waits for the footer to settle before its only click", delegate {
            var appearing = WidePromotion(false);
            var first = appearing.Frame.Texts.Last();
            first.X = 832; first.Y = 974; first.Width = 260;
            appearing.NextClick = null; appearing.NextAfterMilliseconds = 500;
            var settling = WidePromotion(true);
            settling.NextClick = null; settling.NextAfterMilliseconds = 950;
            var ready = WidePromotion(false);
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), appearing, settling, ready, MainFrame());
            Run(ui);
            Require(ui.Actions.Count(a => a == "click:" + ready.NextClick) == 1 &&
                ui.Messages.Any(m => m.Contains("核对角色名称")), "Clicked the opening animation or lost role verification");
        });
        Case("cancelling or losing a promotion during its stable wait sends no click", delegate {
            var cancelled = new FakeUi(WidePromotion(false)) { CancelAfterMilliseconds = 550 };
            Reject(delegate { Run(cancelled); }, "取消");
            Require(cancelled.Actions.Count == 0, "Clicked after cancellation during promotion entry");
            var transient = WidePromotion(false); transient.NextClick = null; transient.NextAfterMilliseconds = 500;
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), transient, MainFrame());
            Run(ui);
            Require(!ui.Actions.Contains("click:" + transient.Frame.Texts.Last().Text) &&
                ui.Messages.Any(m => m.Contains("核对角色名称")), "Acted on a vanished footer");
        });
        Case("an isolated footer still visible in the chat region blocks the covered HUD after a dismissal", delegate {
            var page = WidePromotion(false);
            var covered = MainFrame();
            covered.Frame.Texts.Add(page.Frame.Texts.Last());
            covered.Frame.SeparateChatRows(true);
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), page, covered);
            Reject(delegate { Run(ui); }, "热点推送未能关闭");
            Require(ui.Actions.Count(a => a == "click:" + page.NextClick) == 1, "Clicked through a lingering overlay");
        });
        Case("a lingering promotion receives one click and blocks further login input", delegate {
            var page = Promotion(new[] { "热", "点", "推送" }); page.IgnoreClicks = 10;
            var ui = new FakeUi(page);
            Reject(delegate { Run(ui); }, "热点推送未能关闭");
            Require(ui.Actions.SequenceEqual(new[] { "click:" + page.NextClick }) && ui.Now.Second < 10,
                "Clicked through a persistent promotion or spent the whole login timeout waiting");
        });
        Case("a partial promotion still covers the HUD until the title and footer both disappear", delegate {
            foreach (bool keepTitle in new[] { false, true })
            {
                var page = Promotion(new[] { "热点推送" });
                var coveredHud = MainFrame();
                coveredHud.Frame.Texts.Add(page.Frame.Texts.Single(t => t.Text == (keepTitle ? "热点推送" : page.NextClick)));
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), page, coveredHud);
                Reject(delegate { Run(ui); }, "热点推送未能关闭");
                Require(ui.Actions.Count(a => a == "click:" + page.NextClick) == 1 && !ui.Messages.Any(m => m.Contains("核对角色名称")),
                    "Accepted the HUD underneath a partially visible promotion");
            }
        });
        Case("a promotion cannot substitute for authentication, server choice or character identity", delegate {
            var page = Promotion(new[] { "热点推送" });
            var pending = new FakeUi(Login(), page);
            Reject(delegate { Run(pending); }, "等待超时");
            Require(!pending.Actions.Contains("click:" + page.NextClick), "Dismissed a promotion while waiting for server selection");
            var wrongHud = MainFrame();
            wrongHud.Frame.Texts.Single(t => t.Text == "测试角色").Text = "其他角色";
            var entered = new FakeUi(Login(), Server(), Character(), Enter(), page, wrongHud);
            Reject(delegate { Run(entered); }, "等待超时");
            Require(entered.Actions.Last() == "click:" + page.NextClick && !entered.Messages.Any(m => m.Contains("核对角色名称")),
                "Dismissal allowed login to complete on a different character");
        });
        Case("incomplete, ambiguous or misplaced promotion evidence cannot authorize input", delegate {
            foreach (string variant in new[] { "partial", "reversed", "offscreen", "foreign", "duplicate", "wrong footer", "dialog" })
            {
                var page = Promotion(new[] { "热", "点推送" });
                var first = page.Frame.Texts[0];
                var footer = page.Frame.Texts.Last();
                if (variant == "partial") page.Frame.Texts.Remove(first);
                if (variant == "reversed") first.X = 370;
                if (variant == "offscreen") first.Y = 812;
                if (variant == "foreign") footer.Window = 9;
                if (variant == "duplicate") page.Frame.Texts.Add(footer);
                if (variant == "wrong footer") footer.Y = 742;
                if (variant == "dialog") page.Frame.PasswordDialog = true;
                var ui = new FakeUi(page);
                Reject(delegate { Run(ui); }, variant == "duplicate" ? "多个相同目标" : "等待超时");
                Require(ui.Actions.Count == 0, "Clicked incomplete or ambiguous promotion evidence: " + variant);
            }
        });
        Case("dungeon HUD verifies the selected character, irrespective of the mount bar", delegate {
            foreach(string variant in new[]{"mounted","unmounted","wrong portrait","foreign menu","chat progress","invalid progress","missing route","unexpected dialog"})
            {
                var page=TopLeftMainFrame();
                page.Frame.Texts.RemoveAll(t=>new[]{"花萼楼","行记","背包","菜单"}.Contains(t.Text));
                page.Frame.Texts.Add(new BjxLoginText {Text="退出",X=1632,Y=63,Width=52,Height=30,Window=7});
                page.Frame.Texts.Add(new BjxLoginText {Text="菜单",X=1856,Y=63,Width=50,Height=30,Window=variant=="foreign menu"?8:7});
                page.Frame.Texts.Add(new BjxLoginText {Text=variant=="invalid progress"?"通关进度10/9":"X通关进度0/9",X=92,Y=variant=="chat progress"?970:172,Width=180,Height=34,Window=7});
                if(variant!="missing route") page.Frame.Texts.Add(new BjxLoginText {Text="寻路至下个目标点",X=100,Y=218,Width=230,Height=42,Window=7});
                if(variant=="mounted") page.Frame.Texts.Add(new BjxLoginText {Text="下马[T]",X=1668,Y=761,Width=70,Height=25,Window=7});
                if(variant=="wrong portrait") {page.Frame.Texts.Single(t=>t.Text=="测试角色").Text="旧角色";page.Frame.Texts.Add(new BjxLoginText {Text="测试角色",X=920,Y=1001,Width=92,Height=25,Window=7});}
                page.Frame.PasswordDialog=variant=="unexpected dialog";
                page.Frame.Texts.Add(new BjxLoginText {Text="点击空白区域以继续",X=834,Y=970,Width=256,Height=34,Window=7});
                var ui=new FakeUi(Login(),Server(),Character(),Enter(),page);
                if(variant=="mounted"||variant=="unmounted") Run(ui); else Reject(delegate {Run(ui);},"等待超时");
                Require(!ui.Actions.Contains("click:点击空白区域以继续"), "Clicked a bare promotion sentence in the scene");
            }
        });
        Case("first-login activity Hall closes once before the verified in-world character can complete login", delegate {
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), ActivityHall(), MainFrame());
            Run(ui);
            Require(ui.Actions.Last() == "click:花萼楼关闭" && ui.Actions.Count(v => v == "click:花萼楼关闭") == 1, "Did not close the captured Hall exactly once");
            Require(ui.FilledValues.Count == 2 && ui.Messages.Any(v => v.Contains("核对角色名称")), "Closing Hall skipped authentication or character verification");
        });
        Case("starting in an old character's Hall closes it then reauthenticates instead of trusting the old HUD", delegate {
            var oldHud = MainFrame(); oldHud.NextClick = "菜单";
            var ui = new FakeUi(WithTail(ActivityHall(), oldHud, GameMenu(), ReturnLogin(), Login()));
            Run(ui);
            Require(ui.Actions.Take(6).SequenceEqual(new[] { "click:花萼楼关闭", "click:菜单", "click:退出", "click:返回登录", "fill:账号", "fill:密码" }),
                "Did not leave the previous account after closing initial Hall");
            Require(ui.Actions.Count(v => v == "click:登录") == 1, "Retried login while leaving initial Hall");
        });
        Case("an ineffective initial Hall close stops in a bounded wait with no credentials submitted", delegate {
            var hall = ActivityHall(); hall.IgnoreClicks = 10;
            var ui = new FakeUi(hall);
            Reject(delegate { Run(ui); }, "花萼楼未能关闭");
            Require(ui.Actions.SequenceEqual(new[] { "click:花萼楼关闭" }) && ui.FilledValues.Count == 0, "Repeated a corner click or typed through Hall");
            Require(ui.Now < new DateTime(2026, 11, 11, 12, 0, 10), "Hall close ignored its local wait bound");
        });
        Case("an old account Hall and the newly entered target Hall each close once in their own stage", delegate {
            var oldHud = MainFrame(); oldHud.NextClick = "菜单";
            var ui = new FakeUi(ActivityHall(), oldHud, GameMenu(), ReturnLogin(), Login(),
                Server(), Character(), Enter(), ActivityHall(), MainFrame());
            Run(ui);
            Require(ui.Actions.Count(v => v == "click:花萼楼关闭") == 2 && ui.Actions.Count(v => v == "click:登录") == 1,
                "Did not independently close the old and authenticated target Hall once");
            Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "Stage-specific Hall closing bypassed identity verification");
        });
        Case("the target Hall cannot reappear again after both account stages used their close action", delegate {
            var oldHud = MainFrame(); oldHud.NextClick = "菜单";
            var blank = new Screen(null) { NextAfterMilliseconds = 1000 };
            var ui = new FakeUi(ActivityHall(), oldHud, GameMenu(), ReturnLogin(), Login(),
                Server(), Character(), Enter(), ActivityHall(), blank, ActivityHall());
            Reject(delegate { Run(ui); }, "再次出现");
            Require(ui.Actions.Count(v => v == "click:花萼楼关闭") == 2 && !ui.Messages.Any(v => v.Contains("核对角色名称")),
                "The target stage repeated a corner click or incorrectly completed");
        });
        Case("closing Hall after entry does not authorize a different or missing character identity", delegate {
            foreach (bool missing in new[] { false, true })
            {
                var hud = MainFrame();
                if (missing) hud.Frame.Texts.RemoveAll(t => t.Text == "测试角色");
                else hud.Frame.Texts.Single(t => t.Text == "测试角色").Text = "其他角色";
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), ActivityHall(), hud);
                Reject(delegate { Run(ui); }, "等待超时");
                Require(ui.Actions.Count(v => v == "click:花萼楼关闭") == 1 && !ui.Messages.Any(v => v.Contains("核对角色名称")), "Hall close substituted for identity verification");
            }
        });
        Case("a Hall appearing before server and role verification cannot make the later HUD successful", delegate {
            var ui = new FakeUi(Login(), ActivityHall(), MainFrame());
            Reject(delegate { Run(ui); }, "尚未核实");
            Require(ui.Actions.Count(v => v == "click:花萼楼关闭") == 1 && !ui.Messages.Any(v => v.Contains("核对角色名称")), "Hall close bypassed server/role selection");
        });
        Case("Hall close requires all unique anchors in their captured regions on the same non-password window", delegate {
            foreach (string variant in new[] { "花萼楼", "运营活动", "新内容", "江湖锦囊", "wrong-region", "duplicate", "foreign-window", "password-dialog" })
            {
                var hall = ActivityHall(); hall.NextClick = null;
                if (variant == "wrong-region") foreach (BjxLoginText t in hall.Frame.Texts) t.X += 600;
                else if (variant == "duplicate") hall.Frame.Texts.Add(new BjxLoginText { Text = "新内容", X = 60, Y = 385, Width = 100, Height = 43, Window = 7 });
                else if (variant == "foreign-window") hall.Frame.Texts.Single(t => t.Text == "新内容").Window = 8;
                else if (variant == "password-dialog") hall.Frame.PasswordDialog = true;
                else hall.Frame.Texts.RemoveAll(t => t.Text == variant);
                var ui = new FakeUi(hall);
                Reject(delegate { Run(ui); }, "等待超时");
                Require(ui.Actions.Count == 0, "A partial, ambiguous or unrelated page caused a fixed corner click");
            }
        });
        Case("the normal HUD Hall label is never treated as an open Hall page", delegate {
            var ui = new FakeUi(WithTail(Login())); Run(ui);
            Require(!ui.Actions.Contains("click:花萼楼关闭"), "Clicked the game corner because of a HUD label");
        });
        Case("cancellation in Hall capture and during close waiting prevents all further input", delegate {
            var cancelledBefore = new FakeUi(ActivityHall()) { CancelOnCapture = 1 };
            Reject(delegate { Run(cancelledBefore); }, "取消"); Require(cancelledBefore.Actions.Count == 0, "Closed Hall after capture cancellation");
            var hall = ActivityHall(); hall.IgnoreClicks = 10;
            var cancelledWhile = new FakeUi(hall) { CancelAfterMilliseconds = 1000 };
            Reject(delegate { Run(cancelledWhile); }, "取消");
            Require(cancelledWhile.Actions.SequenceEqual(new[] { "click:花萼楼关闭" }), "Sent input after cancellation while Hall was closing");
        });
        Case("Hall close cannot reset the ordinary login deadline", delegate {
            var loading = new Screen(null, "加载页面") { NextAfterMilliseconds = 29500 };
            var hall = ActivityHall(); hall.IgnoreClicks = 10;
            var ui = new FakeUi(loading, hall);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Now <= new DateTime(2026, 11, 11, 12, 0, 31) && ui.Actions.Count(v => v == "click:花萼楼关闭") <= 1,
                "Hall handling renewed the exhausted ordinary timeout");
        });
        Case("a slow post-close capture cannot turn expired Hall disappearance into successful login", delegate {
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), ActivityHall(), MainFrame()) { CaptureCostAfterHallClose = 9000 };
            Reject(delegate { Run(ui); }, "花萼楼未能关闭");
            Require(ui.Actions.Last() == "click:花萼楼关闭" && !ui.Messages.Any(v => v.Contains("核对角色名称")), "A late capture authorized success or further input");
        });
        Case("one partial disappearance frame cannot prove Hall has closed", delegate {
            var partial = ActivityHall(); partial.Frame.Texts.RemoveAll(t => t.Text == "新内容"); partial.NextClick = null;
            var ui = new FakeUi(ActivityHall(), partial);
            Reject(delegate { Run(ui); }, "花萼楼未能关闭");
            Require(ui.Actions.SequenceEqual(new[] { "click:花萼楼关闭" }), "Retried or accepted a partially recognized Hall");
        });
        Case("a Hall that reappears after two empty transition frames is not clicked a second time", delegate {
            var blank = new Screen(null, "加载页面") { NextAfterMilliseconds = 1500 };
            var ui = new FakeUi(ActivityHall(), blank, ActivityHall());
            Reject(delegate { Run(ui); }, "再次出现");
            Require(ui.Actions.SequenceEqual(new[] { "click:花萼楼关闭" }), "Repeated the one-shot Hall close");
        });
        Case("default HUD Escape opens menu then returns to login without entering settings", delegate {
            var ui = new FakeUi(WithTail(new Screen("<escape>", "花萼楼", "行记", "背包"), GameMenu(), ReturnLogin(), Login()));
            Run(ui);
            Require(ui.Actions.Take(5).SequenceEqual(new[] { "escape", "click:退出", "click:返回登录", "fill:账号", "fill:密码" }), "Wrong real-client return-to-login order");
            Require(!ui.Actions.Contains("click:设置") && !ui.Actions.Contains("click:返回角色"), "Opened graphics settings or reused the old role session");
        });
        Case("already-open game menu uses exit even with main-world background", delegate {
            var ui = new FakeUi(WithTail(GameMenu(), ReturnLogin(), Login()));
            Run(ui);
            Require(ui.Actions.Take(2).SequenceEqual(new[] { "click:退出", "click:返回登录" }) && !ui.Actions.Contains("escape"), "Background HUD distracted the open-menu flow");
        });
        Case("a swallowed first exit click retries only the stable menu entry then authenticates once", delegate {
            var menu = GameMenu(); menu.IgnoreClicks = 1;
            var start = MainFrame(); start.NextClick = "菜单";
            var ui = new FakeUi(WithTail(start, menu, ReturnLogin(), Login()));
            Run(ui);
            Require(ui.Actions.Count(a => a == "click:退出") == 2 && ui.Actions.Count(a => a == "click:返回登录") == 1, "Did not recover the swallowed exit click exactly once");
            Require(ui.ExitTimes[1] - ui.ExitTimes[0] >= 2000, "Exit was retried before feedback had time to arrive");
            Require(ui.FilledValues.Count == 2 && ui.Actions.Count(a => a == "click:登录") == 1, "Navigation retry duplicated credentials");
        });
        Case("persistently unchanged game menu stops after at most three exit clicks", delegate {
            var menu = GameMenu(); menu.IgnoreClicks = 10;
            var start = MainFrame(); start.NextClick = "菜单";
            var ui = new FakeUi(start, menu);
            Reject(delegate { Run(ui); }, "退出入口");
            Require(ui.ExitTimes.Count == 3 && ui.ExitTimes.Zip(ui.ExitTimes.Skip(1), (a, b) => b - a).All(ms => ms >= 2000), "Exit retries were unbounded or too fast");
            Require(ui.FilledValues.Count == 0, "Filled credentials while still on the game menu");
        });
        Case("a transient moving menu frame is never clicked before it settles", delegate {
            var menu = GameMenu(); menu.NextAfterMilliseconds = 400; menu.NextClick = null;
            var ui = new FakeUi(WithTail(menu, ReturnLogin(), Login()));
            Run(ui); Require(ui.ExitTimes.Count == 0 && ui.Actions[0] == "click:返回登录", "Clicked a menu that had not settled");
        });
        Case("a delayed exit response is observed before retrying", delegate {
            var waiting = GameMenu(); waiting.NextClick = null; waiting.NextAfterMilliseconds = 1500;
            var ui = new FakeUi(WithTail(GameMenu(), waiting, ReturnLogin(), Login()));
            Run(ui); Require(ui.ExitTimes.Count == 1 && ui.Actions.Count(a => a == "click:返回登录") == 1, "Repeated exit before delayed response arrived");
        });
        Case("after return-login confirmation an old menu background cannot reopen or re-exit", delegate {
            var stale = GameMenu(); stale.NextClick = null; stale.NextAfterMilliseconds = 1500;
            var ui = new FakeUi(WithTail(GameMenu(), ReturnLogin(), stale, Login()));
            Run(ui);
            Require(ui.ExitTimes.Count == 1 && !ui.Actions.Contains("escape") && ui.Actions.Count(a => a == "click:返回登录") == 1, "Reopened navigation after the return-login choice");
            Require(ui.FilledValues.Count == 2 && ui.Actions.Count(a => a == "click:登录") == 1, "Repeated authentication after stale background");
        });
        Case("cancellation during exit retry delay prevents another click", delegate {
            var menu = GameMenu(); menu.IgnoreClicks = 10;
            var ui = new FakeUi(menu) { CancelAfterFirstExit = true };
            Reject(delegate { Run(ui); }, "取消"); Require(ui.ExitTimes.Count == 1 && ui.FilledValues.Count == 0, "Input after exit cancellation");
        });
        Case("cancellation delivered by the stable menu capture prevents its click", delegate {
            var ui = new FakeUi(GameMenu()) { CancelOnCapture = 3 };
            Reject(delegate { Run(ui); }, "取消"); Require(ui.ExitTimes.Count == 0, "Clicked after cancellation during capture");
        });
        Case("exit retry requires the full menu signature on every attempt", delegate {
            var ui = new FakeUi(GameMenu(), new Screen(null, "退出", "设置", "背包"));
            Reject(delegate { Run(ui); }, "等待超时"); Require(ui.ExitTimes.Count == 1, "Retried a partial menu");
        });
        Case("continuously moving exit coordinates never satisfy stable-target evidence", delegate {
            var menu = GameMenu(); menu.MovingExitTarget = true;
            var ui = new FakeUi(menu);
            Reject(delegate { Run(ui); }, "等待超时"); Require(ui.ExitTimes.Count == 0, "Clicked a moving exit target");
        });
        Case("manual verification between menu frames breaks consecutive stability evidence", delegate {
            var before = GameMenu(); before.NextClick = null; before.NextAfterMilliseconds = 300;
            var verification = new Screen(null, "安全验证") { NextAfterMilliseconds = 1500 };
            var after = GameMenu(); after.NextClick = null; after.NextAfterMilliseconds = 400;
            var ui = new FakeUi(WithTail(before, verification, after, ReturnLogin(), Login()));
            Run(ui); Require(ui.ExitTimes.Count == 0, "Reused menu evidence from before verification");
        });
        Case("partial menu evidence cannot authorize exit or settings fallback", delegate {
            var ui = new FakeUi(new Screen(null, "退出", "设置", "背包"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Acted without the complete game-menu signature");
        });
        Case("a settings button alone after opening the menu is never clicked", delegate {
            var ui = new FakeUi(new Screen("<escape>", "花萼楼", "行记", "背包"), new Screen(null, "设置"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.SequenceEqual(new[] { "escape" }), "Fell back into graphics settings");
        });
        Case("return-login buttons need the matching explanatory text", delegate {
            var ui = new FakeUi(new Screen(null, "返回角色", "返回登录", "其它提示"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Returned to login on an unrelated prompt");
        });
        Case("unchanged return-login prompt is acted on once only", delegate {
            var ui = new FakeUi(ReturnLogin(), new Screen(null, "可以返回角色界面或登录界面", "返回角色", "返回登录"));
            Reject(delegate { Run(ui); }, "返回登录后页面未变化");
            Require(ui.Actions.SequenceEqual(new[] { "click:返回登录" }), "Repeated return-to-login confirmation");
        });
        Case("initial graphics settings closes before reauthentication", delegate {
            var ui = new FakeUi(WithTail(new Screen("关闭游戏设置", "游戏设置", "恢复默认"), Login()));
            Run(ui);
            Require(ui.Actions.Take(2).SequenceEqual(new[] { "click:关闭游戏设置", "fill:账号" }), "Did not leave initial settings before authentication");
            Require(!ui.Actions.Contains("click:恢复默认"), "Reset game settings while recovering the login screen");
        });
        Case("unchanged initial settings closes once and fails", delegate {
            var ui = new FakeUi(new Screen("关闭游戏设置", "游戏设置", "恢复默认"), new Screen(null, "游戏设置", "恢复默认"));
            Reject(delegate { Run(ui); }, "无法退出游戏设置");
            Require(ui.Actions.SequenceEqual(new[] { "click:关闭游戏设置" }), "Repeated a fixed settings-close click");
        });
        Case("one settings label cannot trigger a fixed close", delegate {
            var ui = new FakeUi(new Screen(null, "游戏设置"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Closed an unconfirmed settings page");
        });
        Case("authenticated flow never takes menu or initial-screen exit paths", delegate {
            var oldOptions = new Screen(null, "退出", "设置", "背包", "角色", "可以返回角色界面或登录界面",
                "返回角色", "返回登录", "游戏设置", "恢复默认", "角色选择", "进入游戏", "大区与服务器", "确认选择") { NextAfterMilliseconds = 1500 };
            var ui = new FakeUi(WithTail(Login(), oldOptions));
            Run(ui);
            Require(!ui.Actions.Any(v => v == "click:退出" || v == "click:返回登录" || v == "click:关闭游戏设置" ||
                v == "click:返回登录页" || v == "click:选服页关闭"), "Left the authenticated account while processing a transient frame");
        });
        Case("normal-close recognition requires full question and both choices", delegate {
            foreach (string question in new[] { "你确定要退出游戏吗?", "你确定要退出游戏吗？" })
            {
                var frame = new Screen(null, question, "取消", "确认").Frame;
                Require(Object.ReferenceEquals(BjxLoginFlow.CloseConfirmation(frame), frame.Texts.Single(v => v.Text == "确认")), "Did not select the exact close-confirmation target");
            }
            foreach (var frame in new[] {
                new Screen(null, "确认", "取消").Frame,
                new Screen(null, "你确定要退出游戏吗?", "确认").Frame,
                new Screen(null, "你确定要退出游戏吗?", "取消").Frame,
                new Screen(null, "你确定要退出游戏吗?", "取消", "确定").Frame,
                new Screen(null, "你确定要退出游戏吗", "取消", "确认").Frame,
                new Screen(null, "提示：你确定要退出游戏吗?", "取消", "确认").Frame,
                new Screen(null, "你确定要退出队伍吗?", "取消", "确认").Frame,
                new Screen(null, "可以返回角色界面或登录界面", "返回角色", "返回登录").Frame
            }) Require(BjxLoginFlow.CloseConfirmation(frame) == null, "Accepted incomplete or unrelated close-dialog evidence");
        });
        Case("duplicate close-confirm buttons reject ambiguous input", delegate {
            var frame = new Screen(null, "你确定要退出游戏吗?", "取消", "确认", "确认").Frame;
            Reject(delegate { BjxLoginFlow.CloseConfirmation(frame); }, "多个相同目标");
        });
        Case("login flow never treats game-close confirmation as account switching", delegate {
            var ui = new FakeUi(new Screen(null, "你确定要退出游戏吗?", "取消", "确认"));
            Reject(delegate { Run(ui); }, "等待超时");
            Require(ui.Actions.Count == 0, "Closed the whole client while trying to switch accounts");
        });
        Case("one missing HUD marker still permits verified-character success", delegate {
            foreach (string missing in new[] { "花萼楼", "行记", "背包", "菜单" })
            {
                var main = MainFrame();
                main.Frame.Texts.RemoveAll(v => v.Text == missing);
                var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
                Run(ui);
                Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "A single missing HUD marker blocked a verified character");
            }
        });
        Case("observed truncated travel-log OCR is tolerated by the other three markers", delegate {
            var main = MainFrame();
            main.Frame.Texts.Single(v => v.Text == "行记").Text = "行";
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Run(ui);
            Require(ui.Messages.Any(v => v.Contains("核对角色名称")), "The observed truncated HUD label blocked a verified character");
        });
        Case("two HUD markers cannot authorize success even with the correct role name", delegate {
            var main = MainFrame();
            main.Frame.Texts.RemoveAll(v => v.Text == "背包" || v.Text == "菜单");
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Accepted only two independent HUD markers");
        });
        Case("HUD words elsewhere in the scene cannot authorize main-world success", delegate {
            var main = MainFrame();
            foreach (var word in main.Frame.Texts.Where(v => v.Text != "测试角色")) { word.X = 100; word.Y = 500; }
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Accepted scene text outside the top HUD region");
        });
        Case("repeated copies of two HUD markers cannot make three independent matches", delegate {
            var main = MainFrame();
            main.Frame.Texts.RemoveAll(v => v.Text == "背包" || v.Text == "菜单");
            main.Frame.Texts.Add(new BjxLoginText { Text = "花萼楼", X = 1600, Y = 25, Width = 100, Height = 30 });
            main.Frame.Texts.Add(new BjxLoginText { Text = "行记", X = 1740, Y = 25, Width = 100, Height = 30 });
            var ui = new FakeUi(Login(), Server(), Character(), Enter(), main);
            Reject(delegate { Run(ui); }, "等待超时");
            Require(!ui.Messages.Any(v => v.Contains("核对角色名称")), "Counted duplicated OCR words as independent HUD markers");
        });
        if (failures.Count > 0) throw new InvalidOperationException(string.Join("\n", failures.ToArray()));
        return "PASS: " + checks + " login flow scenarios; fabricated frames only; no real credentials or input.";
    }
}
'@
Set-Content -LiteralPath $helperPath -Value $helper -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compiled = Join-Path $sandbox 'login-flow-test.dll'
$compilerArgs = @('/nologo', '/target:library', '/langversion:5', '/codepage:65001', ('/out:' + $compiled),
    (Join-Path $PSScriptRoot 'bjx-accounts.cs'), (Join-Path $PSScriptRoot 'bjx-login-flow.cs'), $helperPath)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw '登录状态机测试未通过 C# 5 编译。' }
$assembly = [Reflection.Assembly]::LoadFile($compiled)
$result = $assembly.GetType('LoginFlowCases', $true).GetMethod('RunAll').Invoke($null, @())
Write-Output $result

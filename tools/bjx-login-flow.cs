using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

// 流程不接触进程和键鼠，所有动作都由受绑定窗口约束的适配器执行。
internal sealed class BjxLoginText
{
    internal string Text;
    internal int X, Y, Width, Height;
    internal long Window;
}

internal sealed class BjxLoginFrame
{
    internal DateTime CapturedAt;
    internal readonly List<BjxLoginText> Texts = new List<BjxLoginText>();
    internal readonly List<BjxLoginText> ChatRows = new List<BjxLoginText>();
    internal void SeparateChatRows(bool expanded)
    {
        var rows = Texts.Where(t => t.Window == Window && t.X >= 731 && t.X + t.Width <= 1150 &&
            t.Y >= 918 && t.Y + t.Height <= 1080 && t.Height >= 12 && t.Height <= 44).ToList();
        if (!expanded && !rows.Any(t => t.X <= 761 && Regex.IsMatch(t.Text,
            @"^(?:[\[【]?(?:世界|系统|队伍|团队|地图|帮会|阵营|近聊|密聊|门派|战场)[\]】]?\s*[\[【]?\d{1,2}[:：])"))) return;
        foreach (var row in rows) { Texts.Remove(row); ChatRows.Add(row); }
    }
    internal bool PasswordDialog;
    internal bool LoginPopup;
    internal string BottomHudCharacter;
    internal bool ProtocolDialog;
    internal long Window;
    internal BjxLoginText Find(string pattern, Func<BjxLoginText, bool> area = null, [CallerLineNumber] int line = 0)
    {
        var matches = Texts.Where(t => (area == null || area(t)) && Regex.IsMatch(t.Text, pattern)).ToList();
        if (matches.Count > 1)
            throw new InvalidOperationException("登录页面有多个相同目标，请手动确认后重新运行（代码行 " + line + "；识别位置：" +
                String.Join("、", matches.Select(t => "[" + t.X + "," + t.Y + "," + t.Width + "," + t.Height + "]").ToArray()) + "）");
        return matches.Count == 1 ? matches[0] : null;
    }
    internal bool Has(string pattern) { return Texts.Any(t => Regex.IsMatch(t.Text, pattern)); }
    // This is only a reason to run bounded OCR on the same image, never proof of Main or identity.
    internal bool TopLeftHudCandidate
    {
        get
        {
            if (PasswordDialog) return false;
            var names = Texts.Where(t => Bound(t) && t.X >= 120 && t.X + t.Width <= 420 &&
                t.Y >= 0 && t.Y + t.Height <= 55 && !String.IsNullOrEmpty(t.Text) && t.Text.Any(Char.IsLetter)).ToList();
            var health = Texts.Where(t => Bound(t) && t.X >= 120 && t.X + t.Width <= 420 &&
                t.Y >= 40 && t.Y + t.Height <= 85 && Regex.IsMatch(t.Text, "^\\d{1,9}/\\d{1,9}$")).ToList();
            if (names.Count != 1 || health.Count != 1) return false;
            int current, maximum;
            string[] pair = health[0].Text.Split('/');
            return Int32.TryParse(pair[0], out current) && Int32.TryParse(pair[1], out maximum) &&
                maximum > 0 && current <= maximum;
        }
    }
    private bool Bound(BjxLoginText text)
    {
        return text.Width > 0 && text.Height > 0 && (text.Window == 0 || text.Window == Window);
    }
    private bool TopLeftLevelRegion(BjxLoginText text)
    {
        return Bound(text) && text.X >= 110 && text.X + text.Width <= 190 &&
            text.Y >= 68 && text.Y + text.Height <= 110;
    }
    internal bool NeedsTopLeftLevel
    {
        get { return TopLeftHudCandidate && (Main || DungeonSystemMenu()!=null) &&
            !Texts.Any(t=>TopLeftLevelRegion(t) && t.Text.Any(Char.IsDigit)); }
    }
    internal bool NeedsHudLabelRead
    {
        get
        {
            return !PasswordDialog && (TopLeftHudCandidate || Texts.Any(t => Bound(t) && t.Y < 120 &&
                (t.X >= 1250 && (t.Text == "花萼楼" || t.Text == "行记" || t.Text == "背包" || t.Text == "菜单") ||
                 t.X >= 1230 && t.X < 1330 && t.Y >= 52 && t.Y + t.Height <= 103 &&
                 t.X + t.Width >= 1430 && t.X + t.Width <= 1475 &&
                 t.Text.EndsWith("花萼楼行记", StringComparison.Ordinal))));
        }
    }
    internal void AddBottomCharacterEvidence(string expectedName, IEnumerable<BjxLoginText> names, IEnumerable<BjxLoginText> health)
    {
        if (!Main || PasswordDialog) return;
        var matches = names.Where(t => Bound(t) && !String.IsNullOrEmpty(t.Text) && t.Text.Any(Char.IsLetterOrDigit) &&
            t.X >= 906 && t.X + t.Width <= 1043 && t.Y >= 995 && t.Y + t.Height <= 1027).ToList();
        var bars = health.Where(t => Bound(t) && t.X >= 868 && t.X + t.Width <= 1083 &&
            t.Y >= 1025 && t.Y + t.Height <= 1048 && Regex.IsMatch(t.Text, @"^\d{1,9}/\d{1,9}$")).ToList();
        if (matches.Count != 1 || bars.Count != 1) return;
        string[] values = bars[0].Text.Split('/');
        int current, maximum;
        if (Int32.TryParse(values[0], out current) && Int32.TryParse(values[1], out maximum) &&
            maximum > 0 && current <= maximum)
        {
            BottomHudCharacter = matches[0].Text;
            if (BottomHudCharacter == expectedName) Texts.Add(matches[0]);
        }
    }
    internal void AddTopLeftLevelEvidence(IEnumerable<BjxLoginText> observed)
    {
        if (!NeedsTopLeftLevel) return;
        var matches = observed.Where(t => TopLeftLevelRegion(t) && Regex.IsMatch(t.Text, "^[1-9]\\d{0,2}$")).ToList();
        if (matches.Count == 1) Texts.Add(matches[0]);
    }
    internal void AddPortraitEvidence(string expected, IEnumerable<BjxLoginText> names, IEnumerable<BjxLoginText> levels)
    {
        if (PasswordDialog || !Main) return;
        var name = names.Where(t => At(t, 175, 12, 325, 52)).ToList();
        var level = levels.Where(TopLeftLevelRegion).ToList();
        if (name.Count != 1 || name[0].Text != expected || level.Count != 1 ||
            !Regex.IsMatch(level[0].Text, @"^[1-9]\d{0,2}$")) return;
        if (!Texts.Any(t => At(t, 120, 0, 420, 55) && t.Text == expected)) Texts.Add(name[0]);
        if (!Texts.Any(t => TopLeftLevelRegion(t) && Regex.IsMatch(t.Text, @"^\d{1,3}$"))) Texts.Add(level[0]);
    }
    internal bool NeedsEnlargedFlowerLabel
    {
        get
        {
            if (PasswordDialog || Texts.Any(t => t.Text == "花萼楼" && t.X >= 1250 && t.Y < 120)) return false;
            return Main || (Window != 0 && TopLeftHudCandidate &&
                Texts.Count(t => t.Text == "背包" && At(t, 1550, 55, 1640, 105)) == 1 &&
                Texts.Count(t => t.Text == "菜单" && At(t, 1835, 50, 1920, 105)) == 1);
        }
    }
    internal void AddEnlargedFlowerEvidence(IEnumerable<BjxLoginText> observed)
    {
        if (NeedsEnlargedFlowerLabel) AddEnlargedHudEvidence("花萼楼", 1300, 60, 110, 40, observed);
    }
    internal void AddEnlargedHudEvidence(string label, int x, int y, int width, int height, IEnumerable<BjxLoginText> observed)
    {
        var matches = observed.Where(t => t.Text == label).Take(2).ToList();
        if (matches.Count != 1) return;
        BjxLoginText word = matches[0];
        // Convert the 3x crop back to the current frame, excluding its 18px padding.
        if (!Bound(word) || word.X < 18 || word.Y < 18 ||
            word.X + word.Width > 18 + 3 * width || word.Y + word.Height > 18 + 3 * height) return;
        int left = (word.X - 18) / 3, top = (word.Y - 18) / 3;
        int right = (word.X + word.Width - 18 + 2) / 3, bottom = (word.Y + word.Height - 18 + 2) / 3;
        Texts.Add(new BjxLoginText { Text = label, X = x + left, Y = y + top,
            Width = right - left, Height = bottom - top, Window = Window });
    }
    internal bool Main
    {
        get
        {
            // 场景中的名字会干扰全屏 OCR，不能要求“行记”每帧都完整识别。
            // 顶部固定 HUD 区域四个独立标记命中三个；最终仍精确核对自己的角色名。
            string[] markers = { "花萼楼", "行记", "背包", "菜单" };
            return markers.Count(m => Texts.Any(t => t.Text == m && t.X >= 1250 && t.X < 1920 && t.Y >= 0 && t.Y < 120)) >= 3;
        }
    }
    internal bool GameMenu { get { return Has("^退出$") && Has("^设置$") && Has("^背包$") && Has("^角色$"); } }
    private bool At(BjxLoginText t, int left, int top, int right, int bottom)
    {
        return Bound(t) && t.X >= left && t.Y >= top && t.X + t.Width <= right && t.Y + t.Height <= bottom;
    }
    private static readonly Regex DungeonProgress = new Regex(@"^[X×]?通关进度\s*(\d{1,2})\s*/\s*([1-9]\d?)$");

    internal void RecheckDungeonResume(string character, Func<int,int,int,int,IEnumerable<BjxLoginText>> read,
        Action<string> readWhiteLabel = null)
    {
        if (Window == 0 || PasswordDialog || Main ||
            Texts.Count(t => t.Text == "寻路至下个目标点" && At(t,82,210,360,270)) != 1) return;
        if (!Texts.Any(t => t.Text == "菜单" && At(t,1825,50,1920,105)))
        {
            if (!Texts.Any(t => At(t,76,155,364,216) && Regex.IsMatch(t.Text, @"^[Xx×]?通关进度"))) return;
            var menu = read(1843,57,69,38).Where(t => t.Text == "菜单" && At(t,1843,57,1912,95)).ToArray();
            if (menu.Length == 1) Texts.Add(menu[0]);
            else if (menu.Length == 0 && readWhiteLabel != null) readWhiteLabel("菜单");
        }
        if (Texts.Count(t => t.Text == "菜单" && At(t,1825,50,1920,105)) != 1) return;
        if (!Texts.Any(t => t.Text == "退出" && At(t,1600,50,1710,105)))
        {
            var exit = read(1620,50,77,58).Where(t => t.Text == "退出" && At(t,1620,50,1697,105)).ToArray();
            if (exit.Length == 1) Texts.Add(exit[0]);
            else if (exit.Length == 0 && readWhiteLabel != null) readWhiteLabel("退出");
        }
        if (!Texts.Any(t => At(t,76,155,364,216) && DungeonProgress.IsMatch(t.Text)))
        {
            var progress = read(73,157,240,55).Where(t => At(t,76,157,313,212) && DungeonProgress.IsMatch(t.Text)).ToArray();
            if (progress.Length == 1) Texts.Add(progress[0]);
        }
        if (!DungeonHud ||
            Texts.Count(t => t.Text == character && At(t,175,12,325,52)) != 1 ||
            Texts.Any(t => At(t,120,40,420,85) && Regex.IsMatch(t.Text, @"^\d{1,9}/\d{1,9}$"))) return;
        var health = read(135,36,240,40).Where(t => At(t,135,40,375,76) && Regex.IsMatch(t.Text, @"^\d{1,9}/\d{1,9}$")).ToArray();
        if (health.Length == 1) Texts.Add(health[0]);
    }

    internal bool DungeonHud
    {
        get
        {
            if (Window == 0 || PasswordDialog ||
                Texts.Count(t => t.Text == "退出" && At(t, 1600, 50, 1710, 105)) != 1 ||
                Texts.Count(t => t.Text == "菜单" && At(t, 1825, 50, 1920, 105)) != 1 ||
                Texts.Count(t => t.Text == "寻路至下个目标点" && At(t, 82, 210, 360, 270)) != 1) return false;
            var progress = Texts.Where(t => At(t, 76, 155, 364, 216)).Select(t =>
                DungeonProgress.Match(t.Text)).Where(m => m.Success).ToList();
            return progress.Count == 1 && Int32.Parse(progress[0].Groups[1].Value) <= Int32.Parse(progress[0].Groups[2].Value);
        }
    }
    internal void RecheckDungeonPartyTabs(Func<int,int,int,int,IEnumerable<BjxLoginText>> read)
    {
        if (Window==0 || PasswordDialog || !Texts.Any(t=>t.Text=="退出" && At(t,1600,50,1710,108)) ||
            !Texts.Any(t=>t.Text=="1~3" && At(t,95,158,188,208) || t.Text=="4~5" && At(t,192,158,281,208) ||
                t.Text=="全部" && At(t,280,158,371,210))) return;
        Action<string,int,int,int,int,int,int> verify=(label,left,right,x,y,width,height)=>{
            if (Texts.Any(t=>t.Text==label && At(t,left,159,right,207))) return;
            var found=read(x,y,width,height).Where(t=>t.Window==Window && t.Text==label && At(t,left,159,right,207)).Take(2).ToArray();
            if (found.Length==1) Texts.Add(found[0]);
        };
        verify("1~3",95,186,103,163,72,40);
        verify("4~5",192,281,195,163,82,38);
        verify("全部",280,369,287,163,73,40);
    }
    internal BjxLoginText DungeonSystemMenu(bool switchingFromInjury=false)
    {
        if (Window==0 || PasswordDialog || !TopLeftHudCandidate ||
            Texts.Count(t=>t.Text=="退出" && At(t,1600,50,1710,105))!=1) return null;
        bool party=Texts.Any(t=>t.Text=="全部" && At(t,280,158,371,210)) &&
            Texts.Any(t=>t.Text=="1~3" && At(t,95,158,188,208)) &&
            Texts.Any(t=>t.Text=="4~5" && At(t,192,158,281,208));
        if (!party && !DungeonHud && !(switchingFromInjury &&
            Texts.Any(t=>At(t,120,40,420,85) && Regex.IsMatch(t.Text,@"\A[01]/[1-9]\d{0,8}\z")) &&
            Texts.Any(t=>t.Text=="你可以原地疗伤或回营地休息" && At(t,1510,808,1920,884)) &&
            Texts.Any(t=>t.Text=="原地疗伤" && At(t,1510,1008,1697,1072)))) return null;
        var menu=Texts.Where(t=>t.Text=="菜单" && At(t,1825,50,1920,105)).Take(2).ToArray();
        return menu.Length==1 ? menu[0] : null;
    }
    internal bool TargetMenuOpen
    {
        get { return Texts.Any(t=>t.Text=="跟随" && At(t,610,197,852,277)) &&
            Texts.Any(t=>t.Text=="顶部锁定焦点" && At(t,862,197,1151,277)); }
    }
    internal bool RosterRecommendationVisible
    {
        get { return Window != 0 && !PasswordDialog && Texts.Count(t => t.Window == Window &&
            At(t,500,468,1418,549) && Regex.IsMatch(t.Text, "^当前侠缘配置可能不是最佳配置，是否自动配置为最佳配置[？?]$")) == 1; }
    }
    internal BjxLoginText KeepCurrentRoster
    {
        get
        {
            if (!RosterRecommendationVisible) return null;
            var cancel = Texts.Where(t => t.Window == Window && t.Text == "取消" && At(t,741,732,895,836)).Take(2).ToArray();
            return cancel.Length == 1 ? cancel[0] : null;
        }
    }
    private bool PromotionTitle
    {
        get
        {
            if (Window == 0 || PasswordDialog) return false;
            // The wider banner can read as “热点推送” or “热 / 点推送5” on successive frames.
            const string numberedTitle = "热点推送5";
            var parts = Texts.Where(t => At(t, 175, 45, 600, 200) &&
                !String.IsNullOrEmpty(t.Text) && t.Text != "5" && numberedTitle.Contains(t.Text)).OrderBy(t => t.X).ToArray();
            string title = String.Concat(parts.Select(t => t.Text));
            return (title == "热点推送" || title == numberedTitle) &&
                parts.Max(t => t.Y) < parts.Min(t => t.Y + t.Height);
        }
    }
    internal bool IsPromotionFooter(BjxLoginText text)
    {
        return At(text, 790, 935, 1140, 1035) && Regex.IsMatch(text.Text, "^点击空白(?:区域|处)(?:以|即可)?(?:继续|关闭)$");
    }
    private BjxLoginText PromotionFooter
    {
        get
        {
            // The overlay and the expanded chat share this strip of the same captured frame.
            var matches = Texts.Concat(ChatRows).Where(IsPromotionFooter).Take(2).ToArray();
            if (matches.Length > 1) throw new InvalidOperationException("热点推送底部有多个相同目标，已停止");
            return matches.SingleOrDefault();
        }
    }
    internal BjxLoginText PromotionContinue { get { return PromotionTitle ? PromotionFooter : null; } }
    internal bool PromotionVisible { get { return PromotionTitle || PromotionFooter != null; } }
    internal IEnumerable<BjxLoginText> TitleServerBadges
    {
        get { return Texts.Where(t => Bound(t) && t.X >= 600 && t.X + t.Width <= 1320 && t.Y >= 540 && t.Y + t.Height <= 650 && t.Text.Contains("区")); }
    }
    internal bool Title { get { return Has("^登录游戏$") && TitleServerBadges.Any(); } }
    internal bool TitleLayout
    {
        get
        {
            return Window != 0 && !PasswordDialog && TitleServerBadges.Count() == 1 &&
                Texts.Any(t => Bound(t) && (t.Text == "切换账号" || t.Text == "登录") && t.X >= 1780 && t.X+t.Width <= 1920 && t.Y >= 145 && t.Y+t.Height <= 225) &&
                Texts.Any(t => Bound(t) && t.Text == "退出" && t.X >= 1780 && t.X+t.Width <= 1920 && t.Y >= 770 && t.Y+t.Height <= 852) &&
                Texts.Any(t => Bound(t) && t.Text.Contains("我已详细阅读并同意") && t.X >= 550 && t.X+t.Width <= 1410 && t.Y >= 900 && t.Y+t.Height <= 970);
        }
    }
    internal BjxLoginText TitleConnect
    {
        get { return Find("^登录游戏$", t => Bound(t) && t.X >= 850 && t.X + t.Width <= 1070 && t.Y >= 704 && t.Y + t.Height <= 786); }
    }
    internal bool TitleAgreementChecked;
    internal static bool HasTitleCheckmark(Func<int, int, int> brightness)
    {
        // Four points on the two arms of the observed tick, plus the dark gaps on either side.
        return brightness(564, 934) >= 175 && brightness(573, 943) >= 175 &&
            brightness(584, 928) >= 175 && brightness(589, 924) >= 175 &&
            brightness(572, 929) <= 115 && brightness(585, 937) <= 115;
    }
    internal bool SelectedTitleServer(string[] expected)
    {
        if (!TitleLayout) return false;
        string[] badge = TitleServerBadges.Single().Text.Split('·').Select(s => s.Trim()).ToArray();
        return (badge.Length == 1 || badge.Length == 2) && (expected.Length == 1
            ? badge[badge.Length-1] == expected[0] : badge.SequenceEqual(expected));
    }
    internal bool CrossServerOnline
    {
        get { return TitleLayout && Texts.Count(t => Bound(t) && t.Text == "该账号已经在其他区服登录" &&
            t.X >= 740 && t.X + t.Width <= 1180 && t.Y >= 265 && t.Y + t.Height <= 350) == 1; }
    }
}

internal interface IBjxLoginUi
{
    DateTime Now { get; }
    bool Cancelled { get; }
    BjxLoginFrame Capture();
    void Click(BjxLoginText target);
    void Fill(BjxLoginText target, string value);
    void Escape();
    void Delay(int milliseconds);
    void Log(string message);
}

internal sealed class BjxLoginWindowChangedException : InvalidOperationException
{
    internal BjxLoginWindowChangedException() : base("无界登录窗口或客户区刚发生变化，旧画面不再可用") { }
}

internal enum BjxRoleEntry { Inspect, Recovering, TargetReady }

internal static class BjxLoginFlow
{
    private const string PasswordFieldPattern = "^(请输入登录密码|请输入密码|密码)$";
    private const string LoginButtonPattern = "^(登录|登 录|登錄|立即登录|确认登录)$";

    private static BjxLoginText LoginButton(BjxLoginFrame frame)
    {
        if (!frame.PasswordDialog) return frame.Find(LoginButtonPattern);
        // ScreenDC includes the scene behind the password dialog. The observed login button is inside the form.
        return frame.Find(LoginButtonPattern, t => t.X >= 778 && t.X + t.Width <= 1142 && t.Y >= 540 && t.Y + t.Height <= 630);
    }
    internal static BjxLoginText CloseConfirmation(BjxLoginFrame frame)
    {
        if (!frame.Has("^你确定要退出游戏吗[?？]$") || !frame.Has("^取消$")) return null;
        return frame.Find("^确认$");
    }

    private static BjxLoginText AccountInGameNotice(BjxLoginFrame frame)
    {
        if (frame.PasswordDialog || frame.Window == 0) return null;
        return frame.Find("^该账号正在游戏中[，,]?\\s*请稍后再试[。！!]?$", t =>
            (t.Window == 0 || t.Window == frame.Window) && t.X >= 700 && t.X + t.Width <= 1220 &&
            t.Y >= 500 && t.Y + t.Height <= 590);
    }

    private static bool ConsentRequired(BjxLoginFrame frame)
    {
        // Observed first-login dialog, 1920x1080: full agreement sentence above a pair of choices.
        // Plain "同意" text, a link or an article must never activate this manual-confirmation state.
        const string sentence = "请您阅读并同意《金山网络用户协议》和《金山软件隐私政策》";
        var body = frame.Texts.Where(t => t.Text == sentence).ToList();
        var decline = frame.Texts.Where(t => t.Text == "不同意").ToList();
        var accept = frame.Texts.Where(t => t.Text == "同意").ToList();
        if (body.Count != 1 || decline.Count != 1 || accept.Count != 1) return false;
        BjxLoginText text = body[0], left = decline[0], right = accept[0];
        if (new[] { text, left, right }.Any(t => t.Width <= 0 || t.Height <= 0 || (t.Window != 0 && t.Window != frame.Window))) return false;
        if (text.X < 650 || text.X + text.Width > 1300 || text.Y < 400 || text.Y + text.Height > 560) return false;
        if (left.X < text.X - 100 || right.X + right.Width > text.X + text.Width + 100 || left.X + left.Width >= right.X) return false;
        return new[] { left, right }.All(t => t.Y >= text.Y + text.Height + 15 && t.Y + t.Height <= text.Y + text.Height + 140) &&
            Math.Abs(left.Y + left.Height / 2.0 - right.Y - right.Height / 2.0) <= 20;
    }

    private static bool ActivityHallAnchor(BjxLoginFrame frame, BjxLoginText text, string label)
    {
        if (text.Text != label || text.Width <= 0 || text.Height <= 0 ||
            (text.Window != 0 && text.Window != frame.Window)) return false;
        if (label == "花萼楼") return text.X >= 0 && text.X + text.Width <= 350 && text.Y >= 0 && text.Y + text.Height <= 100;
        if (text.X < 0 || text.X + text.Width > 180) return false;
        int top = label == "运营活动" ? 180 : label == "新内容" ? 330 : 490;
        int bottom = label == "运营活动" ? 300 : label == "新内容" ? 460 : 650;
        return text.Y >= top && text.Y + text.Height <= bottom;
    }

    private static bool ActivityHall(BjxLoginFrame frame)
    {
        // Captured first-entry version page: all four unique left-side anchors are mandatory.
        // The normal upper-right HUD "花萼楼" label cannot satisfy this signature.
        return frame.Window != 0 && !frame.PasswordDialog && new[] { "花萼楼", "运营活动", "新内容", "江湖锦囊" }
            .All(label => frame.Texts.Count(t => ActivityHallAnchor(frame, t, label)) == 1);
    }

    private static void CloseLoginOverlay(IBjxLoginUi ui, DateTime deadline, string name,
        BjxLoginText target, Func<BjxLoginFrame, bool> stillVisible)
    {
        DateTime until = ui.Now.AddSeconds(8);
        if (deadline < until) until = deadline;
        if (ui.Cancelled) throw new OperationCanceledException("登录已取消");
        if (ui.Now >= until) throw new InvalidOperationException("登录页面等待超时，已停止");
        ui.Click(target);
        ui.Log("BJX 正在关闭" + name + "，已点击「" + target.Text + "」，等待页面消失并继续核对账号与角色");
        int absentFrames = 0;
        while (ui.Now < until)
        {
            if (ui.Cancelled) throw new OperationCanceledException("登录已取消");
            ui.Delay(Math.Min(300, (int)Math.Ceiling((until - ui.Now).TotalMilliseconds)));
            if (ui.Cancelled) throw new OperationCanceledException("登录已取消");
            if (ui.Now >= until) break;
            BjxLoginFrame frame = ui.Capture();
            if (ui.Cancelled) throw new OperationCanceledException("登录已取消");
            // Late OCR results cannot prove disappearance or allow later authentication/input.
            if (ui.Now >= until) break;
            bool sameWindow = target.Window == 0 || frame.Window == target.Window;
            absentFrames = sameWindow && !stillVisible(frame) ? absentFrames + 1 : 0;
            if (absentFrames >= 2)
            {
                ui.Log("BJX 已连续两帧确认弹窗消失，继续原登录核对流程");
                return;
            }
        }
        if (ui.Now >= deadline) throw new InvalidOperationException("登录页面等待超时，" + name + "关闭未确认，已停止");
        throw new InvalidOperationException(name + "未能关闭，八秒等待超时，已停止");
    }

    internal static bool OwnCharacterMatches(BjxLoginFrame frame, string name)
    {
        // Both captured HUD layouts are allowed; world-space names and party panels are not.
        if (frame.Texts.Any(t => t.Text == name && t.X >= 700 && t.X < 1200 && t.Y >= 960 && t.Y < 1080)) return true;
        return OwnPortraitMatches(frame, name);
    }
    internal static bool OwnPortraitMatches(BjxLoginFrame frame, string name, int minimumHealth = 0)
    {
        Func<BjxLoginText, bool> bound = t => t.Width > 0 && t.Height > 0 && (t.Window == 0 || t.Window == frame.Window);
        var names = frame.Texts.Where(t => bound(t) && t.Text == name && t.X >= 120 && t.X + t.Width <= 420 &&
            t.Y >= 0 && t.Y + t.Height <= 55).ToList();
        var health = frame.Texts.Where(t => bound(t) && t.X >= 120 && t.X + t.Width <= 420 &&
            t.Y >= 40 && t.Y + t.Height <= 85 && Regex.IsMatch(t.Text, "^\\d{1,9}/\\d{1,9}$")).ToList();
        var levels = frame.Texts.Where(t => bound(t) && t.X >= 110 && t.X + t.Width <= 190 &&
            t.Y >= 68 && t.Y + t.Height <= 110 && Regex.IsMatch(t.Text, "^\\d{1,3}$")).ToList();
        if (names.Count != 1 || health.Count != 1 || levels.Count != 1) return false;
        int current, maximum, level;
        string[] value = health[0].Text.Split('/');
        return Int32.TryParse(value[0], out current) && Int32.TryParse(value[1], out maximum) &&
            maximum > 0 && current >= minimumHealth && current <= maximum && Int32.TryParse(levels[0].Text, out level) && level > 0;
    }

    private static string VisibleOwner(BjxLoginFrame frame)
    {
        if (frame.TopLeftHudCandidate)
        {
            var name = frame.Texts.First(t => t.Width > 0 && t.Height > 0 && (t.Window == 0 || t.Window == frame.Window) &&
                t.X >= 120 && t.X + t.Width <= 420 && t.Y >= 0 && t.Y + t.Height <= 55 && !String.IsNullOrEmpty(t.Text) && t.Text.Any(Char.IsLetter));
            if (OwnPortraitMatches(frame, name.Text) || frame.DungeonSystemMenu(switchingFromInjury:true) != null)
                return frame.BottomHudCharacter == null || frame.BottomHudCharacter == name.Text ? name.Text : null;
        }
        return frame.BottomHudCharacter;
    }

    internal static void Run(IBjxLoginUi ui, BjxAccount account, int timeoutSeconds, int verificationSeconds,
        Func<BjxLoginFrame, BjxRoleEntry> periodicEntry = null)
    {
        if (timeoutSeconds < 30 || timeoutSeconds > 600 || verificationSeconds < 30 || verificationSeconds > 1800)
            throw new InvalidOperationException("登录等待时间超出允许范围");
        string[] serverPath = account.Server.Split('/');
        if (serverPath.Length > 2 || serverPath.Any(s => s.Trim().Length == 0))
            throw new InvalidOperationException("区服请填写服务器名，或大区/服务器名");
        serverPath = serverPath.Select(s => s.Trim()).ToArray();
        DateTime deadline = ui.Now.AddSeconds(timeoutSeconds);
        DateTime? verifyStart = null;
        bool awaitingConsent = false;
        bool submitted = false, entered = false, characterSelected = false, switched = false;
        bool openedMenu = false, openedServer = false;
        bool closedDungeonTarget = false;
        bool accountCleared = false;
        bool switchConfirmed = false;
        bool announcementClosed = false;
        bool initialPromotionClosed = false, enteredPromotionClosed = false;
        BjxLoginText lastPromotion = null;
        DateTime promotionStableSince = DateTime.MinValue;
        bool initialRosterKept = false, enteredRosterKept = false;
        bool initialActivityHallClosed = false, enteredActivityHallClosed = false;
        bool initialServerClosed = false;
        bool initialCharacterClosed = false, defaultSceneChosen = false;
        bool initialSettingsClosed = false;
        bool gameExitOpened = false;
        bool returnedToLogin = false;
        int gameExitClicks = 0, stableMenuFrames = 0;
        DateTime stableMenuSince = DateTime.MinValue, lastGameExitClick = DateTime.MinValue;
        BjxLoginText stableExitTarget = null;
        int serverIndex = 0;
        string lastClick = null;
        DateTime lastClickAt = DateTime.MinValue;
        string connectServerBadge = null;
        DateTime dismissedBusyNoticeAt = DateTime.MinValue;
        DateTime? connectRetryAt = null;
        bool clearedInitialBusyNotice = false;
        string otherOwner = null;
        DateTime? inspectUntil = null;
        bool closedInitialMenu = false;
        bool closedInitialReturnMenu = false;
        ui.Log(periodicEntry == null ? "BJX 正在登录账号表第 " + account.Row + " 行" : "BJX 正在核对任务角色 " + account.Character);
        while (true)
        {
            if (ui.Cancelled) throw new OperationCanceledException(verifyStart.HasValue && awaitingConsent ? "手动协议确认等待已取消" : "登录已取消");
            BjxLoginFrame frame = ui.Capture();
            if (ui.Cancelled) throw new OperationCanceledException(verifyStart.HasValue && awaitingConsent ? "手动协议确认等待已取消" : "登录已取消");
            BjxLoginText previousPromotion = lastPromotion;
            lastPromotion = null;
            if (!frame.GameMenu) { stableExitTarget = null; stableMenuFrames = 0; }
            if (frame.Has("账号或密码错误|用户名或密码错误|密码错误|账号不存在|登录失败|登录过于频繁|账号被冻结|账号被封禁"))
                throw new InvalidOperationException("客户端报告登录失败，已停止；请手动检查账号状态，避免重复提交");

            // 默认扫码登录页可以主动切到密码页；提交后的安全验证只能人工完成。
            bool selectedTitle = submitted && !entered && serverIndex == serverPath.Length && frame.SelectedTitleServer(serverPath);
            if (selectedTitle && connectServerBadge != null && frame.CrossServerOnline)
                throw new InvalidOperationException("服务器提示该账号已经在其他区服登录，已停止本次进服；请在其他会话退出后再运行");
            bool consent = frame.ProtocolDialog || ConsentRequired(frame) || (selectedTitle && !frame.TitleAgreementChecked);
            bool passwordPage = frame.PasswordDialog && frame.Has("忘记密码") && frame.Has("验证码登录") &&
                frame.Has(PasswordFieldPattern) && frame.Has(LoginButtonPattern);
            BjxLoginText passwordMode = consent || submitted || passwordPage ? null : frame.Find("^(账号密码登录|密码登录|账号登录)$");
            bool verify = frame.Has("安全验证|登录验证|拖动滑块|完成拼图|请输入验证码|手机验证码|短信验证码|扫码验证|扫码登录|扫描二维码");
            if (consent || (verify && (submitted || passwordMode == null)))
            {
                stableExitTarget = null; stableMenuFrames = 0;
                if (!verifyStart.HasValue || awaitingConsent != consent)
                {
                    // A continuous human-confirmation period shares one bound even if its page type changes.
                    if (!verifyStart.HasValue) verifyStart = ui.Now;
                    awaitingConsent = consent;
                    ui.Log(consent ? "BJX 等待手动确认用户协议与隐私政策；请自行阅读并选择，页面消失后继续，可随时点停止" :
                        "BJX 等待手动完成验证码或扫码；完成后自动继续，可随时点停止");
                }
                if ((ui.Now - verifyStart.Value).TotalSeconds >= verificationSeconds)
                    throw new InvalidOperationException(consent ? "手动协议确认等待超时，已停止本次运行" : "手动验证等待超时，已停止本次运行");
                ui.Delay(500);
                continue;
            }
            if (verifyStart.HasValue)
            {
                deadline = deadline.Add(ui.Now - verifyStart.Value);
                verifyStart = null;
                ui.Log(awaitingConsent ? "BJX 协议确认页面已消失，继续核对登录状态" : "BJX 验证页面已消失，继续核对登录状态");
            }
            if (ui.Now >= deadline) throw new InvalidOperationException("登录页面等待超时，已停止；请检查页面识别或区服角色名称");
            BjxLoginText busyNotice = AccountInGameNotice(frame);
            if (busyNotice != null)
            {
                if ((ui.Now - dismissedBusyNoticeAt).TotalSeconds < 4)
                {
                    ui.Delay(500);
                    continue;
                }
                bool noticeAlreadyHandled = submitted ? connectRetryAt.HasValue : clearedInitialBusyNotice;
                if (noticeAlreadyHandled || (submitted && (connectServerBadge == null || characterSelected)))
                    throw new InvalidOperationException("服务器仍提示该账号正在游戏中，请确认账号已退出后再运行");

                BjxLoginText confirm = frame.Find("^确认$", t => (t.Window == 0 || t.Window == frame.Window) &&
                    t.X >= 860 && t.X + t.Width <= 1060 && t.Y >= 737 && t.Y + t.Height <= 835);
                if (confirm == null) { ui.Delay(500); continue; }
                ui.Click(confirm);
                dismissedBusyNoticeAt = ui.Now;
                if (submitted)
                {
                    connectRetryAt = ui.Now.AddSeconds(12);
                    lastClick = null;
                    ui.Log("BJX 服务器提示该账号正在游戏中，等待12秒后在原区服重试一次进服");
                }
                else
                {
                    clearedInitialBusyNotice = true;
                    ui.Log("BJX 已关闭遗留的账号在游戏中提示，继续核对登录入口");
                }
                ui.Delay(700);
                continue;
            }
            bool selectedAndEntered = submitted && serverIndex == serverPath.Length && characterSelected && entered;
            if ((!submitted || selectedAndEntered) && frame.RosterRecommendationVisible)
            {
                if (selectedAndEntered ? enteredRosterKept : initialRosterKept)
                    throw new InvalidOperationException("侠缘配置推荐在同一登录阶段再次出现，已停止");
                var keep = frame.KeepCurrentRoster;
                if (keep == null) { ui.Delay(300); continue; }
                CloseLoginOverlay(ui, deadline, "侠缘配置推荐", keep, f => f.RosterRecommendationVisible);
                if (selectedAndEntered) enteredRosterKept = true; else initialRosterKept = true;
                continue;
            }
            BjxLoginText dismissPromotion = !submitted || selectedAndEntered ? frame.PromotionContinue : null;
            if (dismissPromotion != null)
            {
                if (selectedAndEntered ? enteredPromotionClosed : initialPromotionClosed)
                    throw new InvalidOperationException("热点推送在当前登录阶段再次出现，已停止");
                // On entry the footer is readable before the game accepts its first click.
                if (previousPromotion == null || previousPromotion.Window != dismissPromotion.Window ||
                    previousPromotion.Text != dismissPromotion.Text || previousPromotion.X != dismissPromotion.X ||
                    previousPromotion.Y != dismissPromotion.Y || previousPromotion.Width != dismissPromotion.Width ||
                    previousPromotion.Height != dismissPromotion.Height)
                    promotionStableSince = ui.Now;
                if (ui.Now < promotionStableSince.AddSeconds(1))
                {
                    lastPromotion = dismissPromotion;
                    ui.Delay(300);
                    continue;
                }
                CloseLoginOverlay(ui, deadline, "热点推送", dismissPromotion, f => f.PromotionVisible);
                if (selectedAndEntered) enteredPromotionClosed = true; else initialPromotionClosed = true;
                continue;
            }
            if (ActivityHall(frame))
            {
                // The old character's open Hall and the target's first-entry version panel are
                // separate observations. Each stage gets one close; neither proves identity.
                if (selectedAndEntered ? enteredActivityHallClosed : initialActivityHallClosed)
                    throw new InvalidOperationException("花萼楼在当前登录阶段再次出现，已停止且不重复点击关闭");
                if (selectedAndEntered) enteredActivityHallClosed = true; else initialActivityHallClosed = true;
                var close = new BjxLoginText { Text = "花萼楼关闭", X = 1817, Y = 18, Width = 56, Height = 54, Window = frame.Window };
                CloseLoginOverlay(ui, deadline, "花萼楼", close, f => new[] { "花萼楼", "运营活动", "新内容", "江湖锦囊" }
                    .Any(label => f.Texts.Any(t => ActivityHallAnchor(f, t, label))));
                continue;
            }
            if (!submitted && frame.Has("^游戏设置$") && frame.Has("^恢复默认$"))
            {
                if (initialSettingsClosed) throw new InvalidOperationException("无法退出游戏设置，请手动关闭设置页后重试");
                ui.Click(new BjxLoginText { Text = "关闭游戏设置", X = 1817, Y = 18, Width = 60, Height = 55, Window = frame.Window });
                initialSettingsClosed = true; ui.Delay(700); continue;
            }
            if (frame.Has("离线场景.*下载资源") && frame.Has("^返回默认场景$") && frame.Has("^下载资源前往$"))
            {
                // 未认证时先退出旧角色的进入确认；认证完成后可进入无需下载的默认场景。
                if (!submitted)
                {
                    BjxLoginText cancel = frame.Find("^取消$");
                    if (cancel != null) { ClickOnce(ui, cancel, ref lastClick, ref lastClickAt); ui.Delay(700); continue; }
                }
                if (submitted && entered && characterSelected && !defaultSceneChosen)
                {
                    ui.Click(frame.Find("^返回默认场景$")); defaultSceneChosen = true;
                    ui.Log("BJX 当前场景资源未安装，已选择返回默认场景进入游戏"); ui.Delay(1000); continue;
                }
            }
            if (!submitted && frame.Has("^角色选择$") && frame.Has("^进入游戏$"))
            {
                if (initialCharacterClosed) throw new InvalidOperationException("无法返回账号登录页，请手动退出角色选择后重试");
                ui.Click(new BjxLoginText { Text = "返回登录页", X = 1817, Y = 18, Width = 65, Height = 60, Window = frame.Window });
                initialCharacterClosed = true; ui.Delay(700); continue;
            }
            if (!submitted && frame.Has("^大区与服务器$") && frame.Has("^确认选择$"))
            {
                if (initialServerClosed) throw new InvalidOperationException("无法返回账号登录页，请手动关闭选服页后重试");
                ui.Click(new BjxLoginText { Text = "选服页关闭", X = 1817, Y = 18, Width = 60, Height = 55, Window = frame.Window });
                initialServerClosed = true; ui.Delay(700); continue;
            }
            if (frame.Has("^[+*·\\s]*游戏公告$") && frame.Has("^[+*·\\s]*更新日志$"))
            {
                if (announcementClosed) throw new InvalidOperationException("公告未能关闭，请手动关闭后重试");
                ui.Click(new BjxLoginText { Text = "公告关闭", X = 1725, Y = 95, Width = 52, Height = 55, Window = frame.Window });
                ui.Log("BJX 已点击公告关闭，等待登录页面");
                announcementClosed = true; ui.Delay(800); continue;
            }

            bool inspectCurrent = !submitted && !switched && !openedMenu && !gameExitOpened && !returnedToLogin && gameExitClicks == 0;
            if (periodicEntry != null && !frame.LoginPopup && !frame.PasswordDialog && (inspectCurrent || selectedAndEntered))
            {
                bool returnMenu = frame.Has("角色界面.*登录界面") && frame.Has("^返回角色$") && frame.Has("^返回登录$");
                if (inspectCurrent && (frame.GameMenu || returnMenu))
                {
                    if (returnMenu && !closedInitialReturnMenu) { ui.Escape(); closedInitialReturnMenu = true; }
                    else if (!returnMenu && !closedInitialMenu) { ui.Escape(); closedInitialMenu = true; }
                    ui.Delay(350);
                    continue;
                }
                BjxRoleEntry entry = selectedAndEntered || !account.AmbiguousCharacter ? periodicEntry(frame) : BjxRoleEntry.Inspect;
                if (entry == BjxRoleEntry.Recovering) { ui.Delay(350); continue; }
                string observedOwner = VisibleOwner(frame);
                bool target = entry == BjxRoleEntry.TargetReady ||
                    ((frame.Main || frame.DungeonHud) && observedOwner == account.Character && (OwnPortraitMatches(frame, account.Character) ||
                        frame.BottomHudCharacter == account.Character));
                if (target && (selectedAndEntered || !account.AmbiguousCharacter))
                {
                    ui.Log("BJX 已核实任务角色 " + account.Character + "，继续本项");
                    return;
                }
                if (inspectCurrent && (frame.Main || frame.DungeonHud || frame.DungeonSystemMenu(switchingFromInjury:true) != null))
                {
                    string owner = target ? account.Character : observedOwner;
                    if (!inspectUntil.HasValue) inspectUntil = ui.Now.AddSeconds(10);
                    if (ui.Now >= inspectUntil.Value) throw new InvalidOperationException("未能在本人头像核实补跑角色");
                    if (owner == null || (owner == account.Character && !account.AmbiguousCharacter) || owner != otherOwner)
                    {
                        otherOwner = owner;
                        ui.Delay(350);
                        continue;
                    }
                    ui.Log("BJX 当前角色不符或角色名重复，按账号表验证目标区服和角色");
                }
                else { otherOwner = null; inspectUntil = null; }
            }

            if (!submitted && frame.Title)
            {
                BjxLoginText accountLogin = frame.Find("^登录$");
                if (accountLogin != null)
                {
                    try { ClickOnce(ui, accountLogin, ref lastClick, ref lastClickAt); }
                    catch (BjxLoginWindowChangedException)
                    {
                        ui.Log("BJX 登录入口准备输入时窗口已切换，丢弃旧标题页并重新截图");
                    }
                    ui.Delay(700);
                    continue;
                }
            }

            if (!submitted && !frame.LoginPopup && !frame.PasswordDialog && frame.Has("角色界面.*登录界面") && frame.Has("^返回角色$") && frame.Has("^返回登录$"))
            {
                // A click is not proof that the submenu opened. Latch only the observed result.
                gameExitOpened = true;
                if (returnedToLogin) throw new InvalidOperationException("返回登录后页面未变化，请手动检查");
                ui.Click(frame.Find("^返回登录$")); returnedToLogin = true;
                ui.Log("BJX 已选择返回登录，等待退出当前角色"); ui.Delay(1000); continue;
            }
            if (!submitted && !frame.LoginPopup && !frame.PasswordDialog && frame.GameMenu && !gameExitOpened && !returnedToLogin && !frame.Has("你确定要退出游戏吗"))
            {
                BjxLoginText exit = frame.Find("^退出$");
                bool sameTarget = stableExitTarget != null && stableExitTarget.Window == frame.Window &&
                    Math.Abs(stableExitTarget.X - exit.X) <= 12 && Math.Abs(stableExitTarget.Y - exit.Y) <= 12 &&
                    Math.Abs(stableExitTarget.Width - exit.Width) <= 24 && Math.Abs(stableExitTarget.Height - exit.Height) <= 24;
                if (!sameTarget)
                {
                    stableExitTarget = new BjxLoginText { Text = exit.Text, X = exit.X, Y = exit.Y, Width = exit.Width, Height = exit.Height, Window = frame.Window };
                    stableMenuFrames = 1; stableMenuSince = ui.Now;
                }
                else stableMenuFrames++;
                bool feedbackWaited = gameExitClicks == 0 || (ui.Now - lastGameExitClick).TotalMilliseconds >= 2000;
                if (stableMenuFrames >= 2 && (ui.Now - stableMenuSince).TotalMilliseconds >= 600 && feedbackWaited)
                {
                    if (gameExitClicks >= 3)
                        throw new InvalidOperationException("游戏退出入口已尝试三次但菜单仍未变化，已停止本次登录；尚未提交账号密码");
                    ui.Click(exit); gameExitClicks++; lastGameExitClick = ui.Now;
                    stableMenuFrames = 0; stableMenuSince = ui.Now;
                    ui.Log("BJX 已点击游戏退出入口，第 " + gameExitClicks + " 次，等待返回登录选项");
                    ui.Delay(700); continue;
                }
                ui.Delay(300); continue;
            }
            stableExitTarget = null; stableMenuFrames = 0;

            if (periodicEntry == null && selectedAndEntered && frame.DungeonHud && frame.TopLeftHudCandidate && OwnPortraitMatches(frame, account.Character))
            {
                ui.Log("BJX 已从指定区服进入主界面，并核对角色名称（秘境左上头像）");
                return;
            }
            if (inspectCurrent && !frame.LoginPopup && !frame.PasswordDialog)
            {
                var dungeonMenu=frame.DungeonSystemMenu(switchingFromInjury:true);
                if (dungeonMenu!=null)
                {
                    if (frame.TargetMenuOpen)
                    {
                        if (!closedDungeonTarget) { ui.Escape(); closedDungeonTarget=true; }
                    }
                    else
                    {
                        ui.Click(dungeonMenu); openedMenu=true;
                        ui.Log("BJX 已从原角色秘境打开系统菜单，接续换号");
                    }
                    ui.Delay(500); continue;
                }
            }
            if (frame.Main && !frame.PasswordDialog && !frame.LoginPopup)
            {
                if (entered && characterSelected && serverIndex == serverPath.Length && submitted)
                {
                    // Keep exact CSV identity verification within one of the two captured own HUDs.
                    bool correctCharacter = OwnCharacterMatches(frame, account.Character);
                    if (correctCharacter && periodicEntry == null)
                    {
                        ui.Log("BJX 已从指定区服进入主界面，并核对角色名称");
                        return;
                    }
                    ui.Delay(500);
                    continue;
                }
                // 不能仅凭已在主城就认定当前账号正确。
                if (submitted && !entered) throw new InvalidOperationException("尚未核实指定区服角色，却返回主界面；停止后续任务");
                BjxLoginText menu = frame.Find("^菜单$");
                if (!switched && !openedMenu && !gameExitOpened && !returnedToLogin && gameExitClicks == 0)
                {
                    if (menu != null) ui.Click(menu); else ui.Escape();
                    ui.Log("BJX 已打开游戏菜单，查找退出账号入口");
                    openedMenu = true;
                    ui.Delay(700);
                    continue;
                }
            }

            BjxLoginText switchButton = frame.Find("^(切换账号|切换帐号|更换账号|其他账号登录|其它账号登录|退出登录)$");
            if (!submitted && switchButton != null && !switched)
            {
                ui.Click(switchButton);
                ui.Log("BJX 已点击切换账号入口");
                switched = true;
                ui.Delay(700);
                continue;
            }
            if (switched && !switchConfirmed && !submitted && frame.Has("(确定|确认|是否).*(切换|退出|注销)|切换.*(账号|帐号)|退出.*登录"))
            {
                BjxLoginText confirm = frame.Find("^(确定|确认)$");
                if (confirm != null) { ui.Click(confirm); switchConfirmed = true; ui.Delay(700); continue; }
            }
            BjxLoginText accountField = submitted || passwordPage ? null : frame.Find("^(请输入账号|请输入帐号|请输入手机号/账号|手机号/账号|账号/手机号|账号|帐号)$");
            BjxLoginText passwordField = submitted ? null : frame.Find(PasswordFieldPattern);
            BjxLoginText login = submitted ? null : LoginButton(frame);
            // 无界西山居密码登录窗口会预填上次账号，账号框不一定有占位文字。
            // 该位置来自1920×1080实机XGLoginByPwdImpl，必须同时认出密码页特征。
            if (passwordPage && passwordField != null && login != null)
                accountField = new BjxLoginText { Text = "账号输入框", X = 778, Y = 413, Width = 364, Height = 56, Window = frame.Window };
            if (!submitted && accountField != null && passwordField != null && login != null)
            {
                if (accountCleared) throw new InvalidOperationException("账号输入后页面未正确切换，停止重复填写");
                ui.Fill(accountField, account.Account);
                if (ui.Cancelled) throw new OperationCanceledException();
                // 刷新密码框识别，防止键盘/页面变化后继续点击旧位置。
                frame = ui.Capture();
                if (ui.Cancelled) throw new OperationCanceledException();
                passwordField = frame.Find(PasswordFieldPattern);
                login = LoginButton(frame);
                if (passwordField == null || login == null)
                    throw new InvalidOperationException("输入账号后无法确认密码框和登录按钮，已停止");
                ui.Fill(passwordField, account.Password);
                accountCleared = true;
                if (ui.Cancelled) throw new OperationCanceledException();
                ui.Click(login);
                submitted = true;
                ui.Log("BJX 已提交登录，等待验证或选服，不会自动重试密码");
                ui.Delay(1000);
                continue;
            }
            if (!submitted && passwordMode != null)
            {
                ClickOnce(ui, passwordMode, ref lastClick, ref lastClickAt);
                ui.Delay(500);
                continue;
            }
            if (!submitted && frame.Has("^安全中心$"))
            {
                BjxLoginText otherMethod = frame.Find("^其他方式登录$");
                if (otherMethod != null) { ClickOnce(ui, otherMethod, ref lastClick, ref lastClickAt); ui.Log("BJX 已选择其他方式登录，核对密码页"); ui.Delay(700); continue; }
            }

            if (submitted && serverIndex < serverPath.Length)
            {
                if (frame.Title && !openedServer)
                {
                    var badges = frame.TitleServerBadges.ToList();
                    if (badges.Count == 1) { ui.Click(badges[0]); openedServer = true; ui.Log("BJX 已打开选服页面"); ui.Delay(700); continue; }
                }
                // 区服页在名称前有装饰图标，最近登录的服务器后会附角色数量。
                // 仅容忍这两种已观察到的 UI 装饰，仍按完整服务器名匹配。
                BjxLoginText server = frame.Find("^[+*·\\s]*" + Regex.Escape(serverPath[serverIndex]) + "\\s*(?:[（(]\\d+[)）])?$");
                if (server != null)
                {
                    ui.Click(server);
                    serverIndex++;
                    ui.Log("BJX 已选择区服层级 " + serverIndex);
                    ui.Delay(800);
                    continue;
                }
                BjxLoginText selectServer = frame.Find("^(选择服务器|选择区服|更换服务器|更换区服|服务器列表|选区)$");
                if (selectServer != null && !openedServer)
                {
                    ui.Click(selectServer); openedServer = true; ui.Delay(700); continue;
                }
            }
            if (submitted && serverIndex == serverPath.Length && !entered)
            {
                if (frame.Title)
                {
                    var badges = frame.TitleServerBadges.ToList();
                    if (connectRetryAt.HasValue)
                    {
                        if (ui.Now < connectRetryAt.Value) { ui.Delay(500); continue; }
                        if (badges.Count != 1 || badges[0].Text != connectServerBadge)
                            throw new InvalidOperationException("账号占用提示关闭后无法确认原区服，已停止进服重试");
                    }
                    if (!frame.TitleLayout || frame.TitleConnect == null) { ui.Delay(500); continue; }
                    if (!selectedTitle) throw new InvalidOperationException("标题页区服与账号表不符，已停止进服");
                    BjxLoginText connect = frame.TitleConnect;
                    connectServerBadge = badges[0].Text;
                    ClickOnce(ui, connect, ref lastClick, ref lastClickAt); ui.Delay(250); continue;
                }
                BjxLoginText enter = frame.Find("^(进入游戏|进入江湖|开始游戏)$");
                BjxLoginText character = frame.Find("^" + Regex.Escape(account.Character) + "$");
                if (!characterSelected && character != null && enter != null)
                {
                    ui.Click(character); characterSelected = true; ui.Log("BJX 已点击指定角色，等待确认进入"); ui.Delay(700); continue;
                }
                if (characterSelected && enter != null && character != null)
                {
                    ui.Click(enter);
                    entered = true;
                    DateTime entryDeadline = ui.Now.AddSeconds(30);
                    if (deadline < entryDeadline) deadline = entryDeadline;
                    ui.Log("BJX 等待所选角色进入主界面");
                    ui.Delay(1000);
                    continue;
                }
                // 选服确认只允许在服务器已按名称点击后进行，不能绕过角色选择。
                BjxLoginText serverConfirm = frame.Find("^(确定|确认|确认选择)$");
                if (!characterSelected && frame.Has("选择服务器|选择区服|大区与服务器") && serverConfirm != null)
                {
                    ClickOnce(ui, serverConfirm, ref lastClick, ref lastClickAt); ui.Delay(700); continue;
                }
            }
            // 初始标题页。只有没有密码框且尚未提交时才进入登录页面。
            if (!submitted && !frame.Main && !frame.Has("进入江湖|角色选择"))
            {
                BjxLoginText begin = frame.Find("^(开始游戏|点击进入游戏|点击屏幕进入游戏)$");
                if (begin != null) { ClickOnce(ui, begin, ref lastClick, ref lastClickAt); ui.Delay(700); continue; }
            }
            ui.Delay(500);
        }
    }

    private static void ClickOnce(IBjxLoginUi ui, BjxLoginText target, ref string last, ref DateTime when)
    {
        string key = target.Text + ":" + target.X + ":" + target.Y;
        if (last == key && (ui.Now - when).TotalSeconds < 8) return;
        if (last == key) throw new InvalidOperationException("登录按钮点击后页面没有变化，停止重复点击");
        ui.Click(target); last = key; when = ui.Now;
    }
}

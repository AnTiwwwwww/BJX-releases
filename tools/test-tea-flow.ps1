# Exercise BJX's tea states and guard conditions with an input-free client.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $project ('debug/tea-flow-test/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$testSource = Join-Path $sandbox 'TeaCases.cs'
Set-Content -LiteralPath $testSource -Encoding utf8 -Value @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

internal sealed class BjxMaaLoginUi : IDisposable
{
    internal BjxMaaLoginUi(IntPtr context) { throw new Exception("No real windows in this test"); }
    internal DateTime Now { get { throw new NotSupportedException(); } }
    internal bool Cancelled { get { throw new NotSupportedException(); } }
    internal BjxLoginFrame CaptureForTea(out byte[] png) { throw new NotSupportedException(); }
    internal void Click(BjxLoginText target) { throw new NotSupportedException(); }
    internal void SwipeTeaCards(bool right) { throw new NotSupportedException(); }
    internal void Delay(int ms) { throw new NotSupportedException(); }
    internal void Log(string message) { throw new NotSupportedException(); }
    internal static IntPtr BoundWindow(IntPtr context) { throw new NotSupportedException(); }
    internal static IntPtr MaaContextGetTasker(IntPtr context) { throw new NotSupportedException(); }
    internal static byte MaaTaskerStopping(IntPtr tasker) { throw new NotSupportedException(); }
    internal static string ReadUtf8(IntPtr value) { throw new NotSupportedException(); }
    public void Dispose() { }
}

internal static class BjxSessionActions
{
    internal static Dictionary<string, object> Parse(string value) { throw new NotSupportedException(); }
    internal static byte Fail(IntPtr context, string phase, Exception error) { throw new NotSupportedException(); }
    internal sealed class WindowLease : IDisposable
    {
        internal WindowLease(IntPtr window) { throw new NotSupportedException(); }
        public void Dispose() { }
    }
}

internal sealed class TeaClient : IBjxTeaUi, IDisposable
{
    internal string Screen = "main";
    internal bool Claimed, IgnoreRead, Blocked, ShowPopup, HoldClaim, AcquireFirst;
    internal bool IgnoreFirstRead, HidePaid, DisableAfterClick, FlickerOnEntry;
    internal int Free = 1, Paid = 5, Visits = 7, ClaimClicks, DrinkClicks, PopupClicks;
    internal int ReadDelay;
    internal readonly List<string> HeroClicks = new List<string>();
    internal readonly List<string> Messages = new List<string>();
    private readonly Bitmap pixels = new Bitmap(1920, 1080);
    private string hero;
    private bool activity, tea;
    private DateTime visitOpened;
    private DateTime? readDue;
    private int readyFrames;
    public DateTime Now { get; private set; }
    public bool Cancelled { get; set; }

    internal TeaClient() { Now = new DateTime(2026, 11, 23); }

    public BjxTeaView Capture()
    {
        if (readDue.HasValue && Now >= readDue.Value)
        {
            Free--;
            Visits++;
            readDue = null;
        }
        var page = new BjxLoginFrame { Window = 7, PasswordDialog = false };
        using (Graphics graphics = Graphics.FromImage(pixels))
        {
            graphics.Clear(Color.Black);
            if (Screen == "main")
            {
                Add(page, "花萼楼", 1345, 70);
                Add(page, "行记", 1420, 70);
                Add(page, "背包", 1570, 70);
                Add(page, "菜单", 1855, 70);
            }
            else if (Screen == "menu") Add(page, "侠影", 1680, 480);
            else if (Screen == "roster" || Screen == "filter")
            {
                Add(page, "红尘侠影", 64, 24);
                Add(page, "江湖侠客", 31, 1020);
                Add(page, Claimed ? "今日已领" : "点击领取", 1650, 1004);
                if (activity) Card(page, "景天", 940, "55级", false);
                else
                {
                    Card(page, "贺闲", 390, "未获得", false);
                    Card(page, "联动客", 715, "未获得", true);
                    Card(page, "何其鲜", 1040, "未获得", false);
                }
                if (Screen == "filter")
                {
                    Add(page, "重置", 1290, 511);
                    Add(page, "确认", 1506, 511);
                    Add(page, "喝茶结交", 1494, 105, 108);
                    Add(page, "活动", 1282, 174);
                    if (activity) graphics.FillRectangle(Brushes.White, 1242, 184, 14, 14);
                    if (tea) graphics.FillRectangle(Brushes.White, 1460, 114, 14, 14);
                }
            }
            else if (Screen == "detail")
            {
                Add(page, "侠客详情", 62, 26);
                Add(page, hero, 1125, 105);
                Add(page, "前往寻访", 1350, 1001);
            }
            else if (Screen == "visit")
            {
                Add(page, hero, 1526, 347);
                Add(page, "喝茶次数：" + Visits + "次", 830, 902, 200);
                Add(page, "开始翻阅", 1530, 895, 148);
                Add(page, Free.ToString(), 1540, 32, 22, 26);
                if (!HidePaid) Add(page, Paid.ToString(), 1666, 32, 22, 26);
                if (Now >= visitOpened.AddMilliseconds(950) && !Blocked && !(DisableAfterClick && DrinkClicks > 0))
                {
                    readyFrames++;
                    if (!FlickerOnEntry || readyFrames != 2)
                        graphics.FillRectangle(Brushes.Khaki, 1463, 903, 33, 26);
                }
                if (ShowPopup && DrinkClicks > 0)
                {
                    Add(page, AcquireFirst ? "点击空白关闭" : "本次未能结识侠客，点击空白关闭", 696, 996, 526, 44);
                    if (AcquireFirst) Add(page, "结识成功", 790, 253, 144, 44);
                }
            }
        }
        return new BjxTeaView(page, pixels);
    }

    public void Click(BjxLoginText target)
    {
        if (Cancelled) throw new OperationCanceledException();
        if (Screen == "main" && target.Text == "菜单") Screen = "menu";
        else if (Screen == "menu" && target.Text == "侠影") Screen = "roster";
        else if (Screen == "roster" && target.Text == "点击领取")
        {
            ClaimClicks++;
            if (!HoldClaim) Claimed = true;
        }
        else if (Screen == "roster" && target.X == 1720) Screen = "filter";
        else if (Screen == "filter" && target.Text == "重置") activity = tea = false;
        else if (Screen == "filter" && target.X == 1250) activity = true;
        else if (Screen == "filter" && target.X == 1466) tea = true;
        else if (Screen == "filter" && target.Text == "确认") Screen = "roster";
        else if (Screen == "roster" && target.Y == 530)
        {
            hero = activity ? "景天" : target.X == 390 ? "贺闲" : target.X == 715 ? "联动客" : "何其鲜";
            HeroClicks.Add(hero);
            Screen = "detail";
        }
        else if (Screen == "detail" && target.Text == "前往寻访")
        {
            Screen = "visit";
            visitOpened = Now;
            readyFrames = 0;
        }
        else if (Screen == "visit" && target.Text == "开始翻阅")
        {
            DrinkClicks++;
            if (IgnoreRead || IgnoreFirstRead && DrinkClicks == 1 || FlickerOnEntry && readyFrames <= 2) return;
            readDue = Now.AddMilliseconds(ReadDelay);
            if (AcquireFirst && DrinkClicks == 1) ShowPopup = true;
        }
        else if (Screen == "visit" && ShowPopup && target.X == 70) ShowPopup = ++PopupClicks < 2;
        else if (target.Y == 46 && target.X >= 1846)
        {
            if (Screen == "menu") Screen = "main";
            else if (Screen == "visit" || Screen == "roster") Screen = "menu";
            else if (Screen == "detail") Screen = "roster";
        }
        else throw new Exception("Unexpected tea action in " + Screen);
    }

    public void Delay(int ms) { Now = Now.AddMilliseconds(ms); }
    public void Swipe(bool right) { if (Screen != "roster") throw new Exception("Swipe outside the roster"); }
    public void Log(string message) { Messages.Add(message); }
    public void Dispose() { pixels.Dispose(); }

    private static void Card(BjxLoginFrame page, string name, int x, string status, bool eventBadge)
    {
        Add(page, eventBadge ? name + "活动" : name, x - 79, 207, 34, 101);
        Add(page, status, x - 48, 756, 96, 37);
    }

    private static void Add(BjxLoginFrame page, string text, int x, int y, int width = 62, int height = 35)
    {
        page.Texts.Add(new BjxLoginText { Text = text, X = x, Y = y, Width = width, Height = height, Window = 7 });
    }
}

internal static class TeaCases
{
    private static void Expect(bool check, string message)
    {
        if (!check) throw new Exception(message);
    }

    private static void Reject(Action action)
    {
        try { action(); }
        catch (BjxTeaStateException) { return; }
        throw new Exception("Unknown result was accepted");
    }

    internal static void Main()
    {
        using (var ui = new TeaClient())
        {
            BjxTeaFlow.Open(ui);
            BjxTeaFlow.Claim(ui);
            BjxTeaFlow.Claim(ui);
            Expect(ui.ClaimClicks == 1, "Free claim should be confirmed and never repeated");
            ui.ShowPopup = true;
            BjxTeaFlow.Drink(ui, "景天、联动客，贺闲,何其鲜", false);
            Expect(ui.HeroClicks.SequenceEqual(new[] { "贺闲" }), "Priority or activity skip was ignored");
            Expect(ui.DrinkClicks == 1 && ui.Free == 0 && ui.Paid == 5, "Spent beyond the free stock");
            Expect(ui.PopupClicks == 2, "A visible result did not retry closing after an ignored click");
            Expect(ui.Messages.Any(t => t.Contains("活动侠客已跳过") && t.Contains("景天") &&
                t.Contains("联动客") && !t.Contains("联动客活动")),
                "Activity names were not reported");
            BjxTeaFlow.Exit(ui);
            Expect(ui.Screen == "main", "Closing the visit should close the underlying menu");
        }
        using (var ui = new TeaClient { Screen = "roster", Claimed = true })
        {
            BjxTeaFlow.Drink(ui, "", true);
            Expect(ui.HeroClicks.Count == 0 && ui.DrinkClicks == 0, "List-only mode sent visit inputs");
            Expect(ui.Messages.Any(t => t.Contains("可饮茶侠客：何其鲜、贺闲")), "Scan did not identify tea names");
            BjxTeaFlow.Drink(ui, "不存在", false);
            Expect(ui.HeroClicks.Count == 0, "An unmatched priority fell back to an unrequested name");
            BjxTeaFlow.Drink(ui, "", false);
            Expect(ui.HeroClicks.SequenceEqual(new[] { "何其鲜" }), "Blank priority did not use the rightmost available hero");
        }
        using (var ui = new TeaClient { Screen = "roster", Free = 0 })
        {
            BjxTeaFlow.Drink(ui, "贺闲", false);
            Expect(ui.DrinkClicks == 0 && ui.Paid == 5, "A positive paid balance permitted a drink");
        }
        using (var ui = new TeaClient { Screen = "roster", AcquireFirst = true, Free = 2 })
        {
            BjxTeaFlow.Drink(ui, "贺闲、何其鲜", false);
            Expect(ui.HeroClicks.SequenceEqual(new[] { "贺闲", "何其鲜" }) && ui.DrinkClicks == 2 && ui.Free == 0,
                "After meeting the first hero the next listed hero was not selected");
        }
        using (var ui = new TeaClient { Screen = "roster", IgnoreRead = true })
        {
            Reject(delegate { BjxTeaFlow.Drink(ui, "贺闲", false); });
            Expect(ui.DrinkClicks == 1, "Unconfirmed read was repeated");
        }
        using (var ui = new TeaClient { Screen = "roster", IgnoreFirstRead = true, Paid = 0 })
        {
            BjxTeaFlow.Drink(ui, "贺闲", false);
            Expect(ui.DrinkClicks == 2 && ui.Free == 0 && ui.Visits == 8, "One ignored click was not recovered");
        }
        using (var ui = new TeaClient { Screen = "roster", IgnoreFirstRead = true, Paid = 0, HidePaid = true })
        {
            Reject(delegate { BjxTeaFlow.Drink(ui, "贺闲", false); });
            Expect(ui.DrinkClicks == 1, "A read was repeated with an unknown paid balance");
        }
        using (var ui = new TeaClient { Screen = "roster", IgnoreFirstRead = true, Paid = 0, DisableAfterClick = true })
        {
            Reject(delegate { BjxTeaFlow.Drink(ui, "贺闲", false); });
            Expect(ui.DrinkClicks == 1, "A read was repeated when the button was disabled");
        }
        using (var ui = new TeaClient { Screen = "roster", Paid = 0, ReadDelay = 10500 })
        {
            BjxTeaFlow.Drink(ui, "贺闲", false);
            Expect(ui.DrinkClicks == 1 && ui.Free == 0, "A delayed result caused another click");
        }
        using (var ui = new TeaClient { Screen = "roster", FlickerOnEntry = true })
        {
            BjxTeaFlow.Drink(ui, "贺闲", false);
            Expect(ui.DrinkClicks == 1 && ui.Free == 0, "A transient enabled-looking button was clicked");
        }
        using (var ui = new TeaClient { Screen = "roster", HoldClaim = true })
        {
            Reject(delegate { BjxTeaFlow.Claim(ui); });
            Expect(ui.ClaimClicks == 1, "Unconfirmed claim was repeated");
        }
        using (var ui = new TeaClient { Screen = "roster", Blocked = true })
        {
            Reject(delegate { BjxTeaFlow.Drink(ui, "贺闲", false); });
            Expect(ui.DrinkClicks == 0, "The disabled read was clicked");
        }
        using (var ui = new TeaClient { Cancelled = true })
        {
            bool cancelled = false;
            try { BjxTeaFlow.Open(ui); }
            catch (OperationCanceledException) { cancelled = true; }
            Expect(cancelled && ui.Screen == "main", "Cancellation did not stop navigation");
        }
        Console.WriteLine("PASS: 13 tea lifecycle scenarios with no live input.");
    }
}
'@
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $sandbox 'tea-cases.exe'
$compilerArgs = @('/nologo', '/target:exe', '/codepage:65001', '/reference:System.Drawing.dll', ('/out:' + $output),
    (Join-Path $PSScriptRoot 'bjx-accounts.cs'), (Join-Path $PSScriptRoot 'bjx-login-flow.cs'),
    (Join-Path $PSScriptRoot 'bjx-tea.cs'), $testSource)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw '茶饼回归测试未通过编译。' }
& $output
if ($LASTEXITCODE -ne 0) { throw '茶饼回归测试失败。' }

# 用假进程/假窗口执行真实生命周期决策；只在 debug 内读写虚构配置。
[CmdletBinding()]
param([string]$ResolveReadOnlyPath)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $root ('debug/game-process-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$harnessPath = Join-Path $sandbox 'GameProcessTests.cs'
$testExe = Join-Path $sandbox 'game-process-tests.exe'
$harness = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

internal sealed class FakeGame : IBjxGameProcessBackend
{
    internal List<BjxGameProcessInfo> Processes = new List<BjxGameProcessInfo>();
    internal Action<FakeGame> OnWait;
    internal Action<FakeGame, string> OnLaunch;
    internal Action<FakeGame> OnClose;
    internal Action<FakeGame> OnTerminate;
    internal Action<FakeGame> OnDeviceRemoval;
    internal int Launches, Closes, Kills, Resizes, Waits;
    internal int Width = 1920, Height = 1080;
    internal bool RejectResize;
    internal bool Visible = true;
    internal DateTime Clock = new DateTime(2026, 11, 11, 0, 0, 0, DateTimeKind.Utc);
    public int SessionId { get { return 1; } }
    public DateTime UtcNow { get { return Clock; } }
    public IList<BjxGameProcessInfo> FindProcesses(string exe) { return new List<BjxGameProcessInfo>(Processes); }
    public BjxGameProcessInfo ReadWindow(IntPtr window)
    {
        foreach (var process in Processes) if (process.Window == window && window != IntPtr.Zero) return process;
        return null;
    }
    public bool IsAlive(BjxGameProcessInfo expected)
    {
        foreach (var process in Processes) if (BjxGameProcess.SameProcess(process, expected)) return true;
        return false;
    }
    public bool TryAcknowledgeDeviceRemoval(BjxGameProcessInfo process)
    {
        if (OnDeviceRemoval == null) return false;
        OnDeviceRemoval(this);
        return true;
    }
    public void Launch(string exe) { Launches++; if (OnLaunch != null) OnLaunch(this, exe); }
    public void RequestClose(BjxGameProcessInfo process) { Closes++; if (OnClose != null) OnClose(this); }
    public void Terminate(BjxGameProcessInfo expected)
    {
        Kills++;
        if (OnTerminate != null) { OnTerminate(this); return; }
        Processes.RemoveAll(delegate(BjxGameProcessInfo process) { return BjxGameProcess.SameProcess(process, expected); });
    }
    public void Wait(int ms) { Waits++; Clock = Clock.AddMilliseconds(ms); if (OnWait != null) OnWait(this); }
    public int[] GetClientSize(IntPtr window) { return new[] { Width, Height }; }
    public void EnsureVisible(IntPtr window) { Visible = true; }
    public void SetClientSize(IntPtr window, int width, int height)
    {
        Resizes++;
        if (!RejectResize) { Width = width; Height = height; }
    }
}

internal static class GameProcessTests
{
    private static int count;
    private static string executable;
    private static string folder;
    private static BjxGameProcessInfo Game(int pid, int window)
    {
        return new BjxGameProcessInfo { ProcessId = pid, SessionId = 1, StartedUtcTicks = 12345 + pid,
            Executable = executable, Window = new IntPtr(window), WindowCount = window == 0 ? 0 : 1, IsGameWindow = window != 0 };
    }
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    private static void Fails<T>(Action action) where T : Exception
    {
        try { action(); } catch (T) { return; }
        throw new Exception("Expected " + typeof(T).Name);
    }
    private static void Test(string name, Action action) { action(); count++; Console.WriteLine("PASS: " + name); }
    private static FakeGame Existing()
    {
        var fake = new FakeGame(); fake.Processes.Add(Game(100, 200)); return fake;
    }
    private static string WriteClient(string installation)
    {
        string target = Path.Combine(installation, "bin", "vk_mb", "bin64_m", "JX3ClientX3DX64.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(target));
        File.WriteAllBytes(target, new byte[] { 0, 1 });
        return target;
    }
    private static IntPtr Start(FakeGame fake, Func<bool> cancel) { return BjxGameProcess.StartAndWaitCore(executable, 1, cancel, fake); }
    private static void Close(FakeGame fake, bool force, Func<bool> cancel, Action confirm = null)
    {
        var identity = BjxGameProcess.RequireWindowCore(new IntPtr(200), fake);
        BjxGameProcess.CloseCore(identity, force, 1, cancel, fake, confirm);
    }

    internal static int Main(string[] arguments)
    {
        try
        {
            folder = Path.Combine(arguments[0], "测试安装 中文 [1]");
            executable = Path.Combine(folder, "bin", "vk_mb", "bin64_m", "JX3ClientX3DX64.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(executable));
            File.WriteAllBytes(executable, new byte[] { 0, 1 });
            Test("GPU 设备移除提示确认后，等原进程退出才启动一次", delegate {
                var fake = Existing();
                fake.OnDeviceRemoval = f => { f.Processes.Clear(); f.OnDeviceRemoval = null; };
                fake.OnLaunch = (f, exe) => f.Processes.Add(Game(101, 201));
                Check(Start(fake, null) == new IntPtr(201) && fake.Launches == 1 && fake.Kills == 0, "did not replace the failed process safely");
            });
            Test("GPU 错误确认后旧进程仍存在时不启动第二个客户端", delegate {
                var fake = Existing();
                fake.OnDeviceRemoval = f => { };
                Fails<TimeoutException>(delegate { Start(fake, null); });
                Check(fake.Launches == 0 && fake.Kills == 0, "started before the failed client exited");
            });
            Test("安装根目录、带空格中文路径和带引号 EXE", delegate {
                Check(BjxGameProcess.ResolveExecutable(folder) == executable, "root resolution");
                Check(BjxGameProcess.ResolveExecutable("\"" + executable + "\"") == executable, "quoted path");
            });
            Test("空路径、旗舰版路径、命令参数、缺失 EXE 拒绝", delegate {
                Fails<ArgumentException>(delegate { BjxGameProcess.ResolveExecutable(" "); });
                Fails<ArgumentException>(delegate { BjxGameProcess.ResolveExecutable(Path.Combine(folder, "bin", "zhcn_hd", "bin64", "JX3ClientX3DX64.exe")); });
                Fails<ArgumentException>(delegate { BjxGameProcess.ResolveExecutable(executable + " --test"); });
                Fails<FileNotFoundException>(delegate { BjxGameProcess.ResolveExecutable(executable.Replace("测试安装", "不存在")); });
            });
            Test("安装目录内层级变化时自动寻找唯一无界客户端", delegate {
                string container = Path.Combine(arguments[0], "层级变化");
                string expected = WriteClient(Path.Combine(container, "版本2026", "游戏", "JX3_WJ"));
                Check(BjxGameProcess.ResolveExecutable(container) == expected, "nested installation discovery");
                Check(BjxGameProcess.ResolveExecutable(Path.GetDirectoryName(expected)) == expected, "client directory discovery");
            });
            Test("识别完整安装后不扫描大量深层资源目录", delegate {
                string container = Path.Combine(arguments[0], "资源很多的安装外层");
                string installation = Path.Combine(container, "无界安装");
                string expected = WriteClient(installation);
                string resource = Path.Combine(installation, "userdata");
                for (int i = 0; i < 12; i++) resource = Path.Combine(resource, "资源层" + i);
                Directory.CreateDirectory(resource);
                for (int i = 0; i < 2050; i++) Directory.CreateDirectory(Path.Combine(installation, "pak", "资源" + i));
                Check(BjxGameProcess.ResolveExecutable(installation) == expected, "direct installation prunes resource tree");
                Check(BjxGameProcess.ResolveExecutable(container) == expected, "nested installation prunes resource tree");
            });
            Test("同一安装目录有旗舰版或其他同名 EXE 时仍只选无界", delegate {
                string container = Path.Combine(arguments[0], "混合客户端");
                string expected = WriteClient(Path.Combine(container, "无界"));
                string flagship = Path.Combine(container, "旗舰", "bin", "zhcn_hd", "bin64", "JX3ClientX3DX64.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(flagship)); File.WriteAllBytes(flagship, new byte[] { 0 });
                File.WriteAllBytes(Path.Combine(container, "JX3ClientX3DX64.exe"), new byte[] { 0 });
                Check(BjxGameProcess.ResolveExecutable(container) == expected, "flagship ignored");
            });
            Test("两份有效无界安装明确报错，精确 EXE 仍可选择", delegate {
                string container = Path.Combine(arguments[0], "两份无界");
                string first = WriteClient(Path.Combine(container, "第一份"));
                WriteClient(Path.Combine(container, "另一份"));
                Fails<InvalidOperationException>(delegate { BjxGameProcess.ResolveExecutable(container); });
                Check(BjxGameProcess.ResolveExecutable(first) == first, "explicit exe disambiguates");
            });
            Test("只有旗舰版或其他同名程序时不启动", delegate {
                string container = Path.Combine(arguments[0], "没有无界");
                string flagship = Path.Combine(container, "bin", "zhcn_hd", "bin64", "JX3ClientX3DX64.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(flagship)); File.WriteAllBytes(flagship, new byte[] { 0 });
                Fails<FileNotFoundException>(delegate { BjxGameProcess.ResolveExecutable(container); });
            });
            Test("外层搜索深度和目录数量有限，超限不使用不完整搜索结果", delegate {
                string container = Path.Combine(arguments[0], "深层目录");
                string deep = container;
                for (int i = 0; i < 8; i++) deep = Path.Combine(deep, "层" + i);
                string expected = WriteClient(deep);
                Check(BjxGameProcess.ResolveExecutable(container) == expected, "outer depth 8 supported");
                string tooDeep = Path.Combine(arguments[0], "过深的外层目录");
                deep = tooDeep;
                for (int i = 0; i < 9; i++) deep = Path.Combine(deep, "层" + i);
                WriteClient(deep);
                Fails<InvalidOperationException>(delegate { BjxGameProcess.ResolveExecutable(tooDeep); });
                string wide = Path.Combine(arguments[0], "过多目录");
                WriteClient(Path.Combine(wide, "一份安装"));
                for (int i = 0; i < 2048; i++) Directory.CreateDirectory(Path.Combine(wide, "目录" + i));
                Fails<InvalidOperationException>(delegate { BjxGameProcess.ResolveExecutable(wide); });
            });
            Test("跳过 junction 候选和循环，不离开所选物理目录", delegate {
                string junctionRoot = Path.Combine(arguments[0], "junction-root");
                string expected = Path.Combine(junctionRoot, "bin", "vk_mb", "bin64_m", "JX3ClientX3DX64.exe");
                Check(BjxGameProcess.ResolveExecutable(junctionRoot) == expected, "junction loop skipped");
                string linked = Path.Combine(arguments[0], "junction-only");
                Fails<FileNotFoundException>(delegate { BjxGameProcess.ResolveExecutable(linked); });
                Fails<InvalidOperationException>(delegate { BjxGameProcess.ResolveExecutable(Path.Combine(linked, "redirect")); });
                Fails<InvalidOperationException>(delegate { BjxGameProcess.ResolveExecutable(Path.Combine(linked, "redirect", "bin", "vk_mb", "bin64_m", "JX3ClientX3DX64.exe")); });
            });
            Test("已有唯一窗口复用，不启动第二个进程", delegate {
                var fake = Existing(); Check(Start(fake, null).ToInt64() == 200 && fake.Launches == 0, "reuse");
            });
            Test("只启动一次，等待进程和窗口", delegate {
                var fake = new FakeGame();
                fake.OnLaunch = delegate(FakeGame f, string path) { f.Processes.Add(Game(100, 0)); };
                fake.OnWait = delegate(FakeGame f) { f.Processes[0] = Game(100, 200); };
                Check(Start(fake, null).ToInt64() == 200 && fake.Launches == 1, "single launch");
            });
            Test("已有进程正在加载时只等待", delegate {
                var fake = new FakeGame(); fake.Processes.Add(Game(100, 0));
                fake.OnWait = delegate(FakeGame f) { f.Processes[0] = Game(100, 200); };
                Check(Start(fake, null).ToInt64() == 200 && fake.Launches == 0, "loading reuse");
            });
            Test("多个目标进程不猜选", delegate {
                var fake = Existing(); fake.Processes.Add(Game(101, 201));
                Fails<InvalidOperationException>(delegate { Start(fake, null); }); Check(fake.Launches == 0, "ambiguity launch");
            });
            Test("其他会话和其他安装路径不当作目标", delegate {
                var fake = new FakeGame(); var otherSession = Game(101, 201); otherSession.SessionId = 2;
                var otherPath = Game(102, 202); otherPath.Executable = executable.Replace("测试安装", "另一个安装");
                fake.Processes.Add(otherSession); fake.Processes.Add(otherPath);
                fake.OnLaunch = delegate(FakeGame f, string path) { f.Processes.Add(Game(100, 200)); };
                Check(Start(fake, null).ToInt64() == 200 && fake.Launches == 1, "target identity");
            });
            Test("超时保留进程，不重复创建或强杀", delegate {
                var fake = new FakeGame();
                fake.OnLaunch = delegate(FakeGame f, string path) { f.Processes.Add(Game(100, 0)); };
                Fails<TimeoutException>(delegate { Start(fake, null); });
                Check(fake.Launches == 1 && fake.Processes.Count == 1 && fake.Kills == 0, "timeout effects");
            });
            Test("启动中的进程退出时不自动重启", delegate {
                var fake = new FakeGame(); fake.Processes.Add(Game(100, 0));
                fake.OnWait = delegate(FakeGame f) { f.Processes.Clear(); };
                Fails<InvalidOperationException>(delegate { Start(fake, null); }); Check(fake.Launches == 0, "no restart");
            });
            Test("开始前及等待中停止均不补启动", delegate {
                var before = new FakeGame();
                Fails<OperationCanceledException>(delegate { Start(before, delegate { return true; }); });
                Check(before.Launches == 0, "cancel before launch");
                var during = new FakeGame();
                Fails<OperationCanceledException>(delegate { Start(during, delegate { return during.Waits > 0; }); });
                Check(during.Launches == 1 && during.Kills == 0, "cancel wait");
            });
            Test("正常关闭等待真实退出，无强杀", delegate {
                var fake = Existing(); fake.OnWait = delegate(FakeGame f) { f.Processes.Clear(); };
                Close(fake, false, null); Check(fake.Closes == 1 && fake.Kills == 0, "graceful close");
            });
            Test("正常关闭立即退出时无需额外等待", delegate {
                var fake = Existing(); fake.OnClose = delegate(FakeGame f) { f.Processes.Clear(); };
                Close(fake, false, null); Check(fake.Closes == 1 && fake.Kills == 0 && fake.Waits == 0, "immediate close");
            });
            Test("正常关闭轮询确认页面，确认后真实退出", delegate {
                var fake = Existing(); int confirmations = 0;
                Close(fake, false, null, delegate {
                    Check(fake.Closes == 1 && fake.Processes.Count == 1, "confirm only original live process after close request");
                    if (++confirmations == 2) fake.Processes.Clear();
                });
                Check(confirmations == 2 && fake.Waits == 1 && fake.Kills == 0, "confirmed graceful exit");
            });
            Test("不存在或正常关闭立即退出后不调用确认", delegate {
                int confirmations = 0;
                var absent = Existing();
                var identity = BjxGameProcess.RequireWindowCore(new IntPtr(200), absent);
                absent.Processes.Clear();
                BjxGameProcess.CloseCore(identity, true, 1, null, absent, delegate { confirmations++; });
                var immediate = Existing(); immediate.OnClose = delegate(FakeGame f) { f.Processes.Clear(); };
                Close(immediate, true, null, delegate { confirmations++; });
                Check(confirmations == 0 && absent.Closes == 0 && immediate.Kills == 0, "no confirmation after exit");
                var duringWait = Existing(); duringWait.OnWait = delegate(FakeGame f) { f.Processes.Clear(); };
                Close(duringWait, true, null, delegate { confirmations++; });
                Check(confirmations == 1 && duringWait.Kills == 0, "no repeated confirmation after wait observes exit");
            });
            Test("关闭请求前后或等待中取消均不再确认或强杀", delegate {
                int confirmations = 0;
                var before = Existing();
                Fails<OperationCanceledException>(delegate { Close(before, true, delegate { return true; }, delegate { confirmations++; }); });
                Check(confirmations == 0 && before.Closes == 0, "cancel before request");
                bool stopped = false;
                var afterRequest = Existing(); afterRequest.OnClose = delegate { stopped = true; };
                Fails<OperationCanceledException>(delegate { Close(afterRequest, true, delegate { return stopped; }, delegate { confirmations++; }); });
                Check(confirmations == 0 && afterRequest.Kills == 0, "cancel after request");
                var during = Existing();
                Fails<OperationCanceledException>(delegate { Close(during, true, delegate { return during.Waits > 0; }, delegate { confirmations++; }); });
                Check(confirmations == 1 && during.Waits == 1 && during.Kills == 0, "cancel during confirmation wait");
            });
            Test("确认回调期间取消立即传播，不额外等待或强杀", delegate {
                var fake = Existing(); bool stopped = false; int confirmations = 0;
                Fails<OperationCanceledException>(delegate { Close(fake, true, delegate { return stopped; }, delegate { confirmations++; stopped = true; }); });
                Check(confirmations == 1 && fake.Waits == 0 && fake.Kills == 0, "cancel in confirmation");
            });
            Test("确认异常且原进程仍在时传播原异常，不转强杀", delegate {
                var fake = Existing(); var expected = new InvalidOperationException("isolated confirmation failure");
                Exception actual = null;
                try { Close(fake, true, null, delegate { throw expected; }); } catch (Exception error) { actual = error; }
                Check(Object.ReferenceEquals(actual, expected) && fake.Kills == 0 && fake.Waits == 0 && fake.Processes.Count == 1, "confirmation failure preserves client");
            });
            Test("确认回调与原进程退出竞态时按退出成功", delegate {
                var fake = Existing(); int confirmations = 0;
                Close(fake, false, null, delegate { confirmations++; fake.Processes.Clear(); throw new InvalidOperationException("window disappeared"); });
                Check(confirmations == 1 && fake.Kills == 0 && fake.Waits == 0, "exit races confirmation error");
            });
            Test("确认异常期间 PID 被复用时保留替代进程", delegate {
                var fake = Existing();
                Close(fake, true, null, delegate {
                    var replacement = Game(100, 200); replacement.StartedUtcTicks++; fake.Processes[0] = replacement;
                    throw new InvalidOperationException("original window disappeared");
                });
                Check(fake.Kills == 0 && fake.Processes.Count == 1 && fake.Waits == 0, "confirmation keeps replacement identity");
            });
            Test("确认耗时计入原关闭期限，不重置或追加等待", delegate {
                var fake = Existing(); int confirmations = 0;
                Fails<TimeoutException>(delegate { Close(fake, false, null, delegate { confirmations++; fake.Clock = fake.Clock.AddMilliseconds(1500); }); });
                Check(confirmations == 1 && fake.Waits == 0 && fake.Kills == 0, "confirmation consumes timeout budget");
            });
            Test("强制终止后的退出等待不再确认页面", delegate {
                var fake = Existing(); int confirmations = 0;
                fake.OnTerminate = delegate { };
                fake.OnWait = delegate(FakeGame f) { if (f.Kills > 0) f.Processes.Clear(); };
                Close(fake, true, null, delegate { Check(fake.Kills == 0, "no confirmation after forced termination"); confirmations++; });
                Check(confirmations == 5 && fake.Kills == 1 && fake.Waits == 6 && fake.Processes.Count == 0, "force wait excludes confirmation");
            });
            Test("未启用强制结束时超时保留进程", delegate {
                var fake = Existing(); Fails<TimeoutException>(delegate { Close(fake, false, null); });
                Check(fake.Processes.Count == 1 && fake.Closes == 1 && fake.Kills == 0, "graceful timeout");
            });
            Test("明确允许时才在正常关闭超时后结束原进程", delegate {
                var fake = Existing(); Close(fake, true, null);
                Check(fake.Closes == 1 && fake.Kills == 1 && fake.Processes.Count == 0, "force close");
            });
            Test("停止关闭等待后不补强杀", delegate {
                var fake = Existing(); Fails<OperationCanceledException>(delegate { Close(fake, true, delegate { return fake.Waits > 0; }); });
                Check(fake.Closes == 1 && fake.Kills == 0, "cancel close");
            });
            Test("没有已核验进程时拒绝关闭，不转向别的客户端", delegate {
                var fake = new FakeGame(); fake.Processes.Add(Game(101, 201));
                Fails<InvalidOperationException>(delegate { Close(fake, true, null); });
                Check(fake.Closes == 0 && fake.Kills == 0, "absent close");
            });
            Test("关闭请求前窗口消失时等待已核验的进程退出", delegate {
                var fake = Existing();
                var original = BjxGameProcess.RequireWindowCore(new IntPtr(200), fake);
                fake.Processes[0] = Game(100, 0);
                int confirmations = 0;
                fake.OnWait = delegate(FakeGame f) { if (f.Waits == 2) f.Processes.Clear(); };
                BjxGameProcess.CloseCore(original, false, 1, null, fake, delegate { confirmations++; });
                Check(fake.Waits == 2 && fake.Closes == 0 && fake.Kills == 0 && confirmations == 0, "windowless process settles without input");
            });
            Test("原进程仍活着时窗口重建不能视为正常退出", delegate {
                var fake = Existing();
                var original = BjxGameProcess.RequireWindowCore(new IntPtr(200), fake);
                fake.Processes[0] = Game(100, 201);
                fake.Processes.Add(Game(101, 200));
                int confirmations = 0;
                Fails<TimeoutException>(delegate {
                    BjxGameProcess.CloseCore(original, false, 1, null, fake, delegate { confirmations++; });
                });
                Check(fake.Processes.Count == 2 && fake.Closes == 0 && fake.Kills == 0 && confirmations == 0, "no input or success for recreated or replaced windows");
            });
            Test("退出确认过程中原窗口消失时仍等待原进程", delegate {
                var fake = Existing();
                int confirmations = 0;
                fake.OnWait = delegate(FakeGame f) { if (f.Waits == 2) f.Processes.Clear(); };
                Close(fake, false, null, delegate {
                    confirmations++;
                    fake.Processes[0] = Game(100, 0);
                    throw new InvalidOperationException("window disappeared before process exited");
                });
                Check(fake.Waits == 2 && fake.Closes == 1 && fake.Kills == 0 && confirmations == 1, "closed after process exit");
            });
            Test("错误窗口类、其他会话、旗舰版、多个窗口均拒绝关闭", delegate {
                for (int variant = 0; variant < 4; variant++)
                {
                    var fake = Existing();
                    if (variant == 0) fake.Processes[0].IsGameWindow = false;
                    if (variant == 1) fake.Processes[0].SessionId = 2;
                    if (variant == 2) fake.Processes[0].Executable = executable.Replace("vk_mb", "zhcn_hd");
                    if (variant == 3) fake.Processes[0].WindowCount = 2;
                    Fails<InvalidOperationException>(delegate { Close(fake, true, null); });
                    Check(fake.Closes == 0 && fake.Kills == 0, "bad window");
                }
            });
            Test("PID 复用时原进程视为退出，不误杀新进程", delegate {
                var fake = Existing(); fake.OnWait = delegate(FakeGame f) {
                    var replacement = Game(100, 200); replacement.StartedUtcTicks++; f.Processes[0] = replacement;
                };
                Close(fake, true, null); Check(fake.Kills == 0 && fake.Processes.Count == 1, "pid reuse");
            });
            Test("启动时实测客户区并调整到 1920×1080", delegate {
                var fake = Existing(); fake.Height = 1017; Start(fake, null);
                Check(fake.Width == 1920 && fake.Height == 1080 && fake.Resizes == 1, "client size");
            });
            Test("已有正确尺寸的隐藏或最小化窗口也要还原", delegate {
                var fake = Existing(); fake.Visible = false; Start(fake, null);
                Check(fake.Visible && fake.Launches == 0 && fake.Resizes == 0, "restore existing");
            });
            Test("窗口拒绝调整时失败，不谎报分辨率成功", delegate {
                var fake = Existing(); fake.Height = 1017; fake.RejectResize = true;
                Fails<InvalidOperationException>(delegate { Start(fake, null); }); Check(fake.Resizes == 3, "bounded resize");
            });
            Test("仅修改三个窗口设置，字节保留其他配置并生成备份", delegate {
                string ini = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(executable)), "config.ini");
                string text = "[Visual]\r\nStandardCanvasHeight=960\r\nCanvasWidth=1600\r\nCanvasHeight=1017\r\nFullScreen=1\r\nUnknown=\u00ff\u00fe\u00a1\r\n";
                byte[] original = Encoding.GetEncoding(28591).GetBytes(text); File.WriteAllBytes(ini, original);
                string backup = BjxGameProcess.PrepareWindowedConfig(executable);
                Check(backup != null && Convert.ToBase64String(File.ReadAllBytes(backup)) == Convert.ToBase64String(original), "byte backup");
                string changed = Encoding.GetEncoding(28591).GetString(File.ReadAllBytes(ini));
                Check(changed == text.Replace("CanvasWidth=1600", "CanvasWidth=1920").Replace("CanvasHeight=1017", "CanvasHeight=1080").Replace("FullScreen=1", "FullScreen=0"), "exact window fields");
                Check(BjxGameProcess.PrepareWindowedConfig(executable) == null, "no redundant write");
            });
            Test("窗口配置键缺失或重复时不覆盖原文件", delegate {
                string ini = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(executable)), "config.ini");
                string text = "CanvasWidth=1600\nCanvasWidth=1280\nCanvasHeight=900\nFullScreen=0\n";
                File.WriteAllText(ini, text, new UTF8Encoding(false));
                Fails<InvalidOperationException>(delegate { BjxGameProcess.PrepareWindowedConfig(executable); });
                Check(File.ReadAllText(ini) == text, "ambiguous config preserved");
            });
            if (arguments.Length > 1)
            {
                Test("指定实际目录仅解析路径，不启动或修改游戏", delegate {
                    var elapsed = System.Diagnostics.Stopwatch.StartNew();
                    string resolved = BjxGameProcess.ResolveExecutable(arguments[1]);
                    Console.WriteLine("READONLY RESOLVED: " + resolved + " (" + elapsed.ElapsedMilliseconds + " ms)");
                });
            }
            Console.WriteLine("PASS: " + count + " lifecycle/configuration cases; no real game process or input.");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.ToString()); return 1; }
    }
}
'@
Set-Content -LiteralPath $harnessPath -Value $harness -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$compilerArgs = @('/nologo', '/target:exe', '/platform:x64', '/codepage:65001', ('/out:' + $testExe), (Join-Path $PSScriptRoot 'bjx-game-process.cs'), $harnessPath)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw '进程模块测试编译失败' }
# 所有 junction 的入口与目标均位于本次新建的隔离目录，保留样本供复查。
$junctionRoot = Join-Path $sandbox 'junction-root'
$junctionTarget = Join-Path $sandbox 'junction-target'
$junctionOnly = Join-Path $sandbox 'junction-only'
foreach ($testInstallation in @($junctionRoot, $junctionTarget)) {
    $testBin = Join-Path $testInstallation 'bin/vk_mb/bin64_m'
    New-Item -ItemType Directory -Path $testBin -Force | Out-Null
    [IO.File]::WriteAllBytes((Join-Path $testBin 'JX3ClientX3DX64.exe'), [byte[]] @(0, 1))
}
New-Item -ItemType Directory -Path $junctionOnly -Force | Out-Null
New-Item -ItemType Junction -Path (Join-Path $junctionRoot 'loop') -Value $junctionRoot | Out-Null
New-Item -ItemType Junction -Path (Join-Path $junctionRoot 'linked-install') -Value $junctionTarget | Out-Null
New-Item -ItemType Junction -Path (Join-Path $junctionOnly 'redirect') -Value $junctionTarget | Out-Null
$testArguments = @($sandbox)
if (-not [string]::IsNullOrWhiteSpace($ResolveReadOnlyPath)) { $testArguments += $ResolveReadOnlyPath }
& $testExe @testArguments
if ($LASTEXITCODE -ne 0) { throw '进程模块测试失败' }

# 真实进程回归：父进程重定向 helper 的输出，helper 调用生产 Launch 创建
# 一个不显示窗口的 WinExe dummy。dummy 仍存活时，两条输出管道都必须收到 EOF。
$pipeRoot = Join-Path $sandbox '管道隔离 中文 [2]'
$dummyDirectory = Join-Path $pipeRoot 'bin/vk_mb/bin64_m'
New-Item -ItemType Directory -Path $dummyDirectory -Force | Out-Null
$dummyExe = Join-Path $dummyDirectory 'JX3ClientX3DX64.exe'
$dummySource = Join-Path $sandbox 'PipeDummy.cs'
$helperSource = Join-Path $sandbox 'PipeHelper.cs'
$helperExe = Join-Path $sandbox 'pipe-helper.exe'
$stopEventName = 'Local\BJX.GamePipeTest.' + [guid]::NewGuid().ToString('n')
$readyFile = Join-Path $dummyDirectory 'pipe-test-ready.txt'
Set-Content -LiteralPath (Join-Path $dummyDirectory 'pipe-test-event.txt') -Value $stopEventName -Encoding utf8
Set-Content -LiteralPath (Join-Path (Split-Path $dummyDirectory -Parent) 'config.ini') -Encoding utf8 -Value @'
[Visual]
CanvasWidth=1920
CanvasHeight=1080
FullScreen=0
'@
Set-Content -LiteralPath $dummySource -Encoding utf8 -Value @'
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
internal static class PipeDummy
{
    [DllImport("kernel32.dll")] private static extern IntPtr GetConsoleWindow();
    private static int Main()
    {
        string directory = AppDomain.CurrentDomain.BaseDirectory;
        string name = File.ReadAllText(Path.Combine(directory, "pipe-test-event.txt")).Trim();
        using (var stop = new EventWaitHandle(false, EventResetMode.ManualReset, name))
        using (Process self = Process.GetCurrentProcess())
        {
            string ready = Path.Combine(directory, "pipe-test-ready.txt");
            File.WriteAllLines(ready + ".tmp", new[] {
                self.Id.ToString(CultureInfo.InvariantCulture),
                self.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture),
                Path.GetFullPath(self.MainModule.FileName),
                Environment.CurrentDirectory,
                Environment.GetCommandLineArgs().Length.ToString(CultureInfo.InvariantCulture),
                GetConsoleWindow().ToInt64().ToString(CultureInfo.InvariantCulture)
            });
            File.Move(ready + ".tmp", ready);
            // 即使测试执行器异常退出，也不会留下永久后台 dummy。
            stop.WaitOne(30000);
        }
        return 0;
    }
}
'@
Set-Content -LiteralPath $helperSource -Encoding utf8 -Value @'
using System;
using System.IO;
using System.Reflection;
using System.Text;
internal static class PipeHelper
{
    private static int Main(string[] arguments)
    {
        Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        try
        {
            var type = typeof(BjxGameProcess).GetNestedType("WindowsBackend", BindingFlags.NonPublic);
            var native = (IBjxGameProcessBackend)Activator.CreateInstance(type, true);
            native.Launch(arguments[0]);
            Console.WriteLine("helper-output-complete");
            Console.Error.WriteLine("helper-error-complete");
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.ToString()); return 1; }
    }
}
'@
& $compiler '/nologo' '/target:winexe' '/platform:x64' '/codepage:65001' ('/out:' + $dummyExe) $dummySource
if ($LASTEXITCODE -ne 0) { throw '隔离 dummy 编译失败' }
& $compiler '/nologo' '/target:winexe' '/platform:x64' '/codepage:65001' ('/out:' + $helperExe) (Join-Path $PSScriptRoot 'bjx-game-process.cs') $helperSource
if ($LASTEXITCODE -ne 0) { throw '隔离 helper 编译失败' }

$helperStart = [Diagnostics.ProcessStartInfo]::new()
$helperStart.FileName = $helperExe
$helperStart.UseShellExecute = $false
$helperStart.CreateNoWindow = $true
$helperStart.RedirectStandardOutput = $true
$helperStart.RedirectStandardError = $true
$helperStart.ArgumentList.Add($dummyExe)
$helper = $null
$ownedDummy = $null
try {
    $helper = [Diagnostics.Process]::Start($helperStart)
    $stdout = $helper.StandardOutput.ReadToEndAsync()
    $stderr = $helper.StandardError.ReadToEndAsync()
    if (-not $helper.WaitForExit(5000)) { throw '隔离 helper 未及时退出' }
    $limit = [Diagnostics.Stopwatch]::StartNew()
    while (-not (Test-Path -LiteralPath $readyFile) -and $limit.ElapsedMilliseconds -lt 5000) { Start-Sleep -Milliseconds 50 }
    if (-not (Test-Path -LiteralPath $readyFile)) { throw '隔离 dummy 未报告启动' }
    $report = [IO.File]::ReadAllLines($readyFile)
    if ($report.Count -ne 6) { throw '隔离 dummy 启动记录不完整' }
    $ownedDummy = [Diagnostics.Process]::GetProcessById([int] $report[0])
    $null = $ownedDummy.Handle
    if ($ownedDummy.MainModule.FileName -ine $dummyExe -or
        $ownedDummy.StartTime.ToUniversalTime().Ticks -ne [long] $report[1]) {
        throw '隔离 dummy 身份不匹配'
    }
    if ($report[2] -ine $dummyExe -or $report[3] -ine $dummyDirectory -or $report[4] -ne '1' -or $report[5] -ne '0') {
        throw 'dummy 的程序路径、工作目录、argv 或无控制台条件不正确'
    }
    if (-not [Threading.Tasks.Task]::WaitAll([Threading.Tasks.Task[]] @($stdout, $stderr), 3000)) {
        throw 'helper 已退出但 stdout/stderr 未返回 EOF，dummy 仍继承了输出管道'
    }
    if ($helper.ExitCode -ne 0 -or $stdout.Result.Trim() -ne 'helper-output-complete' -or $stderr.Result.Trim() -ne 'helper-error-complete') {
        throw '隔离 helper 退出或输出不符合预期'
    }
    if ($ownedDummy.HasExited) { throw 'dummy 提前退出，不能证明输出管道与游戏生命周期独立' }
    Write-Output 'PASS: 真实 WinExe dummy 仍存活时，helper stdout/stderr 已收到 EOF；路径/CWD/argv 正确，无窗口或控制台。'
}
finally {
    # 只回收本测试路径、PID、启动时刻都匹配的进程，不按游戏进程名批量关闭。
    if (-not $ownedDummy -and (Test-Path -LiteralPath $readyFile)) {
        try {
            $report = [IO.File]::ReadAllLines($readyFile)
            if ($report.Count -ge 3) {
                $candidateDummy = [Diagnostics.Process]::GetProcessById([int] $report[0])
                $null = $candidateDummy.Handle
                if ($candidateDummy.MainModule.FileName -ieq $dummyExe -and
                    $candidateDummy.StartTime.ToUniversalTime().Ticks -eq [long] $report[1]) {
                    $ownedDummy = $candidateDummy
                } else { $candidateDummy.Dispose() }
            }
        } catch [ArgumentException] { }
    }
    if ($ownedDummy) {
        try {
            if (-not $ownedDummy.HasExited -and $ownedDummy.MainModule.FileName -ieq $dummyExe -and
                $ownedDummy.StartTime.ToUniversalTime().Ticks -eq [long] $report[1]) {
                $stopSignal = [Threading.EventWaitHandle]::OpenExisting($stopEventName)
                try { $null = $stopSignal.Set() } finally { $stopSignal.Dispose() }
                if (-not $ownedDummy.WaitForExit(5000)) { $ownedDummy.Kill(); $ownedDummy.WaitForExit(5000) | Out-Null }
            }
        } finally { $ownedDummy.Dispose() }
    }
    if ($helper) {
        if (-not $helper.HasExited) { $helper.Kill(); $helper.WaitForExit(5000) | Out-Null }
        $helper.Dispose()
    }
}

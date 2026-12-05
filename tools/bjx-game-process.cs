// 无界进程管理。只认无界安装布局、当前会话和 KGWin32App 游戏窗口。
// OS 调用集中在 Backend；测试以假进程替换该边界，不会启动或关闭真实游戏。
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal sealed class BjxGameProcessInfo
{
    internal int ProcessId;
    internal int SessionId;
    internal long StartedUtcTicks;
    internal string Executable;
    internal IntPtr Window;
    internal int WindowCount;
    internal bool IsGameWindow;
}

internal interface IBjxGameProcessBackend
{
    int SessionId { get; }
    DateTime UtcNow { get; }
    IList<BjxGameProcessInfo> FindProcesses(string executable);
    BjxGameProcessInfo ReadWindow(IntPtr window);
    bool IsAlive(BjxGameProcessInfo process);
    bool TryAcknowledgeDeviceRemoval(BjxGameProcessInfo process);
    void Launch(string executable);
    void RequestClose(BjxGameProcessInfo process);
    void Terminate(BjxGameProcessInfo process);
    void EnsureVisible(IntPtr window);
    int[] GetClientSize(IntPtr window);
    void SetClientSize(IntPtr window, int width, int height);
    void Wait(int milliseconds);
}

internal static class BjxGameProcess
{
    internal const string ExecutableName = "JX3ClientX3DX64.exe";
    private static readonly string RelativeExecutable = Path.Combine("bin", "vk_mb", "bin64_m", ExecutableName);
    private static readonly IBjxGameProcessBackend Native = new WindowsBackend();
    private static readonly Dictionary<IntPtr, BjxGameProcessInfo> KnownWindows = new Dictionary<IntPtr, BjxGameProcessInfo>();

    internal static string ResolveExecutable(string rootOrExe)
    {
        if (String.IsNullOrWhiteSpace(rootOrExe))
            throw new ArgumentException("请填写无界安装目录或客户端 EXE 路径。");
        string value = rootOrExe.Trim();
        if (value.Length >= 2 && value[0] == '"' && value[value.Length - 1] == '"')
            value = value.Substring(1, value.Length - 2);
        string full = Path.GetFullPath(value);
        if (Directory.Exists(full)) full = FindInstalledExecutable(full);
        full = Path.GetFullPath(full);
        if (!IsClientPath(full))
            throw new ArgumentException("请选择无界目录，或 bin\\vk_mb\\bin64_m\\JX3ClientX3DX64.exe；不支持旗舰版和系列启动器。");
        if (!File.Exists(full)) throw new FileNotFoundException("找不到无界客户端 EXE，请检查安装目录。");
        RequirePhysicalDirectory(Path.GetDirectoryName(full));
        if ((File.GetAttributes(full) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("客户端 EXE 是文件链接，请选择实际的无界客户端。");
        return full;
    }

    private static string FindInstalledExecutable(string installation)
    {
        RequirePhysicalDirectory(installation);
        // 限制只约束寻找安装单元的外层目录。标准布局一旦命中，就不扫描
        // 该安装内部的 pak、userdata、插件等资源；并列安装仍继续检查。
        const int maxDepth = 8;
        const int maxDirectories = 2048;
        var pending = new Queue<KeyValuePair<string, int>>();
        pending.Enqueue(new KeyValuePair<string, int>(installation, 0));
        int directories = 1;
        string match = null;
        while (pending.Count > 0)
        {
            KeyValuePair<string, int> current = pending.Dequeue();
            // 每层重新检查，不跟随 junction/symlink，因此目录循环不会进入队列。
            if ((File.GetAttributes(current.Key) & FileAttributes.ReparsePoint) != 0) continue;
            try
            {
                string candidate = Path.Combine(current.Key, RelativeExecutable);
                if (!IsPhysicalClientFile(candidate)) candidate = Path.Combine(current.Key, ExecutableName);
                if (IsPhysicalClientFile(candidate))
                {
                    if (match != null)
                        throw new InvalidOperationException("安装目录下发现多个无界客户端，请填写要启动的完整 EXE 路径。");
                    match = Path.GetFullPath(candidate);
                    continue;
                }
                foreach (string directory in Directory.EnumerateDirectories(current.Key, "*", SearchOption.TopDirectoryOnly))
                {
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) continue;
                    // 超界时拒绝使用已找到的候选，避免漏掉另一份并列安装。
                    if (current.Value >= maxDepth || ++directories > maxDirectories)
                        throw new InvalidOperationException("安装目录外层搜索范围过大（最多8层、2048个目录；已识别安装内部不扫描），请填写更具体的无界目录或完整 EXE 路径。");
                    pending.Enqueue(new KeyValuePair<string, int>(directory, current.Value + 1));
                }
            }
            catch (UnauthorizedAccessException)
            {
                throw new InvalidOperationException("无法完整读取所选安装目录，请填写更具体的无界目录或完整 EXE 路径。");
            }
        }
        if (match == null)
            throw new FileNotFoundException("所选目录的子目录中没有找到无界客户端；请检查安装位置。");
        return match;
    }

    private static bool IsPhysicalClientFile(string candidate)
    {
        if (!IsClientPath(candidate) || !File.Exists(candidate) ||
            (File.GetAttributes(candidate) & FileAttributes.ReparsePoint) != 0) return false;
        // 标准布局的中间目录也不能借助链接跳出待查的物理安装。
        for (DirectoryInfo current = new DirectoryInfo(Path.GetDirectoryName(candidate)); current != null; current = current.Parent)
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0) return false;
        return true;
    }

    private static void RequirePhysicalDirectory(string directory)
    {
        for (DirectoryInfo current = new DirectoryInfo(directory); current != null; current = current.Parent)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidOperationException("安装路径含目录链接，请填写实际的无界目录或完整 EXE 路径。");
        }
    }

    internal static IntPtr StartAndWait(string rootOrExe, int timeoutSeconds, Func<bool> cancelled)
    {
        string executable = ResolveExecutable(rootOrExe);
        ValidateTimeout(timeoutSeconds);
        // 不同 BJX 实例同时开始时，也只允许一次创建客户端进程。
        string key;
        using (SHA256 sha = SHA256.Create())
            key = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(executable.ToUpperInvariant() + "|" + Native.SessionId))).Replace("-", "");
        using (var gate = new Mutex(false, "Local\\BJX.GameStart." + key))
        {
            bool acquired = false;
            var elapsed = Stopwatch.StartNew();
            try
            {
                while (!acquired)
                {
                    CheckCancelled(cancelled);
                    if (elapsed.Elapsed.TotalSeconds >= timeoutSeconds) throw new TimeoutException("等待其他 BJX 实例启动无界超时。");
                    try { acquired = gate.WaitOne(100); }
                    catch (AbandonedMutexException) { acquired = true; }
                }
                int remaining = Math.Max(1, timeoutSeconds - (int)elapsed.Elapsed.TotalSeconds);
                IntPtr window = StartAndWaitCore(executable, remaining, cancelled, Native);
                Remember(RequireWindowCore(window, Native));
                return window;
            }
            finally { if (acquired) gate.ReleaseMutex(); }
        }
    }

    internal static IntPtr FindWindow(string rootOrExe)
    {
        string executable = ResolveExecutable(rootOrExe);
        BjxGameProcessInfo process = SingleProcess(Native.FindProcesses(executable), executable, Native.SessionId);
        if (process == null || process.Window == IntPtr.Zero) return IntPtr.Zero;
        Remember(RequireWindowCore(process.Window, Native));
        return process.Window;
    }

    internal static BjxGameProcessInfo RequireWindow(IntPtr window)
    {
        BjxGameProcessInfo process = RequireWindowCore(window, Native);
        Remember(process);
        return process;
    }

    internal static void EnsureWindowedSize(IntPtr window, int width, int height)
    {
        RequireWindow(window);
        EnsureWindowedSizeCore(window, width, height, null, Native);
    }

    // Both the game HWND and its verified SDK-owned dialogs use physical pixels.
    // Callers establish ownership before measuring; do not resize or change DPI settings here.
    internal static int[] ClientSizeInPixels(IntPtr window)
    {
        return Native.GetClientSize(window);
    }

    internal static void Close(BjxGameProcessInfo process, bool force, int timeoutSeconds, Func<bool> cancelled, Action confirmClose = null)
    {
        CloseCore(process, force, timeoutSeconds, cancelled, Native, confirmClose);
    }

    private static void Remember(BjxGameProcessInfo process)
    {
        lock (KnownWindows)
        {
            BjxGameProcessInfo old;
            if (KnownWindows.TryGetValue(process.Window, out old) && !SameProcess(old, process))
                throw new InvalidOperationException("游戏窗口已被其他进程复用，请重新连接后运行。");
            KnownWindows[process.Window] = process;
        }
    }

    internal static IntPtr StartAndWaitCore(string executable, int timeoutSeconds, Func<bool> cancelled, IBjxGameProcessBackend backend)
    {
        ValidateTimeout(timeoutSeconds);
        DateTime deadline = backend.UtcNow.AddSeconds(timeoutSeconds);
        bool launched = false;
        bool sawProcess = false;
        bool recoveredDeviceRemoval = false;
        while (true)
        {
            CheckCancelled(cancelled);
            BjxGameProcessInfo process = SingleProcess(backend.FindProcesses(executable), executable, backend.SessionId);
            if (process != null)
            {
                if (backend.TryAcknowledgeDeviceRemoval(process))
                {
                    Console.WriteLine("BJX 已确认无界的 GPU 设备移除错误，等待原进程退出");
                    int remaining = Math.Max(0, Math.Min(8, (int)(deadline - backend.UtcNow).TotalSeconds));
                    if (!WaitForExit(process, remaining, cancelled, backend))
                        throw new TimeoutException("无界报告 GPU 设备移除，确认错误后原进程仍未退出。");
                    if (launched || recoveredDeviceRemoval || backend.UtcNow >= deadline)
                        throw new InvalidOperationException("无界启动期间发生 GPU 设备移除，已停止本次启动。");
                    recoveredDeviceRemoval = true;
                    sawProcess = false;
                    continue;
                }
                sawProcess = true;
                if (process.Window != IntPtr.Zero)
                {
                    BjxGameProcessInfo actual = RequireWindowCore(process.Window, backend);
                    if (!SameProcess(process, actual)) throw new InvalidOperationException("无界窗口在连接前发生变化，请重试。");
                    EnsureWindowedSizeCore(process.Window, 1920, 1080, cancelled, backend);
                    return process.Window;
                }
            }
            else if (!launched && !sawProcess)
            {
                CheckCancelled(cancelled);
                backend.Launch(executable);
                launched = true;
            }
            else if (sawProcess)
            {
                throw new InvalidOperationException("无界进程在窗口就绪前退出，请检查客户端更新或启动器。");
            }
            if (backend.UtcNow >= deadline)
                throw new TimeoutException("等待无界窗口超时；已启动的客户端会保留，请检查游戏或启动器。");
            backend.Wait(200);
        }
    }

    internal static void CloseCore(BjxGameProcessInfo process, bool force, int timeoutSeconds, Func<bool> cancelled, IBjxGameProcessBackend backend, Action confirmClose = null)
    {
        if (process == null) throw new ArgumentNullException("process");
        ValidateTimeout(timeoutSeconds);
        CheckCancelled(cancelled);
        if (!backend.IsAlive(process)) return;
        if (!IsOriginalWindow(process, backend)) confirmClose = null;
        else
        {
            CheckCancelled(cancelled);
            try { backend.RequestClose(process); }
            catch
            {
                if (!backend.IsAlive(process)) return;
                if (IsOriginalWindow(process, backend)) throw;
                confirmClose = null;
            }
        }
        if (WaitForExit(process, timeoutSeconds, cancelled, backend, confirmClose)) return;
        CheckCancelled(cancelled);
        if (!force) throw new TimeoutException("无界尚未退出，可能正在等待确认；未启用强制结束，因此保留进程。");
        // 始终终止原身份，PID/HWND 被复用时不得误杀新进程。
        if (!backend.IsAlive(process)) return;
        backend.Terminate(process);
        if (!WaitForExit(process, 5, cancelled, backend)) throw new TimeoutException("无界进程未能退出。");
    }

    private static bool IsOriginalWindow(BjxGameProcessInfo process, IBjxGameProcessBackend backend)
    {
        BjxGameProcessInfo current = backend.ReadWindow(process.Window);
        return SameProcess(process, current) && current.IsGameWindow && current.WindowCount == 1;
    }

    private static bool WaitForExit(BjxGameProcessInfo process, int seconds, Func<bool> cancelled, IBjxGameProcessBackend backend, Action confirmClose = null)
    {
        DateTime deadline = backend.UtcNow.AddSeconds(seconds);
        while (true)
        {
            CheckCancelled(cancelled);
            if (!backend.IsAlive(process)) return true;
            if (backend.UtcNow >= deadline) return false;
            if (confirmClose != null && !IsOriginalWindow(process, backend)) confirmClose = null;
            if (confirmClose != null)
            {
                CheckCancelled(cancelled);
                try { confirmClose(); }
                catch
                {
                    // 原窗口消失后继续等待原进程，不向重建或复用的窗口发送确认。
                    if (!backend.IsAlive(process)) return true;
                    if (IsOriginalWindow(process, backend)) throw;
                    confirmClose = null;
                }
                CheckCancelled(cancelled);
                if (!backend.IsAlive(process)) return true;
                // OCR/确认耗时计入同一个正常关闭期限，不重新计时。
                if (backend.UtcNow >= deadline) return false;
            }
            backend.Wait(200);
        }
    }

    internal static BjxGameProcessInfo RequireWindowCore(IntPtr window, IBjxGameProcessBackend backend)
    {
        BjxGameProcessInfo process = window == IntPtr.Zero ? null : backend.ReadWindow(window);
        if (process == null) throw new InvalidOperationException("无界窗口已关闭，请重新连接。");
        if (process.SessionId != backend.SessionId || !IsClientPath(process.Executable) ||
            !process.IsGameWindow || process.Window != window || process.WindowCount != 1)
            throw new InvalidOperationException("无法唯一确认当前会话的无界窗口，已停止操作。");
        if (!backend.IsAlive(process)) throw new InvalidOperationException("无界进程已退出，请重新连接。");
        return process;
    }

    private static BjxGameProcessInfo SingleProcess(IList<BjxGameProcessInfo> processes, string executable, int session)
    {
        BjxGameProcessInfo selected = null;
        foreach (BjxGameProcessInfo process in processes)
        {
            if (process.SessionId != session || !SamePath(process.Executable, executable)) continue;
            if (selected != null || process.WindowCount > 1)
                throw new InvalidOperationException("发现多个无界进程或窗口，请先保留一个目标客户端。");
            selected = process;
        }
        return selected;
    }

    internal static bool SameProcess(BjxGameProcessInfo first, BjxGameProcessInfo second)
    {
        return first != null && second != null && first.ProcessId == second.ProcessId &&
            first.StartedUtcTicks == second.StartedUtcTicks && first.SessionId == second.SessionId &&
            SamePath(first.Executable, second.Executable);
    }

    internal static void EnsureWindowedSizeCore(IntPtr window, int width, int height, Func<bool> cancelled, IBjxGameProcessBackend backend)
    {
        if (width < 320 || height < 240 || width > 7680 || height > 4320)
            throw new ArgumentOutOfRangeException("width", "客户区尺寸超出支持范围。");
        BjxGameProcessInfo expected = RequireWindowCore(window, backend);
        CheckCancelled(cancelled);
        backend.EnsureVisible(window);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            CheckCancelled(cancelled);
            if (!SameProcess(expected, RequireWindowCore(window, backend)))
                throw new InvalidOperationException("调整尺寸时游戏窗口身份发生变化。");
            int[] size = backend.GetClientSize(window);
            if (size[0] == width && size[1] == height) return;
            backend.SetClientSize(window, width, height);
            backend.Wait(200);
        }
        CheckCancelled(cancelled);
        if (!SameProcess(expected, RequireWindowCore(window, backend)))
            throw new InvalidOperationException("调整尺寸时游戏窗口身份发生变化。");
        int[] finalSize = backend.GetClientSize(window);
        if (finalSize[0] != width || finalSize[1] != height)
            throw new InvalidOperationException("无界客户区未达到 " + width + "×" + height + "，请切换窗口模式后重试。");
    }

    // 只替换三个 ASCII 设置值，其他字节（包括未知本地编码）原样保留。
    // 只在创建新进程前调用；已有进程的磁盘设置由游戏自己保存。
    internal static string PrepareWindowedConfig(string executable)
    {
        executable = ResolveExecutable(executable);
        string ini = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(executable)), "config.ini");
        if (!File.Exists(ini)) throw new FileNotFoundException("找不到无界 config.ini，请先手动启动客户端完成初始化。");
        byte[] original = File.ReadAllBytes(ini);
        Encoding encoding = Encoding.GetEncoding(28591);
        if (original.Length >= 2 && original[0] == 0xff && original[1] == 0xfe) encoding = Encoding.Unicode;
        else if (original.Length >= 2 && original[0] == 0xfe && original[1] == 0xff) encoding = Encoding.BigEndianUnicode;
        string text = encoding.GetString(original);
        string[] keys = { "CanvasWidth", "CanvasHeight", "FullScreen" };
        string[] values = { "1920", "1080", "0" };
        string updated = text;
        for (int i = 0; i < keys.Length; i++)
        {
            var matcher = new Regex("(?m)^(" + keys[i] + @"[ \t]*=[ \t]*)\d+([ \t]*\r?$)");
            if (matcher.Matches(updated).Count != 1)
                throw new InvalidOperationException("无界窗口设置格式不明确，未修改 config.ini。");
            string value = values[i];
            updated = matcher.Replace(updated, delegate(Match match) { return match.Groups[1].Value + value + match.Groups[2].Value; });
        }
        if (updated == text) return null;
        string suffix = Guid.NewGuid().ToString("N");
        string temporary = ini + ".bjx-" + suffix + ".tmp";
        string backup = ini + ".bjx-before-resolution-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + suffix + ".bak";
        try
        {
            File.WriteAllBytes(temporary, encoding.GetBytes(updated));
            File.Replace(temporary, ini, backup, true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
        return backup;
    }

    private static bool SamePath(string first, string second)
    {
        return !String.IsNullOrEmpty(first) && !String.IsNullOrEmpty(second) &&
            String.Equals(Path.GetFullPath(first), Path.GetFullPath(second), StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsClientPath(string path)
    {
        return !String.IsNullOrEmpty(path) && Path.IsPathRooted(path) &&
            Path.GetFullPath(path).EndsWith(Path.DirectorySeparatorChar + RelativeExecutable, StringComparison.OrdinalIgnoreCase);
    }

    private static void ValidateTimeout(int timeoutSeconds)
    {
        if (timeoutSeconds < 1 || timeoutSeconds > 600) throw new ArgumentOutOfRangeException("timeoutSeconds", "等待时间应为 1 至 600 秒。");
    }

    private static void CheckCancelled(Func<bool> cancelled)
    {
        if (cancelled != null && cancelled()) throw new OperationCanceledException("无界进程操作已取消。");
    }

    private sealed class WindowsBackend : IBjxGameProcessBackend
    {
        public int SessionId { get { using (Process self = Process.GetCurrentProcess()) return self.SessionId; } }
        public DateTime UtcNow { get { return DateTime.UtcNow; } }

        public IList<BjxGameProcessInfo> FindProcesses(string executable)
        {
            var matches = new List<BjxGameProcessInfo>();
            foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExecutableName)))
            {
                using (process)
                {
                    try
                    {
                        if (process.SessionId != SessionId) continue;
                        BjxGameProcessInfo info = InspectProcess(process.Id);
                        if (info == null || !SamePath(info.Executable, executable)) continue;
                        AddWindows(info);
                        matches.Add(info);
                    }
                    catch (InvalidOperationException) { if (!process.HasExited) throw; }
                }
            }
            return matches;
        }

        public BjxGameProcessInfo ReadWindow(IntPtr window)
        {
            if (window == IntPtr.Zero || !IsWindow(window)) return null;
            uint pid;
            GetWindowThreadProcessId(window, out pid);
            BjxGameProcessInfo process = InspectProcess((int)pid);
            if (process == null) return null;
            AddWindows(process);
            // 保留传入窗口，不能因为同一进程还有别的窗口而偷换目标。
            process.Window = window;
            process.IsGameWindow = IsQualifiedWindow(window);
            return process;
        }

        public bool IsAlive(BjxGameProcessInfo process)
        {
            return SameProcess(process, InspectProcess(process.ProcessId));
        }

        public bool TryAcknowledgeDeviceRemoval(BjxGameProcessInfo process)
        {
            if (!IsAlive(process)) return false;
            IntPtr dialog = IntPtr.Zero, button = IntPtr.Zero;
            EnumWindows(delegate(IntPtr candidate, IntPtr unused)
            {
                uint pid;
                GetWindowThreadProcessId(candidate, out pid);
                if (pid != process.ProcessId || !IsWindowVisible(candidate) || WindowClass(candidate) != "#32770") return true;
                var title = new StringBuilder(16);
                GetWindowText(candidate, title, title.Capacity);
                if (title.ToString() != "错误") return true;

                bool deviceRemoved = false;
                IntPtr confirm = IntPtr.Zero;
                EnumChildWindows(candidate, delegate(IntPtr child, IntPtr unusedChild)
                {
                    string type = WindowClass(child);
                    if (type == "Static" && DialogText(child).TrimEnd('。') == "GPU设备移除了") deviceRemoved = true;
                    if (type == "Button" && DialogText(child) == "确定") confirm = child;
                    return !deviceRemoved || confirm == IntPtr.Zero;
                }, IntPtr.Zero);
                if (!deviceRemoved || confirm == IntPtr.Zero) return true;
                dialog = candidate;
                button = confirm;
                return false;
            }, IntPtr.Zero);
            if (dialog == IntPtr.Zero) return false;
            if (!IsAlive(process)) return true;
            uint dialogPid, buttonPid;
            GetWindowThreadProcessId(dialog, out dialogPid);
            GetWindowThreadProcessId(button, out buttonPid);
            int buttonId = GetDlgCtrlID(button);
            if (dialogPid != process.ProcessId || buttonPid != dialogPid || !IsChild(dialog, button) || buttonId <= 0 ||
                !PostMessage(dialog, 0x0111, new IntPtr(buttonId), button))
                throw new InvalidOperationException("无法确认无界的 GPU 设备移除提示。");
            return true;
        }

        private static string DialogText(IntPtr window)
        {
            var text = new StringBuilder(64);
            UIntPtr length;
            // WM_GETTEXT with SMTO_ABORTIFHUNG keeps a damaged client from blocking startup.
            return SendMessageTimeout(window, 0x000D, new IntPtr(text.Capacity), text, 2, 150, out length) == IntPtr.Zero
                ? "" : text.ToString().Trim();
        }

        public void Launch(string executable)
        {
            PrepareWindowedConfig(executable);
            var startup = new StartupInfo { Size = Marshal.SizeOf(typeof(StartupInfo)) };
            ProcessInformation process;
            // MXU 会等待预任务 stdout/stderr 的 EOF。游戏不能继承这些管道，
            // 否则 helper 即使退出，MXU 也会一直等到游戏关闭。
            // 使用明确的应用路径；命令行只含带引号的 argv[0]，不经过 shell。
            // CREATE_NO_WINDOW 仅禁止控制台，GUI 游戏窗口仍正常显示。
            if (!CreateProcessW(executable, new StringBuilder("\"" + executable + "\""),
                IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero,
                Path.GetDirectoryName(executable), ref startup, out process))
                throw new InvalidOperationException("无界客户端未能启动，Windows 错误码 " + Marshal.GetLastWin32Error() + "。");
            // helper 不持有游戏句柄，也不等待游戏退出；窗口就绪由外层轮询。
            CloseHandle(process.Thread);
            CloseHandle(process.Process);
        }

        public void RequestClose(BjxGameProcessInfo process)
        {
            if (!IsOriginalWindow(process, this))
                throw new InvalidOperationException("无界窗口身份变化，已取消关闭。");
            if (!PostMessage(process.Window, 0x0010, IntPtr.Zero, IntPtr.Zero))
                throw new InvalidOperationException("无界窗口未接受正常关闭请求；请确认 BJX 与游戏权限一致。");
        }

        public void Terminate(BjxGameProcessInfo process)
        {
            // 查询与终止使用同一原生句柄，避免检查 PID 后 PID 被复用的竞态。
            IntPtr handle = OpenProcess(0x1001, false, (uint)process.ProcessId);
            if (handle == IntPtr.Zero)
            {
                if (!IsAlive(process)) return;
                throw new InvalidOperationException("无法结束无界，请确认 BJX 与游戏权限一致。");
            }
            try
            {
                if (!SameProcess(process, InspectHandle(handle, process.ProcessId))) return;
                if (!TerminateProcess(handle, 0)) throw new InvalidOperationException("结束无界进程失败。");
            }
            finally { CloseHandle(handle); }
        }

        public void Wait(int milliseconds) { Thread.Sleep(milliseconds); }

        public int[] GetClientSize(IntPtr window)
        {
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            try
            {
                Rect rect;
                if (!GetClientRect(window, out rect)) throw new InvalidOperationException("无法测量无界客户区。");
                return new[] { rect.Right - rect.Left, rect.Bottom - rect.Top };
            }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        public void EnsureVisible(IntPtr window)
        {
            if (IsIconic(window) || IsZoomed(window)) ShowWindow(window, 9);
            else if (!IsWindowVisible(window)) ShowWindow(window, 5);
            if (IsIconic(window) || !IsWindowVisible(window))
                throw new InvalidOperationException("无界窗口未能还原，请检查窗口状态后重试。");
            // 标题栏留在工作区内。客户区 1080 高还需额外标题栏空间，不能用负坐标藏起边框。
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            try
            {
                var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                Rect current;
                if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor) || !GetWindowRect(window, out current))
                    throw new InvalidOperationException("无法定位无界窗口标题栏。");
                uint style = unchecked((uint)GetWindowLong(window, -16));
                if ((style & 0x00CF0000U) != 0x00CF0000U)
                    SetWindowLong(window, -16, unchecked((int)((style & ~0x80000000U) | 0x00CF0000U)));
                if (!SetWindowPos(window, IntPtr.Zero, monitor.Work.Left, monitor.Work.Top,
                    current.Right - current.Left, current.Bottom - current.Top, 0x0034))
                    throw new InvalidOperationException("无法还原无界的标准窗口样式。");
            }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        public void SetClientSize(IntPtr window, int width, int height)
        {
            IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
            try
            {
                if (IsIconic(window)) ShowWindow(window, 9);
                Rect outer = new Rect { Right = width, Bottom = height };
                uint style = unchecked((uint)GetWindowLong(window, -16));
                uint exStyle = unchecked((uint)GetWindowLong(window, -20));
                if (!AdjustWindowRectExForDpi(ref outer, style, GetMenu(window) != IntPtr.Zero, exStyle, GetDpiForWindow(window)))
                    throw new InvalidOperationException("无法计算无界窗口边框。");
                // 外框左上对齐工作区，保留标题栏及最小化、最大化、关闭按钮。
                var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (!GetMonitorInfo(MonitorFromWindow(window, 2), ref monitor))
                    throw new InvalidOperationException("无法定位无界显示器。");
                if (!SetWindowPos(window, IntPtr.Zero, monitor.Work.Left,
                    monitor.Work.Top, outer.Right - outer.Left, outer.Bottom - outer.Top, 0x0014))
                    throw new InvalidOperationException("无界窗口未接受尺寸调整。");
            }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        private static BjxGameProcessInfo InspectProcess(int pid)
        {
            if (pid <= 0) return null;
            IntPtr handle = OpenProcess(0x1000, false, (uint)pid);
            if (handle == IntPtr.Zero)
            {
                int error = Marshal.GetLastWin32Error();
                if (error == 87) return null;
                throw new InvalidOperationException("无法读取无界进程身份，请确认 BJX 与游戏权限一致。");
            }
            try { return InspectHandle(handle, pid); }
            finally { CloseHandle(handle); }
        }

        private static BjxGameProcessInfo InspectHandle(IntPtr handle, int pid)
        {
            uint exitCode;
            if (!GetExitCodeProcess(handle, out exitCode) || exitCode != 259) return null;
            var buffer = new StringBuilder(32768);
            int size = buffer.Capacity;
            long creation, exit, kernel, user;
            uint session;
            if (!QueryFullProcessImageName(handle, 0, buffer, ref size) ||
                !GetProcessTimes(handle, out creation, out exit, out kernel, out user) ||
                !ProcessIdToSessionId((uint)pid, out session))
                throw new InvalidOperationException("无法验证无界进程身份。");
            return new BjxGameProcessInfo { ProcessId = pid, SessionId = (int)session,
                StartedUtcTicks = creation, Executable = Path.GetFullPath(buffer.ToString()) };
        }

        private static void AddWindows(BjxGameProcessInfo process)
        {
            EnumWindows(delegate(IntPtr window, IntPtr unused)
            {
                uint pid;
                GetWindowThreadProcessId(window, out pid);
                if (pid == process.ProcessId && IsQualifiedWindow(window))
                {
                    process.Window = window;
                    process.WindowCount++;
                    process.IsGameWindow = true;
                }
                return true;
            }, IntPtr.Zero);
        }

        private static bool IsQualifiedWindow(IntPtr window)
        {
            var title = new StringBuilder(512);
            GetWindowText(window, title, title.Capacity);
            return WindowClass(window) == "KGWin32App" && title.ToString().Contains("剑网3");
        }

        private static string WindowClass(IntPtr window)
        {
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            return name.ToString();
        }
    }

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr arg);
    [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { internal int Size; internal Rect Monitor, Work; internal uint Flags; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct StartupInfo
    {
        internal int Size;
        internal string Reserved, Desktop, Title;
        internal int X, Y, Width, Height, XChars, YChars, FillAttribute, Flags;
        internal short ShowWindow, ReservedSize;
        internal IntPtr ReservedBytes, StandardInput, StandardOutput, StandardError;
    }
    [StructLayout(LayoutKind.Sequential)] private struct ProcessInformation
    {
        internal IntPtr Process, Thread;
        internal uint ProcessId, ThreadId;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CreateProcessW(string application, StringBuilder commandLine,
        IntPtr processAttributes, IntPtr threadAttributes, bool inheritHandles, uint creationFlags,
        IntPtr environment, string currentDirectory, ref StartupInfo startup, out ProcessInformation process);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr arg);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumWindowsCallback callback, IntPtr arg);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsChild(IntPtr parent, IntPtr child);
    [DllImport("user32.dll")] private static extern int GetDlgCtrlID(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int count);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, StringBuilder text, uint flags, uint timeout, out UIntPtr result);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int size);
    [DllImport("kernel32.dll")] private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);
    [DllImport("kernel32.dll")] private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr process, uint exitCode);
    [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool AdjustWindowRectExForDpi(ref Rect rect, uint style, bool menu, uint exStyle, uint dpi);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern IntPtr GetMenu(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rectangle);
    [DllImport("user32.dll", SetLastError = true)] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
}

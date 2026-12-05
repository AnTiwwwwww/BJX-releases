using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal static class BjxSessionActions
{
    private const string DefaultSkillSequence = "1213141E1R";
    internal static string Project { get { return Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..")); } }
    internal static int Start(string options)
    {
        var data = Parse(options);
        var fields = data.ContainsKey("启动无界设置") ? data["启动无界设置"] as Dictionary<string, object> : data;
        if (fields == null) throw new InvalidOperationException("启动无界设置格式不正确");
        string path = fields.ContainsKey("game_path") ? Convert.ToString(fields["game_path"], CultureInfo.InvariantCulture) : "";
        if (String.IsNullOrWhiteSpace(path))
        {
            string local = Path.Combine(Project, "config", "game.local.json");
            if (!File.Exists(local)) throw new InvalidOperationException("请在启动无界设置中填写无界安装目录");
            var config = Parse(File.ReadAllText(local));
            path = config.ContainsKey("game_path") ? Convert.ToString(config["game_path"], CultureInfo.InvariantCulture) : "";
        }
        int timeout = Integer(fields, "timeout_seconds", 180, 10, 600);
        IntPtr window = BjxGameProcess.StartAndWait(path, timeout, null);
        Console.WriteLine("BJX 无界窗口已就绪，客户区 1920×1080，hwnd=" + window.ToInt64());
        return 0;
    }
    internal static byte RequireGameWindow(IntPtr context)
    {
        try
        {
            IntPtr tasker = BjxMaaLoginUi.MaaContextGetTasker(context);
            if (BjxMaaLoginUi.MaaTaskerStopping(tasker) != 0) throw new OperationCanceledException();
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            // Reuse the bound-window identity, physical-size and cancellable
            // foreground guard. No account lookup, recognition or game input.
            using (var lease = new WindowLease(window))
            using (var ui = new BjxMaaLoginUi(context))
            {
                if (ui.Cancelled) throw new OperationCanceledException();
            }
            Console.WriteLine("BJX 当前连接的无界窗口已就绪：1920×1080，前台检查通过");
            return 1;
        }
        catch (OperationCanceledException) { Console.WriteLine("BJX 窗口检查已取消"); return 0; }
        catch (Exception error) { return Fail(context, "窗口检查", error); }
    }
    internal static byte LoopSkillKeys(IntPtr context, IntPtr parameter)
    {
        try
        {
            IntPtr tasker = BjxMaaLoginUi.MaaContextGetTasker(context);
            if (BjxMaaLoginUi.MaaTaskerStopping(tasker) != 0) throw new OperationCanceledException();
            string value = BjxMaaLoginUi.ReadUtf8(parameter);
            var data = String.IsNullOrEmpty(value) || value == "null" ? null : Parse(value);
            string configured = data != null && data.ContainsKey("sequence") ? data["sequence"] as string : DefaultSkillSequence;
            string sequence = configured == null ? "" : Regex.Replace(configured, "[ \\t,，]", "");
            if (!Regex.IsMatch(sequence, @"\A[0-9A-Za-z]{1,64}\z"))
                throw new InvalidOperationException("连招顺序需包含 1 到 64 个字母或数字，可用空格或逗号分隔");
            sequence = sequence.ToUpperInvariant();
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            using (var lease = new WindowLease(window))
            using (var ui = new BjxMaaLoginUi(context))
            {
                Console.WriteLine("BJX 开始循环按键：" + sequence);
                while (true)
                {
                    foreach (char key in sequence)
                    {
                        ui.PressGameKey(key);
                        ui.Delay(key == '1' ? 3000 : 1000);
                    }
                }
            }
        }
        catch (OperationCanceledException) { Console.WriteLine("BJX 循环按键已停止"); return 0; }
        catch (Exception error) { return Fail(context, "循环按键", error); }
    }
    internal static byte Login(IntPtr context, IntPtr parameter)
    {
        try
        {
            var data = Parse(BjxMaaLoginUi.ReadUtf8(parameter));
            int row = Integer(data, "row", 1, 1, 10000);
            int timeout = Integer(data, "timeout_seconds", 180, 30, 600);
            int verification = Integer(data, "verification_seconds", 300, 30, 1800);
            BjxAccount account = BjxAccounts.ReadRow(Path.Combine(Project, "accounts.csv"), row);
            try
            {
                IntPtr window = BjxMaaLoginUi.BoundWindow(context);
                using (var lease = new WindowLease(window))
                using (var ui = new BjxMaaLoginUi(context, expectedCharacter: account.Character))
                    BjxLoginFlow.Run(ui, account, timeout, verification);
            }
            finally { account = null; }
            return 1;
        }
        catch (OperationCanceledException) { Console.WriteLine("BJX 登录已取消"); return 0; }
        catch (Exception error) { return Fail(context, "账号登录", error); }
    }
    internal static byte SignIn(IntPtr context, IntPtr parameter)
    {
        try
        {
            var data = Parse(BjxMaaLoginUi.ReadUtf8(parameter));
            int timeout = Integer(data, "timeout_seconds", 300, 30, 600);
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            using (var lease = new WindowLease(window))
            using (var ui = new BjxMaaSignInUi(context)) BjxSignInFlow.Run(ui, timeout);
            return 1;
        }
        catch (OperationCanceledException) { Console.WriteLine("BJX 签到已取消"); return 0; }
        catch (Exception error) { return Fail(context, "签到", error); }
    }
    internal static byte Close(IntPtr context, IntPtr parameter)
    {
        try
        {
            var data = Parse(BjxMaaLoginUi.ReadUtf8(parameter));
            bool force = data.ContainsKey("force") && data["force"] is bool && (bool)data["force"];
            int timeout = Integer(data, "timeout_seconds", 15, 1, 120);
            IntPtr tasker = BjxMaaLoginUi.MaaContextGetTasker(context);
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            using (var lease = new WindowLease(window))
            using (var ui = new BjxMaaLoginUi(context, false))
            {
                bool confirmed = false;
                BjxGameProcess.Close(lease.Identity, force, timeout,
                    delegate { return BjxMaaLoginUi.MaaTaskerStopping(tasker) != 0; },
                    delegate { if (!confirmed) confirmed = ui.TryConfirmClose(); });
            }
            Console.WriteLine("BJX 已确认无界进程退出");
            return 1;
        }
        catch (OperationCanceledException) { Console.WriteLine("BJX 关闭无界已取消"); return 0; }
        catch (Exception error) { return Fail(context, "关闭无界", error); }
    }
    internal static byte Fail(IntPtr context, string task, Exception error)
    {
        Console.Error.WriteLine("BJX " + task + "失败：" + error.Message);
        // 操作失败时停止队列，避免触发成功后的关机操作。
        BjxMaaLoginUi.MaaTaskerPostStop(BjxMaaLoginUi.MaaContextGetTasker(context));
        return 0;
    }
    internal sealed class WindowLease : IDisposable
    {
        private readonly Mutex mutex;
        internal readonly BjxGameProcessInfo Identity;
        internal WindowLease(IntPtr window)
        {
            Identity = BjxGameProcess.RequireWindow(window);
            mutex = new Mutex(false, "Local\\BJX.AccountSession." + Identity.ProcessId + "." + Identity.StartedUtcTicks);
            bool acquired;
            try { acquired = mutex.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired)
            {
                mutex.Dispose();
                throw new InvalidOperationException("另一个 BJX 操作正在使用此无界窗口，请等待其结束");
            }
        }
        public void Dispose() { mutex.ReleaseMutex(); mutex.Dispose(); }
    }
    internal static Dictionary<string, object> Parse(string value)
    {
        try
        {
            var data = new JavaScriptSerializer().DeserializeObject(value) as Dictionary<string, object>;
            if (data == null) throw new InvalidOperationException();
            return data;
        }
        catch { throw new InvalidOperationException("BJX 任务选项格式不正确"); }
    }
    private static int Integer(Dictionary<string, object> data, string key, int fallback, int minimum, int maximum)
    {
        if (!data.ContainsKey(key)) return fallback;
        int value;
        if (!Int32.TryParse(Convert.ToString(data[key], CultureInfo.InvariantCulture), NumberStyles.None,
            CultureInfo.InvariantCulture, out value) || value < minimum || value > maximum)
            throw new InvalidOperationException("BJX 登录或进程选项数值超出允许范围");
        return value;
    }
}

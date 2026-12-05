using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class RoyaleClock
{
    private const string Server = "MaaAgentServer.dll";
    private const uint LibrarySearchDllLoadDir = 0x100;
    private const uint LibrarySearchDefaultDirs = 0x1000;
    private static readonly byte[] EndNode = Utf8("吃鸡到点结束");
    private static readonly ActionCallback SetDeadlineCallback = SetDeadline;
    private static readonly ActionCallback CheckDeadlineCallback = CheckDeadline;
    private static readonly ActionCallback PrepareRoyaleCallback = PrepareRoyale;
    private static readonly ActionCallback FoldChatCallback = FoldChat;
    private static readonly ActionCallback MarkRoyaleEntryCallback = MarkRoyaleEntry;
    private static readonly ActionCallback CheckRoyaleShiftCallback = CheckRoyaleShift;
    private static readonly RoyaleShiftTimer ShiftTimer = new RoyaleShiftTimer();
    private static readonly Stopwatch ShiftClock = Stopwatch.StartNew();
    private static readonly ActionCallback LoginCallback = Login;
    private static readonly ActionCallback CloseGameCallback = CloseGame;
    private static readonly ActionCallback ServerCheckCallback = ServerCheck;
    private static readonly ActionCallback SignInCallback = SignIn;
    private static readonly ActionCallback TenSoloCallback = TenSolo;
    private static readonly ActionCallback DungeonCallback = Dungeon;
    private static readonly ActionCallback PeriodicCallback = BjxPeriodicTasks.Run;
    private static readonly ActionCallback RequireGameWindowCallback = RequireGameWindow;
    private static readonly ActionCallback LoopSkillKeysCallback = LoopSkillKeys;
    private static readonly ActionCallback TeaCallback = Tea;
    private static long activeTask;
    private static DateTime deadlineUtc;

    private static int Main(string[] args)
    {
        try
        {
            var utf8 = new UTF8Encoding(false);
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true });
            Console.SetError(new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true });
            if (args.Length == 2 && args[0] == "--check-servers")
                return BjxServerCheck.Run(args[1], new BjxServerEnvironment(BjxSessionActions.Project), true, null);
            if (args.Length == 2 && args[0] == "--start-game") return BjxSessionActions.Start(args[1]);
            if (args.Length != 1) throw new ArgumentException("缺少 Maa Agent 连接标识");
            if (PowerShellRuntime.Require7() == null) return 2;
            string project = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ".."));
            string library = Path.Combine(project, "maafw", Server);
            // 从 MaaFramework 自己的目录解析 DLL 及其依赖。
            if (LoadLibraryEx(library, IntPtr.Zero, LibrarySearchDllLoadDir | LibrarySearchDefaultDirs) == IntPtr.Zero)
                throw new InvalidOperationException("无法加载 " + library);

            if (MaaAgentServerRegisterCustomAction("BJX_ROYALE_SET_DEADLINE", SetDeadlineCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_ROYALE_CHECK_DEADLINE", CheckDeadlineCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_PREPARE_ROYALE_OUTPUT", PrepareRoyaleCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_FOLD_WORLD_CHAT", FoldChatCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_ROYALE_MARK_ENTRY", MarkRoyaleEntryCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_ROYALE_CHECK_SHIFT", CheckRoyaleShiftCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_ACCOUNT_LOGIN", LoginCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_CLOSE_GAME", CloseGameCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_SERVER_CHECK", ServerCheckCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_SIGN_IN", SignInCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_TEN_SOLO", TenSoloCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_DUNGEON_ENCOUNTER", DungeonCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_PERIODIC", PeriodicCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_REQUIRE_GAME_WINDOW", RequireGameWindowCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_LOOP_SKILL_KEYS", LoopSkillKeysCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerRegisterCustomAction("BJX_TEA", TeaCallback, IntPtr.Zero) == 0 ||
                MaaAgentServerStartUp(Utf8(args[0])) == 0)
                throw new InvalidOperationException("无法启动 BJX Agent");

            MaaAgentServerJoin();
            MaaAgentServerShutDown();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("BJX Agent " + error.Message);
            return 1;
        }
    }

    private static byte Login(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxSessionActions.Login(context, param);
    }

    private static byte RequireGameWindow(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxSessionActions.RequireGameWindow(context);
    }

    private static byte FoldChat(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        try
        {
            using (var lease=new BjxSessionActions.WindowLease(BjxMaaLoginUi.BoundWindow(context)))
            using (var ui=new BjxMaaLoginUi(context)) ui.Capture();
            return 1;
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception error) { return BjxSessionActions.Fail(context,"检查聊天栏",error); }
    }

    private static byte LoopSkillKeys(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxSessionActions.LoopSkillKeys(context, param);
    }

    private static byte CloseGame(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxSessionActions.Close(context, param);
    }

    private static byte Tea(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxTeaAction.Run(context, param);
    }

    private static byte SignIn(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxSessionActions.SignIn(context, param);
    }

    private static byte TenSolo(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxTenSoloTask.Run(context, param, taskId: taskId, node: node);
    }

    private static byte Dungeon(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        return BjxTenSoloTask.Run(context, param, scripted: true, taskId: taskId, node: node);
    }

    private static byte ServerCheck(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        IntPtr tasker = MaaContextGetTasker(context);
        try
        {
            int result = BjxServerCheck.Run(BjxMaaLoginUi.ReadUtf8(param), new BjxServerEnvironment(BjxSessionActions.Project),
                false, delegate { return MaaTaskerStopping(tasker) != 0; });
            if (result == 0 && MaaTaskerStopping(tasker) == 0) return 1;
        }
        catch { Console.Error.WriteLine("BJX 服务器检查未完成，已停止本次剩余任务"); }
        BjxMaaLoginUi.MaaTaskerPostStop(tasker);
        return 0;
    }

    internal static DateTime NextDeadline(DateTime localNow, TimeSpan time)
    {
        DateTime tomorrow = localNow.Date.AddDays(1);
        return tomorrow + time;
    }

    private static byte MarkRoyaleEntry(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        try
        {
            ShiftTimer.Mark(taskId, BjxGameProcess.RequireWindow(BjxMaaLoginUi.BoundWindow(context)), ShiftClock.ElapsedMilliseconds);
            return 1;
        }
        catch (Exception error) { Console.Error.WriteLine("BJX 无法绑定吃鸡进局窗口：" + error.Message); return 0; }
    }

    private static byte CheckRoyaleShift(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        IntPtr tasker = MaaContextGetTasker(context);
        if (tasker == IntPtr.Zero || MaaTaskerStopping(tasker) != 0) return 0;
        if (taskId != activeTask || DateTime.UtcNow >= deadlineUtc) return 1;
        try
        {
            if (ShiftTimer.TrySend(taskId, ShiftClock.ElapsedMilliseconds,
                delegate { return BjxGameProcess.RequireWindow(BjxMaaLoginUi.BoundWindow(context)); },
                delegate(IntPtr window) { return MaaTaskerStopping(tasker) == 0 && BjxMaaLoginUi.TrySendShiftC(window); }))
                Console.WriteLine("BJX 吃鸡已向当前绑定无界按下 Shift+C");
            return 1;
        }
        catch (Exception error) { Console.Error.WriteLine("BJX 吃鸡 Shift+C 发送失败：" + error.Message); return 0; }
    }

    private static byte SetDeadline(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        string value = Marshal.PtrToStringAnsi(param) ?? "";
        TimeSpan time;
        if (!TimeSpan.TryParseExact(value.Trim('"'), @"hh\:mm", CultureInfo.InvariantCulture, out time))
        {
            Console.Error.WriteLine("BJX 吃鸡截止时间格式应为 HH:mm");
            return 0;
        }

        // MXU 为每个资源实例启动一个 Agent。同一任务的多局共用这个截止点。
        DateTime deadline = NextDeadline(DateTime.Now, time);
        deadlineUtc = deadline.ToUniversalTime();
        activeTask = taskId;
        Console.WriteLine("BJX 吃鸡截止时间 " + deadline.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        return 1;
    }

    private static byte PrepareRoyale(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        if (taskId!=activeTask) return 0;
        if (DateTime.UtcNow>=deadlineUtc) return FinishTask(context,node);
        try
        {
            var window=BjxMaaLoginUi.BoundWindow(context);
            using (var lease=new BjxSessionActions.WindowLease(window))
            using (var ui=new BjxMaaLoginUi(context))
            {
                var limit=ui.Now.AddSeconds(75);
                ui.PrepareRoyaleOutput(limit<deadlineUtc ? limit : deadlineUtc);
            }
            return DateTime.UtcNow>=deadlineUtc ? FinishTask(context,node) : (byte)1;
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception error)
        {
            if (DateTime.UtcNow>=deadlineUtc) return FinishTask(context,node);
            return BjxSessionActions.Fail(context,"吃鸡旗舰输出心法检查",error);
        }
    }

    private static byte CheckDeadline(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData)
    {
        if (taskId != activeTask) return 0;

        string value = Marshal.PtrToStringAnsi(param);
        int waitMs = 0;
        if (value != null && value != "null" &&
            (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out waitMs) || waitMs < 0))
            return 0;

        if (waitMs > 0)
        {
            IntPtr tasker = MaaContextGetTasker(context);
            if (tasker == IntPtr.Zero) return 0;
            var elapsed = Stopwatch.StartNew();
            while (elapsed.ElapsedMilliseconds < waitMs && DateTime.UtcNow < deadlineUtc)
            {
                if (MaaTaskerStopping(tasker) != 0) return 0;
                long remaining = waitMs - elapsed.ElapsedMilliseconds;
                Thread.Sleep((int)Math.Max(1, Math.Min(250, remaining)));
            }
        }

        return DateTime.UtcNow >= deadlineUtc ? FinishTask(context, node) : (byte)1;
    }

    private static byte FinishTask(IntPtr context, IntPtr node)
    {
        IntPtr next = MaaStringListBufferCreate();
        IntPtr end = MaaStringBufferCreate();
        try
        {
            // 只走结束节点，跳过后续画面识别，MXU 仍可继续运行列表里的任务。
            if (MaaStringBufferSet(end, EndNode) == 0 || MaaStringListBufferAppend(next, end) == 0)
                return 0;
            return MaaContextOverrideNext(context, node, next);
        }
        finally
        {
            MaaStringBufferDestroy(end);
            MaaStringListBufferDestroy(next);
        }
    }

    internal static byte FinishDungeonPack(IntPtr context, IntPtr node)
    {
        IntPtr next = MaaStringListBufferCreate();
        if (next == IntPtr.Zero) return 0;
        try { return MaaContextOverrideNext(context, node, next); }
        finally { MaaStringListBufferDestroy(next); }
    }

    internal static byte SetDungeonNext(IntPtr context, IntPtr node, string[] targets)
    {
        IntPtr next = MaaStringListBufferCreate();
        if (next == IntPtr.Zero) return 0;
        try
        {
            foreach (string target in targets)
            {
                IntPtr text = MaaStringBufferCreate();
                if (text == IntPtr.Zero) return 0;
                try
                {
                    if (MaaStringBufferSet(text,Utf8(target)) == 0 || MaaStringListBufferAppend(next,text) == 0) return 0;
                }
                finally { MaaStringBufferDestroy(text); }
            }
            return MaaContextOverrideNext(context,node,next);
        }
        finally { MaaStringListBufferDestroy(next); }
    }

    private static byte[] Utf8(string value)
    {
        return Encoding.UTF8.GetBytes(value + "\0");
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate byte ActionCallback(IntPtr context, long taskId, IntPtr node, IntPtr action, IntPtr param,
        long recognitionId, IntPtr box, IntPtr userData);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaAgentServerRegisterCustomAction(string name, ActionCallback action, IntPtr userData);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaAgentServerStartUp(byte[] identifier);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern void MaaAgentServerJoin();

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern void MaaAgentServerShutDown();

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr MaaContextGetTasker(IntPtr context);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaTaskerStopping(IntPtr tasker);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaContextOverrideNext(IntPtr context, IntPtr node, IntPtr next);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr MaaStringBufferCreate();

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern void MaaStringBufferDestroy(IntPtr buffer);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaStringBufferSet(IntPtr buffer, byte[] value);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr MaaStringListBufferCreate();

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern void MaaStringListBufferDestroy(IntPtr list);

    [DllImport(Server, CallingConvention = CallingConvention.Cdecl)]
    private static extern byte MaaStringListBufferAppend(IntPtr list, IntPtr buffer);
}

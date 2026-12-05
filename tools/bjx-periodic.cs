using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

// Proof of completion is shared by the desktop and MAS under the current Windows user.
internal sealed class BjxPeriodicReceipt
{
    internal readonly string Kind, Character, Period, FileName;
    internal readonly long Task;
    internal readonly IntPtr Window;
    internal BjxPeriodicReceipt(string root, string kind, string server, string character, DateTimeOffset now, long task, IntPtr window)
    {
        if (kind != "daily" && kind != "coin" && kind != "chivalry" && kind != "cave") throw new ArgumentException("未知的补跑任务");
        Kind = kind; Character = character; Period = PeriodAt(now, kind); Task = task; Window = window;
        using (var sha = SHA256.Create())
        {
            var bytes = Encoding.UTF8.GetBytes(server + "\0" + character);
            var id = BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            FileName = Path.Combine(root, id, kind, Period + ".done");
        }
    }
    internal static string PeriodAt(DateTimeOffset now, string kind)
    {
        var day = now.ToOffset(TimeSpan.FromHours(8)).AddHours(-7).Date;
        if (kind == "daily") return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        int sinceMonday = ((int)day.DayOfWeek + 6) % 7;
        int sinceStart = kind != "coin" && sinceMonday >= 4 ? sinceMonday - 4 : sinceMonday;
        return day.AddDays(-sinceStart).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }
    internal bool Done
    {
        get { return File.Exists(FileName) && File.ReadAllText(FileName) == Period; }
    }
    internal bool Confirm(DateTimeOffset now)
    {
        if (PeriodAt(now, Kind) != Period) return false;
        if (Done) return true;
        Directory.CreateDirectory(Path.GetDirectoryName(FileName));
        string temp = FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, Period);
            try { File.Move(temp, FileName); }
            catch (IOException) { if (!Done) throw; }
            return true;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal static class BjxPeriodicTasks
{
    private static readonly Dictionary<IntPtr, BjxPeriodicReceipt> active = new Dictionary<IntPtr, BjxPeriodicReceipt>();
    internal static byte Run(IntPtr context, long task, IntPtr node, IntPtr action, IntPtr param, long recognition, IntPtr box, IntPtr data)
    {
        try
        {
            IntPtr window = BjxMaaLoginUi.BoundWindow(context);
            var options = BjxSessionActions.Parse(BjxMaaLoginUi.ReadUtf8(param));
            string op = (string)options["operation"];
            if (op == "coin-zero" || op == "day-done")
            {
                if (!Confirm(task, window, op == "coin-zero" ? "coin" : "daily", null))
                    throw new InvalidOperationException("找不到本次运行的角色与周期，保留待补");
                return 1;
            }
            if ((op != "begin" && op != "login-if-due") || task <= 0 || window == IntPtr.Zero)
                throw new ArgumentException("无法绑定补跑任务");
            int row;
            if (!Int32.TryParse(Convert.ToString(options["row"], CultureInfo.InvariantCulture), out row) || row < 1 || row > 10000)
                throw new ArgumentException("补跑任务缺少账号表行号");
            var account = BjxAccounts.ReadRow(Path.Combine(BjxSessionActions.Project, "accounts.csv"), row);
            if (!Object.Equals(options["role"], account.Character)) throw new InvalidOperationException("账号表行号与配置的角色不符");
            object server;
            if (options.TryGetValue("server", out server) && !Object.Equals(server, account.Server))
                throw new InvalidOperationException("账号表行号与配置的区服不符");
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BJX", "task-periods");
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string[] kinds = ((string)options["kind"]).Split(',');
            if (kinds.Length > 1 && op != "login-if-due") throw new ArgumentException("本项补跑只接受一个目标");
            BjxPeriodicReceipt run = null;
            foreach (string kind in kinds)
            {
                var candidate = new BjxPeriodicReceipt(root, kind, account.Server, account.Character, now, task, window);
                if (!candidate.Done) { run = candidate; break; }
            }
            if (run == null)
            {
                Console.WriteLine("BJX " + account.Character + " 本期已完成，跳过本项");
                return RoyaleClock.FinishDungeonPack(context, node);
            }
            object roster;
            if (options.TryGetValue("daily_group", out roster))
                RequireDailyComplete(root, (IEnumerable)roster, now);
            if (op == "login-if-due") return 1;
            using (var lease = new BjxSessionActions.WindowLease(window))
            using (var ui = new BjxMaaLoginUi(context, expectedCharacter: account.Character))
            {
                ui.ReadPeriodicIdentity = true;
                ui.ReadCaveGateInjury=run.Kind=="cave";
                DateTime? until = null;
                int closeLootAttempts = 0;
                bool closedMap=false;
                var closedShortcutPages = new HashSet<string>();
                BjxLoginFlow.Run(ui, account, 180, 300, delegate(BjxLoginFrame f)
                {
                    if (run.Kind != "cave" || f.Window != window.ToInt64() || f.PasswordDialog)
                        return BjxRoleEntry.Inspect;
                    var shortcutBack = BjxTenSoloVision.ShortcutPageBack(f,account.Character);
                    if (shortcutBack!=null)
                    {
                        if (closedShortcutPages.Add(shortcutBack.Text))
                        {
                            ui.Click(shortcutBack);
                            until=ui.Now.AddSeconds(10);
                            ui.Log("BJX 已点击"+shortcutBack.Text+"，重新核实本期角色主界面");
                        }
                    }
                    else if (!closedMap && BjxTenSoloVision.AtlasPanel(f))
                    {
                        byte[] png;
                        f=ui.CaptureForTenSolo(out png);
                        using (var stream=new MemoryStream(png,false))
                        using (var image=new System.Drawing.Bitmap(stream))
                        {
                            if (f.Window==window.ToInt64() && BjxTenSoloVision.YizhiAtlasFromImage(f,image))
                            {
                                var close=BjxTenSoloVision.AtlasClose(f);
                                if (close!=null) ui.Click(close);
                                else ui.PressGameKey(27,"无法关闭已核实的一之窟地图");
                                closedMap=true;
                                until=ui.Now.AddSeconds(10);
                                ui.Log("BJX 已收起一之窟大地图，重新核实本期角色头像");
                            }
                        }
                    }
                    else if (DungeonLootPage.HasTitle(f))
                    {
                        var close = DungeonLootPage.CloseAtCaveProgress(f,account.Character);
                        if (close != null && closeLootAttempts<2)
                        {
                            string dir=Path.Combine(BjxSessionActions.Project,"debug","dungeon-loot");
                            if (File.Exists(DungeonTrip.PendingPath(dir,f.Window)))
                            {
                                byte[] png;
                                ui.ReadingDungeonLoot=true;
                                try { f=ui.CaptureForTenSolo(out png); }
                                finally { ui.ReadingDungeonLoot=false; }
                                close=DungeonLootPage.CloseAtCaveProgress(f,account.Character);
                                if (close!=null)
                                    using (var stream=new MemoryStream(png,false))
                                    using (var image=new System.Drawing.Bitmap(stream))
                                        if (DungeonTrip.PreserveOpenCavePickup(dir,task,BjxMaaTenSoloUi.GameProcessStarted(f.Window),account.Character,f,image))
                                            ui.Log("BJX 已在关窗前核实原角色个人宝箱中的已拾取标记");
                            }
                            if (close!=null)
                            {
                                ui.Click(close);
                                closeLootAttempts++;
                                ui.Log("BJX 已点击本人本内掉落列表的关闭按钮，重新核对秘境界面");
                            }
                        }
                    }
                    else if (f.DungeonSystemMenu()!=null && BjxLoginFlow.OwnPortraitMatches(f,account.Character) ||
                        BjxTenSoloVision.AtInjuredDungeonPortrait(f,account.Character)) return BjxRoleEntry.TargetReady;
                    else { until = null; return BjxRoleEntry.Inspect; }
                    if (!until.HasValue) until = ui.Now.AddSeconds(10);
                    if (ui.Now >= until.Value) throw new InvalidOperationException("未能在本人头像核实补跑角色");
                    return BjxRoleEntry.Recovering;
                });
            }
            DateTimeOffset readyAt = DateTimeOffset.UtcNow;
            if (BjxPeriodicReceipt.PeriodAt(readyAt,run.Kind) != run.Period)
                throw new InvalidOperationException("核对角色期间已换期，本项待重新检查");
            if (roster != null && BjxPeriodicReceipt.PeriodAt(now,"daily") != BjxPeriodicReceipt.PeriodAt(readyAt,"daily"))
                RequireDailyComplete(root, (IEnumerable)roster, readyAt);
            if (run.Done) return RoyaleClock.FinishDungeonPack(context,node);
            lock (active) { active[window] = run; }
            Console.WriteLine("BJX " + run.Character + " 本期 " + run.Period + " 尚未完成，继续本项");
            return 1;
        }
        catch (OperationCanceledException) { return 0; }
        catch (Exception e) { return BjxSessionActions.Fail(context, "签到后补跑", e); }
    }

    internal static void RequireDailyComplete(string root, IEnumerable roster, DateTimeOffset now)
    {
        int count = 0;
        foreach (object item in roster)
        {
            var actor = (Dictionary<string,object>)item;
            string role = (string)actor["role"], server = (string)actor["server"];
            if (String.IsNullOrWhiteSpace(role) || String.IsNullOrWhiteSpace(server)) throw new ArgumentException("日常名单不完整");
            if (!new BjxPeriodicReceipt(root, "daily", server, role, now, 0, IntPtr.Zero).Done)
                throw new InvalidOperationException("今日签到与茶饼尚未全部完成，本轮暂缓周常：" + role);
            count++;
        }
        if (count == 0) throw new ArgumentException("日常名单为空");
    }

    internal static string ExpectedDungeonRole(long task,IntPtr window)
    {
        lock (active)
        {
            BjxPeriodicReceipt run;
            return active.TryGetValue(window,out run) && run.Task==task && run.Kind=="cave" ? run.Character : null;
        }
    }

    internal static bool Confirm(long task, IntPtr window, string kind, string role)
    {
        lock (active)
        {
            BjxPeriodicReceipt run;
            if (!active.TryGetValue(window, out run) || run.Task != task || run.Kind != kind) return false;
            if (role != null && role != run.Character) throw new InvalidOperationException("补跑回执角色已变化");
            bool saved = run.Confirm(DateTimeOffset.UtcNow);
            active.Remove(window);
            Console.WriteLine(saved ? "BJX 已核实本期目标完成：" + run.Character + " " + run.Period : "BJX 已跨刷新时间，新一期保留待补");
            return true;
        }
    }
}

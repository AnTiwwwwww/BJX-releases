using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal enum BjxServerState { Open, Maintenance, Unknown }

internal sealed class BjxServerResult
{
    internal BjxServerState State;
    internal string Reason;
    internal BjxServerResult(BjxServerState state, string reason) { State = state; Reason = reason; }
}

// This boundary carries public server names only, never accounts or credentials.
internal interface IBjxServerEnvironment
{
    string Snapshot(bool fresh, Func<bool> cancelled);
    string Notify(BjxServerState state, string detail, Func<bool> cancelled);
    void Log(string message);
}

internal static class BjxServerCheck
{
    internal const string Endpoint = "https://spider2.jx3box.com/api/spider/server/server_state";
    internal const string RepresentativeServer = "电信区/唯我独尊";
    internal const int MaintenanceExit = 20;
    internal const int UnknownExit = 21;
    internal const int CancelledExit = 22;

    internal static void ThrowIfCancelled(Func<bool> cancelled)
    {
        if (cancelled != null && cancelled()) throw new OperationCanceledException();
    }

    internal static Dictionary<string, object> Object(object value)
    {
        var result = value as Dictionary<string, object>;
        if (result == null) throw new InvalidOperationException("服务器检查配置格式不正确");
        return result;
    }

    internal static string Text(Dictionary<string, object> data, string key)
    {
        object value;
        return data.TryGetValue(key, out value) && value is string ? (string)value : "";
    }

    internal static string NormalizeTarget(string value)
    {
        if (String.IsNullOrWhiteSpace(value) || value.Length > 128)
            throw new InvalidOperationException("请填写服务器名称，或大区/服务器名称");
        foreach (char c in value)
            if (Char.IsControl(c) || Char.GetUnicodeCategory(c) == UnicodeCategory.Format)
                throw new InvalidOperationException("服务器名称包含无效字符");
        string[] parts = value.Trim().Split('/');
        if (parts.Length > 2) throw new InvalidOperationException("区服格式应为服务器名称或大区/服务器名称");
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i] = parts[i].Trim();
            if (parts[i].Length == 0) throw new InvalidOperationException("区服名称不能留空");
        }
        return String.Join("/", parts);
    }

    private static bool NeedsServer(string name)
    {
        return !name.StartsWith("__MXU_PRETASK__", StringComparison.Ordinal) &&
            name != "定时开始" && name != "关闭无界" && name != "运行结束后操作" &&
            name != "导出日志" && name != "探测游戏窗口";
    }

    // The user confirmed a shared maintenance window. No CSV or per-account
    // server setting is involved; the queue only decides whether online work exists.
    internal static bool NeedsCheck(string payload)
    {
        var data = Object(new JavaScriptSerializer().DeserializeObject(payload));
        object value;
        if (!data.TryGetValue("tasks", out value) || !(value is object[]))
            throw new InvalidOperationException("服务器检查缺少本次任务列表");
        var tasks = (object[])value;
        if (tasks.Length > 1000) throw new InvalidOperationException("服务器检查任务列表过长");
        int index = -1;
        if (data.TryGetValue("task_index", out value) &&
            (!Int32.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out index) || index < 0 || index >= tasks.Length))
            throw new InvalidOperationException("服务器检查任务位置无效");
        bool needed = false;
        for (int i = 0; i < tasks.Length; i++)
        {
            var task = Object(tasks[i]);
            string name = Text(task, "name");
            if (name.Length == 0) throw new InvalidOperationException("服务器检查任务名称缺失");
            if (index == -1 || index == i)
                needed |= NeedsServer(name) || (index == -1 && name == "__MXU_PRETASK__启动无界");
        }
        return needed;
    }

    internal static BjxServerResult Evaluate(string snapshot, string target)
    {
        try
        {
            string[] parts = NormalizeTarget(target).Split('/');
            string server = parts[parts.Length - 1];
            string zone = parts.Length == 2 ? parts[0] : "";
            var records = new JavaScriptSerializer { MaxJsonLength = 524288 }.DeserializeObject(snapshot) as object[];
            if (records == null || records.Length == 0 || records.Length > 2000)
                return new BjxServerResult(BjxServerState.Unknown, "接口返回格式不符合约定");
            BjxServerState? state = null;
            string identity = null;
            foreach (object entry in records)
            {
                var row = entry as Dictionary<string, object>;
                if (row == null) return new BjxServerResult(BjxServerState.Unknown, "接口记录格式不正确");
                string rowZone = Text(row, "zone_name");
                string rowName = Text(row, "server_name");
                string main = Text(row, "main_server");
                if (rowName != server && main != server) continue;
                if (zone.Length > 0 && rowZone != zone) continue;
                object connected;
                if (rowZone.Length == 0 || rowName.Length == 0 || main.Length == 0 ||
                    !row.TryGetValue("connect_state", out connected) || !(connected is bool))
                    return new BjxServerResult(BjxServerState.Unknown, "目标区服缺少有效状态字段");
                string heat = Text(row, "heat");
                BjxServerState parsed;
                if ((bool)connected && (heat == "6" || heat == "7" || heat == "8")) parsed = BjxServerState.Open;
                else if (!(bool)connected && heat == "3") parsed = BjxServerState.Maintenance;
                else return new BjxServerResult(BjxServerState.Unknown, "目标区服状态字段矛盾或无法识别");
                string key = rowZone + "/" + main;
                if (state.HasValue && (identity != key || state.Value != parsed))
                    return new BjxServerResult(BjxServerState.Unknown, "目标区服匹配不唯一或记录相互矛盾");
                state = parsed;
                identity = key;
            }
            if (!state.HasValue) return new BjxServerResult(BjxServerState.Unknown, "未找到目标区服，请核对当前大区与主服名称");
            return new BjxServerResult(state.Value, state == BjxServerState.Open ? "开放" : "维护");
        }
        catch { return new BjxServerResult(BjxServerState.Unknown, "接口返回无法解析"); }
    }

    internal static int Run(string payload, IBjxServerEnvironment environment, bool fresh, Func<bool> cancelled)
    {
        try
        {
            ThrowIfCancelled(cancelled);
            bool needed;
            try { needed = NeedsCheck(payload); }
            catch { return Block(environment, BjxServerState.Unknown, "本次任务列表不可用，请停止并重新开始。", cancelled); }
            if (!needed) return 0;
            string snapshot;
            try { snapshot = environment.Snapshot(fresh, cancelled); }
            catch (OperationCanceledException) { throw; }
            catch { return Block(environment, BjxServerState.Unknown, "魔盒开服接口请求失败或超时。", cancelled); }
            ThrowIfCancelled(cancelled);
            var result = Evaluate(snapshot, RepresentativeServer);
            environment.Log("BJX 开服检查：" + RepresentativeServer + "，" + result.Reason);
            ThrowIfCancelled(cancelled);
            if (result.State == BjxServerState.Open) return 0;
            return Block(environment, result.State, "参考区服：" + RepresentativeServer + "。" + result.Reason, cancelled);
        }
        catch (OperationCanceledException) { environment.Log("BJX 服务器检查已取消"); return CancelledExit; }
    }

    private static int Block(IBjxServerEnvironment environment, BjxServerState state, string detail, Func<bool> cancelled)
    {
        ThrowIfCancelled(cancelled);
        environment.Log(state == BjxServerState.Maintenance ? "BJX 服务器维护，跳过本次剩余任务及结束后操作" : "BJX 服务器状态无法确认，跳过本次剩余任务及结束后操作");
        environment.Log(detail);
        try { environment.Log(environment.Notify(state, detail, cancelled)); }
        catch (OperationCanceledException) { throw; }
        catch { environment.Log("BJX 提醒邮件发送失败；任务保持停止，请检查本机邮件配置"); }
        return state == BjxServerState.Maintenance ? MaintenanceExit : UnknownExit;
    }
}

internal sealed class BjxServerEnvironment : IBjxServerEnvironment
{
    private readonly string project;
    private readonly Action<SmtpClient, MailMessage> send;
    private const int Limit = 524288;
    internal BjxServerEnvironment(string projectPath) : this(projectPath, delegate(SmtpClient smtp, MailMessage mail) { smtp.Send(mail); }) { }
    internal BjxServerEnvironment(string projectPath, Action<SmtpClient, MailMessage> delivery) { project = projectPath; send = delivery; }

    internal static bool CacheIsFresh(DateTime fetched, DateTime now)
    {
        var age = now - fetched;
        return age >= TimeSpan.Zero && age < TimeSpan.FromSeconds(60);
    }

    public string Snapshot(bool fresh, Func<bool> cancelled)
    {
        BjxServerCheck.ThrowIfCancelled(cancelled);
        string path = Path.Combine(project, "debug", "server-status-cache.json");
        if (!fresh)
        {
            try
            {
                if (new FileInfo(path).Length <= Limit * 2)
                {
                    var cache = BjxServerCheck.Object(new JavaScriptSerializer { MaxJsonLength = Limit * 2 }.DeserializeObject(File.ReadAllText(path)));
                    DateTime fetched;
                    if (BjxServerCheck.Text(cache, "source") == BjxServerCheck.Endpoint &&
                        BjxServerCheck.Text(cache, "scope") == BjxServerCheck.RepresentativeServer &&
                        DateTime.TryParseExact(BjxServerCheck.Text(cache, "fetched_utc"), "o", CultureInfo.InvariantCulture,
                            DateTimeStyles.RoundtripKind, out fetched) && fetched.Kind == DateTimeKind.Utc && CacheIsFresh(fetched, DateTime.UtcNow))
                    {
                        string cachedBody = BjxServerCheck.Text(cache, "body");
                        if (BjxServerCheck.Evaluate(cachedBody, BjxServerCheck.RepresentativeServer).State != BjxServerState.Unknown)
                            return cachedBody;
                    }
                }
            }
            catch { /* A missing, old or damaged cache must cause a fresh query. */ }
        }
        string body = Download(BjxServerCheck.Endpoint, cancelled);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, new JavaScriptSerializer { MaxJsonLength = Limit * 2 }.Serialize(new {
                    source = BjxServerCheck.Endpoint, scope = BjxServerCheck.RepresentativeServer, fetched_utc = DateTime.UtcNow.ToString("o"), body = body
                }), new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temporary, path, null); else File.Move(temporary, path);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        catch { /* Cache failure cannot turn a valid live response into a failure. */ }
        return body;
    }

    internal static string Download(string endpoint, Func<bool> cancelled)
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        var request = (HttpWebRequest)WebRequest.Create(endpoint);
        request.Method = "GET";
        request.AllowAutoRedirect = false;
        request.Timeout = 8000;
        request.ReadWriteTimeout = 8000;
        request.UserAgent = "BJX-server-check/1";
        request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var pending = request.BeginGetResponse(null, null);
            using (var wait = pending.AsyncWaitHandle)
            {
                while (!wait.WaitOne(100))
                {
                    BjxServerCheck.ThrowIfCancelled(cancelled);
                    if (timer.ElapsedMilliseconds >= 8000) throw new TimeoutException();
                }
            }
            using (var response = (HttpWebResponse)request.EndGetResponse(pending))
            using (var input = response.GetResponseStream())
            using (var buffer = new MemoryStream())
            {
                if (response.StatusCode != HttpStatusCode.OK || response.ContentLength > Limit) throw new InvalidDataException();
                var chunk = new byte[8192];
                while (true)
                {
                    var read = input.BeginRead(chunk, 0, chunk.Length, null, null);
                    using (var wait = read.AsyncWaitHandle)
                    {
                        while (!wait.WaitOne(100))
                        {
                            BjxServerCheck.ThrowIfCancelled(cancelled);
                            if (timer.ElapsedMilliseconds >= 8000) throw new TimeoutException();
                        }
                    }
                    int count = input.EndRead(read);
                    if (count == 0) break;
                    BjxServerCheck.ThrowIfCancelled(cancelled);
                    if (buffer.Length + count > Limit || timer.ElapsedMilliseconds >= 8000) throw new InvalidDataException();
                    buffer.Write(chunk, 0, count);
                }
                return new UTF8Encoding(false, true).GetString(buffer.ToArray());
            }
        }
        finally { request.Abort(); }
    }

    public string Notify(BjxServerState state, string detail, Func<bool> cancelled)
    {
        BjxServerCheck.ThrowIfCancelled(cancelled);
        string path = Path.Combine(project, "config", "royale-mail.local.json");
        if (!File.Exists(path)) return "BJX 提醒邮件未发送：尚未配置 config/royale-mail.local.json；任务已停止";
        if (new FileInfo(path).Length > 65536) throw new InvalidDataException();
        var cfg = BjxServerCheck.Object(new JavaScriptSerializer().DeserializeObject(File.ReadAllText(path)));
        string host = BjxServerCheck.Text(cfg, "host"), to = BjxServerCheck.Text(cfg, "to");
        string user = BjxServerCheck.Text(cfg, "user"), secret = BjxServerCheck.Text(cfg, "password");
        string from = BjxServerCheck.Text(cfg, "from");
        if (String.IsNullOrWhiteSpace(from)) from = user;
        if (String.IsNullOrWhiteSpace(host) || String.IsNullOrWhiteSpace(to) || String.IsNullOrWhiteSpace(user) || String.IsNullOrWhiteSpace(secret))
            return "BJX 提醒邮件未发送：本机邮件配置不完整；任务已停止";
        int port = cfg.ContainsKey("port") ? Convert.ToInt32(cfg["port"], CultureInfo.InvariantCulture) : 587;
        if (port < 1 || port > 65535) throw new InvalidDataException();
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        using (var mail = new MailMessage())
        using (var smtp = new SmtpClient(host, port))
        {
            mail.From = new MailAddress(from);
            mail.To.Add(to);
            mail.SubjectEncoding = Encoding.UTF8;
            mail.BodyEncoding = Encoding.UTF8;
            mail.Subject = state == BjxServerState.Maintenance ? "BJX 服务器维护，本次任务已跳过" : "BJX 服务器状态无法确认，本次任务已跳过";
            mail.Body = "检查时间：" + DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) + Environment.NewLine +
                detail + Environment.NewLine + "已停止本次剩余任务，不执行结束后关闭或关机操作。已打开的游戏保持原状。" + Environment.NewLine +
                "请确认开服后重新开始；BJX 不会自动等待或重试。本邮件不包含账号、密码或角色名。" + Environment.NewLine +
                "参考区服：" + BjxServerCheck.RepresentativeServer + Environment.NewLine + "状态来源：" + BjxServerCheck.Endpoint;
            smtp.EnableSsl = true;
            smtp.Timeout = 5000;
            smtp.UseDefaultCredentials = false;
            smtp.Credentials = new NetworkCredential(user, secret);
            BjxServerCheck.ThrowIfCancelled(cancelled);
            send(smtp, mail);
        }
        return "BJX 提醒邮件已提交至邮件服务器";
    }

    public void Log(string message)
    {
        Console.WriteLine(message);
        try
        {
            string path = Path.Combine(project, "debug", "server-check.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.AppendAllText(path, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + message + Environment.NewLine, new UTF8Encoding(false));
        }
        catch { }
    }
}

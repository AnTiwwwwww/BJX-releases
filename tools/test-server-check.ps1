# Fabricated public server lists, mock mail, and loopback-only HTTP; no game or real credentials.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $project ('debug/server-check-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox | Out-Null
$source = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal static class ServerCheckCases
{
    private static int checks;
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
    private const string Sentinel = "SENSITIVE_TEST_ONLY";
    private static void Check(bool ok, string name) { if (!ok) throw new Exception("FAIL: " + name); checks++; }
    private static void Reject(Action action, string name)
    {
        bool rejected = false;
        try { action(); } catch { rejected = true; }
        Check(rejected, name);
    }
    private static string Record(string server, object connected, object heat, string zone = "电信区", string main = null)
    {
        return Json.Serialize(new { zone_name = zone, server_name = server, main_server = main ?? server, connect_state = connected, heat = heat });
    }
    private static string Representative(bool open)
    {
        return "[" + Record("唯我独尊", open, open ? "7" : "3") + "," +
            Record("其他测试服", !open, open ? "3" : "8") + "]";
    }
    private static object QueueTask(string name)
    {
        return new Dictionary<string, object> { { "name", name }, { "options", new Dictionary<string, object>() } };
    }
    private static string Payload(object[] tasks, int index = -1)
    {
        var data = new Dictionary<string, object> { { "tasks", tasks }, { "options", new Dictionary<string, object>() } };
        if (index >= 0) data["task_index"] = index;
        return Json.Serialize(data);
    }
    private sealed class Fake : IBjxServerEnvironment
    {
        internal string Body = Representative(true);
        internal bool NetworkFails, NetworkCancelled, MailFails, MailCancelled;
        internal int Queries, Mails;
        internal bool Fresh;
        internal BjxServerState? NoticeState;
        internal List<string> Logs = new List<string>();
        public string Snapshot(bool fresh, Func<bool> cancelled)
        {
            Queries++; Fresh = fresh;
            if (NetworkCancelled) throw new OperationCanceledException();
            if (NetworkFails) throw new Exception(Sentinel);
            return Body;
        }
        public string Notify(BjxServerState state, string detail, Func<bool> cancelled)
        {
            Mails++; NoticeState = state;
            Check(!detail.Contains(Sentinel), "no private data in notice detail");
            if (MailCancelled) throw new OperationCanceledException();
            if (MailFails) throw new Exception(Sentinel);
            return "mail mock delivered";
        }
        public void Log(string text) { Check(!text.Contains(Sentinel), "no private exception text"); Logs.Add(text); }
    }

    // A real local TCP peer can send headers and then withhold the rest of the
    // body. This exercises the asynchronous body read, not merely header waiting.
    private sealed class LoopbackHttp : IDisposable
    {
        private readonly TcpListener listener;
        private readonly Thread worker;
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly string response;
        private readonly bool stall;
        private readonly int headerDelay;
        internal readonly ManualResetEvent HeadersSent = new ManualResetEvent(false);
        internal readonly string Url;
        internal Exception Failure;

        internal LoopbackHttp(string body, bool stallBody, int delayHeaders)
        {
            response = body; stall = stallBody; headerDelay = delayHeaders;
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            Url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/status";
            worker = new Thread(Serve); worker.IsBackground = true; worker.Start();
        }
        private void Serve()
        {
            try
            {
                using (var client = listener.AcceptTcpClient())
                using (var stream = client.GetStream())
                {
                    client.NoDelay = true;
                    stream.ReadTimeout = 3000;
                    var request = new StringBuilder();
                    while (request.Length < 8192 && !request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
                    {
                        int next = stream.ReadByte();
                        if (next < 0) throw new IOException("Fixture client closed before headers");
                        request.Append((char)next);
                    }
                    if (!request.ToString().StartsWith("GET /status ", StringComparison.Ordinal))
                        throw new IOException("Fixture expected direct loopback GET");
                    if (stop.WaitOne(headerDelay)) return;
                    byte[] bytes = Encoding.UTF8.GetBytes(response);
                    byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + bytes.Length + "\r\nConnection: close\r\n\r\n");
                    stream.Write(headers, 0, headers.Length);
                    stream.Write(bytes, 0, stall ? 1 : bytes.Length);
                    stream.Flush();
                    HeadersSent.Set();
                    if (stall) stop.WaitOne(15000);
                }
            }
            catch (Exception error) { if (!stop.WaitOne(0)) Failure = error; }
        }
        public void Dispose()
        {
            stop.Set(); listener.Stop();
            if (!worker.Join(3000)) throw new Exception("Loopback fixture did not shut down");
            HeadersSent.Dispose(); stop.Dispose();
        }
    }

    private static void DownloadCases()
    {
        // Do not inherit a machine proxy when talking to our 127.0.0.1 fixture.
        IWebProxy previous = WebRequest.DefaultWebProxy;
        WebRequest.DefaultWebProxy = null;
        try
        {
            string body = "{\"state\":\"本地测试\"}";
            using (var peer = new LoopbackHttp(body, false, 0))
            {
                Check(BjxServerEnvironment.Download(peer.Url, null) == body, "loopback UTF-8 body succeeds");
                Check(peer.HeadersSent.WaitOne(1000) && peer.Failure == null, "loopback success used fixture");
            }
            using (var peer = new LoopbackHttp(body, true, 0))
            {
                var timer = Stopwatch.StartNew();
                bool cancelled = false;
                try { BjxServerEnvironment.Download(peer.Url, delegate { return peer.HeadersSent.WaitOne(0) && timer.ElapsedMilliseconds >= 300; }); }
                catch (OperationCanceledException) { cancelled = true; }
                Check(cancelled && peer.HeadersSent.WaitOne(0), "body stall observes cancellation");
                Check(timer.ElapsedMilliseconds <= 2000, "body cancellation completes within two seconds");
                Check(peer.Failure == null, "body-cancel fixture stayed connected");
                Console.WriteLine("LOOPBACK: body cancellation " + timer.ElapsedMilliseconds + " ms");
            }
            using (var peer = new LoopbackHttp(body, true, 1500))
            {
                var timer = Stopwatch.StartNew();
                bool timedOut = false;
                try { BjxServerEnvironment.Download(peer.Url, null); }
                catch (TimeoutException) { timedOut = true; }
                Check(timedOut && peer.HeadersSent.WaitOne(0), "body stall observes whole-request timeout");
                Check(timer.ElapsedMilliseconds >= 7700 && timer.ElapsedMilliseconds <= 9500, "eight-second budget includes header delay and body read");
                Check(peer.Failure == null, "body-timeout fixture stayed connected");
                Console.WriteLine("LOOPBACK: complete request timeout " + timer.ElapsedMilliseconds + " ms");
            }
        }
        finally { WebRequest.DefaultWebProxy = previous; }
    }

    private sealed class RejectingProxy : IWebProxy
    {
        internal int Attempts;
        public ICredentials Credentials { get; set; }
        public bool IsBypassed(Uri destination) { return false; }
        public Uri GetProxy(Uri destination)
        {
            Attempts++;
            throw new InvalidOperationException("Network is disabled in cache tests");
        }
    }

    private static Dictionary<string, object> CacheData()
    {
        return new Dictionary<string, object> {
            { "source", BjxServerCheck.Endpoint }, { "scope", BjxServerCheck.RepresentativeServer },
            { "fetched_utc", DateTime.UtcNow.ToString("o") }, { "body", Representative(true) }
        };
    }

    private static void CacheCases(string project)
    {
        var previous = WebRequest.DefaultWebProxy;
        var proxy = new RejectingProxy();
        WebRequest.DefaultWebProxy = proxy;
        string folder = Path.Combine(project, "debug");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "server-status-cache.json");
        var environment = new BjxServerEnvironment(project);
        try
        {
            var valid = CacheData();
            File.WriteAllText(path, Json.Serialize(valid));
            Check(environment.Snapshot(false, null) == (string)valid["body"] && proxy.Attempts == 0, "fresh matching scope is reused without HTTP");
            valid["body"] = Representative(false);
            File.WriteAllText(path, Json.Serialize(valid));
            Check(environment.Snapshot(false, null) == (string)valid["body"] && proxy.Attempts == 0, "valid cached maintenance is reused");
            var changes = new Action<Dictionary<string, object>>[] {
                delegate(Dictionary<string, object> data) { data["source"] = "https://example.com/wrong"; },
                delegate(Dictionary<string, object> data) { data["scope"] = "电信区/其他测试服"; },
                delegate(Dictionary<string, object> data) { data.Remove("scope"); },
                delegate(Dictionary<string, object> data) { data["fetched_utc"] = DateTime.UtcNow.AddMinutes(-2).ToString("o"); },
                delegate(Dictionary<string, object> data) { data["fetched_utc"] = DateTime.UtcNow.AddMinutes(2).ToString("o"); },
                delegate(Dictionary<string, object> data) { data["fetched_utc"] = "not a timestamp"; },
                delegate(Dictionary<string, object> data) { data.Remove("body"); },
                delegate(Dictionary<string, object> data) { data["body"] = new[] { Representative(true) }; },
                delegate(Dictionary<string, object> data) { data["body"] = "not JSON"; },
                delegate(Dictionary<string, object> data) { data["body"] = "[]"; }
            };
            foreach (var change in changes)
            {
                var invalid = CacheData(); change(invalid);
                File.WriteAllText(path, Json.Serialize(invalid));
                int before = proxy.Attempts;
                Reject(delegate { environment.Snapshot(false, null); }, "invalid cache cannot bypass disabled network");
                Check(proxy.Attempts > before, "invalid source/scope/time/body requires fresh HTTP");
            }
            foreach (string invalid in new[] { "not json", "[]", new string(' ', 1048577) })
            {
                File.WriteAllText(path, invalid);
                int before = proxy.Attempts;
                Reject(delegate { environment.Snapshot(false, null); }, "malformed or oversized cache is not trusted");
                Check(proxy.Attempts > before, "damaged cache requires fresh HTTP");
            }
            File.WriteAllText(path, Json.Serialize(CacheData()));
            int attempts = proxy.Attempts;
            Reject(delegate { environment.Snapshot(true, null); }, "startup fresh query ignores otherwise valid cache");
            Check(proxy.Attempts > attempts, "startup requests current status");
            attempts = proxy.Attempts;
            Reject(delegate { environment.Snapshot(false, delegate { return true; }); }, "cancel before cache read is honored");
            Check(proxy.Attempts == attempts, "cancel before cache cannot start HTTP");
        }
        finally { WebRequest.DefaultWebProxy = previous; }
    }

    public static int Main(string[] args)
    {
        foreach (string heat in new[] { "6", "7", "8" })
            Check(BjxServerCheck.Evaluate("[" + Record("甲服", true, heat) + "]", "甲服").State == BjxServerState.Open, "open " + heat);
        Check(BjxServerCheck.Evaluate("[" + Record("甲服", false, "3") + "]", "甲服").State == BjxServerState.Maintenance, "maintenance");
        foreach (string broken in new[] { "null", "{}", "[]", "not json", "[null]", "[{\"server_name\":\"甲服\"}]",
            "[" + Record("甲服", true, "3") + "]", "[" + Record("甲服", false, "7") + "]",
            "[" + Record("甲服", "true", "7") + "]", "[" + Record("甲服", true, 7) + "]",
            "[" + Record("甲服", true, "99") + "]", "[" + Record("甲服", null, "7") + "]" })
            Check(BjxServerCheck.Evaluate(broken, "甲服").State == BjxServerState.Unknown, "invalid state is unknown");
        string both = "[" + Record("甲服", true, "7") + "," + Record("甲服", true, "7", "双线区") + "]";
        Check(BjxServerCheck.Evaluate(both, "甲服").State == BjxServerState.Unknown, "ambiguous name");
        Check(BjxServerCheck.Evaluate(both, "电信区 / 甲服").State == BjxServerState.Open, "exact zone");
        Check(BjxServerCheck.Evaluate(both, "电信五区/甲服").State == BjxServerState.Unknown, "no invented zone alias");
        Check(BjxServerCheck.Evaluate(both, "甲").State == BjxServerState.Unknown, "no partial name");
        string aliases = "[" + Record("甲服", true, "7", "电信区", "主服") + "," + Record("乙服", true, "8", "电信区", "主服") + "]";
        Check(BjxServerCheck.Evaluate(aliases, "主服").State == BjxServerState.Open, "consistent main-server group");
        Check(BjxServerCheck.Evaluate(aliases, "甲服").State == BjxServerState.Open, "explicit server_name");
        Check(BjxServerCheck.Evaluate(aliases.Replace("\"8\"", "\"3\""), "主服").State == BjxServerState.Unknown, "contradictory aliases");
        string different = "[" + Record("甲服", true, "7", "电信区", "一主服") + "," + Record("甲服", true, "7", "电信区", "二主服") + "]";
        Check(BjxServerCheck.Evaluate(different, "甲服").State == BjxServerState.Unknown, "different main-server identities");

        Check(BjxServerCheck.RepresentativeServer == "电信区/唯我独尊", "documented fixed representative");
        Check(BjxServerCheck.Evaluate(Representative(true), BjxServerCheck.RepresentativeServer).State == BjxServerState.Open, "other maintenance cannot block open representative");
        Check(BjxServerCheck.Evaluate(Representative(false), BjxServerCheck.RepresentativeServer).State == BjxServerState.Maintenance, "other open server cannot bypass representative maintenance");
        string missing = "[" + Record("其他测试服", true, "8") + "]";
        Check(BjxServerCheck.Evaluate(missing, BjxServerCheck.RepresentativeServer).State == BjxServerState.Unknown, "missing representative cannot authorize continuation");
        string wrongZone = "[" + Record("唯我独尊", true, "7", "双线区") + "]";
        Check(BjxServerCheck.Evaluate(wrongZone, BjxServerCheck.RepresentativeServer).State == BjxServerState.Unknown, "same name in another zone cannot authorize continuation");
        string conflicting = "[" + Record("唯我独尊", true, "7") + "," + Record("唯我独尊", false, "3") + "]";
        Check(BjxServerCheck.Evaluate(conflicting, BjxServerCheck.RepresentativeServer).State == BjxServerState.Unknown, "conflicting representative records block");

        var queue = new[] { QueueTask("__MXU_PRETASK__启动无界"), QueueTask("登录账号"), QueueTask("定时开始"), QueueTask("单人吃鸡刷币"), QueueTask("切换账号"), QueueTask("单人吃鸡刷币"), QueueTask("关闭无界") };
        Check(BjxServerCheck.NeedsCheck(Payload(queue)), "online queue needs representative check");
        Check(BjxServerCheck.NeedsCheck(Payload(queue, 3)), "task after scheduled wait needs check");
        Check(BjxServerCheck.NeedsCheck(Payload(queue, 4)), "switch task needs check without account row lookup");
        Check(!BjxServerCheck.NeedsCheck(Payload(queue, 6)), "cleanup remains available after login tasks");
        Check(BjxServerCheck.NeedsCheck(Payload(new[] { QueueTask("__MXU_PRETASK__启动无界") })), "launch-only is checked at startup");
        Check(!BjxServerCheck.NeedsCheck(Payload(new[] { QueueTask("关闭无界"), QueueTask("运行结束后操作"), QueueTask("导出日志"), QueueTask("探测游戏窗口"), QueueTask("定时开始") })), "offline cleanup and diagnostics do not require servers");
        Check(!BjxServerCheck.NeedsCheck(Payload(new[] { QueueTask("登录账号"), QueueTask("导出日志") }, 1)), "per-task log export is independent of earlier login");
        Check(!BjxServerCheck.NeedsCheck(Payload(new object[0])), "empty queue has no online work");
        string obsoleteOptions = Json.Serialize(new { options = new { server = Sentinel }, tasks = new[] { new { name = "登录账号", options = new { account_row = Sentinel } } } });
        Check(BjxServerCheck.NeedsCheck(obsoleteOptions), "account/server options no longer drive guard selection");
        Reject(delegate { BjxServerCheck.NeedsCheck("{\"tasks\":[{\"entry\":\"签到\"}]}"); }, "entry-only developer payload lacks the required task name");
        Check(BjxServerCheck.NeedsCheck("{\"tasks\":[{\"name\":\"签到\",\"entry\":\"签到\",\"options\":{}}]}"), "normal MXU sign-in payload triggers a server check");
        foreach (string broken in new[] { "null", "{}", "not json", "{\"tasks\":{}}", "{\"tasks\":[null]}", "{\"tasks\":[{}]}", "{\"tasks\":[{\"name\":1}]}", "{\"tasks\":[],\"task_index\":0}", "{\"tasks\":[{\"name\":\"关闭无界\"}],\"task_index\":-1}" })
            Reject(delegate { BjxServerCheck.NeedsCheck(broken); }, "invalid queue is rejected");

        string payload = Payload(new[] { QueueTask("单人吃鸡刷币") });
        var env = new Fake();
        Check(BjxServerCheck.Run(payload, env, true, null) == 0 && env.Fresh && env.Queries == 1 && env.Mails == 0, "open representative passes freshly despite other maintenance");
        env = new Fake(); env.Body = Representative(false);
        Check(BjxServerCheck.Run(payload, env, false, null) == 20 && !env.Fresh && env.Mails == 1 && env.NoticeState == BjxServerState.Maintenance, "representative maintenance blocks despite other open server and sends once");
        env = new Fake(); env.Body = missing;
        Check(BjxServerCheck.Run(payload, env, false, null) == 21 && env.Mails == 1 && env.NoticeState == BjxServerState.Unknown, "missing representative sends unknown notice");
        env = new Fake(); env.Body = conflicting;
        Check(BjxServerCheck.Run(payload, env, false, null) == 21 && env.Mails == 1 && env.NoticeState == BjxServerState.Unknown, "contradictory representative sends unknown notice");
        env = new Fake(); env.NetworkFails = true;
        Check(BjxServerCheck.Run(payload, env, true, null) == 21 && env.Mails == 1 && env.NoticeState == BjxServerState.Unknown, "network failure blocks with redacted unknown notice");
        env = new Fake(); env.Body = "[]"; env.MailFails = true;
        Check(BjxServerCheck.Run(payload, env, true, null) == 21 && env.Mails == 1, "mail failure cannot resume or retry");
        env = new Fake();
        Check(BjxServerCheck.Run("invalid " + Sentinel, env, true, null) == 21 && env.Queries == 0 && env.Mails == 1, "invalid queue blocks without leak");
        env = new Fake();
        Check(BjxServerCheck.Run(payload, env, true, delegate { return true; }) == 22 && env.Queries == 0 && env.Mails == 0, "cancel before query has no mail");
        env = new Fake(); env.NetworkCancelled = true;
        Check(BjxServerCheck.Run(payload, env, true, null) == 22 && env.Mails == 0, "network cancellation is not maintenance");
        env = new Fake();
        Check(BjxServerCheck.Run(payload, env, true, delegate { return env.Queries > 0; }) == 22 && env.Mails == 0, "cancel after query has no mail");
        env = new Fake(); env.Body = Representative(false);
        Check(BjxServerCheck.Run(payload, env, true, delegate { return env.Logs.Count > 0; }) == 22 && env.Mails == 0, "cancel after classification suppresses mail");
        env = new Fake(); env.Body = Representative(false); env.MailCancelled = true;
        Check(BjxServerCheck.Run(payload, env, true, null) == 22 && env.Mails == 1, "mail cancellation remains cancellation");
        env = new Fake();
        Check(BjxServerCheck.Run(Payload(new[] { QueueTask("关闭无界"), QueueTask("导出日志") }), env, true, null) == 0 && env.Queries == 0 && env.Mails == 0, "cleanup and export work offline");
        foreach (string name in new[] { " ", "/甲服", "甲服/", "区/服/多余", "甲\n服", "甲\u200b服" })
            Reject(delegate { BjxServerCheck.NormalizeTarget(name); }, "invalid public target rejected");
        DateTime now = new DateTime(2026, 11, 12, 8, 0, 0, DateTimeKind.Utc);
        Check(BjxServerEnvironment.CacheIsFresh(now, now), "just fetched cache");
        Check(BjxServerEnvironment.CacheIsFresh(now.AddMilliseconds(-59999), now), "cache before exact expiry");
        Check(!BjxServerEnvironment.CacheIsFresh(now.AddSeconds(-60), now), "scheduled wait expires cache");
        Check(!BjxServerEnvironment.CacheIsFresh(now.AddMilliseconds(1), now), "clock rollback does not reuse future cache");

        string project = args[0];
        CacheCases(project);
        Directory.CreateDirectory(Path.Combine(project, "config"));
        int deliveries = 0;
        var realMail = new BjxServerEnvironment(project, delegate(SmtpClient smtp, MailMessage mail) {
            deliveries++;
            Check(smtp.Host == "smtp.example.com" && smtp.Port == 587 && smtp.EnableSsl && smtp.Timeout == 5000, "mail config and timeout");
            Check(smtp.Credentials.GetCredential("smtp.example.com", 587, "smtp").Password == Sentinel, "mock SMTP auth stays in memory");
            Check(mail.To.ToString() == "receiver@example.com" && mail.From.Address == "sender@example.com", "mock recipients");
            Check(!mail.Subject.Contains(Sentinel) && !mail.Body.Contains(Sentinel), "no credential in mail");
            Check(mail.Subject.Contains(deliveries == 1 ? "维护" : "无法确认") && mail.Body.Contains("停止本次剩余任务"), "accurate notice state");
            Check(mail.Body.Contains(BjxServerCheck.Endpoint) && mail.Body.Contains(BjxServerCheck.RepresentativeServer), "mail identifies public source and representative scope");
        });
        Check(realMail.Notify(BjxServerState.Maintenance, "代表服维护", null).Contains("尚未配置"), "missing mail config visible");
        string config = Path.Combine(project, "config", "royale-mail.local.json");
        File.WriteAllText(config, Json.Serialize(new { host = "smtp.example.com", port = 587, user = "", password = "", from = "", to = "" }));
        Check(realMail.Notify(BjxServerState.Maintenance, "代表服维护", null).Contains("不完整") && deliveries == 0, "incomplete mock config sends nothing");
        File.WriteAllText(config, Json.Serialize(new { host = "smtp.example.com", port = 587, user = "sender@example.com", password = Sentinel, from = "", to = "receiver@example.com" }));
        Check(realMail.Notify(BjxServerState.Maintenance, "代表服维护", null).Contains("已提交"), "maintenance mail accepted by mock");
        Check(realMail.Notify(BjxServerState.Unknown, "代表服状态无法确认", null).Contains("已提交"), "unknown mail accepted by mock");
        Reject(delegate { realMail.Notify(BjxServerState.Maintenance, "代表服维护", delegate { return true; }); }, "cancelled mock notice is not sent");
        Check(deliveries == 2, "no automatic SMTP retry or post-cancel delivery");
        DownloadCases();
        Console.WriteLine("PASS: " + checks + " server guard assertions, including 3 real loopback HTTP cases; fabricated server data and mock SMTP only");
        return 0;
    }
}
'@
$helper = Join-Path $sandbox 'ServerCheckCases.cs'
[IO.File]::WriteAllText($helper, $source, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$program = Join-Path $sandbox 'ServerCheckCases.exe'
& $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /reference:System.Web.Extensions.dll ('/out:' + $program) $helper (Join-Path $PSScriptRoot 'bjx-server-check.cs')
if ($LASTEXITCODE -ne 0) { throw 'Server guard test compilation failed' }
& $program $sandbox
if ($LASTEXITCODE -ne 0) { throw 'Server guard test failed' }

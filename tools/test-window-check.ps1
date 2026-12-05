# Exercise the real session-action boundary with input-free window/MAA stubs.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$sandbox = Join-Path $project ('debug/window-check-test/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$sourcePath = Join-Path $sandbox 'WindowCheckCases.cs'
$source = @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

internal static class Probe
{
    internal static bool Stopping, CancelDuringPrepare, CancelAfterPrepare, BadWindow, BadIdentity, BadDispose;
    internal static int Prepared, Disposed, StopCalls, BoundCalls;
    internal static int DelaysUntilStop;
    internal static readonly List<string> KeyEvents = new List<string>();
    internal static Exception PrepareError;
    internal static string ActionParameter;
    internal static void Reset()
    {
        Stopping = CancelDuringPrepare = CancelAfterPrepare = BadWindow = BadIdentity = BadDispose = false;
        Prepared = Disposed = StopCalls = BoundCalls = DelaysUntilStop = 0; PrepareError = null; ActionParameter = "null";
        KeyEvents.Clear();
    }
}
internal sealed class BjxAccount { internal string Character { get { throw new Exception("Unexpected account access"); } } }
internal static class BjxAccounts
{
    internal static BjxAccount ReadRow(string path, int row) { throw new Exception("Window preparation accessed accounts"); }
}
internal sealed class BjxGameProcessInfo { internal int ProcessId = 424242; internal long StartedUtcTicks = 1; }
internal static class BjxGameProcess
{
    internal static BjxGameProcessInfo RequireWindow(IntPtr window)
    {
        if (Probe.BadIdentity) throw new InvalidOperationException("窗口身份不符");
        return new BjxGameProcessInfo();
    }
    internal static IntPtr StartAndWait(string path, int timeout, Func<bool> cancelled) { throw new Exception("Unexpected start"); }
    internal static void Close(BjxGameProcessInfo identity, bool force, int timeout, Func<bool> cancelled, Action confirm) { throw new Exception("Unexpected close"); }
}
internal sealed class BjxMaaLoginUi : IDisposable
{
    internal BjxMaaLoginUi(IntPtr context, bool foreground = true, string expectedCharacter = null)
    {
        if (!foreground) throw new Exception("Window check omitted foreground guard");
        Probe.Prepared++;
        if (Probe.CancelDuringPrepare) { Probe.Stopping = true; throw new OperationCanceledException(); }
        if (Probe.PrepareError != null) throw Probe.PrepareError;
        if (Probe.CancelAfterPrepare) Probe.Stopping = true;
    }
    internal bool Cancelled { get { return Probe.Stopping; } }
    internal static IntPtr BoundWindow(IntPtr context)
    {
        Probe.BoundCalls++;
        if (Probe.BadWindow) throw new InvalidOperationException("控制器未绑定无界窗口");
        return new IntPtr(404);
    }
    internal static IntPtr MaaContextGetTasker(IntPtr context) { return new IntPtr(202); }
    internal static byte MaaTaskerStopping(IntPtr tasker) { return Probe.Stopping ? (byte)1 : (byte)0; }
    internal static long MaaTaskerPostStop(IntPtr tasker) { Probe.StopCalls++; Probe.Stopping = true; return 1; }
    internal static string ReadUtf8(IntPtr value)
    {
        if (value != new IntPtr(303)) throw new Exception("Window check unexpectedly read action parameters");
        return Probe.ActionParameter;
    }
    internal bool TryConfirmClose() { throw new Exception("Unexpected confirmation"); }
    internal void PressGameKey(int key)
    {
        if (Cancelled) throw new OperationCanceledException();
        Probe.KeyEvents.Add(((char)key).ToString());
    }
    internal void Delay(int milliseconds)
    {
        Probe.KeyEvents.Add(milliseconds.ToString());
        if (--Probe.DelaysUntilStop == 0)
        {
            Probe.Stopping = true;
            throw new OperationCanceledException();
        }
    }
    public void Dispose()
    {
        Probe.Disposed++;
        if (Probe.BadDispose) throw new InvalidOperationException("窗口控制器释放失败");
    }
}
internal static class BjxLoginFlow
{
    internal static void Run(BjxMaaLoginUi ui, BjxAccount account, int timeout, int verify) { throw new Exception("Unexpected login"); }
}
internal sealed class BjxMaaSignInUi : IDisposable
{
    internal BjxMaaSignInUi(IntPtr context) { throw new Exception("Unexpected sign-in"); }
    public void Dispose() { }
}
internal static class BjxSignInFlow
{
    internal static void Run(BjxMaaSignInUi ui, int timeout) { throw new Exception("Unexpected sign-in"); }
}
public static class WindowCheckCases
{
    private static int count;
    private static MethodInfo action;
    private static byte Run()
    {
        return (byte)action.Invoke(null, new object[] { new IntPtr(101) });
    }
    private static byte RunKeys()
    {
        return BjxSessionActions.LoopSkillKeys(new IntPtr(101), new IntPtr(303));
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    private static void Case(Action run) { Probe.Reset(); run(); count++; }
    public static void Main()
    {
        action = typeof(BjxSessionActions).GetMethod("RequireGameWindow", BindingFlags.NonPublic | BindingFlags.Static);
        Check(action != null, "Missing cancellable window check action; current pipeline waits on an uncancellable modal process");
        var previousOut = Console.Out; var previousError = Console.Error;
        var messages = new StringWriter(); Console.SetOut(messages); Console.SetError(messages);
        try
        {
            Case(delegate {
                Check(Run() == 1 && Probe.Prepared == 1 && Probe.Disposed == 1 && Probe.StopCalls == 0, "Prepared window did not complete exactly once");
            });
            Case(delegate {
                Probe.Stopping = true;
                Check(Run() == 0 && Probe.Prepared == 0 && Probe.BoundCalls == 0 && Probe.StopCalls == 0, "Cancellation allowed window/focus preparation");
            });
            Case(delegate {
                Probe.CancelDuringPrepare = true;
                Check(Run() == 0 && Probe.Prepared == 1 && Probe.StopCalls == 0, "Cancellation during focus wait was not returned promptly");
            });
            Case(delegate {
                Probe.CancelAfterPrepare = true;
                Check(Run() == 0 && Probe.Disposed == 1 && Probe.StopCalls == 0, "Late cancellation reported successful preparation");
            });
            Case(delegate {
                Probe.BadWindow = true;
                Check(Run() == 0 && Probe.Prepared == 0 && Probe.StopCalls == 1, "Missing bound window did not stop the queue");
            });
            Case(delegate {
                Probe.BadIdentity = true;
                Check(Run() == 0 && Probe.Prepared == 0 && Probe.StopCalls == 1, "Untrusted window identity did not stop the queue");
            });
            foreach (string error in new[] { "客户区不是1920×1080", "三十秒内未恢复前台", "窗口已关闭" })
                Case(delegate {
                    Probe.PrepareError = new InvalidOperationException(error);
                    Check(Run() == 0 && Probe.Prepared == 1 && Probe.StopCalls == 1, "Preparation failure allowed continuation: " + error);
                });
            Case(delegate {
                Probe.BadDispose = true;
                Check(Run() == 0 && Probe.StopCalls == 1, "Controller disposal failure reported success");
            });
            Case(delegate {
                Check(Run() == 1, "Lease remained held after prior failure or cancellation");
                Check(messages.ToString().Contains("窗口检查已取消"), "Cancellation has no explicit diagnostic");
            });
            const string cycle = "1,3000,2,1000,1,3000,3,1000,1,3000,4,1000,1,3000,E,1000,1,3000,R,1000";
            Case(delegate {
                Probe.DelaysUntilStop = 20;
                Check(RunKeys() == 0 &&
                      String.Join(",", Probe.KeyEvents) == cycle + "," + cycle,
                      "Skill cycle did not repeat the requested keys and delays");
                Check(Probe.Prepared == 1 && Probe.Disposed == 1 && Probe.StopCalls == 0, "Cancellation did not release the window");
            });
            Case(delegate {
                Probe.DelaysUntilStop = 1;
                Check(RunKeys() == 0 &&
                      String.Join(",", Probe.KeyEvents) == "1,3000", "A skill was sent after stopping during the delay");
            });
            Case(delegate {
                Probe.BadWindow = true;
                Check(RunKeys() == 0 &&
                      Probe.KeyEvents.Count == 0 && Probe.StopCalls == 1, "Missing game window allowed input");
            });
            Case(delegate {
                Probe.ActionParameter = "{\"sequence\":\"1, z 2，a\"}";
                Probe.DelaysUntilStop = 8;
                Check(RunKeys() == 0 && String.Join(",", Probe.KeyEvents) == "1,3000,Z,1000,2,1000,A,1000,1,3000,Z,1000,2,1000,A,1000",
                      "Edited skill keys did not repeat in the configured order: " + String.Join(",", Probe.KeyEvents));
            });
            foreach (string invalid in new[] { "", " ，, ", "1+E", "一E", new string('1', 65) })
                Case(delegate {
                    Probe.ActionParameter = "{\"sequence\":\"" + invalid + "\"}";
                    Probe.DelaysUntilStop = 1;
                    Check(RunKeys() == 0 && Probe.KeyEvents.Count == 0 && Probe.BoundCalls == 0 && Probe.StopCalls == 1,
                          "An invalid edited sequence reached game input");
                });
        }
        finally { Console.SetOut(previousOut); Console.SetError(previousError); messages.Dispose(); }
        Console.WriteLine("PASS: " + count + " window-check and key-cycle scenarios; stubs only, no game or account access.");
    }
}
'@
Set-Content -LiteralPath $sourcePath -Value $source -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = Join-Path $sandbox 'window-check-test.exe'
$compilerArgs = @('/nologo', '/target:exe', '/langversion:5', '/codepage:65001', '/reference:System.Web.Extensions.dll', ('/out:' + $output),
    (Join-Path $PSScriptRoot 'bjx-session-actions.cs'), $sourcePath)
& $compiler @compilerArgs
if ($LASTEXITCODE -ne 0) { throw '窗口检查状态机未通过编译。' }
& $output
if ($LASTEXITCODE -ne 0) { throw '窗口检查和循环按键回归失败。' }

$expectedNodes = [ordered]@{
    'solo_royale.json' = '吃鸡检查窗口'; 'hero_path.json' = '大侠之路'; 'mail.json' = '领取邮件'
    'tea.json' = '喝茶饼'; 'switch_actor.json' = '切换角色'; 'resolution.json' = '探测前确认'
}
foreach ($item in $expectedNodes.GetEnumerator()) {
    $pipeline = Get-Content -LiteralPath (Join-Path $project ('resource/pipeline/' + $item.Key)) -Raw | ConvertFrom-Json -AsHashtable
    $node = $pipeline[$item.Value]
    if ($node.action -ne 'Custom' -or $node.custom_action -ne 'BJX_REQUIRE_GAME_WINDOW' -or $node.ContainsKey('exec') -or $node.ContainsKey('args') -or $node.ContainsKey('on_error')) {
        throw ('窗口检查仍可能阻塞或失败后点击：' + $item.Key + '/' + $item.Value)
    }
}
$stillUsed = Get-ChildItem -LiteralPath (Join-Path $project 'resource/pipeline') -Filter '*.json' | Select-String -SimpleMatch 'remind-resolution.ps1'
if ($stillUsed) { throw 'Pipeline 中仍有无限分辨率提示命令。' }
$agent = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'bjx-royale-clock.cs') -Raw
if ($agent -notmatch 'MaaAgentServerRegisterCustomAction\("BJX_REQUIRE_GAME_WINDOW",\s*RequireGameWindowCallback') { throw '窗口检查 Action 尚未在 Agent 注册。' }
Write-Output 'PASS: 6 pipelines use the registered cancellable action; no modal command or error-input fallback.'

$interface = Get-Content -LiteralPath (Join-Path $project 'interface.json') -Raw | ConvertFrom-Json
$task = @($interface.task | Where-Object entry -EQ '循环按键')
$keyOption = $interface.option.'连招顺序'
$keyCycle = Get-Content -LiteralPath (Join-Path $project 'resource/pipeline/key_cycle.json') -Raw | ConvertFrom-Json
if ($task.Count -ne 1 -or $task[0].default_check -ne $false -or
    $task[0].option -notcontains '连招顺序' -or $keyOption.type -ne 'input' -or
    $keyOption.inputs[0].default -ne '1213141E1R' -or
    $keyOption.pipeline_override.'循环按键'.custom_action_param.sequence -ne '{sequence}' -or
    $keyCycle.'循环按键'.custom_action_param.sequence -ne $keyOption.inputs[0].default -or
    $keyCycle.'循环按键'.custom_action -ne 'BJX_LOOP_SKILL_KEYS' -or
    $agent -notmatch 'MaaAgentServerRegisterCustomAction\("BJX_LOOP_SKILL_KEYS",\s*LoopSkillKeysCallback') {
    throw '循环按键必须是已注册且默认不勾选的任务'
}
Write-Output 'PASS: key cycle is registered with an editable option and matching defaults.'

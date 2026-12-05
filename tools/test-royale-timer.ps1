# 模拟绑定窗口和前台窗口，不向真实应用发键。
$ErrorActionPreference = 'Stop'
$sandbox = Join-Path ([IO.Path]::GetTempPath()) ('bjx-royale-timer-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $sandbox | Out-Null
$source = @'
using System;

internal static class RoyaleShiftCases
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static BjxGameProcessInfo Game(long window, long started)
    {
        return new BjxGameProcessInfo {
            Window = new IntPtr(window), ProcessId = 100, StartedUtcTicks = started,
            SessionId = 1, Executable = @"C:\JX3\bin\vk_mb\bin64_m\JX3ClientX3DX64.exe"
        };
    }

    private static int Main()
    {
        var timer = new RoyaleShiftTimer();
        var game = Game(200, 1000);
        var bound = game;
        IntPtr foreground = game.Window;
        int presses = 0, attempts = 0;
        Func<BjxGameProcessInfo> read = delegate { return bound; };
        Func<IntPtr, bool> send = delegate(IntPtr target) {
            attempts++;
            Check(target == game.Window, "only the original HWND can receive the chord");
            if (foreground != target) return false;
            presses++;
            return true;
        };

        Check(!timer.TrySend(12, 600000, read, send), "require a confirmed entry");
        timer.Mark(12, game, 100);
        Check(!timer.TrySend(12, 600099, read, send), "do not send before ten minutes");
        Check(!timer.TrySend(13, 600100, read, send), "another task cannot use this entry");
        bound = Game(201, 1000);
        Check(!timer.TrySend(12, 600100, read, send), "do not use a newly bound HWND");
        bound = Game(200, 1001);
        Check(!timer.TrySend(12, 600100, read, send) && attempts == 0, "do not use reused HWND or PID");
        bound = game;
        foreground = new IntPtr(201);
        Check(!timer.TrySend(12, 600100, read, send) && presses == 0, "another game in foreground must not receive keys");
        foreground = game.Window;
        Check(timer.TrySend(12, 600101, read, send) && presses == 1, "recover the opportunity when the original window returns");
        Check(!timer.TrySend(12, 600102, read, send) && presses == 1, "at most once per round");
        timer.Mark(12, game, 700000);
        Check(!timer.TrySend(12, 1299999, read, send), "rearm only after ten minutes in the next round");
        Check(timer.TrySend(12, 1300000, read, send) && presses == 2, "next round can send its own chord");
        Console.WriteLine("PASS: 10 royale timer assertions");
        return 0;
    }
}
'@
$helper = Join-Path $sandbox 'RoyaleShiftCases.cs'
[IO.File]::WriteAllText($helper, $source, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$program = Join-Path $sandbox 'RoyaleShiftCases.exe'
& $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 ('/out:' + $program) $helper (Join-Path $PSScriptRoot 'bjx-royale-shift.cs') (Join-Path $PSScriptRoot 'bjx-game-process.cs')
if ($LASTEXITCODE -ne 0) { throw 'Royale timer test compilation failed' }
& $program
if ($LASTEXITCODE -ne 0) { throw 'Royale timer test failed' }

# Read production window-size validation against this test's hidden native window.
# No game input, screenshots, account access or persistent display settings.
[CmdletBinding()]
param([string]$AssemblyPath = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if (-not $AssemblyPath) { $AssemblyPath = Join-Path $root 'build/tools/bjx-royale-clock.exe' }
$AssemblyPath = [IO.Path]::GetFullPath($AssemblyPath)
$sandbox = Join-Path $root ('debug/window-dpi-test/' + [guid]::NewGuid().ToString('n'))
New-Item -ItemType Directory -Path $sandbox -Force | Out-Null
$source = @'
using System;
using System.Reflection;
using System.Runtime.InteropServices;
internal static class WindowDpiTest {
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
    [DllImport("user32.dll")] static extern bool AreDpiAwarenessContextsEqual(IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern IntPtr CreateWindowEx(uint ex, string cls, string title, uint style, int x, int y,
        int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static int Main(string[] args) {
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        IntPtr expected = IntPtr.Zero, wrong = IntPtr.Zero;
        try {
            Require(previous != IntPtr.Zero, "Cannot establish physical-pixel test context");
            // WS_POPUP without WS_VISIBLE: hidden windows, no focus or desktop input.
            expected = CreateWindowEx(0, "STATIC", "BJX DPI regression", 0x80000000, 0, 0, 1920, 1080, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            wrong = CreateWindowEx(0, "STATIC", "BJX wrong size regression", 0x80000000, 0, 0, 1600, 900, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Require(expected != IntPtr.Zero && wrong != IntPtr.Zero, "Cannot create isolated hidden windows");
            var assembly = Assembly.LoadFrom(args[0]);
            var method = assembly.GetType("BjxMaaLoginUi", true).GetMethod("HasExpectedClientSize", BindingFlags.Static | BindingFlags.NonPublic);
            Require(method != null, "Production size-check seam not found");
            uint dpi = GetDpiForWindow(expected);
            int checks = 0;
            foreach (int awareness in new[] {-1, -2, -4}) {
                Require(SetThreadDpiAwarenessContext(new IntPtr(awareness)) != IntPtr.Zero, "Cannot select test DPI context");
                IntPtr context = GetThreadDpiAwarenessContext();
                Rect logical; Require(GetClientRect(expected, out logical), "Cannot read test window");
                Console.WriteLine("DPI=" + dpi + " context=" + awareness + " caller-view=" + (logical.Right-logical.Left) + "x" + (logical.Bottom-logical.Top));
                Require((bool)method.Invoke(null, new object[] {expected}), "1920x1080 physical window rejected from DPI context " + awareness);
                Require(!(bool)method.Invoke(null, new object[] {wrong}), "Wrong physical size accepted from DPI context " + awareness);
                Require(AreDpiAwarenessContextsEqual(context, GetThreadDpiAwarenessContext()), "Caller DPI context was not restored");
                checks += 3;
            }
            Console.WriteLine("PASS: " + checks + " production DPI assertions; hidden windows only; display DPI=" + dpi);
            return 0;
        } catch (Exception error) { Console.Error.WriteLine("FAIL: " + error.GetBaseException().Message); return 1; }
        finally {
            SetThreadDpiAwarenessContext(new IntPtr(-4));
            if (expected != IntPtr.Zero) DestroyWindow(expected);
            if (wrong != IntPtr.Zero) DestroyWindow(wrong);
            if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous);
        }
    }
}
'@
$sourcePath = Join-Path $sandbox 'WindowDpiTest.cs'
$program = Join-Path $sandbox 'window-dpi-test.exe'
Set-Content -LiteralPath $sourcePath -Value $source -Encoding utf8
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /target:exe /platform:x64 /codepage:65001 "/out:$program" $sourcePath
if ($LASTEXITCODE -ne 0) { throw 'DPI harness did not compile' }
& $program $AssemblyPath
if ($LASTEXITCODE -ne 0) { throw 'Production DPI regression failed' }

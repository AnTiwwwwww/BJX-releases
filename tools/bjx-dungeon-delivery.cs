using System;
using System.Diagnostics;
using System.IO;

internal static class DungeonLootDelivery
{
    internal static void Finish(string path, bool completed)
    {
        if (String.IsNullOrEmpty(path)) return;
        try
        {
            Guid id;
            string project = BjxSessionActions.Project;
            string directory = Path.GetFullPath(Path.Combine(project, "debug", "dungeon-loot"));
            string runId = Path.GetFileNameWithoutExtension(path);
            if (!Guid.TryParse(runId, out id) || !String.Equals(Path.GetFullPath(path),
                Path.Combine(directory, runId + ".json"), StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                throw new InvalidDataException("本轮掉落记录路径无效");
            string shell = PowerShellRuntime.Find7(Environment.GetEnvironmentVariable("PATH"),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            if (shell == null) throw new InvalidOperationException("找不到 PowerShell 7");
            string script = Path.Combine(project, "tools", "send-dungeon-loot.ps1");
            var start = new ProcessStartInfo(shell, "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"" + script +
                "\" -RunId " + runId + " -Outcome " + (completed ? "completed" : "stopped")) {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = project
            };
            // The child owns the report after launch. Slow mail must not delay other tasks.
            using (Process process = Process.Start(start))
            {
                if (process == null) throw new InvalidOperationException("汇总进程未启动");
            }
        }
        catch (Exception e) { Console.Error.WriteLine("BJX 掉落汇总未启动：" + e.Message); }
    }
}

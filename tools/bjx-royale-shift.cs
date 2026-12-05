using System;

// 进局与确认局内时由同一个 Maa Agent 同步调用。只有已投递按键才消耗本局机会。
internal sealed class RoyaleShiftTimer
{
    private readonly object gate = new object();
    private BjxGameProcessInfo game;
    private long task, enteredAt;
    private bool pressed;

    internal void Mark(long taskId, BjxGameProcessInfo target, long now)
    {
        lock (gate)
        {
            task = taskId;
            game = target;
            enteredAt = now;
            pressed = false;
        }
    }

    internal bool TrySend(long taskId, long now, Func<BjxGameProcessInfo> readBoundGame, Func<IntPtr, bool> send)
    {
        lock (gate)
        {
            if (game == null || task != taskId || pressed || now - enteredAt < 600000) return false;
            BjxGameProcessInfo current = readBoundGame();
            if (!BjxGameProcess.SameProcess(game, current) || current.Window != game.Window) return false;
            pressed = send(game.Window);
            return pressed;
        }
    }
}

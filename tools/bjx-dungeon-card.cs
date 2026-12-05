using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

internal enum DungeonActivity { Check, Enter, Quota, Roster, Navigate, Ride, Follow, Fight, Dodge, Revive, Story, Loot, Exit }

internal interface IBjxDungeonCardUi { DungeonCardFeed Card { get; } }

internal static class DungeonCardActions
{
    internal static void CardStep(this IBjxTenSoloUi ui, DungeonActivity step, string boss = null, string dungeon = null, string retry = null)
    {
        var display = ui as IBjxDungeonCardUi;
        if (display != null && display.Card != null) display.Card.Step(step, boss, dungeon, retry);
    }
}

// One feed per Maa task and game window. Only a change in verified state emits stdout.
internal sealed class DungeonCardFeed
{
    internal const string Prefix = "BJX_DUNGEON_CARD ";
    private sealed class Stage
    {
        public string dungeon { get; set; }
        public int? cleared { get; set; }
        public int? total { get; set; }
        public string boss { get; set; }
        public long at { get; set; }
    }
    private readonly long taskId;
    private readonly string run = Guid.NewGuid().ToString("N");
    private readonly Action<string> write;
    private readonly Func<long> clock;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer();
    private readonly List<Stage> stages = new List<Stage>();
    private string role, dungeon, boss, retry;
    private string loot = "unchecked";
    private int? cleared, total;
    private DungeonActivity activity = DungeonActivity.Check;
    private long since, sequence;

    internal DungeonCardFeed(long taskId, Action<string> write, Func<long> clock)
    {
        this.taskId = taskId;
        this.write = write;
        this.clock = clock;
        since = clock();
    }

    private void NewStage(long at)
    {
        stages.Add(new Stage { dungeon = dungeon, cleared = cleared, total = total, at = at });
    }

    internal void Observe(string who, int? progress, int maximum)
    {
        if (String.IsNullOrEmpty(who)) return;
        bool newRole = role == null;
        if (!newRole && role != who) return;
        if (newRole) role = who;
        bool newProgress = dungeon != null && maximum > 0 && progress.HasValue && progress >= 0 && progress <= maximum &&
            (cleared != progress || total != maximum);
        if (newProgress)
        {
            cleared = progress; total = maximum; boss = null; loot = "unchecked";
            since = clock();
            NewStage(since);
        }
        if (newRole || newProgress) Emit();
    }

    internal void Step(DungeonActivity step, string target = null, string raid = null, string reason = null)
    {
        bool newDungeon = !String.IsNullOrEmpty(raid) && raid != dungeon;
        bool newTarget = target != null && (target.Length == 0 ? null : target) != boss;
        if (sequence != 0 && !newDungeon && !newTarget && step == activity && reason == null) return;
        if (newDungeon)
        {
            dungeon = raid; boss = null; cleared = total = null; loot = "unchecked";
            NewStage(clock());
        }
        if (target != null)
        {
            boss = target.Length == 0 ? null : target;
            if (boss != null && stages.Count > 0) stages[stages.Count-1].boss = boss;
        }
        if (reason != null) retry = reason;
        activity = step;
        since = clock();
        Emit();
    }

    internal void PersonalLoot(string status)
    {
        if (loot == status) return;
        loot = status;
        Emit();
    }

    private void Emit()
    {
        var snapshot = new { v = 1, task = taskId, run = run, seq = ++sequence, at = clock(), since = since,
            role = role, dungeon = dungeon, boss = boss, cleared = cleared, total = total,
            step = activity.ToString().ToLowerInvariant(), retry = retry, loot = loot, stages = stages };
        try { write(Prefix + json.Serialize(snapshot)); }
        catch (IOException) { /* A closed log consumer must not interrupt game actions. */ }
    }
}

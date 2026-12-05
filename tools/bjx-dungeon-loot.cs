using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

// This is one confirmed kill's personal chest. Kept as rows because two slots can
// contain the same item; reading the same slot twice must not increase its amount.
internal sealed class DungeonLootItem
{
    public string name { get; set; }
    public int? quantity { get; set; }
    public string unit { get; set; }
    public bool? claimed { get; set; }
    public bool? pickup_requested { get; set; }
    internal DungeonLootItem Snapshot() { return (DungeonLootItem)MemberwiseClone(); }
}

internal sealed class DungeonLootBoss
{
    public string dungeon { get; set; }
    public string boss { get; set; }
    public string status { get; set; }
    public string reason { get; set; }
    public bool recovered_from_chest { get; set; }
    public bool personal_sweep { get; set; }
    public bool chest_cleared { get; set; }
    public string source_run { get; set; }
    public string source_sha256 { get; set; }
    public string source_evidence_sha256 { get; set; }
    public List<DungeonLootItem> items { get; set; }

    internal bool AllPersonalItemsClaimed()
    {
        return (status == "verified" || status == "partial" && chest_cleared) && items != null && items.Count > 0 &&
            items.All(i => i != null && i.claimed == true && !String.IsNullOrWhiteSpace(i.name) &&
                !String.IsNullOrWhiteSpace(i.unit) && (i.quantity > 0 || !i.quantity.HasValue && status == "partial"));
    }

    internal bool ObserveOpenChestBadges(DungeonLootPage page)
    {
        if (!page.Personal || !page.Complete || page.Chest==null || page.Boss!=boss || items==null ||
            !items.Select(i=>i.name).SequenceEqual(page.Rows.Select(r=>r.Item.name))) return false;
        bool gained=false;
        for (int i=0;i<items.Count;i++)
        {
            var item=items[i];
            var row=page.Rows[i];
            if (item.pickup_requested!=true || item.claimed==true || row.Item.claimed!=true || row.Take!=null ||
                item.quantity.HasValue && row.Item.quantity.HasValue && item.quantity!=row.Item.quantity) continue;
            item.claimed=true;
            if (!item.quantity.HasValue) item.quantity=row.Item.quantity;
            gained=true;
        }
        return gained;
    }

    internal bool AdvancesPending(DungeonLootItem[] before)
    {
        if (AllPersonalItemsClaimed() || before == null) return true;
        if (items == null || items.Count == 0) return false;
        if (before.Length == 0) return true;
        if (items.Count != before.Length || !items.Select(i=>i.name).SequenceEqual(before.Select(i=>i.name))) return false;
        bool gained = false, weakened = false;
        for (int index=0; index<before.Length; index++)
        {
            var old = before[index];
            var now = items[index];
            // An issued click must survive a retry even if its acknowledgement was obscured.
            if (old.pickup_requested != true && now.pickup_requested == true) return true;
            gained |= old.claimed != true && now.claimed == true || !old.quantity.HasValue && now.quantity > 0;
            weakened |= old.claimed == true && now.claimed != true || old.claimed.HasValue && now.claimed == null ||
                old.quantity.HasValue && now.quantity != old.quantity || old.unit != null && now.unit != old.unit;
        }
        return gained && !weakened;
    }
}

internal sealed partial class DungeonTrip
{
    private string instanceId, instanceRole, instanceName;
    private DateTimeOffset instanceStarted;
    private readonly Dictionary<string,DungeonLootBoss> instanceChests = new Dictionary<string,DungeonLootBoss>();

    internal void BeginInstanceReport(string role, string raid)
    {
        if (String.IsNullOrWhiteSpace(role) || String.IsNullOrWhiteSpace(raid)) return;
        if (instanceId!=null && instanceRole==role && instanceName==raid) return;
        FinishInstanceReport(false);
        ClaimedStage=null;
        instanceId=Guid.NewGuid().ToString("N"); instanceStarted=DateTimeOffset.UtcNow;
        instanceRole=role; instanceName=raid; instanceChests.Clear();
        EmitInstanceReport("open");
    }
    internal void FinishInstanceReport(bool completed)
    {
        if (instanceId==null) return;
        EmitInstanceReport(completed ? "finished" : "stopped");
        instanceId=null;
    }
    private void ReportChest(DungeonLootBoss chest)
    {
        if (instanceId==null || chest==null || chest.dungeon!=instanceName || String.IsNullOrEmpty(chest.boss)) return;
        instanceChests[chest.boss]=chest;
        EmitInstanceReport("open");
    }
    private void EmitInstanceReport(string state)
    {
        var sums=new Dictionary<string,long>();
        var uncertain=new SortedSet<string>();
        foreach (var chest in instanceChests.Values)
        {
            if (chest.status!="verified" && !chest.chest_cleared) uncertain.Add(chest.boss+"宝箱待核实");
            foreach (var item in chest.items ?? new List<DungeonLootItem>())
            {
                if (String.IsNullOrWhiteSpace(item.name)) continue;
                if (item.claimed!=true || !(item.quantity>0))
                {
                    uncertain.Add(item.name+(item.claimed==true ? "（数量待核）" : "（领取待核）"));
                    continue;
                }
                string key=item.name+"\t"+item.unit;
                long count; sums.TryGetValue(key,out count); sums[key]=count+item.quantity.Value;
            }
        }
        var items=sums.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>{
            string[] parts=x.Key.Split('\t');
            return parts[0]+" ×"+x.Value+parts[1];
        }).Concat(uncertain).ToArray();
        var lines=new List<string>();
        foreach (var item in items)
        {
            if (String.Join("、",lines).Length+item.Length>1150) break;
            lines.Add(item);
        }
        string loot=lines.Count==0 ? "暂无已核实的掉落" : String.Join("、",lines);
        if (lines.Count<items.Length) loot+="（另有 "+(items.Length-lines.Count)+" 项，见本机掉落明细）";
        var record=new { v=1, id=instanceId, state=state, title=instanceRole+" · "+instanceName,
            started_ms=instanceStarted.ToUnixTimeMilliseconds(), at_ms=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
            text="掉落："+loot };
        try { Console.WriteLine("MAS_INSTANCE_REPORT "+new JavaScriptSerializer().Serialize(record)); }
        catch (IOException) { }
    }
    private string lootRunId = Guid.NewGuid().ToString("N");
    private readonly List<DungeonLootBoss> lootBosses = new List<DungeonLootBoss>();
    internal PendingChest ClaimedStage;

    internal bool CanConfirmEmptyList(string role,string dungeon,int? cleared)
    {
        if (!cleared.HasValue || ClaimedStage==null || ClaimedStage.character!=role ||
            ClaimedStage.dungeon!=dungeon || ClaimedStage.cleared!=cleared || String.IsNullOrWhiteSpace(ClaimedStage.boss)) return false;
        var chest=RecordedLoot(dungeon,ClaimedStage.boss);
        return chest!=null && chest.AllPersonalItemsClaimed() && lootBosses.Where(b=>b.dungeon==dungeon).All(b=>b.AllPersonalItemsClaimed());
    }
    internal string LootReportPath { get; private set; }

    internal sealed class PendingChest
    {
        internal string FinalExitSource;
        public string run_id { get; set; }
        public string character { get; set; }
        public string dungeon { get; set; }
        public string boss { get; set; }
        public string package { get; set; }
        public long window { get; set; }
        public long process_started { get; set; }
        public int cleared { get; set; }
        public int total { get; set; }
    }

    private sealed class StoredLoot
    {
        public string run_id { get; set; }
        public string character { get; set; }
        public string dungeon { get; set; }
        public long window { get; set; }
        public List<DungeonLootBoss> bosses { get; set; }
    }

    internal static string PendingPath(string directory, long window)
    {
        return Path.Combine(directory, "pending", window.ToString(CultureInfo.InvariantCulture) + ".json");
    }

    internal void SavePendingChest(string directory, PendingChest pending)
    {
        pending.run_id = lootRunId;
        string path = PendingPath(directory, pending.window);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(pending), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal void ClearPendingChest(string directory, long window)
    {
        string path = PendingPath(directory, window);
        if (!File.Exists(path)) return;
        var saved = new JavaScriptSerializer().Deserialize<PendingChest>(File.ReadAllText(path));
        if (saved != null && saved.run_id == lootRunId && saved.window == window) File.Delete(path);
    }

    internal PendingChest RestorePendingChest(string directory, PendingChest current, string expectedFinalBoss = null)
    {
        string path = PendingPath(directory, current.window);
        if (LootReportPath != null || !File.Exists(path)) return null;
        var json = new JavaScriptSerializer();
        var saved = json.Deserialize<PendingChest>(File.ReadAllText(path));
        Guid id;
        bool samePack=saved!=null && (saved.package==current.package || current.dungeon=="太极宫" && current.total==6 &&
            (saved.package=="太极宫 · 前二与侯青对话" && current.package=="太极宫 · 自动前三" ||
             saved.package=="太极宫 · 前二" && current.package=="太极宫 · 前三"));
        if (saved == null || !Guid.TryParseExact(saved.run_id, "N", out id) ||
            saved.window != current.window || saved.process_started != current.process_started ||
            saved.character != current.character || saved.dungeon != current.dungeon || !samePack ||
            saved.cleared != current.cleared || saved.total != current.total || String.IsNullOrWhiteSpace(saved.boss)) return null;
        // An older Taiji package could only search for the combat target's chest.
        if (current.dungeon=="太极宫" && current.cleared==1 && current.total==6 && expectedFinalBoss=="邢廷恩" && saved.boss=="马英俊") return null;
        string rawPath = Path.Combine(directory, id.ToString("N") + ".json");
        var raw = json.Deserialize<StoredLoot>(File.ReadAllText(rawPath));
        if (raw == null || raw.run_id != saved.run_id || raw.window != saved.window || raw.character != saved.character ||
            raw.dungeon != saved.dungeon || raw.bosses == null || raw.bosses.Count == 0 ||
            raw.bosses.Count(b=>b!=null && b.boss==saved.boss && b.dungeon==saved.dungeon)!=1 ||
            raw.bosses.SkipWhile(b=>b!=null && b.boss!=saved.boss).Skip(1)
                .Any(b=>b==null || !b.personal_sweep || b.dungeon!=saved.dungeon))
            throw new InvalidDataException("未领宝箱与原始掉落记录不符");
        var summaryPath = Path.ChangeExtension(rawPath, ".summary.json");
        if (File.Exists(summaryPath))
        {
            var summary = json.Deserialize<Dictionary<string,object>>(File.ReadAllText(summaryPath));
            object outcome;
            if (!summary.TryGetValue("outcome", out outcome) || !Object.Equals(outcome, "stopped")) return null;
            var prior = raw.bosses.Last(b=>b.boss==saved.boss && b.dungeon==saved.dungeon);
            if (prior.source_run == null)
            {
                prior.source_run = saved.run_id;
                using (var digest=System.Security.Cryptography.SHA256.Create())
                using (var stream=File.OpenRead(rawPath))
                    prior.source_sha256=BitConverter.ToString(digest.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
            }
            object summaryId;
            if (saved.cleared > 0 && saved.cleared == saved.total && saved.boss == expectedFinalBoss &&
                summary.TryGetValue("run_id", out summaryId) && Object.Equals(summaryId, saved.run_id) &&
                raw.bosses.All(b => b != null && b.dungeon == saved.dungeon && !String.IsNullOrWhiteSpace(b.boss) &&
                    b.AllPersonalItemsClaimed()))
                saved.FinalExitSource = saved.run_id;
            // Keep a completed notification immutable. Continued work gets its own final receipt.
        }
        else { lootRunId = saved.run_id; LootReportPath = rawPath; }
        lootBosses.AddRange(raw.bosses);
        foreach (var chest in raw.bosses) ReportChest(chest);
        return saved;
    }

    internal DungeonLootBoss RecordedLoot(string dungeon, string boss)
    {
        return lootBosses.Find(b => b.dungeon == dungeon && b.boss == boss);
    }

    internal static bool PreserveOpenCavePickup(string directory, long taskId, long processStarted, string role, BjxLoginFrame frame, Bitmap image)
    {
        int stage;
        if (DungeonLootPage.CloseAtCaveProgress(frame,role,out stage)==null) return false;
        string path=PendingPath(directory,frame.Window);
        if (!File.Exists(path)) return false;
        var marker=new JavaScriptSerializer().Deserialize<PendingChest>(File.ReadAllText(path));
        if (marker==null || marker.character!=role || marker.window!=frame.Window || marker.process_started!=processStarted ||
            marker.dungeon!="一之窟" || marker.total!=9 || marker.cleared!=stage || String.IsNullOrWhiteSpace(marker.boss)) return false;
        var page=DungeonLootPage.Read(image,frame,marker.boss);
        if (!page.Personal || !page.Complete || page.Chest==null) return false;
        var trip=new DungeonTrip();
        if (trip.RestorePendingChest(directory,marker)==null) return false;
        var record=trip.RecordedLoot(marker.dungeon,marker.boss);
        if (record==null || !record.ObserveOpenChestBadges(page)) return false;
        record.reason="已从原角色的具名个人宝箱复核先前点过的已拾取标记，等待继续核对清单";
        trip.SaveLoot(directory,taskId,frame.Window,role,record);
        trip.SavePendingChest(directory,marker);
        return true;
    }

    internal bool FinalCaveLootClaimed(string dungeon)
    {
        if (dungeon != "一之窟") return false;
        var final = RecordedLoot(dungeon,"芭德");
        var reward = RecordedLoot(dungeon,"通关宝箱");
        return final != null && final.chest_cleared && reward != null && reward.chest_cleared && reward.personal_sweep &&
            lootBosses.Where(b => b.dungeon == dungeon).All(b => b.AllPersonalItemsClaimed());
    }

    internal void SaveLoot(string directory, long taskId, long window, string character, DungeonLootBoss result)
    {
        if (String.IsNullOrWhiteSpace(character) || taskId <= 0 || window == 0) throw new InvalidOperationException("掉落记录未绑定任务、窗口和角色");
        int index = lootBosses.FindIndex(b => b.dungeon == result.dungeon && b.boss == result.boss);
        if (index < 0) lootBosses.Add(result);
        else lootBosses[index] = result;
        WriteLoot(directory, taskId, window, character, result.dungeon, null);
        ReportChest(result);
    }

    internal void EnsureEmptyLoot(string directory, long taskId, long window, string character, string source, string reason)
    {
        if (LootReportPath != null) return;
        if (taskId <= 0 || window == 0 || String.IsNullOrWhiteSpace(source)) throw new InvalidOperationException("空汇总未绑定任务、窗口和脚本");
        WriteLoot(directory, taskId, window, character, source, reason);
    }

    private void WriteLoot(string directory, long taskId, long window, string character, string source, string emptyReason)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, lootRunId + ".json");
        var data = new { schema_version = 1, run_id = lootRunId, task_id = taskId, window = window,
            character = character, dungeon = source, updated_at = DateTimeOffset.Now.ToString("o"), bosses = lootBosses, empty_reason = emptyReason };
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(data), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
            LootReportPath = path;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}

internal interface IBjxDungeonLootUi
{
    DungeonLootPage ReadLoot(string character, string boss);
    void ExpectPickup(string name);
    void Click(BjxLoginText target);
    void Delay(int milliseconds);
    bool Cancelled { get; }
}

internal static class DungeonLootReader
{
    internal sealed class PersonalList
    {
        internal readonly List<string> Sources=new List<string>();
        internal bool Empty,HasFree;
    }

    internal static bool SweepPersonal(IBjxDungeonLootUi ui,string role,Action<bool> scroll,
        Action<string,Action,Action> collect,Action<string> log, Func<bool> finalLootClaimed = null)
    {
        bool anyTaken=false;
        for (int pass=0;pass<3;pass++)
        {
            var list=InspectPersonal(ui,role,scroll,finalLootClaimed);
            if (list.Empty) { log("BJX 掉落列表已核实无待领个人物品"); return anyTaken; }
            bool took=false;
            foreach (string source in list.Sources)
            {
                bool clean=false;
                collect(source,()=>took=true,()=>clean=true);
                if (!clean) throw new InvalidOperationException("个人拾取仍有待核对的物品："+source+"，保留副本");
            }
            anyTaken|=took;
            if (!took)
            {
                var finalList=InspectPersonal(ui,role,scroll,finalLootClaimed);
                if (finalList.HasFree || finalList.Sources.Except(list.Sources).Any()) continue;
                log("BJX 终点个人拾取已逐项复核，无可领行。来源："+String.Join("、",list.Sources));
                return anyTaken;
            }
        }
        throw new InvalidOperationException("个人拾取多次复查仍有新增掉落，保留副本");
    }

    // The right-side list is an accordion. Look through the whole list before declaring a solo run clear.
    internal static PersonalList InspectPersonal(IBjxDungeonLootUi ui,string role,Action<bool> scroll,Func<bool> finalLootClaimed = null)
    {
        const string source="通关宝箱";
        var list=new PersonalList();
        var page=Read(ui,role,source,waitForEntry:true);
        if (page.Close==null)
        {
            if (page.Open==null) throw new InvalidOperationException("无法核实个人掉落列表入口，保留副本");
            ui.Click(page.Open); ui.Delay(450); page=Read(ui,role,source);
        }
        if (page.Close != null && page.OnlyEmptyAuction && finalLootClaimed != null && finalLootClaimed())
        {
            long window = page.Close.Window;
            ui.Delay(350);
            page=Read(ui,role,source);
            list.Empty=page.OnlyEmptyAuction && page.Close!=null && page.Close.Window==window;
        }
        if (page.Close==null || !list.Empty && !page.Personal) throw new InvalidOperationException("无法核实个人拾取页");
        if (page.Personal) list.Empty=page.EmptyPersonal && !page.HasFree && page.Headers.Length==0;
        if (!list.Empty)
        {
            page=WalkList(ui,role,source,page,scroll,false,null);
            page=WalkList(ui,role,source,page,scroll,true,f=>{
                list.HasFree|=f.HasFree;
                foreach (var header in f.Headers)
                {
                    var owner=DungeonLootPage.SourceForTitle(header.Text);
                    if (!list.Sources.Contains(owner)) list.Sources.Add(owner);
                }
                return false;
            });
            if (list.Sources.Count==0) throw new InvalidOperationException("个人拾取页未找到可核实的分组或空列表提示");
        }
        ui.Click(page.Close); ui.Delay(350);
        if (Read(ui,role,source).Close!=null) throw new InvalidOperationException("个人拾取页未关闭");
        return list;
    }

    private static DungeonLootPage WalkList(IBjxDungeonLootUi ui,string role,string source,DungeonLootPage page,
        Action<bool> scroll,bool down,Func<DungeonLootPage,bool> visit)
    {
        for (int step=0;step<25;step++)
        {
            if (!page.Personal || page.Close==null) throw new InvalidOperationException("滚动时个人拾取页已改变");
            if (visit!=null && visit(page)) return page;
            var before=page;
            scroll(down); ui.Delay(350);
            page=Read(ui,role,source);
            if (page.Personal && page.Close!=null && page.SameListPosition(before)) return page;
        }
        throw new InvalidOperationException("未核实个人掉落列表边界，保留副本");
    }

    private static DungeonLootPage Read(IBjxDungeonLootUi ui, string character, string boss, bool waitForEntry = false)
    {
        for (int attempt = 0; attempt < 4; attempt++)
        {
            if (ui.Cancelled) throw new OperationCanceledException();
            var page = ui.ReadLoot(character, boss);
            if (page != null && (!waitForEntry || page.Open != null || page.Close != null || attempt == 3)) return page;
            if (attempt < 3) ui.Delay(350);
        }
        throw new InvalidOperationException("掉落读取连续四帧未确认同一存活角色，已停止操作");
    }

    internal static void Collect(IBjxDungeonLootUi ui, string character, string dungeon, string boss, Action<DungeonLootBoss> save,
        DungeonLootBoss previous = null, bool discover = false, Action onPickup = null,
        Action<bool> scroll=null,Action onClean=null,Action otherSources=null)
    {
        if (previous != null && (previous.dungeon != dungeon || previous.boss != boss || previous.items == null))
            throw new InvalidOperationException("上次拾取回执与当前秘境、首领不一致");
        var result = previous ?? new DungeonLootBoss { dungeon = dungeon, boss = boss, status = "unverified",
            personal_sweep=scroll!=null, reason = "已确认击败，等待读取个人掉落", items = new List<DungeonLootItem>() };
        bool evidenced = !discover || previous != null;
        if (evidenced) save(result);
        bool opened = false, freshlyClean=false;
        try
        {
            var page = Read(ui, character, boss, waitForEntry: true);
            if (page.Close == null)
            {
                if (page.Open == null) { result.reason = "未识别小地图的团队掉落入口"; return; }
                ui.Click(page.Open);
                opened = true;
                ui.Delay(450);
                page = Read(ui, character, boss);
                if (page.Close == null) { ui.Delay(480); page = Read(ui, character, boss); }
            }
            opened = opened || page.Close != null;
            if (!page.Personal) { result.reason = "未核实个人拾取页"; return; }
            if (scroll!=null && page.Chest==null)
            {
                page=WalkList(ui,character,boss,page,scroll,false,f=>f.Chest!=null);
                if (page.Chest==null) page=WalkList(ui,character,boss,page,scroll,true,f=>f.Chest!=null);
            }
            if (page.Chest == null) { result.reason = "未在可见列表中核实该首领的具名宝箱"; return; }
            bool toggled = false;
            for (int retry = 0; retry < 12 && (page.Rows.Count == 0 || !page.Complete); retry++)
            {
                // The victory banner temporarily obscures the first item in an expanded chest.
                if (page.Rows.Count == 0 && page.Expanded == false && !toggled)
                {
                    ui.Click(page.Chest);
                    toggled = true;
                }
                else if (scroll!=null && page.Expanded==true && page.Chest.Y>220 && !page.Complete)
                    scroll(true);
                ui.Delay(450);
                page = Read(ui, character, boss);
                if (!page.Personal || page.Chest == null) { result.reason = "复读时未核实同一具名个人宝箱"; return; }
            }
            if (page.Rows.Count == 0 || !page.Complete) { result.reason = "未核实具名宝箱的完整物品行"; return; }
            if (onClean!=null && page.Rows.All(r=>r.Take==null && r.Item.claimed==true) &&
                (previous==null || previous.AllPersonalItemsClaimed()))
            {
                freshlyClean=true; onClean();
                return;
            }
            var originalRows = page.Rows.Select(row => row.Item).ToArray();
            int[] slots;
            if (!evidenced)
            {
                if (!page.Complete) return;
                slots = new int[page.Rows.Count];
                for (int i = 0; i < slots.Length; i++)
                {
                    var row = page.Rows[i];
                    if (row.Item.claimed != false || row.Take == null) { slots[i] = -1; continue; }
                    slots[i] = result.items.Count;
                    result.items.Add(row.Item);
                }
                if (result.items.Count == 0)
                {
                    if (onClean!=null && page.Rows.All(r=>r.Item.claimed==true && r.Take==null)) { freshlyClean=true; onClean(); }
                    return;
                }
                evidenced = true;
                result.recovered_from_chest = true;
            }
            else
            {
                if (result.items.Count == 0) result.items.AddRange(page.Rows.Select(r => r.Item));
                else if (scroll!=null && result.items.Count<originalRows.Length &&
                    result.items.Select(i=>i.name).SequenceEqual(originalRows.Take(result.items.Count).Select(i=>i.name)))
                    result.items.AddRange(originalRows.Skip(result.items.Count).Select(i=>i.Snapshot()));
                slots = MatchVisibleSlots(result.items, originalRows.Select(item => item.name).ToArray(), page.Complete);
            }
            if (slots == null) { result.reason = "具名宝箱的物品行与上次回执不符，未继续拾取"; return; }
            result.status = "partial";
            result.chest_cleared = false;
            result.reason = "部分数量、拾取状态或列表末尾尚未核实";
            save(result);
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] < 0) continue;
                var before = VisibleRow(page, originalRows, i);
                var saved = result.items[slots[i]];
                if (before == null)
                {
                    if (originalRows[i].claimed == true) continue;
                    result.reason = "拾取前未核实原物品行，未继续点击";
                    return;
                }
                if (before.Item.claimed == true)
                {
                    saved.claimed = true;
                    if (!saved.quantity.HasValue) saved.quantity = before.Item.quantity ?? before.ToastQuantity;
                    if (before.Item.unit != null) saved.unit = before.Item.unit;
                    continue;
                }
                // A prior click is not safe to repeat even when the badge has not arrived yet.
                if (scroll!=null && before.Take!=null && (saved.claimed==true || saved.pickup_requested==true ||
                    previous!=null && saved.claimed==null))
                {
                    ui.Delay(450);
                    page=Read(ui,character,boss);
                    before=VisibleRow(page,originalRows,i);
                    if (before==null || !page.Complete || before.Take==null || before.Item.claimed!=false)
                    { result.reason="再次核对时可领取行发生变化"; return; }
                    result.source_run=null; result.source_sha256=null; result.source_evidence_sha256=null;
                    saved.claimed=false; saved.pickup_requested=false;
                }
                else if (saved.claimed == true && before.Take != null)
                {
                    result.reason = "同一物品上次已拾取，本次按钮状态不一致，未重复点击";
                    saved.claimed = null;
                    saved.pickup_requested = true;
                    return;
                }
                bool oldClickUnclear = previous != null && saved.pickup_requested == null && saved.claimed == null;
                if (before.Take == null || oldClickUnclear || saved.pickup_requested == true) continue;
                bool repeated=originalRows.Count(r=>r.name==saved.name)>1;
                bool sharedBox=repeated && i==1 && originalRows.Length==2 && boss=="通关宝箱" && saved.name=="秘境宝藏·通关宝箱";
                // A stop between the click and its receipt leaves the item in an unknown state.
                saved.claimed = null;
                saved.pickup_requested = true;
                save(result);
                ui.ExpectPickup(before.Item.name);
                ui.Click(before.Take);
                ui.Delay(500);
                page = Read(ui, character, boss);
                var after = VisibleRow(page, originalRows, i);
                for (int reread=0; reread<3; reread++)
                {
                    bool hadBadge=after!=null && after.Item.claimed==true;
                    if (hadBadge && (before.Item.name=="金钱" ||
                        after.ToastQuantity.HasValue || after.SystemQuantity.HasValue || after.HeldGainFrom(before,sharedBox).HasValue)) break;
                    ui.Delay(650);
                    page = Read(ui, character, boss);
                    var visible=VisibleRow(page,originalRows,i);
                    if (hadBadge && visible==null) break;
                    after=visible;
                    if (hadBadge) break;
                }
                if (after == null || after.Item.claimed!=true)
                {
                    result.reason = "拾取后未核实原物品行的领取标记，等待接续";
                    saved.claimed = null;
                    return;
                }
                var item = saved;
                item.claimed = after.Item.claimed;
                originalRows[i].claimed = after.Item.claimed;
                if (item.claimed == true && item.name != "金钱")
                    item.quantity=after.QuantityAfterClick(before,repeated,sharedBox,item.quantity);
                save(result);
                if (item.claimed == true && onPickup != null) onPickup();
            }
            result.chest_cleared = page.Personal && page.Chest != null && page.Complete && page.Rows.Count > 0 &&
                page.Rows.All(r => r.Take == null && r.Item.claimed == true) &&
                MatchVisibleSlots(originalRows,page.Rows.Select(r=>r.Item.name).ToArray(),true) != null &&
                result.items.All(item=>item.claimed==true);
            if (result.AllPersonalItemsClaimed() && result.items.All(item => item.quantity.HasValue))
            {
                result.status = "verified";
                result.reason = null;
            }
            else if (result.AllPersonalItemsClaimed())
                result.reason = "已核实具名个人宝箱全部领完，部分物品数量未核实";
            if (onClean!=null && result.chest_cleared) { freshlyClean=true; onClean(); }
            if (otherSources!=null && result.chest_cleared && (page.HasFree ||
                page.Headers.Any(header=>DungeonLootPage.SourceForTitle(header.Text)!=boss))) otherSources();
        }
        catch (InvalidOperationException error)
        {
            result.reason = error.Message;
            opened = false; // No input on an unauthorized window, changed role or injury screen.
            throw;
        }
        finally
        {
            ui.ExpectPickup(null);
            if (scroll!=null && !freshlyClean) { result.status="partial"; result.chest_cleared=false; }
            if (evidenced) save(result);
            if (opened && !ui.Cancelled)
            {
                var page = Read(ui, character, boss);
                if (page.Close != null)
                {
                    if (evidenced && result.ObserveOpenChestBadges(page)) save(result);
                    ui.Click(page.Close);
                    ui.Delay(400);
                    if (Read(ui, character, boss).Close != null)
                        throw new InvalidOperationException("个人掉落列表未关闭，停止后续副本操作");
                }
            }
        }
    }

    private static int[] MatchVisibleSlots(IList<DungeonLootItem> items, string[] names, bool complete)
    {
        if (items.Select(item => item.name).SequenceEqual(names))
            return Enumerable.Range(0, names.Length).ToArray();
        // A chest may hide confirmed slots while open or after reopening.
        if (!complete || items.Select(item => item.name).Distinct().Count() != items.Count) return null;
        var slots = new List<int>();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (slots.Count < names.Length && names[slots.Count] == item.name) slots.Add(i);
            else if (item.claimed != true) return null;
        }
        return slots.Count == names.Length ? slots.ToArray() : null;
    }

    private static DungeonLootRow VisibleRow(DungeonLootPage page, DungeonLootItem[] original, int slot)
    {
        if (!page.Personal || page.Chest == null) return null;
        var visible = MatchVisibleSlots(original, page.Rows.Select(row => row.Item.name).ToArray(), page.Complete);
        int index = visible == null ? -1 : Array.IndexOf(visible, slot);
        return index < 0 ? null : page.Rows[index];
    }
}

internal sealed class DungeonLootRow
{
    internal DungeonLootItem Item;
    internal int? Held, ToastQuantity, SystemQuantity, EdgeToastQuantity, SameItemHeldGain, CumulativeBoxToast;
    internal bool SameItemHeldConflict;
    internal BjxLoginText Take;

    internal int? HeldGainFrom(DungeonLootRow before,bool sharedBox)
    {
        // The second identical box row can still display the inventory from before either pickup.
        if (sharedBox) return SameItemHeldGain;
        return before.Held.HasValue && Held>before.Held ? Held-before.Held : null;
    }

    internal int? QuantityAfterClick(DungeonLootRow before,bool repeated,bool sharedBox,int? listed)
    {
        if (sharedBox && SameItemHeldConflict) return null;
        int? toast=ToastQuantity;
        if ((repeated && toast==before.ToastQuantity) || (sharedBox && toast==CumulativeBoxToast)) toast=null;
        var quantities=new[]{toast,SystemQuantity,HeldGainFrom(before,sharedBox),listed}
            .Where(q=>q.HasValue).Distinct().ToArray();
        return quantities.Length==1 ? quantities[0] : null;
    }
}

internal sealed class DungeonLootPage
{
    internal BjxLoginText Open, Close, Chest;
    internal bool Personal, Complete;
    internal bool EmptyPersonal,HasFree,OnlyEmptyAuction;
    internal BjxLoginText[] Headers=new BjxLoginText[0], ListAnchors=new BjxLoginText[0];
    internal static string SourceForTitle(string title)
    {
        return title=="通关宝箱" || !title.EndsWith("宝箱",StringComparison.Ordinal) ? title : title.Substring(0,title.Length-2);
    }
    internal bool SameListPosition(DungeonLootPage before)
    {
        return ListAnchors.Length>0 && ListAnchors.Length==before.ListAnchors.Length &&
            ListAnchors.Zip(before.ListAnchors,(a,b)=>a.Text==b.Text && Math.Abs(a.Y-b.Y)<=7).All(x=>x);
    }
    internal bool? Expanded;
    internal readonly List<DungeonLootRow> Rows = new List<DungeonLootRow>();
    internal string Character, Boss;
    internal DateTime CapturedAt;
    internal BjxLoginText[] Chat = new BjxLoginText[0];
    internal readonly HashSet<BjxLoginText> SystemHeaders = new HashSet<BjxLoginText>();
    private static readonly Regex SystemPickup = new Regex(@"\A系统\[(?<time>[0-9]{2}:[0-9]{2}:[0-9]{2})\]你获得[:：][\[【](?<body>.+)\z");
    private static readonly Regex ItemAmount = new Regex(@"\A(?<item>[^\[\]【】]+)[\]】][×xX](?<amount>[1-9][0-9]{0,5})\z");

    internal static bool GoldSystemBadge(Bitmap image, BjxLoginText line)
    {
        int middle = line.Y + line.Height / 2;
        if (image.Width != 1920 || image.Height != 1080 || middle < 10 || middle > 1069) return false;
        int goldLines = 0;
        for (int y = middle - 9; y <= middle + 9; y += 3)
        {
            int gold = 0;
            for (int x = 745; x <= 785; x += 2)
            {
                Color c = image.GetPixel(x, y);
                if (c.R >= 96 && c.R - c.G > 15 && c.G - c.B >= 45) gold++;
            }
            if (gold >= 8) goldLines++;
        }
        return goldLines >= 4;
    }

    private IEnumerable<KeyValuePair<TimeSpan,int>> PickupMessages(string item, bool requireBadge)
    {
        foreach (var line in Chat)
        {
            if (requireBadge && !SystemHeaders.Contains(line)) continue;
            var header=SystemPickup.Match(line.Text);
            TimeSpan time;
            if (!header.Success || !TimeSpan.TryParseExact(header.Groups["time"].Value,@"hh\:mm\:ss",CultureInfo.InvariantCulture,out time)) continue;
            string first=header.Groups["body"].Value;
            var parsed=ItemAmount.Match(first);
            if (!parsed.Success)
            {
                if (!item.StartsWith(first,StringComparison.Ordinal) || first.Length>=item.Length) continue;
                var next=Chat.Where(t=>t.Y+ t.Height/2-(line.Y+line.Height/2)>=20 &&
                    t.Y+t.Height/2-(line.Y+line.Height/2)<=36 && Math.Abs(t.X-line.X)<=10).Take(2).ToArray();
                if (next.Length!=1) continue;
                parsed=ItemAmount.Match(first+next[0].Text);
                // A centered separator at the wrap can be absent from both OCR boxes.
                if (!parsed.Success || parsed.Groups["item"].Value!=item) parsed=ItemAmount.Match(first+"·"+next[0].Text);
            }
            if (!parsed.Success || parsed.Groups["item"].Value!=item) continue;
            yield return new KeyValuePair<TimeSpan,int>(time,Int32.Parse(parsed.Groups["amount"].Value,CultureInfo.InvariantCulture));
        }
    }

    internal void ApplySystemPickup(DungeonLootPage before,string item,DateTime clicked)
    {
        if (before==null || item==null || item=="金钱" || !Personal || !Complete || Chest==null ||
            !before.Personal || !before.Complete || before.Chest==null || Character==null || Character!=before.Character ||
            Boss==null || Boss!=before.Boss || Chest.Window!=before.Chest.Window ||
            clicked<before.CapturedAt || clicked-before.CapturedAt>TimeSpan.FromSeconds(8) ||
            CapturedAt<clicked || CapturedAt-clicked>TimeSpan.FromSeconds(8)) return;
        var oldRows=before.Rows.Where(r=>r.Item.name==item).ToArray();
        var current=Rows.Where(r=>r.Item.name==item).ToArray();
        if (oldRows.Length!=current.Length || !Rows.Select(r=>r.Item.name).SequenceEqual(before.Rows.Select(r=>r.Item.name))) return;
        var changed=Enumerable.Range(0,current.Length).Where(i=>oldRows[i].Take!=null &&
            current[i].Item.claimed==true && current[i].Take==null).ToArray();
        if (changed.Length!=1) return;
        var old=oldRows[changed[0]];
        var picked=current[changed[0]];
        if (!old.EdgeToastQuantity.HasValue && !old.ToastQuantity.HasValue && !picked.ToastQuantity.HasValue)
            picked.ToastQuantity=picked.EdgeToastQuantity;
        DateTime start=clicked.ToLocalTime();
        start=start.AddTicks(-(start.Ticks%TimeSpan.TicksPerSecond));
        var events=PickupMessages(item,true).Where(e=>{
            DateTime at=start.Date+e.Key;
            if (at<start && start.Hour==23) at=at.AddDays(1);
            return at>=start && at<=CapturedAt.ToLocalTime();
        }).ToArray();
        if (events.Length==1 && !before.PickupMessages(item,false).Any(e=>e.Key==events[0].Key))
            picked.SystemQuantity=events[0].Value;
        if (Boss=="通关宝箱" && item=="秘境宝藏·通关宝箱" && Rows.Count==2 && current.Length==2 &&
            changed[0]==1 && oldRows[0].Item.claimed==true && current[0].Item.claimed==true &&
            oldRows[0].Take==null && current[0].Take==null && oldRows[0].Held==current[0].Held)
        {
            int? gained=picked.Held-oldRows[0].Held;
            int? combined=picked.Held-old.Held;
            if (gained>0 && old.Held<oldRows[0].Held && picked.SystemQuantity==gained && combined>gained)
                picked.CumulativeBoxToast=combined;
            var amounts=new[]{picked.ToastQuantity,picked.EdgeToastQuantity}.Where(n=>n!=picked.CumulativeBoxToast)
                .Concat(new[]{picked.SystemQuantity}).Where(n=>n.HasValue).Distinct().ToArray();
            if (old.Held>oldRows[0].Held) picked.SameItemHeldConflict=true;
            else if (gained>0 && amounts.Length==1 && amounts[0]==gained)
                picked.SameItemHeldGain=gained;
            else if (gained.HasValue && amounts.Length>0) picked.SameItemHeldConflict=true;
        }
    }

    internal static void AddPanelEvidence(BjxLoginFrame frame, IEnumerable<BjxLoginText> words)
    {
        // The panel crop can resolve a middle dot which the full frame read as a question mark.
        foreach (var uncertain in frame.Texts.Where(t=>t.Window==frame.Window && t.X>=1318 && t.X<=1350 &&
            t.Y>=95 && t.Y<1030 && t.X+t.Width<1768 && !String.IsNullOrEmpty(t.Text) &&
            (t.Text.Contains("?") || t.Text.Contains("？"))).ToArray())
        {
            string name=uncertain.Text.Replace('?','·').Replace('？','·');
            var labels=words.Where(t=>t.Window==frame.Window && t.X>=1318 && t.X<=1350 && t.X+t.Width<1768 &&
                Math.Abs(t.X-uncertain.X)<9 && Math.Abs(t.Y-uncertain.Y)<10).ToArray();
            if (labels.Length==1 && labels[0].Text==name)
            {
                frame.Texts.Remove(uncertain);
                frame.Texts.Add(labels[0]);
            }
        }
        // A separate ROI picks up the vertical 已拾取 badge and separates the gold
        // icon from the amount (full-page OCR can join "10" to the icon as "100").
        foreach (var word in words.Where(t => t.Text == "已拾取" || t.X >= 1530 && t.X + t.Width <= 1728 &&
            !String.IsNullOrEmpty(t.Text) && t.Text.All(Char.IsDigit)))
        {
            frame.Texts.RemoveAll(t => Math.Abs(t.X - word.X) < 9 && Math.Abs(t.Y - word.Y) < 10 &&
                (t.Text == word.Text || !String.IsNullOrEmpty(t.Text) && t.Text.All(Char.IsDigit)));
            frame.Texts.Add(word);
        }
    }

    internal static bool HasTitle(BjxLoginFrame frame)
    {
        return frame.Texts.Any(t => t.Window == frame.Window && t.Text == "掉落列表" && t.X >= 1210 && t.X < 1260 && t.Y < 62);
    }

    internal static bool ConfirmedForRole(BjxLoginFrame frame, string role)
    {
        return role != null && frame.Window != 0 && !frame.PasswordDialog && !frame.LoginPopup && HasTitle(frame) &&
            BjxLoginFlow.OwnPortraitMatches(frame, role, minimumHealth: 2);
    }

    internal static BjxLoginText CloseAtCaveProgress(BjxLoginFrame frame, string role)
    {
        int stage;
        return CloseAtCaveProgress(frame,role,out stage);
    }

    internal static BjxLoginText CloseAtCaveProgress(BjxLoginFrame frame, string role, out int stage)
    {
        stage=-1;
        if (frame.Window == 0 || frame.PasswordDialog || !HasTitle(frame) || !BjxLoginFlow.OwnPortraitMatches(frame,role)) return null;
        var words=frame.Texts.Where(t=>t.Window==frame.Window && t.Width>0 && t.Height>0);
        var progress=words.Where(t=>t.X>=73 && t.X+t.Width<=337 && t.Y>=157 && t.Y+t.Height<=217 &&
            Regex.IsMatch(t.Text,@"^[Xx×]?通关进度\s*[0-9]\s*/\s*9$")).ToArray();
        if (progress.Length!=1 ||
            words.Count(t=>t.Text=="寻路至下个目标点" && t.X>=82 && t.X+t.Width<=360 && t.Y>=210 && t.Y+t.Height<=270)!=1) return null;
        stage=Int32.Parse(Regex.Match(progress[0].Text,@"([0-9])\s*/").Groups[1].Value,CultureInfo.InvariantCulture);
        if (stage!=9 &&
            !words.Any(t=>t.X>=1230 && t.X<1330 && t.Y>=86 && t.Y<1040 && t.Text.EndsWith("宝箱",StringComparison.Ordinal))) return null;
        return CloseButton(frame);
    }

    private static BjxLoginText CloseButton(BjxLoginFrame frame)
    {
        return Point(frame.Window,"关闭掉落列表",1860,40);
    }

    private static int? UniqueQuantity(IEnumerable<string> strings, int minimum = 1)
    {
        var amounts = new HashSet<int>();
        foreach (string s in strings)
        {
            int n;
            if (Int32.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) && n >= minimum) amounts.Add(n);
        }
        return amounts.Count == 1 ? (int?)amounts.First() : null;
    }

    internal static int? ReadToastQuantity(IEnumerable<BjxLoginText> words, string name, bool leftEdge)
    {
        var region = leftEdge
            ? words.Where(t => t.X >= 0 && t.X < 45 && t.Width >= 250 && t.X+t.Width <= 450 &&
                t.Y >= 770 && t.Y <= 865 && t.Height >= 18 && t.Height <= 50)
            : words.Where(t => t.X >= 45 && t.X < 115 && t.Y >= 720 && t.Y < 908);
        string pattern = "^" + Regex.Escape(name) + @"\s*[xX×]\s*(\d+)$";
        return UniqueQuantity(region.Select(t => Regex.Match(t.Text, pattern))
            .Where(m => m.Success).Select(m => m.Groups[1].Value));
    }

    private static BjxLoginText Point(long window, string label, int x, int y)
    {
        return new BjxLoginText { Window = window, Text = label, X = x, Y = y, Width = 1, Height = 1 };
    }

    private static int White(Bitmap im, int x, int y)
    {
        Color c = im.GetPixel(x, y);
        return Math.Min(c.R, Math.Min(c.G, c.B));
    }

    private static bool? ChestExpanded(Bitmap image, BjxLoginText header)
    {
        // The accordion's white chevron points down when open and right when closed.
        // Locate its centre relative to the recognised header, allowing for OCR baseline shifts.
        int mid = header.Y + header.Height / 2;
        if (mid < 13 || mid + 13 >= image.Height) return null;
        for (int y = mid - 4; y <= mid + 4; y++)
        {
            if (White(image, 1732, y - 6) > 175 && White(image, 1754, y - 6) > 175 && White(image, 1743, y + 4) > 175 &&
                White(image, 1737, y + 9) < 150 && White(image, 1748, y + 9) < 150) return true;
            if (White(image, 1738, y - 9) > 175 && White(image, 1738, y + 9) > 175 && White(image, 1748, y - 1) > 175 &&
                White(image, 1732, y - 6) < 150 && White(image, 1754, y - 6) < 150) return false;
        }
        return null;
    }

    private static bool Hammer(Bitmap im,int offset)
    {
        // Head, diagonal handle and 团 label in the round minimap button. Its
        // translucent background varies with the scene, so check adjacent dark gaps as well.
        int[,] white = { {1667,154},{1665,158},{1667,160},{1659,162},{1663,164},{1667,166},{1669,168},
            {1671,170},{1673,172},{1673,174},{1655,170},{1663,174} };
        int[,] dark = { {1651,152},{1655,154},{1671,156},{1653,160},{1675,162},{1651,166},
            {1673,166},{1667,172},{1671,176},{1677,170} };
        int lit = 0, gaps = 0;
        for (int i = 0; i < white.GetLength(0); i++) if (White(im, white[i,0]+offset, white[i,1]) > 157) lit++;
        for (int i = 0; i < dark.GetLength(0); i++) if (White(im, dark[i,0]+offset, dark[i,1]) < 151) gaps++;
        return lit >= 10 && gaps >= 7;
    }

    private static bool GreenText(Bitmap im, BjxLoginText button)
    {
        int strong = 0;
        for (int y = button.Y; y < button.Y + button.Height; y += 2)
            for (int x = button.X; x < button.X + button.Width; x += 2)
            {
                Color c = im.GetPixel(x,y);
                if (c.G >= 175 && c.G > c.R + 35 && c.G > c.B + 35) strong++;
            }
        return strong >= 12;
    }

    private static bool GoldIcon(Bitmap im, int amountY)
    {
        int gold = 0;
        for (int y = amountY + 1; y < amountY + 23; y += 2)
            for (int x = 1728; x < 1754; x += 2)
            {
                Color c = im.GetPixel(x,y);
                if (c.R >= 84 && c.R >= c.G + 13 && c.G >= c.B + 19) gold++;
            }
        return gold >= 22;
    }

    private static bool EmptyCardSpace(Bitmap im, int rowY)
    {
        if (rowY + 117 >= 1050) return false;
        // The right edge of a real card has a continuous vertical outline, even
        // when both the item name and the allocation label fail OCR.
        int edge = 0;
        for (int y = rowY + 5; y < rowY + 112; y += 8)
        {
            Color a = im.GetPixel(1763,y), b = im.GetPixel(1764,y);
            if (Math.Abs(a.R-b.R) + Math.Abs(a.G-b.G) + Math.Abs(a.B-b.B) > 13) edge++;
        }
        return edge <= 2;
    }

    internal static DungeonLootPage Read(Bitmap image, BjxLoginFrame frame, string boss)
    {
        var page = new DungeonLootPage { Boss=boss,CapturedAt=frame.CapturedAt };
        if (frame.PasswordDialog || image.Width != 1920 || image.Height != 1080) return page;
        if (!HasTitle(frame))
        {
            bool standard=Hammer(image,0), shifted=Hammer(image,-50);
            if (standard!=shifted) page.Open=Point(frame.Window,"团队掉落",standard?1664:1614,166);
            return page;
        }
        page.Close = CloseButton(frame);
        var words = frame.Texts.Where(t => t.Window == frame.Window && !String.IsNullOrWhiteSpace(t.Text) &&
            t.Width > 0 && t.Height > 0 && t.X >= 0 && t.Y >= 0 && t.X + t.Width <= 1920 && t.Y + t.Height <= 1080).ToArray();
        var tab = words.Where(t => t.X >= 1792 && t.Y >= 96 && t.Y < 183).Select(t => t.Text);
        page.Personal = tab.Contains("个人拾取") || tab.Contains("个人") && tab.Contains("拾取");
        if (!page.Personal)
        {
            // After the last personal items are claimed the game removes the side tabs and displays its empty auction list.
            page.OnlyEmptyAuction = !tab.Any() && words.Count(t => t.Text=="暂无待拍物品" && t.X>=1380 && t.X+t.Width<=1640 &&
                t.Y>=676 && t.Y+t.Height<=754)==1 && !words.Any(t => t.X>=1230 && t.X<1770 && t.Y>=86 && t.Y<1040 &&
                (t.Text.EndsWith("宝箱",StringComparison.Ordinal) || t.Text=="自由拾取" || t.Text=="已拾取"));
            return page;
        }
        page.HasFree=words.Any(w=>w.Text=="自由拾取" && w.X>=1610 && w.X+w.Width<1768 &&
            GreenText(image,w) && !words.Any(b=>b.Text=="已拾取" && b.X>=1238 && b.X<1269 && Math.Abs(w.Y-b.Y-90)<=19));
        var headers = words.Where(t => t.X >= 1235 && t.X < 1292 && t.Y >= 86 && t.Y+t.Height<1040 &&
            (t.Text.EndsWith("宝箱", StringComparison.Ordinal) || t.Text!="已拾取" && t.Text.Length>=2 &&
                ChestExpanded(image,t).HasValue)).OrderBy(t => t.Y).ToArray();
        page.Headers=headers;
        page.ListAnchors=words.Where(t=>headers.Contains(t) || t.X>=1318 && t.X<=1350 && t.Y>=95 &&
            t.Y<1030 && !t.Text.StartsWith("持有") && t.Text.Length>=2).OrderBy(t=>t.Y).ToArray();
        page.EmptyPersonal=words.Any(t=>t.X>=1240 && t.X<1750 && t.Y>=135 && t.Y<990 &&
            (t.Text=="暂无掉落" || t.Text=="暂无可拾取物品" || t.Text=="暂无可拾取的物品"));
        var own = headers.Where(t => SourceForTitle(t.Text)==boss).ToArray();
        if (own.Length != 1) return page;
        page.Chest = own[0];
        page.Chat=frame.ChatRows.Concat(words).Where(t=>t.Window==frame.Window && t.X>=732 && t.X<=754 && t.X+t.Width<=1144 &&
            t.Y>=924 && t.Y+t.Height<=1080 && t.Height>=16 && t.Height<=40).ToArray();
        foreach (var line in page.Chat.Where(t => t.Text.StartsWith("系统[",StringComparison.Ordinal)))
            if (GoldSystemBadge(image, line)) page.SystemHeaders.Add(line);
        page.Expanded = ChestExpanded(image, own[0]);
        var next = headers.FirstOrDefault(t => t.Y > own[0].Y + 28);
        int end = next == null ? 1050 : next.Y - 40;
        // Card name to name is 157 pixels; accordion headers may move all rows down together.
        for (int rowY = own[0].Y + 87; rowY + 30 < end; rowY += 157)
        {
            var names = words.Where(t => t.X >= 1318 && t.X <= 1350 && Math.Abs(t.Y - rowY) <= 14 &&
                t.X + t.Width < 1768 && Regex.IsMatch(t.Text, @"\A[\p{L}\p{N}·（）()【】\- ]{1,38}\z")).Select(t => t.Text).Distinct().ToArray();
            var states = words.Where(t => t.X >= 1610 && t.X < 1750 && t.X + t.Width < 1768 && Math.Abs(t.Y - (rowY + 90)) <= 16).ToArray();
            if (names.Length != 1)
            {
                page.Complete = names.Length == 0 && states.Length == 0 && page.Rows.Count > 0 &&
                    EmptyCardSpace(image, rowY) && !words.Any(t => t.X >= 1318 && t.X <= 1350 &&
                    t.Y >= rowY && t.Y < end && Regex.IsMatch(t.Text, @"[\u3400-\u9fff]"));
                return page;
            }
            var free = states.FirstOrDefault(t => t.Text == "自由拾取");
            bool badge = words.Any(t => t.X >= 1238 && t.X < 1269 && Math.Abs(t.Y - rowY) <= 15 && t.Text == "已拾取");
            bool canTake = !badge && free != null && GreenText(image, free);
            string name = names[0];
            var item = new DungeonLootItem { name = name, unit = name == "金钱" ? null : "件",
                claimed = badge ? true : canTake ? (bool?)false : null };
            var row = new DungeonLootRow { Item = item, Take = canTake ? free : null };
            if (name == "金钱")
            {
                var coins = words.Where(t => t.X >= 1530 && t.X + t.Width <= 1728 && Math.Abs(t.Y - (rowY + 47)) <= 13 &&
                    Regex.IsMatch(t.Text, @"^\d+$")).ToArray();
                if (coins.Length == 1 && GoldIcon(image, coins[0].Y))
                {
                    item.unit = "金";
                    item.quantity = UniqueQuantity(coins.Select(t => t.Text));
                }
            }
            else
            {
                row.Held = UniqueQuantity(words.Where(t => t.X >= 1316 && t.X < 1352 && Math.Abs(t.Y - (rowY + 39)) <= 11)
                    .Select(t => Regex.Match(t.Text, @"^持有数量\s*[:：]\s*(\d+)$")).Where(m => m.Success).Select(m => m.Groups[1].Value), 0);
                item.quantity = UniqueQuantity(words.Where(t => t.X >= 1254 && t.X + t.Width <= 1333 &&
                    t.Y >= rowY + 26 && t.Y <= rowY + 54 && Regex.IsMatch(t.Text, @"^[xX×]\s*\d+$"))
                    .Select(t => Regex.Match(t.Text, @"\d+$").Value));
                row.ToastQuantity = ReadToastQuantity(words, name, false);
                // Long item names can extend to the left edge. Use this evidence only across its own verified click.
                row.EdgeToastQuantity = ReadToastQuantity(words, name, true);
            }
            page.Rows.Add(row);
        }
        // The next named chest is an explicit end-of-section marker. Reaching
        // the bottom of the viewport instead can leave rows below the fold.
        page.Complete = next != null && page.Rows.Count > 0;
        return page;
    }
}

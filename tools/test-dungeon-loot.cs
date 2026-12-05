using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class DungeonLootCases
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 16000000 };

    private static void Check(bool value, string message)
    {
        if (!value) throw new Exception(message);
    }

    private static DungeonLootPage Chest(bool picked, int held)
    {
        var free = new BjxLoginText { Text = "自由拾取" };
        var page = new DungeonLootPage { Personal = true, Complete = true, Close = new BjxLoginText { Text = "关闭" },
            Chest = new BjxLoginText { Text = "甲宝箱" } };
        page.Rows.Add(new DungeonLootRow { Item = new DungeonLootItem { name = "装备", unit = "件", claimed = picked },
            Held = held, Take = picked ? null : free });
        return page;
    }

    private sealed class MockUi : IBjxDungeonLootUi
    {
        public void ExpectPickup(string name) {}
        internal readonly List<string> Clicks = new List<string>();
        internal bool InPanel, Claimed, WrongChest, CancelOnClick, Mixed;
        internal int UnreadableRowAfterClick;
        internal bool ChangedAfterClick, HasClaimedGold, HideGoldAfterClick, HideItemAfterClick;
        internal bool NoHeld, ConflictingSystemQuantity, ExtraUnconfirmedSlot;
        internal int MissingAfterClick, HiddenRows, HiddenEntrance;
        internal bool Folded;
        public bool Cancelled { get; private set; }
        public DungeonLootPage ReadLoot(string character, string boss)
        {
            Check(character == "测试" && boss == "甲", "掉落未绑定角色和首领");
            if (!InPanel && HiddenEntrance > 0) { HiddenEntrance--; return new DungeonLootPage(); }
            if (!InPanel) return new DungeonLootPage { Open = new BjxLoginText { Text = "锤子" } };
            if (Claimed && ChangedAfterClick) throw new InvalidOperationException("角色已改变");
            if (Claimed && MissingAfterClick-- > 0) return null;
            var page = Chest(Claimed, Claimed ? 38 : 35);
            if (NoHeld) page.Rows[0].Held=null;
            if (Claimed && ConflictingSystemQuantity) page.Rows[0].SystemQuantity=1;
            if (ExtraUnconfirmedSlot) page.Rows.Add(new DungeonLootRow { Item=new DungeonLootItem {name="未辨槽位",unit="件",claimed=null} });
            page.Expanded = !Folded;
            if (Folded || HiddenRows-- > 0) { page.Rows.Clear(); page.Complete = false; }
            if (Claimed && HideItemAfterClick) page.Rows.Clear();
            if (HasClaimedGold && !(Claimed && HideGoldAfterClick)) page.Rows.Insert(0, new DungeonLootRow {
                Item = new DungeonLootItem { name = "金钱", unit = "金", quantity = 10, claimed = true } });
            if (WrongChest) { page.Chest = null; page.Rows.Clear(); }
            if (Mixed && Claimed) page.Rows[0].Item.name = "其他物品";
            if (Claimed && UnreadableRowAfterClick-- > 0) { page.Rows.Clear(); page.Complete=false; }
            return page;
        }
        public void Click(BjxLoginText word)
        {
            Check(!Cancelled, "取消后发生点击");
            Clicks.Add(word.Text);
            if (word.Text == "锤子") InPanel = true;
            else if (word.Text == "关闭") InPanel = false;
            else if (word.Text == "甲宝箱" && Folded) Folded = false;
            else if (word.Text == "自由拾取" && !WrongChest)
            {
                Claimed = true;
                if (CancelOnClick) Cancelled = true;
            }
            else throw new Exception("意外点击 " + word.Text);
        }
        public void Delay(int ms) {}
    }

    private static DungeonLootBoss Run(MockUi ui)
    {
        DungeonLootBoss output = null;
        try { DungeonLootReader.Collect(ui, "测试", "副本", "甲", r => output = r); }
        catch (OperationCanceledException) { if (!ui.Cancelled) throw; }
        return output;
    }

    private static void Flow(string work)
    {
        var panel=new BjxLoginFrame {Window=77};
        panel.Texts.Add(new BjxLoginText {Window=77,Text="测试",X=211,Y=20,Width=70,Height=25});
        var hp=new BjxLoginText {Window=77,Text="800/900",X=196,Y=50,Width=86,Height=21};
        panel.Texts.Add(hp);
        panel.Texts.Add(new BjxLoginText {Window=77,Text="50",X=132,Y=75,Width=25,Height=16});
        var title=new BjxLoginText {Window=77,Text="掉落列表",X=1232,Y=20,Width=97,Height=28};
        panel.Texts.Add(title);
        Check(DungeonLootPage.ConfirmedForRole(panel,"测试") && !DungeonLootPage.ConfirmedForRole(panel,"另一位"),"掉落面板仅可为当前角色省去战斗识别");
        hp.Text="1/900";
        Check(!DungeonLootPage.ConfirmedForRole(panel,"测试"),"重伤时保留完整识别");
        hp.Text="800/900";
        title.Window=78;
        Check(!DungeonLootPage.ConfirmedForRole(panel,"测试"),"其他窗口的标题不能确认本窗掉落面板");
        var ui = new MockUi();
        var result = Run(ui);
        Check(!ui.InPanel && result.status == "verified" && result.items.Single().quantity == 3 &&
            result.items[0].claimed == true, "拾取后应使用增量3，而非持有38");
        Check(ui.Clicks.SequenceEqual(new[]{"锤子","自由拾取","关闭"}), "点击顺序");
        var delayed = new MockUi { HiddenEntrance = 2 };
        Check(Run(delayed).status == "verified" && delayed.Clicks.SequenceEqual(ui.Clicks), "入口暂未显示时重读原角色，再打开一次");
        var missingEntrance = new MockUi { HiddenEntrance = 5 };
        Check(Run(missingEntrance).status == "unverified" && missingEntrance.HiddenEntrance == 1 && missingEntrance.Clicks.Count == 0,
            "连续四帧没有个人掉落入口时保留未确认状态");
        var banner = new MockUi { HiddenRows = 4 };
        Check(Run(banner).status == "verified" && banner.Clicks.SequenceEqual(ui.Clicks),
            "已展开宝箱首行被奖励横幅遮挡时只能只读等待");
        var folded = new MockUi { Folded = true };
        Check(Run(folded).status == "verified" && folded.Clicks.SequenceEqual(new[]{"锤子","甲宝箱","自由拾取","关闭"}),
            "仅确认右箭头的折叠宝箱可展开一次");
        var unreadable = new MockUi { HiddenRows = 20 };
        Check(Run(unreadable).status == "unverified" && unreadable.Clicks.SequenceEqual(new[]{"锤子","关闭"}),
            "持续无法核实物品行时不碰箱头或物品");
        var missed = new MockUi { MissingAfterClick = 2 };
        Check(Run(missed).status == "verified" && missed.Clicks.SequenceEqual(ui.Clicks), "拾取后偶发实名失读应只读重验");
        foreach (var unsafeUi in new[] { new MockUi { ChangedAfterClick = true }, new MockUi { MissingAfterClick = 5 } })
        {
            bool stopped = false;
            try { Run(unsafeUi); } catch (InvalidOperationException) { stopped = true; }
            Check(stopped && unsafeUi.Clicks.SequenceEqual(new[]{"锤子","自由拾取"}), "角色变化或持续失读后不得再次拾取或关闭");
        }
        var wrong = new MockUi { WrongChest = true };
        Check(Run(wrong).status == "unverified" && !wrong.Clicks.Contains("自由拾取"), "其他首领的宝箱不能入账或拾取");
        var mixed = new MockUi { Mixed = true };
        Check(Run(mixed).items[0].claimed == null && !mixed.InPanel, "内容改变时必须保留未核实状态");
        var briefRowGaps=new MockUi{UnreadableRowAfterClick=1};
        Check(Run(briefRowGaps).status=="verified" && briefRowGaps.Clicks.SequenceEqual(ui.Clicks),
            "领取后有一帧物品名缺失时先只读复核原清单，整趟只点一次物品");
        var delayedList=new MockUi{UnreadableRowAfterClick=3};
        Check(Run(delayedList).status=="verified" && delayedList.Clicks.SequenceEqual(ui.Clicks),
            "原箱连续三帧缺行，回执恢复后应在同次运行内领空，全程只点一次物品");
        var lostList=new MockUi{UnreadableRowAfterClick=100};
        Check(Run(lostList).status=="partial" && lostList.Clicks.SequenceEqual(ui.Clicks),
            "持续缺行时保留未核实收据，禁止重发拾取");
        const string weaponName="探幽宝藏·武器·洛阳";
        foreach (string scene in new[]{"同窗","另一行","他窗","两个候选","不同物品"})
        {
            var words=new BjxLoginFrame{Window=7};
            var unclearLabel=new BjxLoginText{Text="探幽宝藏·武器?洛阳",X=1332,Y=377,Width=193,Height=22,Window=7};
            words.Texts.Add(unclearLabel);
            var item=new BjxLoginText{Text=scene=="不同物品"?"探幽宝藏·防具·洛阳":weaponName,X=1334,
                Y=scene=="另一行"?220:378,Width=190,Height=21,Window=scene=="他窗"?8:7};
            DungeonLootPage.AddPanelEvidence(words,scene=="两个候选"?new[]{item,item}:new[]{item});
            Check(words.Texts.Any(t=>t.Text==weaponName)==(scene=="同窗"),"同帧物品标点须由同格唯一完整名称复核："+scene);
        }
        var collapsedGold = new MockUi { HasClaimedGold = true, HideGoldAfterClick = true };
        var compact = Run(collapsedGold);
        Check(compact.status == "verified" && compact.items[0].quantity == 10 && compact.items[1].quantity == 3 &&
            compact.items.All(item => item.claimed == true) && collapsedGold.Clicks.SequenceEqual(ui.Clicks),
            "伍靖远个人箱收首饰后，已核实金钱行消失，用同名首饰徽标和库存增量单次入账");
        var hiddenTarget = new MockUi { HasClaimedGold = true, HideItemAfterClick = true };
        var uncertain = Run(hiddenTarget);
        Check(uncertain.status == "partial" && uncertain.items[1].claimed == null && hiddenTarget.Clicks.SequenceEqual(ui.Clicks),
            "被点物品消失且没有拾取徽标时不得补记已领或再次点击");
        var canceled = new MockUi { CancelOnClick = true };
        var interrupted = Run(canceled);
        Check(interrupted.status == "partial" && interrupted.items[0].claimed == null && !canceled.Clicks.Contains("关闭"), "未保留取消时的部分进展");
        var recover = new MockUi { Claimed = true };
        interrupted.items[0].quantity = 3;
        int newlyPicked = 0;
        DungeonLootReader.Collect(recover, "测试", "副本", "甲", r => interrupted = r, interrupted, false, () => newlyPicked++);
        Check(newlyPicked == 0, "重读原有已拾取回执不能触发补领退本");
        DungeonLootReader.Collect(new MockUi(), "测试", "副本", "甲", r => {}, null, true, () => newlyPicked++);
        Check(newlyPicked == 1, "本次点选且核实的物品才算实际补领");
        Check(interrupted.status == "verified" && interrupted.items[0].claimed == true && interrupted.items[0].quantity == 3 &&
            recover.Clicks.SequenceEqual(new[]{"锤子","关闭"}), "既有数量和拾取回执必须保留，已领取行不得重按");
        var older = new DungeonLootBoss { dungeon = "副本", boss = "甲", status = "partial", items = new List<DungeonLootItem> {
            new DungeonLootItem { name = "金钱", unit = "金", quantity = 10, claimed = null },
            new DungeonLootItem { name = "装备", unit = "件", claimed = false } } };
        var remaining = new MockUi { HasClaimedGold = true };
        DungeonLootReader.Collect(remaining, "测试", "副本", "甲", r => older = r, older);
        Check(older.status == "verified" && older.items.All(i => i.claimed == true) &&
            older.items.Select(i => i.quantity).SequenceEqual(new int?[]{10,3}) && remaining.Clicks.SequenceEqual(ui.Clicks),
            "恢复已点金钱和未点装备的旧版两行回执时，只点一次装备并按行补齐数量");
        older.status = "partial";
        older.items[1].claimed = false;
        older.items[1].pickup_requested = false;
        older.items[1].quantity = null;
        var hiddenGold = new MockUi();
        DungeonLootReader.Collect(hiddenGold, "测试", "副本", "甲", r => older = r, older);
        Check(older.status == "verified" && older.items.Select(i => i.quantity).SequenceEqual(new int?[]{10,3}) &&
            hiddenGold.Clicks.SequenceEqual(ui.Clicks), "重开具名宝箱不再显示已收金钱时，应按原槽位领取唯一剩余装备");
        older.status = "partial";
        older.items[0].claimed = null;
        older.items[1].claimed = false;
        var missingGold = new MockUi();
        DungeonLootReader.Collect(missingGold, "测试", "副本", "甲", r => older = r, older);
        Check(older.status == "partial" && older.items[0].claimed == null && !missingGold.Clicks.Contains("自由拾取"),
            "缺少金钱徽标回执时，重开后少一行不能证明它已拾取");
        foreach (string scenario in new[]{"原箱","错箱","尚有按钮","未曾点过","行序改变","数量冲突","列表不完整"})
        {
            var page=Chest(true,13);
            page.Boss=scenario=="错箱"?"乙":"甲";
            page.Complete=scenario!="列表不完整";
            page.Rows.Insert(0,new DungeonLootRow{Item=new DungeonLootItem{name="金钱",claimed=true,quantity=10},
                Take=scenario=="尚有按钮"?new BjxLoginText{Text="自由拾取"}:null});
            if(scenario=="行序改变") page.Rows.Reverse();
            var pending=new DungeonLootBoss{boss="甲",items=new List<DungeonLootItem>{
                new DungeonLootItem{name="金钱",quantity=scenario=="数量冲突"?9:10,pickup_requested=scenario!="未曾点过"},
                new DungeonLootItem{name="装备",claimed=false}}};
            Check(pending.ObserveOpenChestBadges(page)==(scenario=="原箱") && pending.items[1].claimed==false &&
                (pending.items[0].claimed==true)==(scenario=="原箱") && !pending.ObserveOpenChestBadges(page),
                "关窗前只补充原箱、原顺序、已点行的实际领取徽标，重复读取无新增："+scenario);
        }
        foreach (var noLoot in new[] { new MockUi { WrongChest = true }, new MockUi { Claimed = true } })
        {
            DungeonLootBoss absent = null;
            DungeonLootReader.Collect(noLoot, "测试", "副本", "甲", r => absent = r, null, true);
            Check(absent == null && noLoot.Clicks.SequenceEqual(new[]{"锤子","关闭"}),
                "仅有通关进度、其他宝箱或全已领取时，不得新增账本或进行拾取");
        }
        var discovery = new MockUi { HasClaimedGold = true };
        DungeonLootBoss found = null;
        DungeonLootReader.Collect(discovery, "测试", "副本", "甲", r => found = r, null, true);
        Check(found.recovered_from_chest && found.status == "verified" && found.items.Count == 1 &&
            found.items[0].name == "装备" && found.items[0].quantity == 3 && found.items[0].claimed == true &&
            discovery.Clicks.SequenceEqual(ui.Clicks), "本内接续只将预期具名箱中本次确证可领且实际领取的行入账");
        foreach (var sight in new[]{"无数量","来源冲突","一行不明","旧凭据重新开箱","旧凭据错箱","旧凭据少物品","旧凭据页面不全"})
        {
            bool old=sight.StartsWith("旧");
            var view=new MockUi { NoHeld=sight!="来源冲突",ConflictingSystemQuantity=sight=="来源冲突",Claimed=old,
                WrongChest=sight=="旧凭据错箱",ExtraUnconfirmedSlot=sight=="一行不明",HiddenRows=sight=="旧凭据页面不全"?99:0 };
            DungeonLootBoss last=old ? new DungeonLootBoss {dungeon="副本",boss="甲",status="partial",
                items=new List<DungeonLootItem>{new DungeonLootItem{name="装备",unit="件",claimed=true,pickup_requested=true}}} : null;
            if (sight=="旧凭据少物品") last.items.Add(new DungeonLootItem{name="其他物品",unit="件",claimed=null});
            DungeonLootReader.Collect(view,"测试","副本","甲",r=>last=r,last);
            bool all=sight=="无数量" || sight=="来源冲突" || sight=="旧凭据重新开箱";
            Check(last!=null && last.AllPersonalItemsClaimed()==all && (!all || last.chest_cleared && last.status=="partial" &&
                last.items[0].quantity==null) && (!old || !view.Clicks.Contains("自由拾取")),"领空与数量独立，旧凭据实名复核 "+sight);
        }
        var trip = new DungeonTrip();
        var priorEvidence=new[]{new DungeonLootItem{name="武器",unit="件",claimed=true,quantity=1},
            new DungeonLootItem{name="陨铁",unit="件",claimed=false}};
        var later=new DungeonLootBoss{status="partial",items=priorEvidence.Select(x=>x.Snapshot()).ToList()};
        Check(!later.AdvancesPending(priorEvidence),"仅换为宽泛的部分记录不能替换原凭据");
        later.items[0].quantity=null;
        Check(!later.AdvancesPending(priorEvidence),"已知数量丢失不能替换原凭据");
        later.items[1].claimed=true;
        Check(!later.AdvancesPending(priorEvidence),"新辨一行但另一已知数量退化应保留原凭据");
        later.items[0].quantity=1;
        Check(later.AdvancesPending(priorEvidence),"保留旧事实并新核实一行可前进");
        later.items[0].quantity=null; later.items[1].claimed=null; later.items[1].pickup_requested=true;
        Check(later.AdvancesPending(priorEvidence),"实际发送的新拾取请求必须保留以免重复点击");
        trip.SaveLoot(work, 8, 77, "测试", result);
        trip.SaveLoot(work, 8, 77, "测试", result);
        var file = Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(trip.LootReportPath));
        Check(((System.Collections.IList)file["bosses"]).Count == 1 && file["character"].Equals("测试"), "重复入账或身份混合");
        var marker = new DungeonTrip.PendingChest { character="测试", dungeon=result.dungeon, boss=result.boss, package="同一个包",
            window=77, process_started=111, cleared=1, total=6 };
        trip.SavePendingChest(work, marker);
        var restored = new DungeonTrip();
        marker.cleared = 2;
        Check(restored.RestorePendingChest(work, marker) == null, "不同首领进度不续接宝箱");
        marker.cleared = 1; marker.process_started++;
        Check(restored.RestorePendingChest(work, marker) == null, "新游戏进程不续接旧宝箱");
        marker.process_started--;
        Check(restored.RestorePendingChest(work, marker) != null && restored.LootReportPath == trip.LootReportPath &&
            restored.RecordedLoot(result.dungeon, result.boss) != null, "同窗同角色同进度恢复原账本");
        var unrelated = new DungeonTrip();
        unrelated.ClearPendingChest(work, 77);
        Check(File.Exists(DungeonTrip.PendingPath(work,77)), "其他任务不能清除原任务的已领取进度");
        var stoppedSummary=Path.ChangeExtension(trip.LootReportPath, ".summary.json");
        File.WriteAllText(stoppedSummary, Json.Serialize(new { run_id=marker.run_id, outcome="stopped" }));
        Check(new DungeonTrip().RestorePendingChest(work,marker,result.boss).FinalExitSource == null, "非终点的已领箱不能恢复退本");
        marker.cleared=marker.total;
        trip.SavePendingChest(work,marker);
        Check(new DungeonTrip().RestorePendingChest(work,marker,"别的首领").FinalExitSource == null, "最终首领不符不能恢复退本");
        Check(new DungeonTrip().RestorePendingChest(work,marker,result.boss).FinalExitSource == marker.run_id, "完全相符的已领终点中止回执可以恢复退本");
        File.WriteAllText(stoppedSummary, Json.Serialize(new { run_id=Guid.NewGuid().ToString("N"), outcome="stopped" }));
        Check(new DungeonTrip().RestorePendingChest(work,marker,result.boss).FinalExitSource == null, "汇总编号不符不能恢复退本");
        File.WriteAllText(Path.ChangeExtension(trip.LootReportPath, ".summary.json"), "{\"outcome\":\"completed\"}");
        Check(new DungeonTrip().RestorePendingChest(work, marker) == null, "已经发出完成汇总的已领取回执不应恢复");
        restored.ClearPendingChest(work, 77);
        Check(!File.Exists(DungeonTrip.PendingPath(work,77)), "正常退本或结束应清理本任务的掉落恢复标记");
        var second = new DungeonTrip();
        second.SaveLoot(work, 8, 77, "测试乙", result);
        Check(second.LootReportPath != trip.LootReportPath && Guid.Parse(Path.GetFileNameWithoutExtension(trip.LootReportPath)) != Guid.Empty, "同编号的新任务重用了旧文件");
        string original = File.ReadAllText(trip.LootReportPath);
        trip.EnsureEmptyLoot(work, 8, 77, "测试", "副本包", "本轮没有已核实的首领击杀");
        Check(File.ReadAllText(trip.LootReportPath) == original, "完成回调清掉了已有掉落");
        var empty = new DungeonTrip();
        Check(empty.LootReportPath == null, "仅创建任务不应该提前生成空报告");
        empty.EnsureEmptyLoot(work, 9, 77, null, "接续包", "本轮没有已核实的首领击杀");
        var header = Json.Deserialize<Dictionary<string,object>>(File.ReadAllText(empty.LootReportPath));
        Check(header["character"] == null && (string)header["dungeon"] == "接续包" &&
            ((System.Collections.IList)header["bosses"]).Count == 0 && (string)header["empty_reason"] == "本轮没有已核实的首领击杀",
            "无首领时的完成汇总不应该猜测角色或拾取既有宝箱");
        Console.WriteLine("PASS 单次拾取、库存差、换箱、取消、去重和独立任务文件");
    }

    private static IEnumerable<BjxLoginText> Words(object raw)
    {
        foreach (Dictionary<string,object> item in (System.Collections.IEnumerable)raw)
        {
            if (Convert.ToDouble(item["score"]) < .65) continue;
            int[] box = ((System.Collections.IEnumerable)item["box"]).Cast<object>().Select(Convert.ToInt32).ToArray();
            yield return new BjxLoginText { Window = 77, X = box[0], Y = box[1], Width = box[2], Height = box[3], Text = (string)item["text"] };
        }
    }

    private sealed class ReplayUi : IBjxDungeonLootUi
    {
        public void ExpectPickup(string name) {}
        internal readonly Queue<DungeonLootPage> Pages = new Queue<DungeonLootPage>();
        internal readonly List<string> Clicks = new List<string>();
        public bool Cancelled { get { return false; } }
        public void Click(BjxLoginText target) { Clicks.Add(target.Text); }
        public void Delay(int milliseconds) {}
        public DungeonLootPage ReadLoot(string character, string boss) { return Pages.Dequeue(); }
    }

    private static void Replay(string manifest)
    {
        var frames = new Dictionary<string,Dictionary<string,object>>();
        foreach (var obj in Json.Deserialize<Dictionary<string,object>[]>(File.ReadAllText(manifest)))
            frames[Path.GetFileNameWithoutExtension((string)obj["image"])] = obj;
        Func<string,string,DungeonLootPage> read = (name,boss) => {
            var e = frames[name];
            var f = new BjxLoginFrame { Window=77 };
            f.Texts.AddRange(Words(e["whole"]));
            DungeonLootPage.AddPanelEvidence(f, Words(e["roi"]));
            using (var im = new Bitmap((string)e["image"])) return DungeonLootPage.Read(im,f,boss);
        };
        foreach (string name in new[]{"002101-luo-two-loot-open-951c8-before","001251-luo-one-open-team-loot-c0081-before",
            "233949-open-team-loot-8cec3-before","234734-cen-open-team-loot-a8ae5-before","luo-twins-orbit-active"})
            Check(read(name,"岑伤").Open != null, name + " 未识别锤子");
        Check(read("luo-final-parked","岑伤").Open == null, "户外不能误认锤子");
        var rows = read("luoyang-two-loot","田承嗣");
        Check(rows.Personal && rows.Complete && rows.Rows.Count==3 && rows.Rows.All(r=>r.Take!=null && r.Item.claimed==false), "田承嗣三项可自由拾取");
        var lostRow = frames["luoyang-two-loot"];
        var overlay = new BjxLoginFrame { Window=77 };
        overlay.Texts.AddRange(Words(lostRow["whole"]));
        DungeonLootPage.AddPanelEvidence(overlay,Words(lostRow["roi"]));
        var extra = new BjxLoginText { Window=77,Text="位移",X=1610,Width=195,Height=65,
            Y=rows.Chest.Y+87+rows.Rows.Count*157+90 };
        overlay.Texts.Add(extra);
        using (var image=new Bitmap((string)lostRow["image"]))
        {
            Check(DungeonLootPage.Read(image,overlay,"田承嗣").Complete,
                "越过掉落卡右界的骑乘技能不能充当下一行的分配状态");
            extra.X=1664; extra.Width=94; extra.Height=30; extra.Text="待分配";
            Check(!DungeonLootPage.Read(image,overlay,"田承嗣").Complete,
                "物品名称不清但卡内仍有分配状态时，不可把该行报为空");
        }
        var damaged = new BjxLoginFrame { Window=77 };
        damaged.Texts.AddRange(Words(lostRow["whole"]).Where(t => t.X < 1230 || t.Y < 510 || t.Y > 680));
        using (var image = new Bitmap((string)lostRow["image"]))
        {
            var incomplete = DungeonLootPage.Read(image, damaged, "田承嗣");
            Check(incomplete.Rows.Count == 2 && !incomplete.Complete, "物品名字和状态都失读时不能误报列表完整");
        }
        Check(rows.Rows[0].Item.quantity==10 && rows.Rows[0].Item.unit=="金", "必须读出10金");
        Check(rows.Rows[1].Item.name=="泽天陨铁" && rows.Rows[2].Item.name=="探幽宝藏·首饰·洛阳", "实名");
        var taken=read("luoyang-two-claimed","田承嗣");
        Check(taken.Rows.Count==3 && taken.Rows.All(r=>r.Item.claimed==true && r.Take==null) && taken.Rows[0].Item.quantity==10, "已拾取状态及暗色10金");
        Check(taken.Rows[2].ToastQuantity==1, "首饰宝藏的拾取提示数量");
        var wei=read("jiulao-team-loot-menu","魏华");
        var zhong=read("jiulao-team-loot-menu","钟不归");
        Check(wei.Rows.Count==3 && wei.Rows[2].Held==30 && wei.Rows[2].Item.quantity==null, "库存30不能变成掉落30");
        Check(zhong.Chest!=null && zhong.Rows.Count==0 && zhong.Expanded == false, "折叠宝箱箭头识别及相邻物品隔离");
        Check(wei.Expanded == true && rows.Expanded == true, "具名宝箱向下箭头应识别为已展开");
        var z=read("zhong-team-loot-items","钟不归");
        Check(z.Rows.Count==2 && z.Rows[0].Item.quantity==10, "第二个展开宝箱");
        foreach (var name in new[]{"luoyang-one-claimed","cen-claimed-items","zhong-loot-claimed"})
        {
            string boss=name.StartsWith("luo")?"突利和顺":name.StartsWith("cen")?"岑伤":"钟不归";
            var page=read(name,boss);
            Check(page.Complete && page.Rows.Count==2 && page.Rows.All(r=>r.Item.claimed==true),name+"逐行确认拾取状态");
        }
        Check(read("luoyang-two-loot","钟不归").Chest==null, "读到其他人的具名宝箱");
        var battle = new ReplayUi();
        foreach (var image in new[] {"002101-luo-two-loot-open-951c8-before","luoyang-two-loot",
            "002115-luo-two-gold-890a8-after","002119-luo-two-iron-27332-after","002123-luo-two-jewelry-23edf-before",
            "002123-luo-two-jewelry-23edf-after","luoyang-two-claimed","luoyang-two-claimed",
            "002101-luo-two-loot-open-951c8-before"})
            battle.Pages.Enqueue(read(image,"田承嗣"));
        DungeonLootBoss receipt = null;
        DungeonLootReader.Collect(battle, "云雪河","洛阳之战","田承嗣", value => receipt = value);
        Check(battle.Pages.Count == 0 && battle.Clicks.SequenceEqual(new[]{"团队掉落","自由拾取","自由拾取","自由拾取","关闭掉落列表"}),
            "逐次真实截图交易的点击或复读次数错误");
        Check(receipt.status == "verified" && receipt.items.All(i=>i.claimed==true) &&
            receipt.items.Select(i=>i.quantity).SequenceEqual(new int?[]{10,1,1}), "真实截图回放未收齐三项");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(manifest), "luoyang-two-replay-result.json"), Json.Serialize(receipt));
        Console.WriteLine("PASS 真实 Maa OCR 与截图回放：锤子、两箱切换、库存和色签；田承嗣完整处理三项（10金、泽天陨铁1、首饰宝藏1）");
    }

    private static void SystemPickupCases()
    {
        const string item = "探幽宝藏·武器·洛阳";
        var click = new DateTime(2026,11,29,2,6,47,829,DateTimeKind.Local).ToUniversalTime();
        Func<string,int,int,int,int,BjxLoginText> line = (s,x,y,w,h) =>
            new BjxLoginText { Window=77, Text=s, X=x, Y=y, Width=w, Height=h };
        var top = line("系统[02:06:47]你获得：[探幽宝藏",744,1018,358,28);
        var bottom = line("武器·洛阳]×1",738,1040,150,34);
        var single = line("系统[02:06:48]你获得：[探幽宝藏·武器·洛阳]×2",741,991,391,28);
        Func<bool,DungeonLootPage> page = taken => {
            var p = Chest(taken, 0);
            p.Character = "云雪河"; p.Boss = "宋泉"; p.Chest.Window=77;
            p.CapturedAt = click.AddSeconds(taken ? 1.067 : -1.2);
            p.Rows[0].Item.name=item;
            p.Chat=taken ? new[]{top,bottom} : new BjxLoginText[0];

            return p;
        };
        Action<Action<DungeonLootPage,DungeonLootPage>,int?,string> verify = (amend,expected,label) => {
            var before=page(false);
            var after=page(true);
            amend(before,after);
            after.SystemHeaders.UnionWith(after.Chat);
            after.ApplySystemPickup(before,item,click);
            Check(after.Rows[0].SystemQuantity==expected,"领取系统消息："+label);
        };
        verify((a,b)=>{},1,"宋泉真实换行及分隔点");
        verify((a,b)=>b.Chat=new[]{single},2,"同名完整单行");
        const string clearBox="秘境宝藏·通关宝箱";
        foreach(string scenario in new[]{"实景","库存不增","旧行变化","浮字不同","浮字不全","浮字冲突","其他箱","第二行未领"})
        {
            var before=page(false); var after=page(true);
            foreach(var p in new[]{before,after})
            {
                p.Boss=scenario=="其他箱" ? "芭德" : "通关宝箱";
                p.Rows[0].Item.name=clearBox;
                p.Rows.Insert(0,new DungeonLootRow{Item=new DungeonLootItem{name=clearBox,claimed=true},Held=1});
            }
            before.Rows[1].Held=null; after.Rows[1].Held=scenario=="库存不增"?1:2;
            if (scenario=="旧行变化") after.Rows[0].Held=2;
            if (scenario=="第二行未领") after.Rows[1].Item.claimed=false;
            after.Rows[1].ToastQuantity=scenario=="浮字不全"?(int?)null:scenario=="浮字不同"?2:1;
            if (scenario=="浮字冲突") after.Rows[1].EdgeToastQuantity=2;
            after.ApplySystemPickup(before,clearBox,click);
            Check(after.Rows[1].SameItemHeldGain==(scenario=="实景"?(int?)1:null),"终场同名两行各领一件，第二行核对库存和同名浮字 "+scenario);
        }
        foreach (string scene in new[]{"累计浮字","浮字已淡","边缘累计","浮字三件","没有新消息","旧消息","待领库存超前","旧行库存变动"})
        {
            var before=page(false);var after=page(true);
            foreach (var p in new[]{before,after})
            {
                p.Boss="通关宝箱";p.Character="橘子懒懒";
                p.Rows[0].Item.name=clearBox;
                p.Rows.Insert(0,new DungeonLootRow{Item=new DungeonLootItem{name=clearBox,claimed=true},Held=3});
            }
            before.Rows[1].Held=scene=="待领库存超前"?4:2;
            after.Rows[1].Held=4;
            if (scene=="旧行库存变动") after.Rows[0].Held=4;
            after.Rows[1].ToastQuantity=scene=="浮字已淡" || scene=="边缘累计"?(int?)null:scene=="浮字三件"?3:2;
            if (scene=="边缘累计") after.Rows[1].EdgeToastQuantity=2;
            var notice=line("系统[02:06:47]你获得：[秘境宝藏·",744,1018,350,28);
            after.Chat=new[]{notice,line("通关宝箱]x1",740,1040,134,32)};
            if (scene!="没有新消息") after.SystemHeaders.Add(notice);
            if (scene=="旧消息") before.Chat=after.Chat;
            after.ApplySystemPickup(before,clearBox,click);
            int? result=after.Rows[1].QuantityAfterClick(before.Rows[1],true,true,null);
            bool proven=scene=="累计浮字" || scene=="浮字已淡" || scene=="边缘累计";
            Check(result==(proven?(int?)1:null),"同名通关箱只计算第二次点击的数量 "+scene);
        }
        var plain = page(true);
        plain.ApplySystemPickup(page(false),item,click);
        Check(!plain.Rows[0].SystemQuantity.HasValue,"普通频道转述同样的句子");
        var edge = page(true);
        edge.Rows[0].EdgeToastQuantity=1;
        edge.ApplySystemPickup(page(false),item,click);
        Check(edge.Rows[0].ToastQuantity==1,"领取后同名长浮字延伸至窗口左缘");
        var stale = page(false);
        stale.Rows[0].EdgeToastQuantity=1;
        edge.Rows[0].ToastQuantity=null;
        edge.ApplySystemPickup(stale,item,click);
        Check(!edge.Rows[0].ToastQuantity.HasValue,"领取前已有同名长浮字");
        verify((a,b)=>a.Chat=new[]{top,bottom},null,"同秒旧消息");
        verify((a,b)=>b.Chat=new[]{top,bottom,single},null,"两次消息归属不明");
        verify((a,b)=>b.Chat=new[]{top,bottom,bottom},null,"相邻行重复");
        verify((a,b)=>b.Chat=new[]{top,line("首饰·洛阳]×1",738,1040,155,34)},null,"物品不同");
        verify((a,b)=>b.Chat=new[]{top,line("武器·洛阳]×1",738,986,155,34)},null,"相邻关系倒置");
        verify((a,b)=>b.Chat=new[]{line("世界[02:06:47]你获得：[探幽宝藏",744,1018,358,28),bottom},null,"其他频道");
        verify((a,b)=>b.Chat=new[]{line("系统[02:06:46]你获得：[探幽宝藏",744,1018,358,28),bottom},null,"点击前一秒");
        verify((a,b)=>b.Chat=new[]{line("系统[02:06:49]你获得：[探幽宝藏",744,1018,358,28),bottom},null,"画面之后的时间");
        verify((a,b)=>a.CapturedAt=click.AddSeconds(-9),null,"过期的点击前画面");
        verify((a,b)=>b.CapturedAt=click.AddSeconds(9),null,"过期的点击后画面");
        verify((a,b)=>a.Rows[0].Take=null,null,"点击前没有可领物品");
        verify((a,b)=>b.Rows[0].Item.claimed=null,null,"点击后状态不明");
        verify((a,b)=>b.Character="其他人",null,"角色变化");
        verify((a,b)=>b.Boss="其他首领",null,"首领变化");
        verify((a,b)=>b.Chest.Window=88,null,"窗口变化");
        verify((a,b)=>b.Complete=false,null,"物品页不完整");
        verify((a,b)=>b.Personal=false,null,"其他拾取方式");
        Console.WriteLine("PASS 同窗同人同首领个人拾取系统消息，换行、旧消息和错配反例");
    }

    private sealed class SoloListUi : IBjxDungeonLootUi
    {
        internal bool Panel,Bottom,Unreadable;
        internal int EmptyAuctionFrames;
        private int hiddenAfterClose;
        internal bool[] Taken={false,false};
        internal readonly List<int> Picked=new List<int>();
        public bool Cancelled { get { return false; } }
        public void ExpectPickup(string name) {}
        public void Delay(int ms) {}
        internal void Scroll(bool down) { Bottom=down; }
        public void Click(BjxLoginText t)
        {
            if (t.Text=="锤") Panel=true;
            else if (t.Text=="关") { Panel=false; hiddenAfterClose=2; }
            else if (t.Text=="自由拾取" && Panel && !Bottom && !Taken[t.Y])
            { Taken[t.Y]=true; Picked.Add(t.Y); }
            else throw new Exception("意外的个人拾取操作 "+t.Text);
        }
        public DungeonLootPage ReadLoot(string role,string owner)
        {
            if (!Panel && hiddenAfterClose > 0) { hiddenAfterClose--; return new DungeonLootPage(); }
            if (!Panel) return new DungeonLootPage{Open=new BjxLoginText{Text="锤"}};
            if (EmptyAuctionFrames > 0)
            {
                EmptyAuctionFrames--;
                return new DungeonLootPage{OnlyEmptyAuction=true,Close=new BjxLoginText{Text="关",Window=9}};
            }
            var h=new BjxLoginText{Text=Bottom?"芭德宝箱":"通关宝箱",Y=130};
            var p=new DungeonLootPage{Personal=true,Complete=true,Expanded=true,Close=new BjxLoginText{Text="关"},
                Headers=new[]{h}, ListAnchors=new[]{h}, HasFree=!Bottom && Taken.Any(t=>!t)};
            if (DungeonLootPage.SourceForTitle(h.Text)!=owner) return p;
            p.Chest=h;
            if (Bottom) p.Rows.Add(new DungeonLootRow{Item=new DungeonLootItem{name="金钱",unit="金",quantity=10,claimed=true}});
            else for (int i=0;i<2;i++)
                p.Rows.Add(new DungeonLootRow{Item=new DungeonLootItem{name="秘境宝藏·通关宝箱",unit="件",quantity=1,
                    claimed=Unreadable && i==1?(bool?)null:Taken[i]},Take=Taken[i] || Unreadable && i==1?null:new BjxLoginText{Text="自由拾取",Y=i}});
            return p;
        }
    }

    private static void CheckMinimapTeamLoot(string cropPath)
    {
        var frame=new BjxLoginFrame {Window=1};
        using(var samples=new System.Drawing.Bitmap(cropPath))
        using(var hud=new System.Drawing.Bitmap(1920,1080))
        using(var g=System.Drawing.Graphics.FromImage(hud))
            for(int row=0;row<=3;row++)
            {
                using(var strip=samples.Clone(new System.Drawing.Rectangle(0,40*Math.Min(row,2),110,40),samples.PixelFormat))
                    g.DrawImageUnscaled(strip,1585,145);
                if (row==3)
                    for(int layout=0;layout<2;layout++)
                        using(var icon=samples.Clone(new System.Drawing.Rectangle(layout==0?60:10,40*layout,40,40),samples.PixelFormat))
                            g.DrawImageUnscaled(icon,layout==0?1645:1595,145);
                var entry=DungeonLootPage.Read(hud,frame,"骆耀阳").Open;
                Check(row<2 ? entry!=null && entry.X+entry.Width/2==(row==0?1664:1614) : entry==null,
                    "只点实拍小地图上唯一的团队掉落锤，排除相邻奇遇图标和重复目标："+row);
            }
    }

    private static void CheckSoloSweep()
    {
        var clear = new SoloListUi { EmptyAuctionFrames=2 };
        Check(DungeonLootReader.InspectPersonal(clear,"测试",clear.Scroll,()=>true).Empty && !clear.Panel,
            "本场个人回执齐全且两帧显示无分类空列表，关页后才完成复查");
        var unproven = new SoloListUi { EmptyAuctionFrames=2 };
        bool refused=false;
        try { DungeonLootReader.InspectPersonal(unproven,"测试",unproven.Scroll,()=>false); }
        catch (InvalidOperationException) { refused=true; }
        Check(refused, "只有暂无待拍物品不能证明个人物品已领");
        foreach (bool unreadable in new[]{false,true})
        {
            var ui=new SoloListUi{Unreadable=unreadable,Bottom=true};
            var receipts=new Dictionary<string,DungeonLootBoss>();
            // Last night's two same-name free rows live under 通关宝箱, independently of 芭德宝箱.
            receipts["通关宝箱"]=new DungeonLootBoss{boss="通关宝箱",dungeon="一之窟",status="verified",chest_cleared=true,
                items=Enumerable.Range(0,2).Select(i=>new DungeonLootItem{name="秘境宝藏·通关宝箱",claimed=true,unit="件",quantity=1}).ToList()};
            Action<string,Action,Action> collect=(owner,picked,clean)=>{
                DungeonLootBoss old; receipts.TryGetValue(owner,out old);
                DungeonLootReader.Collect(ui,"无花空折","一之窟",owner,r=>receipts[owner]=r,old,true,picked,ui.Scroll,clean);
            };
            bool finished=false;
            try { finished=DungeonLootReader.SweepPersonal(ui,"无花空折",ui.Scroll,collect,x=>{}); }
            catch (InvalidOperationException) { if (!unreadable) throw; }
            Check(finished!=unreadable && ui.Picked.SequenceEqual(unreadable?new[]{0}:new[]{0,1}),"跨页逐行自由拾取，未知行留本");
            if (finished)
                Check(!DungeonLootReader.SweepPersonal(ui,"无花空折",ui.Scroll,collect,x=>{}) && ui.Picked.Count==2 &&
                    receipts["通关宝箱"].items.Sum(i=>i.quantity)==2,"再次核对不重复拾取或计量");
        }
        Console.WriteLine("PASS 单人自由拾取整表、两行同名通关奖励、旧回执纠正、跨页复核及失败留本");
    }

    private static void CheckEmptyAuction(string work)
    {
        using (var image = new Bitmap(1920,1080))
        {
            var f = new BjxLoginFrame { Window=7 };
            Action<string,int,int,int,int> add=(s,x,y,w,h)=>f.Texts.Add(new BjxLoginText{Window=7,Text=s,X=x,Y=y,Width=w,Height=h});
            add("掉落列表",1234,19,146,42);
            add("暂无待拍物品",1412,690,190,48);
            Check(DungeonLootPage.Read(image,f,"芭德").OnlyEmptyAuction,"真实终场无页签的空面板");
            add("自由拾取",1660,425,100,36);
            Check(!DungeonLootPage.Read(image,f,"芭德").OnlyEmptyAuction,"仍有自由拾取行不可判空");
            f.Texts.RemoveAt(2);
            add("竞拍",1820,115,60,35);
            Check(!DungeonLootPage.Read(image,f,"芭德").OnlyEmptyAuction,"有其他分类页签的空拍卖页不可采纳");
            f.Texts.RemoveAt(2);
            add("通关进度9/9",90,170,182,38);
            add("寻路至下个目标点",100,220,228,38);
            add("祖银",224,23,44,22); add("61256/61256",178,51,138,20); add("50",134,75,24,16);
            Check(DungeonLootPage.CloseAtCaveProgress(f,"祖银")!=null && DungeonLootPage.CloseAtCaveProgress(f,"其他")==null,"已有列表须核对当前角色头像和全通进度");
            f.Texts[2].Text="通关进度8/9";
            Check(DungeonLootPage.CloseAtCaveProgress(f,"祖银")==null,"未全通且无具名宝箱，不收起掉落列表");
            add("骆耀阳宝箱",1252,122,181,38);
            Check(DungeonLootPage.CloseAtCaveProgress(f,"祖银")!=null && DungeonLootPage.CloseAtCaveProgress(f,"其他")==null,"中途重启只在本人的九关副本和具名宝箱列表收窗");
        }
        var trip=new DungeonTrip();
        foreach (var name in new[]{"芭德","通关宝箱"})
        {
            var receipt=new DungeonLootBoss{boss=name,dungeon="一之窟",chest_cleared=true,personal_sweep=name=="通关宝箱",status="partial",
                items=new List<DungeonLootItem>{new DungeonLootItem{name="物品",claimed=true,unit="件"}}};
            trip.SaveLoot(work,11,7,"测试",receipt);
            Check(trip.FinalCaveLootClaimed("一之窟")==(name=="通关宝箱"),"须有两个本场具名拾取回执");
        }
        trip.RecordedLoot("一之窟","通关宝箱").items[0].claimed=null;
        Check(!trip.FinalCaveLootClaimed("一之窟") && !trip.FinalCaveLootClaimed("其他"),"任何未领行或其他副本均不能证明个人列表已清");
    }

    private static int Main(string[] args)
    {
        try
        {
            var crop = args.Length > 2 ? args[2] : System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "minimap-team-loot.png");
            if (!String.IsNullOrEmpty(crop)) CheckMinimapTeamLoot(crop);
            CheckSoloSweep();
            CheckEmptyAuction(args[0]);
            SystemPickupCases();
            Flow(args[0]);
            if (args.Length > 1 && !String.IsNullOrEmpty(args[1])) Replay(args[1]);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }
    }
}

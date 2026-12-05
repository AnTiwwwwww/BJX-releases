using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

internal static class WeeklyTaijiReplay
{
    private static readonly JavaScriptSerializer Json=new JavaScriptSerializer {MaxJsonLength=16*1024*1024};
    private static readonly Dictionary<string,BjxTenSoloFrame> Frames=new Dictionary<string,BjxTenSoloFrame>();
    private static int checks;
    // A captured frame advances only when the production flow emits the expected input.
    private sealed class FramesUi : IBjxDungeonEncounterUi
    {
        internal BjxTenSoloFrame Frame;
        internal Action Tick;
        internal readonly Queue<KeyValuePair<string,BjxTenSoloFrame>> Steps=new Queue<KeyValuePair<string,BjxTenSoloFrame>>();
        public DateTime Now {get;private set;}
        public bool Cancelled {get{return false;}}
        public BjxTenSoloFrame Capture(){return Frame;}
        public void Delay(int ms){Now=Now.AddMilliseconds(ms); if (Tick!=null) Tick();}
        public void Log(string s){}
        internal void Then(string action,BjxTenSoloFrame next){Steps.Enqueue(new KeyValuePair<string,BjxTenSoloFrame>(action,next));}
        private void Input(string action)
        {
            if (Steps.Count==0 || Steps.Peek().Key!=action) throw new Exception("意外输入 "+action);
            Frame=Steps.Dequeue().Value;
        }
        public void Click(BjxLoginText b){Input(b.Text);}
        public void HoldMovementKey(char key,int ms){Input(key.ToString());}
        public void ExpectWalkingToast(bool enabled){}
        public void TapGameKey(char key){Input(key.ToString());}
        public void Jump(){throw new NotSupportedException();}
        public void Fill(BjxLoginText target,string value){throw new NotSupportedException();}
        public void ScrollRoster(bool down){throw new NotSupportedException();}
    }
    private static void Check(bool ok,string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS "+label);
        checks++;
    }

    private static IEnumerable<BjxLoginText> Words(object values)
    {
        foreach (Dictionary<string,object> w in (object[])values)
        {
            if (Convert.ToDouble(w["score"])<.70) continue;
            var b=((object[])w["box"]).Select(Convert.ToInt32).ToArray();
            yield return new BjxLoginText {Window=77,Text=(string)w["text"],X=b[0],Y=b[1],Width=b[2],Height=b[3]};
        }
    }

    private static void Read(Dictionary<string,object> row,string owner)
    {
        string name=(string)row["name"], kind=(string)row["kind"];
        var words=new BjxLoginFrame {Window=77};
        words.Texts.AddRange(Words(row["whole"]));
        using (var image=new Bitmap((string)row["image"]))
        {
            if (kind=="loot")
            {
                DungeonLootPage.AddPanelEvidence(words,Words(row["panel"]));
                if (!DungeonLootPage.ConfirmedForRole(words,"橘子獭獭") || DungeonLootPage.ConfirmedForRole(words,"五包橘子"))
                    throw new InvalidOperationException(name+" 掉落面板须与本次角色匹配");
                var loot=DungeonLootPage.Read(image,words,owner);
                if (name.EndsWith("-start") || name.EndsWith("-picked"))
                {
                    bool picked=name.EndsWith("-picked");
                    Check(loot.Personal && loot.Chest!=null && loot.Complete && loot.Rows.Count==2 &&
                        loot.Rows.All(r=>picked ? r.Item.claimed==true : r.Take!=null),name+" 当前箱主与两行领取状态");
                    Check(DungeonLootPage.Read(image,words,"马英俊").Chest==null,name+" 战斗目标不能冒充箱主");
                    if (picked)
                    {
                        var trip=new DungeonTrip();
                        var receipt=new DungeonLootBoss {dungeon="太极宫",boss=owner,status="partial",chest_cleared=true,
                            items=loot.Rows.Select(r=>r.Item.Snapshot()).ToList()};
                        trip.SaveLoot(Path.Combine(Path.GetDirectoryName((string)row["image"]),"receipts"),23,77,"橘子獭獭",receipt);
                        trip.ClaimedStage=new DungeonTrip.PendingChest {character="橘子獭獭",dungeon="太极宫",cleared=1,boss=owner};
                        Check(trip.CanConfirmEmptyList("橘子獭獭","太极宫",1) && !trip.CanConfirmEmptyList("其他角色","太极宫",1) &&
                            !trip.CanConfirmEmptyList("橘子獭獭","太极宫",2),"空页回执须匹配本人、本次进度及所有已领行");
                        receipt.items[0].claimed=false;
                        Check(!trip.CanConfirmEmptyList("橘子獭獭","太极宫",1),"任一行未领完时保留副本");
                    }
                }
                else Check(loot.Close!=null && loot.OnlyEmptyAuction && !loot.Personal && !loot.HasFree,name+" 无个人标签的空列表");
                return;
            }
            string boss=kind=="menu"?"康疑":kind=="hou"?"侯青":"马英俊";
            var f=BjxTenSoloVision.Analyze(image,words,boss,kind=="menu"?5:6,true);
            if (name=="otter-taiji-track") Check(BjxTenSoloVision.WeeklyTravelSeconds(words)==660,"神行技能同框的 11m 冷却");
            if (BjxTenSoloVision.AtlasPanel(words))
            {
                f.AtlasPanelOpen=true;
                f.AtlasClose=BjxTenSoloVision.AtlasClose(words);
                BjxTenSoloVision.ReadTaijiMap(image,words,f);
            }
            if (f.TaijiMapOpen!=null) f.FirstRouteTerrain=BjxTenSoloVision.ReadFirstRouteTerrain(image);
            Frames[name]=f;
        }
    }

    private static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e.GetType().Name+" "+e.Message+"\n"+e.StackTrace); return 1; }
    }

    private static void Run(string[] args)
    {
        var pipeline=(Dictionary<string,object>)Json.DeserializeObject(File.ReadAllText(args[1]));
        var enter=(Dictionary<string,object>)((Dictionary<string,object>)pipeline["Weekly.taijigong.Enter"])["custom_action_param"];
        string owner=(string)((Dictionary<string,object>)enter["resume_chests"])["1"];
        var node=(Dictionary<string,object>)((Dictionary<string,object>)pipeline["Weekly.taijigong.MaYingjun"])["custom_action_param"];
        var spec=DungeonEncounter.Parse(node["encounter"]);
        Check(spec.TaijiFirst && spec.Boss=="马英俊" && owner==spec.ChestOwner,"周刷击杀与接续使用同一个结算箱名");
        var dispatch=(Dictionary<string,object>)((Dictionary<string,object>)pipeline["Weekly.Advance"])["custom_action_param"];
        var stages=(object[])dispatch["stages"];
        var trip=new DungeonTrip();
        Check(trip.NextWeeklyStage(stages,0)=="Weekly.Finish" && trip.NextWeeklyStage(stages,400)=="Weekly.huangxue.Enter" &&
            trip.NextWeeklyStage(stages,140,361)=="Weekly.leiyu.Enter","零额结束、大额顺序及 140 点含冷却的尾段");
        trip.WeeklyVisited.Add("Weekly.leiyu.Enter"); trip.WeeklyVisited.Add("Weekly.huangxue.Enter");
        Check(trip.NextWeeklyStage(stages,140)=="Weekly.damo.Enter","已尝试首领排除后回落到余晖");
        foreach (Dictionary<string,object> row in (object[])Json.DeserializeObject(File.ReadAllText(args[0]))) Read(row,owner);
        var gate=Frames["otter-taiji-track"];
        var map=Frames["otter-taiji-map"];
        var pin=Frames["otter-taiji-first"];
        Check(map.AtlasDungeon=="太极宫" && map.XingMarker!=null && map.XingAutoPath==null,"未选标记时只允许选定首关图标");
        Check(pin.AtlasDungeon=="太极宫" && pin.XingAutoPath!=null,"选中 1-邢廷恩后才允许自动寻路");
        Check(gate.TaijiMapOpen!=null && gate.Character=="橘子獭獭" && gate.FirstRouteTerrain!=null,"门前同角色、地形和地图入口");
        var stall=new BjxTenSoloTask.TaijiRouteStall();
        var now=DateTime.UtcNow;
        Check(!stall.Observe(gate,gate.Character,now) && !stall.Observe(gate,gate.Character,now.AddSeconds(5)) &&
            !stall.Observe(gate,gate.Character,now.AddSeconds(10)) && stall.Observe(gate,gate.Character,now.AddSeconds(15)),
            "按 0、5、10、15 秒重复门前原帧，仅第四帧触发");
        var mapUi=new FramesUi{Frame=gate};
        mapUi.Then(gate.TaijiMapOpen.Text,map); mapUi.Then(map.XingMarker.Text,pin); mapUi.Then(pin.XingAutoPath.Text,Frames["otter-taiji-walk"]);
        BjxTenSoloTask.FollowXingMarker(mapUi,gate,gate.Character);
        Check(mapUi.Steps.Count==0,"原帧依次驱动开图、选标记、点寻路、返回原角色 0/6");
        var wrongMap=new FramesUi{Frame=gate};
        var other=new BjxTenSoloFrame {AtlasPanelOpen=true,AtlasDungeon="一之窟",AtlasClose=map.AtlasClose};
        wrongMap.Then(gate.TaijiMapOpen.Text,other); wrongMap.Then(other.AtlasClose.Text,gate);
        bool rejected=false;
        try { BjxTenSoloTask.FollowXingMarker(wrongMap,gate,gate.Character); }
        catch (InvalidOperationException) { rejected=true; }
        Check(rejected && wrongMap.Steps.Count==0,"错误地图只关闭，不下达移动指令");
        Check(!stall.Observe(gate,"其他角色",now.AddSeconds(16)) && !stall.Observe(gate,gate.Character,now.AddSeconds(17)) &&
            !stall.Observe(Frames["otter-taiji-near"],gate.Character,now.AddSeconds(35)),"换人或前进后的画面不触发");
        var before=Frames["otter-hou-at-liang"]; var dialogue=Frames["otter-hou-liang3"];
        var start=Frames["otter-hou-start3"]; var center=Frames["otter-hou-mid3"];
        var far=Frames["otter-hou-mid"]; var target=Frames["otter-hou-target3"];
        Check(before.LiangTalk!=null && dialogue.LiangStart!=null && before.LiangStart==null,"梁天火 F 与专属对话分开核实");
        Check(start.HouAhead && start.LiangDistance==2 && center.LiangDistance==11 && center.LiangTalk==null &&
            far.LiangDistance==15,"开战朝向、成功停步与走过头的原图");
        Check(target.BossBar!=null && target.BossDistance==6 && target.BossHealth<target.BossMaximum &&
            Frames["otter-hou-target2"].BossDistance==10 && Frames["otter-hou-midfight-cleared"].BossesDefeated==3,
            "侯青成功六尺、失败十尺与 3/6（读取 "+target.BossDistance+"尺 "+target.BossHealth+"/"+target.BossMaximum+
                "，早停 "+Frames["otter-hou-target2"].BossDistance+"尺，进度 "+Frames["otter-hou-midfight-cleared"].BossesDefeated+"）");
        var houNode=(Dictionary<string,object>)((Dictionary<string,object>)pipeline["Weekly.taijigong.Houqing"])["custom_action_param"];
        var hou=DungeonEncounter.Parse(houNode["encounter"],"DungeonVictory");
        var houUi=new FramesUi{Frame=before};
        houUi.Then(before.LiangTalk.Text,dialogue); houUi.Then(dialogue.LiangStart.Text,start);
        houUi.Then("W",center);
        Check(center.SelectTarget!=null,"停步原帧上有选敌按钮");
        houUi.Then(center.SelectTarget.Text,target);
        Check(BjxTenSoloTask.AtlasHud(target,gate.Character,2,6) && target.PartyTab!=null &&
            target.MinimapLabels.Any(hou.Areas.Contains) && target.AssistantActive && !target.DifferentBossSelected,
            "选敌原帧的角色="+target.Character+"、进度="+target.BossesDefeated+"、出口="+(target.DungeonExit!=null)+
            "、寻路="+(target.PathToNext!=null)+"、地名="+String.Join("/",target.MinimapLabels)+"、助手="+target.AssistantActive);
        if (target.Engage!=null) houUi.Then(target.Engage.Text,Frames["otter-hou-command3"]);
        var fight=BjxTenSoloTask.EnterHouArena(houUi,hou,gate.Character,before);
        Check(houUi.Steps.Count==0 && fight.BossDistance<=8 && fight.AssistantActive,"从 NPC 到助手已启用、近距具名掉血的回放");
        var covered=Frames["five-kang-infight"]; var cleared=Frames["five-kang-endcheck"];
        Check(covered.Character=="五包橘子" && covered.CombatMenuClose!=null && covered.MenuProgress==0 &&
            covered.BossBar!=null && covered.BossHealth<covered.BossMaximum && cleared.CombatMenuClose!=null &&
            cleared.MenuProgress==1 && !cleared.BossesDefeated.HasValue,"菜单内实名掉血与进度，判胜须回到秘境 HUD");
        var world=Frames["five-kang-world"];
        var kang=new DungeonEncounter {Operation="DungeonVictory",Boss="康疑",Areas=new[]{"荒血路"},Cleared=0,Total=5,CombatSeconds=30};
        foreach (bool sameBoss in new[]{true,false})
        {
            var opening=new BjxTenSoloFrame {Character=covered.Character,PlayerHealth=covered.PlayerHealth,MinimapLabels=kang.Areas,
                BossesDefeated=0,PartyTab=world.PartyTab,PathToNext=world.PathToNext,DungeonExit=world.DungeonExit,
                BossBar=covered.BossBar,BossHealth=covered.BossMaximum,BossMaximum=covered.BossMaximum};
            var battle=new FramesUi {Frame=opening};
            battle.Tick=()=>{ battle.Frame=covered; battle.Tick=null; };
            battle.Then(covered.CombatMenuClose.Text,world);
            covered.DifferentBossSelected=!sameBoss;
            bool victory=false;
            try { BjxTenSoloTask.RunEncounter(battle,kang,covered.Character,s=>victory=true); }
            catch (InvalidOperationException) { if (sameBoss) throw; }
            Check(battle.Steps.Count==0 && victory==sameBoss,sameBoss?"菜单原帧掉血，回到本人 1/5 后判胜":"目标相冲突时 1/5 不能单独判胜");
        }
        foreach (int balance in new[]{0,140})
        {
            var probe=new FramesUi{Frame=world};
            var bag=new BjxTenSoloFrame {DetailVisible=true,WeeklyRemaining=balance,BagClose=new BjxLoginText {Text="关闭背包"}};
            probe.Then(world.TrackingMenu.Text,cleared);
            probe.Then(cleared.MenuBag.Text,bag);
            probe.Then(bag.BagClose.Text,cleared);
            probe.Then(cleared.CombatMenuClose.Text,world);
            Check(BjxTenSoloTask.ReadInstanceTailQuota(probe,world.Character,kang)==balance && probe.Steps.Count==0,
                "本内菜单原帧与模拟背包 "+balance+"，关包后回到原角色原进度");
        }
        Console.WriteLine(checks+" checks; "+(Frames.Count+4)+" original captures");
    }
}

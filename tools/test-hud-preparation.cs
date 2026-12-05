using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Web.Script.Serialization;

internal static class PreparationTests
{
    private static int checks;
    private static void Check(bool ok,string message)
    {
        if (!ok) throw new Exception(message);
        checks++;
    }
    private static BjxLoginText Add(BjxLoginFrame f,string text,int x,int y,int w,int h)
    {
        var word=new BjxLoginText { Window=f.Window, Text=text, X=x, Y=y, Width=w, Height=h };
        f.Texts.Add(word);
        return word;
    }
    public static void Main(string[] args)
    {
        string fixtures=args[0];
        foreach (string name in new[]{"combat","world","menu"})
        using (var crop=new Bitmap(Path.Combine(fixtures,name+"-chat.png")))
            Check(BjxHudPreparation.ChatArrow((x,y)=>crop.GetPixel(x-1102,y-1045))==BjxChatArrow.Down,name+" down arrow");
        using (var crop=new Bitmap(Path.Combine(fixtures,"combat-chat.png")))
            Check(BjxHudPreparation.ChatArrow((x,y)=>crop.GetPixel(x-1102,2122-y-1045))==BjxChatArrow.Up,"reversed arrow");
        Check(BjxHudPreparation.ChatArrow((x,y)=>Color.White)==BjxChatArrow.Unknown,"bright scene");
        Check(BjxHudPreparation.ChatArrow((x,y)=>Color.Black)==BjxChatArrow.Unknown,"no control");
        var f=new BjxLoginFrame {Window=7};
        Add(f,"世界[18:38:22]进入游戏",739,930,362,28);
        Add(f,"武学",743,961,80,25);
        Add(f,"系统[18:38:26]你获得：【测试物品】×2",738,1003,395,27);
        var real=Add(f,"菜单",1840,65,60,30);
        f.SeparateChatRows(false);
        Check(f.Texts.SequenceEqual(new[]{real}) && f.ChatRows.Count==3 && !f.Has("进入游戏|武学"),"channel keywords removed, raw receipt retained");
        var panel=new BjxLoginFrame {Window=7};
        Add(panel,"个人匹配",1450,955,130,45); Add(panel,"绝境战场",40,54,140,50);
        Check(!BjxHudPreparation.OnSoloPanel(panel),"five-person or unrelated panel");
        Add(panel,"龙门绝境",1330,720,135,43);
        Check(BjxHudPreparation.OnSoloPanel(panel),"single-person panel");
        Add(panel,"取消匹配",1520,966,140,42);
        Check(!BjxHudPreparation.OnSoloPanel(panel),"queued");
        var styles=new BjxLoginFrame {Window=7};
        Add(styles,"武学",33,21,96,49); Add(styles,"无界武学",26,1019,181,44); Add(styles,"旗舰武学",281,1022,138,36);
        var dps=Add(styles,"分山劲·悟",57,361,132,32); Add(styles,"攻击",99,333,45,22);
        Add(styles,"铁骨衣",56,564,136,35); Add(styles,"防御",103,540,42,18);
        Add(styles,"幽罗引",57,770,134,32); Add(styles,"攻击",100,742,43,21);
        using (var image=new Bitmap(1920,1080))
        using (var styleCrop=new Bitmap(Path.Combine(fixtures,"martial-styles.png")))
        using (var tabs=new Bitmap(Path.Combine(fixtures,"martial-tabs.png")))
        {
            using (var g=Graphics.FromImage(image)) { g.DrawImageUnscaled(styleCrop,0,196); g.DrawImageUnscaled(tabs,0,983); }
            Check(BjxHudPreparation.MartialPage(styles) && !BjxHudPreparation.FlagshipEquipped(image),"both labels visible on actual lite page");
            Check(BjxHudPreparation.AttackStyle(styles,image,true)==null,"lite suffix, tank and locked attack");
            using (var g=Graphics.FromImage(image))
            {
                g.FillRectangle(Brushes.Black,192,989,49,37);
                g.DrawImage(tabs,new Rectangle(422,989,49,37),new Rectangle(192,6,49,37),GraphicsUnit.Pixel);
            }
            dps.Text="分山劲";
            Check(BjxHudPreparation.FlagshipEquipped(image) && BjxHudPreparation.AttackStyle(styles,image,true)==dps,
                "constructed flagship check with equipped attack");
            using (var g=Graphics.FromImage(image)) g.FillRectangle(Brushes.Black,dps.X,dps.Y,dps.Width,dps.Height);
            Check(BjxHudPreparation.AttackStyle(styles,image,true)==null && BjxHudPreparation.AttackStyle(styles,image,false)==dps,
                "attack available but unequipped");
        }
        var trip=new DungeonTrip();
        string temp=Path.GetTempPath();
        string trace;
        var output=Console.Out;
        using (var log=new StringWriter())
        {
            Console.SetOut(log);
            try
            {
                trip.BeginInstanceReport("回放角色","一之窟");
                trip.BeginInstanceReport("回放角色","一之窟");
                var chest=new DungeonLootBoss { dungeon="一之窟",boss="宋泉",status="partial",items=new List<DungeonLootItem>{
                    new DungeonLootItem { name="金",quantity=10,unit="金",claimed=true },
                    new DungeonLootItem { name="装备",quantity=null,unit="件",claimed=true },
                    new DungeonLootItem { name="装备",quantity=1,unit="件",claimed=false }
                }};
                trip.SaveLoot(temp,1,3,"回放角色",chest); trip.SaveLoot(temp,1,3,"回放角色",chest);
                trip.FinishInstanceReport(true); trip.FinishInstanceReport(true);
                trip.BeginInstanceReport("回放角色","一之窟"); trip.FinishInstanceReport(false);
            }
            finally { Console.SetOut(output); if (trip.LootReportPath!=null) File.Delete(trip.LootReportPath); }
            trace=log.ToString();
        }
        var json=new JavaScriptSerializer();
        var events=trace.Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries)
            .Select(line=>json.Deserialize<Dictionary<string,object>>(line.Substring("MAS_INSTANCE_REPORT ".Length))).ToArray();
        var done=events.Where(e=>(string)e["state"]!="open").ToArray();
        Check(done.Length==2 && !Equals(done[0]["id"],done[1]["id"]), "two runs, duplicate finish ignored");
        string body=(string)done[0]["text"];
        Check(body.Contains("金 ×10金") && !body.Contains("×20") && body.Contains("数量待核") && body.Contains("领取待核"),"claimed, duplicate and unknown loot quantities");
        Check(((string)done[1]["text"]).Contains("暂无已核实的掉落"),"second run starts with empty loot");
        if (args.Length==2)
        {
            var raw=json.Deserialize<HistoricalLoot>(File.ReadAllText(args[1]));
            var actual=new DungeonTrip();
            using (var log=new StringWriter())
            {
                Console.SetOut(log);
                try
                {
                    actual.BeginInstanceReport(raw.character,raw.dungeon);
                    foreach (var chest in raw.bosses) actual.SaveLoot(temp,1,3,raw.character,chest);
                    actual.FinishInstanceReport(true);
                }
                finally { Console.SetOut(output); if (actual.LootReportPath!=null) File.Delete(actual.LootReportPath); }
                var terminal=log.ToString().Split(new[]{"\r\n","\n"},StringSplitOptions.RemoveEmptyEntries)
                    .Select(line=>json.Deserialize<Dictionary<string,object>>(line.Substring("MAS_INSTANCE_REPORT ".Length)))
                    .Single(e=>(string)e["state"]=="finished");
                Console.WriteLine("历史回放 "+terminal["title"]+"（"+raw.bosses.Count+" 个宝箱） "+terminal["text"]);
            }
        }
        Console.WriteLine("PASS "+checks+" HUD, chat, match panel, martial evidence and dungeon report checks");
    }
    public sealed class HistoricalLoot
    {
        public string character { get; set; }
        public string dungeon { get; set; }
        public List<DungeonLootBoss> bosses { get; set; }
    }
}

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

internal enum BjxChatArrow { Unknown, Down, Up }

internal static class BjxHudPreparation
{
    internal static BjxChatArrow ChatArrow(Func<int,int,Color> pixel)
    {
        Func<int,int,bool> bright = (x,y) => {
            var c = pixel(x,y);
            return c.R >= 167 && c.G >= 185 && c.B >= 185 && Math.Abs(c.G-c.B) <= 32;
        };
        // Both diagonal strokes, their dark centre and the opposite empty corners.
        Func<bool,bool> arrow = down => {
            int strokes = 0, space = 0;
            for (int i = 0; i < 9; i++)
            {
                int y = down ? 1056+i : 1066-i;
                int dx = 8 - (i*7/8);
                if (bright(1125-dx,y) || bright(1126-dx,y)) strokes++;
                if (bright(1125+dx,y) || bright(1126+dx,y)) strokes++;
                if (i < 4 && !bright(1125,y)) space++;
                if (i >= 5 && !bright(1117,y) && !bright(1134,y)) space++;
            }
            return strokes >= 15 && space >= 6;
        };
        bool downArrow = arrow(true), upArrow = arrow(false);
        if (downArrow == upArrow) return BjxChatArrow.Unknown;
        return downArrow ? BjxChatArrow.Down : BjxChatArrow.Up;
    }

    internal static BjxLoginText Word(BjxLoginFrame f, string re, int l, int t, int r, int b)
    {
        return f.Find(re, w => w.Window == f.Window && w.X >= l && w.Y >= t &&
            w.Width > 0 && w.Height > 0 && w.X + w.Width <= r && w.Y + w.Height <= b);
    }
    internal static bool OnSoloPanel(BjxLoginFrame f)
    {
        return Word(f,"绝境战场",0,0,720,220) != null &&
            Word(f,"龙门绝境",1160,640,1900,960) != null &&
            Word(f,"^个人匹配$",1335,925,1865,1065) != null &&
            !f.Has("取消匹配|预计排队");
    }
    internal static bool MartialPage(BjxLoginFrame f)
    {
        return Word(f,"^武学$",0,0,170,90) != null && Word(f,"^无界武学$",0,990,245,1080) != null &&
            Word(f,"^旗舰武学$",240,990,500,1080) != null;
    }
    private static int Count(Bitmap image, int l, int t, int r, int b, Func<Color,bool> test)
    {
        int count = 0;
        for (int y=t; y<b; y+=2)
            for (int x=l; x<r; x+=2)
                if (test(image.GetPixel(x,y))) count++;
        return count;
    }
    internal static bool FlagshipEquipped(Bitmap image)
    {
        Func<Color,bool> green = c => c.G > 175 && c.G-c.R > 22 && c.G-c.B > 20;
        return Count(image,192,989,241,1026,green) < 5 && Count(image,408,989,480,1026,green) >= 22;
    }
    internal static BjxLoginText AttackStyle(BjxLoginFrame f, Bitmap image, bool equipped)
    {
        var styles = new List<BjxLoginText>();
        foreach (var badge in f.Texts.Where(w => w.Window == f.Window && (w.Text=="攻击" || w.Text=="输出") &&
            w.X>=70 && w.X+w.Width<=183 && w.Y>=170 && w.Y+w.Height<=915))
        {
            int middle=badge.Y+badge.Height/2;
            if (Count(image,75,middle-8,170,middle+9,c=>c.R>108 && c.R-c.G>34 && c.R-c.B>28) < 48) continue;
            var name = Word(f,@"^[\p{IsCJKUnifiedIdeographs}·・]{2,12}$",10,middle+12,239,middle+72);
            if (name==null || name.Text.Contains("·悟") || name.Text.EndsWith("・悟")) continue;
            if (equipped && Count(image,name.X,name.Y,name.X+name.Width,name.Y+name.Height,
                c=>c.R>185 && c.G>140 && c.R-c.B>70 && c.G-c.B>40) < 22) continue;
            styles.Add(name);
        }
        return equipped ? (styles.Count==1 ? styles[0] : null) : styles.OrderBy(w=>w.Y).FirstOrDefault();
    }
}

internal sealed partial class BjxMaaLoginUi
{
    private BjxChatArrow attemptedChatArrow;
    private bool ReadingRoyaleMartial;
    private BjxChatArrow ReadChatArrow(IntPtr image)
    {
        int channels=MaaImageBufferChannels(image);
        var pixels=MaaImageBufferGetRawData(image);
        if (pixels==IntPtr.Zero || channels!=3 && channels!=4) return BjxChatArrow.Unknown;
        return BjxHudPreparation.ChatArrow((x,y)=>{
            int i=(y*1920+x)*channels;
            return Color.FromArgb(Marshal.ReadByte(pixels,i+2),Marshal.ReadByte(pixels,i+1),Marshal.ReadByte(pixels,i));
        });
    }
    private bool AdjustChat(BjxLoginFrame f, BjxChatArrow arrow, bool afterClick)
    {
        bool loot = DungeonLootPage.HasTitle(f);
        bool receipt = ReadingDungeonLoot && loot && f.Texts.Any(w=>w.X>=1792 && w.Y>=96 && w.Y<183 &&
            (w.Text=="个人拾取" || w.Text=="个人"));
        bool hud = !loot && !f.GameMenu && !f.PromotionVisible && !f.PasswordDialog &&
            (f.Main && BjxHudPreparation.Word(f,"^菜单$",1823,45,1920,110)!=null || f.DungeonSystemMenu()!=null);
        var wanted = receipt ? BjxChatArrow.Up : hud ? BjxChatArrow.Down : BjxChatArrow.Unknown;
        if (afterClick)
        {
            if (arrow != attemptedChatArrow && (hud || receipt))
                Log(receipt ? "BJX 已展开聊天以核对系统拾取回执" : "BJX 已收起世界聊天");
            else Log("BJX 聊天箭头变化未核实，继续隔离频道文字");
            return false;
        }
        if (wanted==BjxChatArrow.Unknown || arrow!=wanted)
        {
            if (arrow!=attemptedChatArrow) attemptedChatArrow=BjxChatArrow.Unknown;
            return false;
        }
        if (attemptedChatArrow==arrow) return false;
        attemptedChatArrow=arrow;
        Click(new BjxLoginText { Text="聊天折叠箭头", X=1117, Y=1055, Width=18, Height=14, Window=f.Window });
        Delay(320);
        return true;
    }

    private BjxLoginFrame WaitHudPage(Func<BjxLoginFrame,bool> ready, string label, DateTime deadline)
    {
        while (Now < deadline)
        {
            var f=Capture();
            if (f.Window!=window.ToInt64()) throw new InvalidOperationException("吃鸡准备期间游戏窗口变化");
            if (ready(f)) return f;
            Delay(250);
        }
        throw new InvalidOperationException("吃鸡准备未核实"+label);
    }
    private void OpenMartial(DateTime deadline, string role)
    {
        var f=WaitHudPage(x=>IsRoleHud(x,role) || MartialMenu(x)!=null,"角色菜单",deadline);
        if (MartialMenu(f)==null)
        {
            Click(BjxHudPreparation.Word(f,"^菜单$",1823,45,1920,110));
            f=WaitHudPage(x=>MartialMenu(x)!=null,"菜单内的武学入口",deadline);
        }
        Click(MartialMenu(f));
    }
    private static BjxLoginText MartialMenu(BjxLoginFrame f)
    {
        return BjxHudPreparation.Word(f,"^角色$",1140,190,1380,447)!=null
            ? BjxHudPreparation.Word(f,"^武学$",1290,196,1520,447) : null;
    }
    private static BjxLoginText PortraitName(BjxLoginFrame f)
    {
        var upper=BjxHudPreparation.Word(f,@"^[\p{L}\p{N}·]{1,16}$",164,4,371,49);
        if (upper!=null && f.TopLeftHudCandidate) return upper;
        var health=BjxHudPreparation.Word(f,@"^\d{1,9}/[1-9]\d{0,8}$",868,1025,1083,1049);
        return health==null ? null : BjxHudPreparation.Word(f,@"^[\p{L}\p{N}·]{1,16}$",906,995,1043,1028);
    }
    private static bool IsRoleHud(BjxLoginFrame f,string role)
    {
        if (!f.Main || BjxHudPreparation.Word(f,"^菜单$",1823,45,1920,110)==null) return false;
        var who=PortraitName(f);
        return who!=null && (role==null || who.Text==role);
    }
    private string ReadOrEquipAttack(DateTime deadline, bool verifyOnly)
    {
        bool tabClicked=false, styleClicked=false, applied=false, confirmed=false;
        while (Now < deadline)
        {
            byte[] png;
            var f=CaptureWithPixels(out png);
            if (f.Window!=window.ToInt64() || png==null) throw new InvalidOperationException("武学准备期间窗口变化");
            var action=BjxHudPreparation.Word(f,"^(?:确定|确认|切换)$",875,550,1440,875);
            if (!verifyOnly && !confirmed && (tabClicked || styleClicked || applied) && action!=null &&
                f.Texts.Any(w=>w.X>=400 && w.X+w.Width<=1520 && w.Y>=225 && w.Y<700 &&
                Regex.IsMatch(w.Text,"(?:切换|启用|激活).*(?:心法|旗舰武学)|(?:心法|旗舰武学).*(?:切换|启用)")))
            { Click(action); confirmed=true; Delay(600); continue; }
            if (!BjxHudPreparation.MartialPage(f)) { Delay(250); continue; }
            using (var input=new MemoryStream(png,false))
            using (var pixels=new Bitmap(input))
            {
                bool flagship=BjxHudPreparation.FlagshipEquipped(pixels);
                var current=flagship ? BjxHudPreparation.AttackStyle(f,pixels,true) : null;
                var equip=BjxHudPreparation.Word(f,"^(?:启用旗舰武学|切换至旗舰武学|切换武学|切换心法|启用心法|激活心法|启用|激活|切换)$",300,130,1880,1060);
                if (current!=null && action==null && equip==null) return current.Text;
                if (verifyOnly) throw new InvalidOperationException("重开武学后未核实旗舰输出心法生效");
                if (!flagship && !tabClicked)
                {
                    Click(BjxHudPreparation.Word(f,"^旗舰武学$",240,990,500,1080));
                    tabClicked=true;
                }
                else
                {
                    var target=BjxHudPreparation.AttackStyle(f,pixels,false);
                    if (target!=null && !styleClicked) { Click(target); styleClicked=true; }
                    else if (equip!=null && !applied) { Click(equip); applied=true; }
                }
            }
            Delay(450);
        }
        throw new InvalidOperationException("未核实旗舰武学绿勾和已启用的攻击心法");
    }
    internal void PrepareRoyaleOutput(DateTime deadline)
    {
        var panel=Capture();
        if (!BjxHudPreparation.OnSoloPanel(panel)) throw new InvalidOperationException("吃鸡心法检查需要可提交的个人匹配页");
        Escape();
        var hud=WaitHudPage(f=>IsRoleHud(f,null),"本人主界面",deadline);
        string role=PortraitName(hud).Text;
        ReadingRoyaleMartial=true;
        OpenMartial(deadline,role);
        string selected=ReadOrEquipAttack(deadline,false);
        Escape();
        OpenMartial(deadline,role);
        string equipped=ReadOrEquipAttack(deadline,true);
        ReadingRoyaleMartial=false;
        if (selected!=equipped) throw new InvalidOperationException("重开武学后攻击心法名称发生变化");
        Escape();
        var back=WaitHudPage(f=>MartialMenu(f)!=null || IsRoleHud(f,role),"武学返回页",deadline);
        if (MartialMenu(back)!=null) Escape();
        WaitHudPage(f=>IsRoleHud(f,role),"同一角色的主界面",deadline);
        Log("BJX "+role+" 吃鸡前已复核旗舰输出心法「"+equipped+"」");
        Guard(true);
        try
        {
            if (MaaControllerWait(controller,MaaControllerPostKeyDown(controller,162))!=3000) throw new InvalidOperationException("打开绝境时 Ctrl 未按下");
            PressGameKey(76,"无法打开绝境战场");
        }
        finally
        {
            if (MaaControllerWait(controller,MaaControllerPostKeyUp(controller,162))!=3000) throw new InvalidOperationException("打开绝境时 Ctrl 未释放");
        }
        var reopened=WaitHudPage(f=>BjxHudPreparation.OnSoloPanel(f) || BjxHudPreparation.Word(f,"绝境战场",0,0,720,220)!=null &&
            BjxHudPreparation.Word(f,"^单人模式$",0,365,280,485)!=null && !f.Has("取消匹配|预计排队"),"绝境战场",deadline);
        if (!BjxHudPreparation.OnSoloPanel(reopened)) Click(BjxHudPreparation.Word(reopened,"^单人模式$",0,365,280,485));
        WaitHudPage(BjxHudPreparation.OnSoloPanel,"可提交的单人匹配页",deadline);
    }
}

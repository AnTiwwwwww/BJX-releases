using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed class BjxShortcutSetting
{
    internal string Name;
    internal bool Selected;
    internal BjxLoginText Button;
}

internal sealed partial class BjxTenSoloFrame
{
    internal BjxLoginText ShortcutSchemeList, CompanionSchemeChoice;
    internal bool CompanionScheme;
    internal BjxShortcutSetting[] ShortcutSettings = new BjxShortcutSetting[0];
    internal bool ShortcutPanelVisible, ShortcutEditorVisible;
    internal bool AllShortcutSlotsExcludeWalk;
    internal BjxLoginText ShortcutSwitch, ShortcutPanelEntry, CloseShortcutPanel, BackFromShortcutEditor;
    internal BjxLoginText PanelSummon, PanelEngage, AutoWalk, Walking, WalkingStopped;
}

internal interface IBjxShortcutScroll { void ScrollShortcutSettings(bool down); }

internal static partial class BjxTenSoloTask
{
    private static BjxTenSoloFrame OpenLeiyuShortcutPanel(IBjxTenSoloUi ui, BjxTenSoloFrame instance, string character)
    {
        if (instance.ShortcutPanelEntry != null)
        {
            ui.Click(instance.ShortcutPanelEntry);
            BjxTenSoloFrame panel = WaitFor(ui, frame => frame.CloseShortcutPanel != null && frame.Character == character);
            if (panel != null) return panel;
        }
        BjxTenSoloFrame hud = WaitFor(ui, frame => frame.ShortcutSwitch != null && frame.Character == character);
        if (hud == null) return null;
        ui.Click(hud.ShortcutSwitch);
        BjxTenSoloFrame editor = WaitFor(ui, frame => frame.BackFromShortcutEditor != null && frame.Character == character);
        if (editor == null) return null;
        ui.Click(editor.BackFromShortcutEditor);
        return WaitFor(ui, frame => frame.CloseShortcutPanel != null && frame.Character == character);
    }

    private static void CloseLeiyuShortcutPanel(IBjxTenSoloUi ui, string character)
    {
        BjxTenSoloFrame frame = WaitFor(ui, observed => observed.Character == character &&
            (observed.PlayerDead || observed.DungeonExit != null || observed.CloseShortcutPanel != null || observed.BackFromShortcutEditor != null));
        if (frame == null || frame.PlayerDead) return;
        if (frame.BackFromShortcutEditor != null)
        {
            ui.Click(frame.BackFromShortcutEditor);
            frame = WaitFor(ui, observed => observed.Character == character && (observed.PlayerDead || observed.CloseShortcutPanel != null));
        }
        if (frame != null && !frame.PlayerDead && frame.CloseShortcutPanel != null) ui.Click(frame.CloseShortcutPanel);
    }
}

internal static partial class BjxTenSoloVision
{
    private static readonly Regex ShortcutEditorTitle = new Regex(@"\A侠客快捷\s*[(（]应对侠客玩法[)）]\z");
    private static readonly Regex ShortcutEditorHint = new Regex(@"\A点击可配置快捷或取消快捷\s*[,，]\s*最多配置\s*3\s*个[。.]?\z");
    private static readonly Regex ShortcutCardRow = new Regex(@"\A召请侠客\s*侠客跟随\s*侠客开战\s*侠客攻击\s*侠客停留\z");

    private static bool IsHudShortcutLabel(string label)
    {
        return label == "开战" || label == "召请" || label == "跟随" || label == "行走";
    }

    internal static bool ThreeShortcutsExcludeWalk(BjxLoginFrame frame)
    {
        var occupied = new HashSet<string>();
        for (int slot = 0; slot < 3; slot++)
        {
            int y = 912 + slot * 56;
            var words = frame.Texts.Where(t => IsHudShortcutLabel(t.Text) &&
                Inside(frame, t, 7, y - 4, 85, Math.Min(1080, y + 59))).Take(2).ToArray();
            if (words.Length != 1 || words[0].Text == "行走" || !occupied.Add(words[0].Text)) return false;
        }
        return true;
    }

    internal static void RecheckHudSlots(BjxLoginFrame frame, Func<int,int,int,int,IEnumerable<BjxLoginText>> read,
        Action<int> enlarge)
    {
        for (int slot = 0; slot < 3; slot++)
        {
            int y = 912 + 56 * slot;
            Func<BjxLoginText,bool> inSlot = t => IsHudShortcutLabel(t.Text) && Inside(frame,t,7,y-4,85,y+59);
            if (frame.Texts.Any(inSlot)) continue;
            var words = read(8,y,70,56).Where(inSlot).ToArray();
            if (words.Length == 0)
                words = read(15,926 + 57 * slot,57,39).Where(inSlot).ToArray();
            if (words.Length == 1) frame.Texts.Add(words[0]);
            else if (words.Length == 0 && enlarge != null) enlarge(y + 18);
        }
    }

    internal static void RecheckShortcutCards(BjxLoginFrame words, Func<int,int,int,int,IEnumerable<BjxLoginText>> read)
    {
        if (Find(words, "快捷操作", 1211, 7, 1415, 90) == null ||
            Find(words, "编辑快捷指令", 1273, 978, 1547, 1066) == null ||
            Find(words, "主界面设置", 1590, 978, 1842, 1068) == null ||
            FindRaid(words, ShortcutCardRow, 1205, 231, 1918, 941) != null ||
            Find(words, "召请侠客", 1234, 231, 1358, 941) != null && Find(words, "侠客开战", 1498, 231, 1629, 941) != null) return;
        // A split row may place 开战 inside an OCR token covering several cards.
        // Locate the row first, since scrolling the drawer moves these controls.
        int[] centers = words.Texts.Where(t => Inside(words,t,1205,231,1918,941) &&
            (t.Text.Contains("召请侠客") || t.Text.Contains("侠客跟随") || t.Text.Contains("侠客开战") ||
             t.Text.Contains("侠客攻击") || t.Text.Contains("侠客停留"))).Select(t => t.Y + t.Height / 2).OrderBy(y => y).ToArray();
        if (centers.Length == 0 || centers[centers.Length-1] - centers[0] > 12) return;
        int top = centers[centers.Length / 2] - 28;
        foreach (var t in read(1210,top,690,56))
            if (t.Text == "召请侠客" && Inside(words,t,1234,top,1358,top+56) ||
                t.Text == "侠客开战" && Inside(words,t,1498,top,1629,top+56))
                ReplaceNearbyReading(words,t);
    }

    internal static BjxLoginText ShortcutSwitchButton(BjxLoginFrame words)
    {
        var labels=words.Texts.Where(t=>t.Text=="切换" && Inside(words,t,7,864,86,1080)).Take(2).ToArray();
        if (labels.Length!=1) return null;
        for (int slot=0;slot<=3;slot++)
        {
            int offset=56*slot;
            if (Inside(words,labels[0],7,864+offset,86,913+offset))
                return Point(words,"切换",40,870+offset);
        }
        return null;
    }

    private static void AnalyzeLeiyuHudShortcuts(BjxLoginFrame words, BjxTenSoloFrame result)
    {
        result.Summon = Find(words, "召请", 7, 908, 85, 1080);
        result.Engage = Find(words, "开战", 7, 908, 85, 1080);
        result.AutoWalk = Find(words, "行走", 7, 908, 85, 1080);
        result.AllShortcutSlotsExcludeWalk = result.AutoWalk == null && ThreeShortcutsExcludeWalk(words);
        result.Walking = WalkingToast(words, "已开启自动前进");
        result.WalkingStopped = WalkingToast(words, "已关闭自动前进");
        result.ShortcutPanelEntry = Point(words, "快捷操作", 1879, 162);
        result.ShortcutSwitch = ShortcutSwitchButton(words);
    }

    internal static BjxLoginText WalkingToast(BjxLoginFrame words, string expected)
    {
        // Consecutive combat messages can place the banner on either of two rows.
        var exact=Find(words,expected,800,245,1120,362);
        if (exact!=null || expected!="已开启自动前进") return exact;
        // The fading leading glyph can be missing in the immediate post-click banner.
        return Find(words,"开启自动前进",827,250,1082,356);
    }

    private static readonly Regex OtherShortcutScheme = new Regex(@"\A(?:常用快捷\s*[(（]应对主城和野外[)）]|竞技快捷\s*[(（]应对竞技类玩法[)）]|秘境快捷\s*[(（]应对秘境玩法[)）])\z");

    internal static BjxLoginText ShortcutPageBack(BjxLoginFrame words, string role)
    {
        if (!BjxLoginFlow.OwnPortraitMatches(words, role)) return null;
        var controls = new BjxTenSoloFrame();
        AnalyzeLeiyuShortcutPanel(null, words, controls);
        return controls.BackFromShortcutEditor ?? controls.CloseShortcutPanel;
    }

    private static void AnalyzeLeiyuShortcutPanel(Bitmap pixels,BjxLoginFrame words, BjxTenSoloFrame result)
    {
        result.CompanionScheme=FindRaid(words, ShortcutEditorTitle, 1213, 6, 1760, 84)!=null;
        result.ShortcutEditorVisible=result.CompanionScheme || FindRaid(words,OtherShortcutScheme,1213,6,1760,84)!=null;
        if (result.ShortcutEditorVisible)
        {
            if (FindRaid(words, ShortcutEditorHint, 1240, 979, 1880, 1075) != null)
            {
                result.BackFromShortcutEditor = Point(words, "退出侠客快捷设置", 1872, 37);
                result.ShortcutSchemeList=Point(words,"快捷方案列表",1772,38);
                result.CompanionSchemeChoice=FindRaid(words,ShortcutEditorTitle,1240,325,1798,410);
                if (pixels!=null && result.CompanionScheme && result.CompanionSchemeChoice==null)
                    result.ShortcutSettings=ReadShortcutSettings(pixels,words);
            }
            return;
        }
        result.ShortcutPanelVisible = Find(words, "快捷操作", 1211, 7, 1415, 90) != null;
        if (!result.ShortcutPanelVisible || Find(words, "编辑快捷指令", 1273, 978, 1547, 1066) == null ||
            Find(words, "主界面设置", 1590, 978, 1842, 1068) == null) return;
        result.CloseShortcutPanel = Point(words, "关闭快捷操作", 1870, 38);
        BjxLoginText row = FindRaid(words, ShortcutCardRow, 1205, 231, 1918, 941);
        BjxLoginText summon = Find(words, "召请侠客", 1234, 231, 1358, 941);
        BjxLoginText engage = Find(words, "侠客开战", 1498, 231, 1629, 941);
        if (row != null || summon != null) result.PanelSummon = Point(words, "召请侠客", 1298, (row ?? summon).Y - 42);
        if (row != null || engage != null) result.PanelEngage = Point(words, "侠客开战", 1560, (row ?? engage).Y - 42);
    }

    private static readonly string[][] EncounterShortcutRows = {
        new[] { "隐藏界面","镜头重置","阵营同模","经典轻功","阵营模式" },
        new[] { "自绝经脉","玩家显示","屏蔽NPC","战斗数据","焦点列表" },
        new[] { "切换走路","自动行走","垂钓","寻宝","套马" },
        new[] { "召请侠客","侠客跟随","侠客开战","侠客攻击","侠客停留" },
        new[] { "召唤宠物","宠物交互","外观预设","摆擂","暗器" }
    };

    internal static BjxShortcutSetting[] ReadShortcutSettings(Bitmap pixels,BjxLoginFrame words)
    {
        var settings=new List<BjxShortcutSetting>();
        if (pixels==null || pixels.Width!=1920 || pixels.Height!=1080) return settings.ToArray();
        var labels=words.Texts.Where(t=>Inside(words,t,1210,130,1908,963) && t.Height>=14 && t.Height<=49).ToArray();
        Action<string,int,int> add=(name,col,y)=>{
            if (y<222 || settings.Any(s=>s.Name==name)) return;
            var mark=ReadShortcutMark(pixels,col,y);
            if (mark.HasValue) settings.Add(new BjxShortcutSetting {
                Name=name,Selected=mark.Value,Button=Point(words,name,1298+132*col,y-54)
            });
        };
        foreach (var names in EncounterShortcutRows)
        {
            var left=labels.Where(t=>t.X<1390 && t.Text.Contains(names[0])).ToArray();
            if (left.Length!=1) continue;
            int y=left[0].Y+left[0].Height/2;
            string row=String.Concat(labels.Where(t=>Math.Abs(t.Y+t.Height/2-y)<=15)
                .OrderBy(t=>t.X).Select(t=>t.Text)).Replace(" ","");
            if (!names.Take(3).All(row.Contains)) continue;
            for (int col=0;col<names.Length;col++)
                if (row.Contains(names[col])) add(names[col],col,y);
        }
        // Other user-selected tiles use the same five columns. Require a complete
        // label in one tile and another label on the row before using its checkmark.
        foreach (var label in labels)
        {
            int x=label.X+label.Width/2, y=label.Y+label.Height/2;
            int col=(int)Math.Round((x-1298)/132.0);
            string name=label.Text.Replace(" ","");
            if (col<0 || col>4 || Math.Abs(x-(1298+132*col))>16 || label.Width>130 ||
                !Regex.IsMatch(name,@"\A[\p{L}]{2,8}\z") || name=="不可配置" ||
                name=="自动行走" || name=="侠客开战" || name=="召请侠客") continue;
            if (labels.Any(t=>Math.Abs(t.Y+t.Height/2-y)<=12 && Math.Abs(t.X+t.Width/2-x)>=110))
                add(name,col,y);
        }
        return settings.ToArray();
    }

    private static bool? ReadShortcutMark(Bitmap pixels,int col,int y)
    {
        int green=0;
        for (int py=y-92;py<=y-67;py+=2)
            for (int x=1324+132*col;x<=1350+132*col;x+=2)
            {
                Color pixel=pixels.GetPixel(x,py);
                if (pixel.G-pixel.R>=32 && pixel.G-pixel.B>=10 && pixel.G>=104) green++;
            }
        return green>45 ? (bool?)true : green<6 ? (bool?)false : null;
    }
}

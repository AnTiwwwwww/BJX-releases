using System;
using System.Drawing;
using System.Linq;
using System.Text.RegularExpressions;

internal sealed partial class BjxTenSoloFrame
{
    internal DungeonSushiCast SushiCast;
    internal bool SushiLowerMarker;
    internal bool SushiBossCasting;
}

internal interface IDungeonSushiProbe
{
    DungeonSushiCast ReadSushiProbe(string role);
}

// Read the active cast underneath the selected enemy's health, never the advance warnings at top right.
internal sealed class DungeonSushiCast
{
    internal const string Narrow = "沙葬腿", Broad = "狂沙噬骨掌", Knockback = "黄沙震荡";
    internal string Name;
    internal double Progress;
    internal decimal? Distance;
    internal bool AtFeet, Marked, JumpBound;
    internal DateTime ObservedAt;
    internal char Strafe;
    internal BjxLoginText Leap;

    internal DateTime ExtendProbeWindow(DateTime until, DateTime limit)
    {
        // A just-started four-second cast can cross the end of the three-second burst while its floor is still filling.
        double seconds=Name==Narrow ? 4 : 5;
        DateTime finish=ObservedAt.AddSeconds(seconds*(1-Progress)+.20);
        return finish<=until ? until : finish<limit ? finish : limit;
    }

    internal static DungeonSushiCast Read(Bitmap image, BjxLoginFrame words, string role, decimal? distance = null)
    {
        if (image == null || image.Width != 1920 || image.Height != 1080 || String.IsNullOrEmpty(role)) return null;
        var cast = ActiveLabel(words);
        double fraction;
        if (cast == null || !ReadBar(image, out fraction)) return null;
        var result = new DungeonSushiCast { Name = cast.Text, Progress = fraction, Distance = distance };
        if (cast.Text==Knockback)
        {
            result.AtFeet=ShockRingAtFeet(image,out result.Strafe);
            return result;
        }
        result.AtFeet = cast.Text == Broad ? BroadGroundAtFeet(image) : NarrowGroundAtFeet(image, distance, out result.Strafe);
        if (cast.Text == Broad)
        {
            result.Marked = words.Texts.Any(t => t.Window == words.Window &&
                (t.Text == role && t.X >= 945 && t.X + t.Width <= 1100 && t.Y >= 0 && t.Y + t.Height <= 47 ||
                 t.X >= 360 && t.X + t.Width <= 1550 && t.Y >= 150 && t.Y < 485 &&
                    (t.Text.Contains(role) || t.Text.Contains("你被")) &&
                    (t.Text.Contains(Broad) || t.Text.Contains("点名"))));
            var label = LeapLabel(words);
            result.JumpBound = HasSpaceBinding(words);
            if (label != null && LeapReady(image)) result.Leap = new BjxLoginText { Text = "扶摇", X = 1712, Y = 997,
                Width = 1, Height = 1, Window = words.Window };
        }
        return result;
    }

    internal static BjxLoginText LeapLabel(BjxLoginFrame words)
    {
        return words.Texts.FirstOrDefault(t => t.Window == words.Window && t.Text.StartsWith("扶摇", StringComparison.Ordinal) &&
            t.X >= 1630 && t.X + t.Width <= 1795 && t.Y >= 1008 && t.Y + t.Height <= 1065);
    }

    internal static bool HasSpaceBinding(BjxLoginFrame words)
    {
        return words.Texts.Any(t => t.Window == words.Window && t.Text.TrimStart('一','—','-').StartsWith("跳跃",StringComparison.Ordinal) &&
            t.Text.Contains("空格") && t.X >= 1435 && t.X+t.Width <= 1595 && t.Y >= 956 && t.Y+t.Height <= 1021);
    }

    internal static bool LowerMarkerNearBoss(BjxLoginFrame words, string boss)
    {
        return words.Texts.Any(m => m.Window==words.Window && m.X>=660 && m.X+m.Width<=1260 && m.Y>=400 && m.Y<=880 &&
            Regex.IsMatch(m.Text.Replace(" ",String.Empty),@"^[1-9]\d?(\.\d+)?尺低处$") &&
            words.Texts.Any(b => b.Window==words.Window && b.Text.StartsWith(boss,StringComparison.Ordinal) &&
                b.Text.Contains("尺") && Math.Abs(m.X-b.X)<=100 && Math.Abs(m.Y-b.Y)<=80));
    }

    internal static bool LeapReady(Bitmap image)
    {
        // The ready icon has a bright cyan halo. In cooldown its dial darkens and white seconds cover the figure.
        int cyan=0, white=0;
        for (int y=966; y<1012; y++)
            for (int x=1688; x<1738; x++) {
                var p=image.GetPixel(x,y);
                if (p.B>100 && p.B-p.R>40 && p.G-p.R>30) cyan++;
                if (x>=1692 && x<1733 && y>=984 && y<1008 &&
                    Math.Min(p.R,Math.Min(p.G,p.B))>210 && Math.Max(p.R,Math.Max(p.G,p.B))-Math.Min(p.R,Math.Min(p.G,p.B))<30) white++;
            }
        // The same lit icon contains 611 cyan pixels over the sand and 920 over a dark background.
        return cyan>=560 && white<50;
    }

    internal static BjxLoginText ActiveLabel(BjxLoginFrame words)
    {
        return words.Texts.FirstOrDefault(t => t.Window == words.Window && (t.Text == Narrow || t.Text == Broad || t.Text == Knockback) &&
            t.X >= 892 && t.X + t.Width <= 1095 && t.Y >= 73 && t.Y + t.Height <= 108);
    }

    internal static bool ReadBar(Bitmap image, out double fraction)
    {
        return ReadBar(x=>image.GetPixel(926+x,108),out fraction);
    }

    internal static bool ReadBar(Func<int,Color> at, out double fraction)
    {
        // The same 144 px grey fill and black track appear on every live boss cast in the default HUD.
        int fill = 0;
        fraction = 0;
        bool foundTrack = false;
        for (int x = 0; x < 144; x++)
        {
            var pixel = at(x);
            if (pixel.R <= 14 && pixel.G <= 14 && pixel.B <= 14) { foundTrack = true; continue; }
            if (foundTrack || pixel.R < 65 || Math.Abs(pixel.R-pixel.G) > 6 || Math.Abs(pixel.R-pixel.B) > 6) return false;
            fill++;
        }
        if (fill == 0 || !foundTrack) return false;
        fraction = fill / 144.0;
        return true;
    }

    private static bool Red(Bitmap image, int x, int y)
    {
        Color p = image.GetPixel(x,y);
        return p.R >= 96 && p.R - p.G >= 48 && p.R - p.B >= 60 && p.G > p.B - 12;
    }

    private static bool FloorPatch(Bitmap image, int x, int y)
    {
        int votes = 0;
        for (int dy = -6; dy <= 6; dy += 6)
            for (int dx = -6; dx <= 6; dx += 6)
                if (Red(image,x+dx,y+dy)) votes++;
        return votes >= 4;
    }

    private static int SideCoverage(Bitmap image, int direction)
    {
        int covered = 0;
        for (int x = 20; x <= 132; x += 16)
            for (int y = 595; y <= 637; y += 14)
                if (FloorPatch(image,960 + direction*x,y)) covered++;
        return covered;
    }

    private static bool BroadGroundAtFeet(Bitmap image)
    {
        // In the live melee stack the actor's boots land at (947,655); the text and character models cover the strip above.
        int rows=0;
        for (int y=649; y<=673; y+=12)
        {
            int covered=0;
            for (int x=887; x<=1007; x+=12)
                if (FloorPatch(image,x,y)) covered++;
            if (covered>=5 && (FloorPatch(image,935,y) || FloorPatch(image,947,y) || FloorPatch(image,959,y))) rows++;
        }
        return rows>=2;
    }

    private static bool ShockRim(Bitmap image, int x, int y)
    {
        Color c=image.GetPixel(x,y);
        return c.R>=125 && c.R-c.G>=80 && c.R-c.B>=85;
    }

    private static bool RimNear(Bitmap image, int x, int y)
    {
        for (int dx=-14; dx<=14; dx+=2) if (ShockRim(image,x+dx,y)) return true;
        return false;
    }

    // A close white arena edge spans several floor rows; isolated white effects and the golden target circle do not.
    private static int SideRoom(Bitmap image, int direction)
    {
        for (int offset=72; offset<490; offset+=12)
        {
            int rows=0;
            for (int y=580; y<=660; y+=20)
            {
                int white=0;
                for (int dx=-40; dx<=40; dx+=4)
                {
                    var p=image.GetPixel(960+direction*offset+dx,y);
                    if (Math.Min(p.R,Math.Min(p.G,p.B))>=178 && Math.Max(p.R,Math.Max(p.G,p.B))-Math.Min(p.R,Math.Min(p.G,p.B))<=25) white++;
                }
                if (white>=4) rows++;
            }
            if (rows>=4) return offset;
        }
        return 490;
    }

    private static bool ShockRingAtFeet(Bitmap image, out char toward)
    {
        toward='\0';
        var edges=new System.Collections.Generic.List<int>();
        int start=-1;
        for (int x=446; x<=1474; x+=2)
        {
            if (ShockRim(image,x,619)) { if (start<0) start=x; }
            else if (start>=0)
            {
                if (x-start<=22) edges.Add((x+start-2)/2);
                start=-1;
            }
        }
        foreach (int left in edges)
        foreach (int right in edges)
        {
            int width=right-left;
            if (width<315 || width>495 || left>966 || right<954) continue;
            int mid=(left+right)/2, rx=width/2, matched=0;
            foreach (int dy in new[]{-72,-48,48,72})
            {
                double ratio=dy/(rx*.50);
                int x=(int)Math.Round(rx*Math.Sqrt(1-ratio*ratio));
                if (RimNear(image,mid-x,619+dy) && RimNear(image,mid+x,619+dy)) matched++;
            }
            if (matched<3) continue;
            int leftRoom=SideRoom(image,-1), rightRoom=SideRoom(image,1);
            int toLeft=960-left, toRight=right-960;
            bool leftSafe=leftRoom>toLeft+45, rightSafe=rightRoom>toRight+45;
            if (!leftSafe && !rightSafe) return false;
            toward=leftSafe && (!rightSafe || toLeft<=toRight+8) ? 'A' : 'D';
            return true;
        }
        return false;
    }

    private struct GroundBand
    {
        internal int Left, Right;
    }

    // At melee distance the stack and the golden targeting ring can hide the red edge beside the feet.
    // Read both edges on three unobstructed rows lower on the floor, then project back to the feet.
    private static System.Collections.Generic.List<GroundBand> NarrowBands(Bitmap image, int fixedPixel, bool column=false)
    {
        var bands = new System.Collections.Generic.List<GroundBand>();
        int start = -1;
        int step = column ? 3 : 4;
        int end = column ? 868 : 1516;
        for (int along = column ? 385 : 476; along <= end; along += step)
        {
            int x = column ? fixedPixel : along, y = column ? along : fixedPixel;
            int reds = 0;
            for (int n = 0; n < 5; n++)
            {
                int dx = n == 0 ? -3 : n == 1 ? 3 : 0;
                int dy = n == 2 ? -3 : n == 3 ? 3 : 0;
                Color p = image.GetPixel(x + dx, y + dy);
                if (p.R-p.G >= 51 && p.R-p.G <= 112 && p.R-p.B >= 61 && p.G > p.B-12) reds++;
            }
            if (reds >= 3)
            {
                if (start < 0) start = along;
            }
            else if (start >= 0)
            {
                int width = along-start;
                if (width >= (column ? 42 : 110) && width <= (column ? 187 : 367))
                    bands.Add(new GroundBand {Left=start, Right=along-step});
                start = -1;
            }
        }
        return bands;
    }

    private static bool MeleeBandAtFeet(Bitmap image, out char strafe)
    {
        strafe = '\0';
        var top = NarrowBands(image,725);
        if (top.Count == 0) return false;
        var middle = NarrowBands(image,755);
        if (middle.Count == 0) return false;
        var bottom = NarrowBands(image,785);
        foreach (var a in top)
        foreach (var b in middle)
        foreach (var c in bottom)
        {
            int dl = b.Left-a.Left, dr = b.Right-a.Right;
            if (Math.Abs(dl)>85 || Math.Abs(dr)>85 || Math.Abs(dl-dr)>37 ||
                Math.Abs(c.Left-b.Left-dl)>13 || Math.Abs(c.Right-b.Right-dr)>13) continue;
            const int footX=954, footY=655;
            double left=a.Left+(c.Left-a.Left)*(footY-725)/60.0;
            double right=a.Right+(c.Right-a.Right)*(footY-725)/60.0;
            if (footX < left-12 || footX > right+12) continue;
            char side = footX-left <= right-footX ? 'A' : 'D';
            if (strafe != '\0' && strafe != side) return false;
            strafe = side;
        }
        return strafe != '\0';
    }

    private static bool HorizontalBandAtFeet(Bitmap image, int footY, out char direction)
    {
        direction = '\0';
        for (int offsetMagnitude=230;offsetMagnitude<=350;offsetMagnitude+=40)
        foreach (int side in new[]{1,-1})
        {
            int firstX=960+side*offsetMagnitude, gap=side*80;
            var first=NarrowBands(image,firstX,true);
            if (first.Count==0) continue;
            var mid=NarrowBands(image,firstX+gap,true);
            if (mid.Count==0) continue;
            var last=NarrowBands(image,firstX+2*gap,true);
            foreach (var a in first)
            foreach (var b in mid)
            foreach (var c in last)
            {
                if (Math.Abs(a.Left-c.Left)>38 || Math.Abs(a.Right-c.Right)>21 ||
                    Math.Abs(2*b.Left-a.Left-c.Left)>41 || Math.Abs(2*b.Right-a.Right-c.Right)>16) continue;
                double fraction=(954-firstX)/(2.0*gap);
                double top=a.Left+(c.Left-a.Left)*fraction, bottom=a.Right+(c.Right-a.Right)*fraction;
                if (footY<top-16 || footY>bottom+16) continue;
                char exit=footY-top<bottom-footY ? 'W' : 'S';
                if (direction!='\0' && direction!=exit) return false;
                direction=exit;
            }
        }
        return direction!='\0';
    }

    private static bool TetherInk(Bitmap image,int x,int y)
    {
        Color p=image.GetPixel(x,y);
        if (p.R<167 || p.R-p.G<53 || p.R-p.B<65 || p.G<=p.B-12) return false;
        Color a=image.GetPixel(x,y-4), b=image.GetPixel(x,y+4);
        return 2*p.R-a.R-b.R>=14 && 2*(p.R-p.G)-(a.R-a.G)-(b.R-b.G)>=10;
    }

    private static bool TetherToSelectedBoss(Bitmap image,int side)
    {
        // A narrow pink target line connects the displaced actor's torso to the selected boss's gold ring.
        const int samples=16;
        var ink=new bool[samples,570];
        for (int i=0;i<samples;i++)
            for (int y=270;y<=559;y++)
                ink[i,y]=TetherInk(image,960+side*(68+i*12),y);
        for (int end=482;end<=565;end+=3)
        for (int slope=30;slope<=74;slope+=2)
        {
            int hits=0;
            for (int i=0;i<samples;i++)
            {
                int y=end-(int)Math.Round(slope*(68+i*12)/100.0);
                if (ink[i,y-1] || ink[i,y] || ink[i,y+1]) hits++;
            }
            if (hits<12) continue;
            int goldColumns=0;
            for (int delta=246;delta<=416;delta+=6)
            {
                int y0=end-(int)Math.Round(slope*delta/100.0);
                for (int y=y0-20;y<y0+70;y+=2)
                {
                    Color p=image.GetPixel(960+side*delta,y);
                    if (p.R>220 && p.G>156 && p.R-p.G<90 && p.G-p.B>42) { goldColumns++; break; }
                }
            }
            if (goldColumns>=3) return true;
        }
        return false;
    }

    private static bool NarrowGroundAtFeet(Bitmap image, decimal? distance, out char strafe)
    {
        if (distance>=15 && distance<=30)
        {
            bool leftBoss=TetherToSelectedBoss(image,-1), rightBoss=TetherToSelectedBoss(image,1);
            if (leftBoss!=rightBoss) { strafe=leftBoss?'A':'D'; return true; }
        }
        if ((distance<=8 || distance>=15) && HorizontalBandAtFeet(image,distance<=8 ? 648 : 605,out strafe)) return true;
        if (distance<=8 && MeleeBandAtFeet(image,out strafe)) return true;
        int left = SideCoverage(image,-1), right = SideCoverage(image,1);
        strafe = left <= right ? 'A' : 'D';
        // The actor and the melee stack can cover the centre pixel. Check both sides of the planted feet.
        if (!FloorPatch(image,942,620) && !FloorPatch(image,979,620) &&
            !FloorPatch(image,955,633) && !FloorPatch(image,968,633)) return false;
        for (int angle = 0; angle < 360; angle += 15)
        {
            double dx = Math.Cos(angle*Math.PI/180), dy = Math.Sin(angle*Math.PI/180);
            int inside = 0, outside = 0;
            for (int d = 24; d <= 144; d += 24)
            {
                int x = 960 + (int)(d*dx), y = 620 + (int)(d*dy);
                if (FloorPatch(image,x,y)) inside++;
                if (!FloorPatch(image,x+(int)(120*dy),y-(int)(120*dx)) &&
                    !FloorPatch(image,x-(int)(120*dy),y+(int)(120*dx))) outside++;
            }
            if (inside >= 4 && outside >= 3) return true;
        }
        return false;
    }
}

internal sealed class DungeonSushiEvasion
{
    private string lastCast;
    private double lastFraction;
    private DateTime lastSeen, lastStep, lastCoverage, armedAt, jumpAt;
    private char strafe;
    private int steps;
    private bool armed, jumped, jumpBound, awaitingHeight, earlyNarrowStep;
    private double castDuration;
    private DateTime lastKnockback, nextFollow;
    private bool openingFollow, following;
    private DateTime missingSince, lastMissing;
    private int missingFrames;

    internal bool LostAfterKnockback(DateTime now,bool missing)
    {
        if (!missing || lastKnockback==default(DateTime) || (now-lastKnockback).TotalSeconds>75)
        {
            missingFrames=0;
            return false;
        }
        if (missingFrames==0 || (now-lastMissing).TotalSeconds>8)
        {
            missingSince=now;
            missingFrames=0;
        }
        lastMissing=now;
        missingFrames++;
        return missingFrames>=3 && (now-missingSince).TotalSeconds>=12;
    }

    internal bool CanProbeMount(DateTime now)
    {
        return missingFrames>=3 && (now-missingSince).TotalSeconds>=3 && now==lastMissing;
    }

    internal bool ReturnAfterKnockback(IBjxDungeonEncounterUi ui, BjxTenSoloFrame f)
    {
        var now=ui.Now;
        if (f.BossBar==null || f.BossBar.Text!="苏什血条" || f.DifferentBossSelected || !(f.BossHealth>0) ||
            !(f.BossHealth<f.BossMaximum) || !(f.PlayerHealth>1) || f.PlayerDead || !f.BossDistance.HasValue) return false;
        if (f.SushiBossCasting || f.SushiCast!=null || f.SushiLowerMarker || (now-jumpAt).TotalSeconds<4)
        {
            following=false;
            if (openingFollow && f.BossMenuVisible)
            {
                ui.TapGameKey((char)27);
                openingFollow=false;
                nextFollow=now;
                Update(ui,f.SushiCast,f.SushiLowerMarker);
                return true;
            }
            return false;
        }
        if (f.BossMenuVisible)
        {
            if (!openingFollow || f.BossFollow==null) return false;
            ui.Click(f.BossFollow);
            ui.CardStep(DungeonActivity.Follow, "苏什");
            ui.Log("BJX 苏什规避空档已从实名菜单点击跟随，当前 " + f.BossDistance + " 尺");
            openingFollow=false; following=true; nextFollow=now.AddSeconds(3);
            return true;
        }
        if (following && f.BossDistance<=4 || now<nextFollow) return false;
        ui.Click(f.BossBar);
        ui.Log("BJX 苏什 "+f.BossDistance+" 尺，当前无读条或腾空，打开实名菜单跟随");
        openingFollow=true; nextFollow=now.AddSeconds(3);
        return true;
    }

    internal void Update(IBjxDungeonEncounterUi ui, DungeonSushiCast cast, bool lowerMarker=false)
    {
        if (awaitingHeight)
        {
            if ((ui.Now-jumpAt).TotalSeconds>3) awaitingHeight=false;
            else if (lowerMarker)
            {
                ui.Log("BJX 苏什扶摇空格后，首领身旁新出现「尺低处」高度标记");
                awaitingHeight=false;
            }
        }
        if (cast == null) return;
        following=false;
        var seen=cast.ObservedAt==default(DateTime) ? ui.Now : cast.ObservedAt;
        double between=(seen-lastSeen).TotalSeconds;
        bool newCast = lastCast != cast.Name || cast.Progress + .10 < lastFraction || between > 5;
        if (newCast)
        {
            steps = 0; earlyNarrowStep=false;
            armed = jumped = jumpBound = false;
            lastCoverage = DateTime.MinValue;
            castDuration = 0;
            ui.Log("BJX 苏什开始读条" + cast.Name + "，核对脚下预警");
        }
        else if (between >= .12 && cast.Progress-lastFraction >= .04)
        {
            double measured = between/(cast.Progress-lastFraction);
            if (measured>=.8 && measured<=15) castDuration=measured;
        }
        lastCast = cast.Name; lastFraction = cast.Progress; lastSeen = seen;
        if (cast.Name==DungeonSushiCast.Knockback)
        {
            lastKnockback=seen;
            double remaining=(castDuration>0 ? castDuration : 4.5)*(1-cast.Progress)-(ui.Now-seen).TotalSeconds;
            if (cast.AtFeet && steps<2 && remaining>.35 && (steps==0 || cast.Strafe==strafe && seen>lastStep))
            {
                strafe=cast.Strafe; steps++;
                ui.Log("BJX 苏什黄沙震荡落点红圈覆盖本人，按 " + strafe + " 1250 毫秒离开红圈");
                ui.CardStep(DungeonActivity.Dodge);
                ui.HoldMovementKey(strafe,1250);
                lastStep=ui.Now;
            }
            return;
        }
        if (cast.Name == DungeonSushiCast.Narrow)
        {
            if (steps>=2 || steps>0 && (seen<=lastStep || !earlyNarrowStep && (ui.Now-lastStep).TotalSeconds<.45)) return;
            // The 6%–99% narrow cast in the second live pull took 3.8 s. An old full-frame result can arrive after impact.
            double narrowSeconds=castDuration>0 ? castDuration : 4.0;
            double remaining=narrowSeconds*(1-cast.Progress)-(ui.Now-seen).TotalSeconds;
            if (remaining<(steps==0 ? .20 : .55)) return;
            bool early=steps==0 && !cast.AtFeet && cast.Distance<=6 && cast.Progress*narrowSeconds>=.4;
            if (!cast.AtFeet && !early && !earlyNarrowStep) return;
            if (steps==0 || earlyNarrowStep && cast.AtFeet) strafe=cast.Strafe;
            int hold=early ? 650 : earlyNarrowStep && !cast.AtFeet ? 500 :
                steps>0 && !earlyNarrowStep ? 480 : cast.Distance>=15 ? 1250 : cast.Distance<=8 ? 1100 : 480;
            if (early) ui.Log("BJX 苏什近身沙葬腿已读条，先按 " + strafe + " 650 毫秒，下一帧核对红带方向");
            else ui.Log("BJX 苏什沙葬腿按 " + strafe + " " + hold + " 毫秒穿出红带");
            ui.CardStep(DungeonActivity.Dodge);
            ui.HoldMovementKey(strafe,hold);
            earlyNarrowStep=early;
            steps++; lastStep = ui.Now;
        }
        else if (cast.Name == DungeonSushiCast.Broad && !jumped)
        {
            if (cast.AtFeet) lastCoverage = seen;
            if (cast.JumpBound) jumpBound = true;
            double frameAge=(ui.Now-seen).TotalSeconds;
            // The live 17%, 55% and 94% HUD samples span 3.85 seconds. Account for full-frame OCR latency.
            double duration=castDuration>0 ? castDuration : 5.0;
            double remaining = duration*(1-cast.Progress)-frameAge;
            if (frameAge>2.6 || remaining<=.15 || (seen-lastCoverage).TotalSeconds>.75) return;
            if (!armed)
            {
                if (!cast.Marked || !cast.AtFeet || cast.Leap==null || !jumpBound) return;
                ui.Click(cast.Leap);
                armed = true; armedAt = ui.Now;
                ui.Log("BJX 苏什宽矩形点名本人且覆盖脚下，已挂扶摇");
            }
            // In live combat both pulls still showed the ground distance at 88–89%; maximum elevation followed Space by 1.6–2.2 s.
            if (remaining>2.90) return;
            double untilLaunch=(remaining-1.75)*1000;
            int wait=(int)Math.Ceiling(Math.Max(untilLaunch,150-(ui.Now-armedAt).TotalMilliseconds));
            if (wait>0) ui.Delay(wait);
            if (ui.Cancelled) return;
            jumped = true;
            ui.CardStep(DungeonActivity.Dodge);
            ui.Jump();
            jumpAt=ui.Now; awaitingHeight=!lowerMarker;
            ui.Log("BJX 苏什狂沙噬骨掌已按一次空格起跳，最近实读进度 " + (int)(100*cast.Progress) + "%");
        }
    }
}

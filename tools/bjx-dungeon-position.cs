using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed partial class BjxTenSoloFrame
{
    internal DungeonGroundFacing Facing;
    internal bool ArenaBoundaryWarning;
    internal BjxLoginText SwordField;
    internal decimal? SwordHealth, SwordDistance;
}

internal static class DungeonSwordNameplate
{
    // Native 1920×1080 enemy-name font: 66×21 red strokes from the three characters above
    // the sword's HP strip. Separate glyph votes survive white combat numbers over one glyph.
    private static readonly byte[] Ink = Convert.FromBase64String(
        "AHAAAGAADADAAHAAAGAAHgDAf//wAGAAPwzAYAAwAGAAcYzAYwwwYGDAYczAAw4AYGDAwOzAP//AYGDDwEzAAwwAYGDDf4zAH//AYGDAPwzAP//AYGDAAAzAAwwAYGDBmMzAA44AYGDAmMzA///wYGDAyYzABwcAYGDAzYzADoOAYGDAzYzAHP3AYGDAQQjAeBzwYGDAQwDA5wAwf//AH+DAB/AAf//D/+HAAP4AAADB4A+AAAYAAABAAA8A");
    private const int Width = 1920;
    private static bool Red(byte[] rgb, int i)
    {
        int r = rgb[i+2], g = rgb[i+1];
        return r > 107 && Math.Abs(g-rgb[i]) < 8 && Math.Abs(115*r - 246*g) < 1400;
    }
    private static bool Matches(byte[] rgb, int stride, int x, int y)
    {
        // The first stroke is 24 pixels above the top of the five-pixel HP fill.
        int strong = 0, outside = 0, hits = 0;
        for (int glyph = 0; glyph < 3; glyph++)
        {
            int count = 0, match = 0;
            for (int row = 0; row < 21; row++)
            {
                int i = (y-24+row)*stride + (x+glyph*22)*3;
                for (int col = glyph*22; col < (glyph+1)*22; col++, i+=3)
                {
                    bool expected = (Ink[row*9 + col/8] & (128 >> (col%8))) != 0;
                    bool seen = Red(rgb,i);
                    if (expected) { count++; if (seen) match++; }
                    else if (seen) outside++;
                }
            }
            if (match < count*.45 || outside > 80) return false;
            if (match >= count*.78) strong++;
            hits += match;
        }
        return strong >= 2 && hits >= 285;
    }
    internal static Point? Locate(Bitmap bitmap)
    {
        if (bitmap == null || bitmap.Width != Width || bitmap.Height != 1080) return null;
        const int top = 140, height = 710;
        var data = bitmap.LockBits(new Rectangle(0,top,Width,height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var rgb = new byte[data.Stride*height];
            Marshal.Copy(data.Scan0,rgb,0,rgb.Length);
            int stride = data.Stride;
            for (int y = 24; y < height-6; y++)
            {
                int left = y+top < 385 ? 350 : 95;
                int right = y+top < 260 ? 1560 : y+top >= 473 ? 1590 : 1820;
                for (int x = left; x < right; x++)
                {
                    int i = y*stride+x*3;
                    if (!Red(rgb,i)) continue;
                    int start = x;
                    while (x < right && Red(rgb,y*stride+x*3)) x++;
                    int width = x-start;
                    if (width < 10 || width > 76) continue;
                    int mid = y*stride + (start+width/2)*3;
                    if (Red(rgb,mid-stride) || !Red(rgb,mid+4*stride) || Red(rgb,mid+5*stride)) continue;
                    for (int xx = start+2; xx >= start-68 && xx >= left; xx--)
                    {
                        if (!Matches(rgb,stride,xx,y)) continue;
                        int cx = xx+33, cy = top+y;
                        // Prefer the slim steel hilt under the enemy bar; otherwise use the
                        // centre of the model immediately below it. Subsequent input requires
                        // independent identification in the top target HUD.
                        for (int dy = 11; dy <= 28 && y+dy < height; dy++)
                            for (int order = 0; order <= 8; order++)
                            {
                                int dx = (order+1)/2 * (order%2 == 1 ? -1 : 1);
                                int p = (y+dy)*stride + (cx+dx)*3;
                                int low = Math.Min(rgb[p],Math.Min(rgb[p+1],rgb[p+2]));
                                int high = Math.Max(rgb[p],Math.Max(rgb[p+1],rgb[p+2]));
                                int leftEdge = Math.Max(rgb[p-30],Math.Max(rgb[p-29],rgb[p-28]));
                                int rightEdge = Math.Max(rgb[p+30],Math.Max(rgb[p+31],rgb[p+32]));
                                if (low >= 76 && high-low <= 56 && rgb[p]+7 >= rgb[p+2] &&
                                    low >= Math.Max(leftEdge,rightEdge)+28)
                                    return new Point(cx+dx,cy+dy);
                            }
                        return new Point(cx,Math.Min(cy+17,top+height-1));
                    }
                }
            }
            return null;
        }
        finally { bitmap.UnlockBits(data); }
    }
}

internal static partial class BjxTenSoloVision
{
    static partial void AnalyzeScriptSword(Bitmap pixels, BjxLoginFrame words, BjxTenSoloFrame result, bool tracking)
    {
        if (result.BossBar == null)
        {
            var sword = new BjxTenSoloFrame();
            AnalyzeLeiyuBoss(pixels,words,sword,"寒山剑",true);
            if (sword.BossBar != null)
            {
                result.SwordHealth = sword.BossHealth;
                result.SwordDistance = sword.BossDistance;
            }
        }
        else if (tracking)
        {
            var point = DungeonSwordNameplate.Locate(pixels);
            if (point.HasValue) result.SwordField = Point(words,"寒山剑剑身",point.Value.X,point.Value.Y);
        }
    }
}

internal sealed class DungeonGroundFacing
{
    // Positive distance is inside the golden frontal semicircle, in screen pixels.
    internal double Distance;
    internal char Away;
    private const int X = 535, Y = 485, Width = 856, Height = 256;
    private static readonly double[] Cos = new double[720], Sin = new double[720];
    static DungeonGroundFacing()
    {
        for (int i = 0; i < Cos.Length; i++) { Cos[i] = Math.Cos(i * Math.PI / 720); Sin[i] = Math.Sin(i * Math.PI / 720); }
    }

    internal static DungeonGroundFacing Read(Bitmap bitmap)
    {
        if (bitmap.Width != 1920 || bitmap.Height != 1080) return null;
        var diameter = new List<Point>();
        var rim = new List<Point>();
        var data = bitmap.LockBits(new Rectangle(X, Y, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
        try
        {
            var row = new byte[Width * 3];
            for (int y = 0; y < Height; y++)
            {
                Marshal.Copy(IntPtr.Add(data.Scan0, data.Stride * y), row, 0, row.Length);
                for (int x = 0, i = 0; x < Width; x++, i += 3)
                {
                    int b = row[i], g = row[i + 1], r = row[i + 2];
                    if (r == 255 && g >= 253 && b >= 165 && b <= 230) diameter.Add(new Point(x, y));
                    if (r > 246 && g >= 175 && g < 249 && r - g < 81 && g - b > 79) rim.Add(new Point(x, y));
                }
            }
        }
        finally { bitmap.UnlockBits(data); }
        if (diameter.Count < 78 || diameter.Count > 6500 || rim.Count < 38) return null;
        // Vote for the straight diameter. A curved rim or a skill line on its own cannot establish facing.
        var bins = new int[2048];
        int bestAngle = 0, bestBin = 0, bestCount = 0;
        for (int i = 0; i < Cos.Length; i++)
        {
            Array.Clear(bins, 0, bins.Length);
            double c = Cos[i], s = Sin[i];
            foreach (var point in diameter) bins[1024 + (int)Math.Round(-s * point.X + c * point.Y)]++;
            for (int j = 1; j < bins.Length; j++)
                if (bins[j] + bins[j - 1] > bestCount)
                { bestCount = bins[j] + bins[j - 1]; bestAngle = i; bestBin = j; }
        }
        if (bestCount < 78) return null;
        double cosine = Cos[bestAngle], sine = Sin[bestAngle], offset = bestBin - 1024.5;
        var samples = new SortedSet<int>();
        foreach (var point in diameter)
            if (Math.Abs(-sine * point.X + cosine * point.Y - offset) <= 1.45)
                samples.Add((int)Math.Round(cosine * point.X + sine * point.Y));
        int count = 0, first = 0, last = 0, strongest = 0;
        DungeonGroundFacing result = null;
        foreach (int t in samples)
        {
            if (count > 0 && t - last > 65)
            {
                MeasureSegment(first, last, count, cosine, sine, offset, rim, ref strongest, ref result);
                count = 0;
            }
            if (count == 0) first = t;
            last = t;
            count++;
        }
        MeasureSegment(first, last, count, cosine, sine, offset, rim, ref strongest, ref result);
        return result;
    }

    private static void MeasureSegment(int lo, int hi, int count, double c, double s, double offset, List<Point> rim,
        ref int strongest, ref DungeonGroundFacing result)
    {
        int length = hi - lo;
        if (count <= strongest || count < 78 || length < 130 || length > 575 || count < length * .38) return;
        double middle = (lo + hi) / 2.0;
        if (Math.Abs(c * middle - s * offset - 425) > 215 || Math.Abs(s * middle + c * offset - 125) > 100) return;
        var sectors = new int[2, 14];
        // At an oblique camera angle the bright flank of the semicircle can project past its diameter.
        const int margin = 135;
        foreach (var point in rim)
        {
            double d = -s * point.X + c * point.Y - offset, t = c * point.X + s * point.Y;
            if (Math.Abs(d) <= 5 || Math.Abs(d) >= 104 || t < lo - margin || t >= hi + margin) continue;
            sectors[d < 0 ? 0 : 1, (int)((t - lo + margin) * 14 / (length + 2*margin))]++;
        }
        int[] votes = new int[2];
        for (int side = 0; side < 2; side++)
            for (int j = 0; j < 14; j++) votes[side] += Math.Min(9, sectors[side, j]);
        int high = Math.Max(votes[0], votes[1]), low = Math.Min(votes[0], votes[1]);
        if (high < 30 || high < 2 * low + 10 || high < 38 && count < 150) return;
        int front = votes[0] > votes[1] ? -1 : 1;
        double fx = -s * front, fy = c * front;
        strongest = count;
        result = new DungeonGroundFacing {
            Distance = front * (-s * 425 + c * 125 - offset),
            Away = Math.Abs(fx) > .055 ? (fx < 0 ? 'D' : 'A') : (fy < 0 ? 'S' : 'W')
        };
    }
}

internal sealed class DungeonCombatPosition
{
    private static readonly System.Text.RegularExpressions.Regex BoundaryText = new System.Text.RegularExpressions.Regex(
        @"(?:即将|即將|請勿|请勿|不可|禁止|不能|已经|已經|不要).{0,6}(?:离开|離開|离开了|离开当前|脱离|超出|越出).{0,5}(?:战斗|交战|场地|戰鬥|交戰|場地|擂台)");

    internal static bool AtArenaBoundary(BjxLoginFrame words)
    {
        foreach (var text in words.Texts)
            if (text.X >= 300 && text.X + text.Width <= 1620 && text.Y >= 65 && text.Y <= 570 &&
                BoundaryText.IsMatch(text.Text)) return true;
        return false;
    }
    private readonly DungeonEncounter spec;
    private readonly bool rear;
    private readonly IBjxDungeonEncounterUi ui;
    private DateTime lastEvidence, requestedOff;
    private bool inPosition;
    private int pulses, stalled;
    private decimal? previousDistance;
    private decimal? fineFrom, fineObserved;
    private int fineSteps;
    private char lastOutward = 'S';
    internal DungeonCombatPosition(DungeonEncounter spec, IBjxDungeonEncounterUi ui, bool rear)
    {
        this.spec = spec;
        this.rear = rear;
        this.ui = ui;
        StartCombat();
    }
    internal void StartCombat()
    {
        inPosition = false;
        lastEvidence = ui.Now;
        pulses = 0;
    }
    internal bool Adjust(BjxTenSoloFrame frame, bool progressing = false)
    {
        if (frame.BossBar == null || frame.BossHealth <= 0 || !frame.BossDistance.HasValue) return Missing();
        if (rear)
        {
            if (frame.Facing == null || frame.BossDistance > 8)
            {
                // The same stationary rear position can be covered by effects for over a minute.
                if (inPosition && progressing && frame.BossDistance <= 8) lastEvidence = ui.Now;
                return Missing();
            }
            lastEvidence = ui.Now;
            if (frame.Facing.Distance <= (inPosition ? 0 : -3)) return Arrived("地面正面半圆已在角色脚点另一侧，确认背后");
            Move(frame.Facing.Away, frame.Facing.Distance >= 12 ? 480 : 240, "正面半圆距脚点 " + Math.Round(frame.Facing.Distance) + " 像素");
            return false;
        }
        if (!frame.AssistantOff)
        {
            if (requestedOff != DateTime.MinValue && (ui.Now - requestedOff).TotalSeconds > 14)
                throw new InvalidOperationException("关闭武学助手后未确认灰色按钮，已停止拉距");
            if (frame.AssistantActive && frame.Assistant != null && requestedOff == DateTime.MinValue)
            {
                ui.Click(frame.Assistant);
                requestedOff = ui.Now;
                ui.Log("BJX " + spec.Boss + "已令侠客开战，关闭武学助手以保持距离");
            }
            return Missing();
        }
        requestedOff = DateTime.MinValue;
        lastEvidence = ui.Now;
        decimal distance = frame.BossDistance.Value;
        if (spec.TargetDistance == 22) return HoldOutsideTwenty(distance, frame.ArenaBoundaryWarning);
        if (distance >= 14 && distance <= 16)
        {
            previousDistance = null;
            stalled = 0;
            if (distance != 15 && fineFrom.HasValue && (fineFrom < 15) != (distance < 15)) fineSteps = 2;
            bool repeated = fineObserved == distance;
            fineObserved = distance;
            if (distance != 15 && repeated && fineSteps < 2)
            {
                fineFrom = distance;
                fineSteps++;
                char fineKey = distance < 15 ? 'A' : 'D';
                lastOutward = 'A';
                Move(fineKey, 150, "实名目标距离 " + distance + " 尺，微调至 15 尺");
                return false;
            }
            return Arrived("实名目标距离 " + distance + " 尺，停止移动");
        }
        fineFrom = fineObserved = null;
        fineSteps = 0;
        if (distance > 25) throw new InvalidOperationException("首领距离超过 25 尺，无法从当前站位校正");
        decimal error = Math.Abs(15 - distance);
        if (previousDistance.HasValue && Math.Abs(15 - previousDistance.Value) <= error) stalled++; else stalled = 0;
        if (stalled > 4) throw new InvalidOperationException("多次位移后实名首领距离没有接近 15 尺");
        char key;
        if (distance < 14)
        {
            key = distance < 12 ? 'S' : 'A';
            if (stalled >= 2) key = key == 'S' ? 'A' : 'S';
            lastOutward = key;
        }
        else key = lastOutward == 'S' ? 'W' : 'D';
        previousDistance = distance;
        Move(key, error >= 6 ? 650 : error >= 3 ? 380 : 220, "实名目标距离 " + distance + " 尺");
        return false;
    }
    private bool HoldOutsideTwenty(decimal distance, bool boundaryWarning)
    {
        if (boundaryWarning)
            throw new InvalidOperationException("游戏提示即将离开战斗场地，已停止位移");
        if (distance >= 22 && distance <= 24)
        {
            previousDistance = null;
            stalled = 0;
            return Arrived("实名目标距离 " + distance + " 尺，停在场内等待，被拉近后重新拉距");
        }
        if (distance > 30)
            throw new InvalidOperationException("目标超过 30 尺，无法确认当前仍在场内");
        decimal error = Math.Abs(distance - 22);
        if (previousDistance.HasValue && Math.Abs(previousDistance.Value - 22) <= error) stalled++;
        else stalled = 0;
        if (stalled >= 3)
            throw new InvalidOperationException("拉距未见改善，停止继续向场边移动");
        previousDistance = distance;
        char key = distance < 22 ? 'S' : 'W';
        Move(key, error >= 7 ? 550 : error >= 3 ? 300 : 160,
            "实名目标距离 " + distance + " 尺，" + (key == 'S' ? "后撤至 22 尺" : "回到场地内侧"));
        return false;
    }
    private bool Arrived(string evidence)
    {
        if (!inPosition) ui.Log("BJX " + spec.Boss + " " + evidence);
        pulses = 0;
        inPosition = true;
        return true;
    }
    private bool Missing()
    {
        if ((ui.Now - lastEvidence).TotalSeconds > 35)
            throw new InvalidOperationException("持续未识别" + spec.Boss + (rear ? "的近距正面半圆，无法确认背后" : "的实名距离及助手灰色关闭状态"));
        return false;
    }
    private void Move(char key, int milliseconds, string evidence)
    {
        if (++pulses > 14) throw new InvalidOperationException("多次短移后仍未达到" + spec.Boss + "所需站位");
        inPosition = false;
        ui.Log("BJX " + spec.Boss + " " + evidence + "，短按 " + key + " " + milliseconds + "ms 后重新读取");
        ui.HoldMovementKey(key, milliseconds);
    }
}

internal sealed class DungeonSwordTurn
{
    private enum Phase { Watching, Selecting, Fighting, Returning }
    private Phase phase;
    private readonly IBjxDungeonEncounterUi ui;
    private readonly Func<BjxTenSoloFrame,bool,bool> command;
    private DateTime deadline, quietUntil;
    private int selections, missed;
    private bool following;
    internal DungeonSwordTurn(IBjxDungeonEncounterUi ui, Func<BjxTenSoloFrame,bool,bool> command)
    { this.ui = ui; this.command = command; }

    // Called only on the same living character, same area and unchanged instance progress.
    // A true result owns movement for this frame so sword and boss movement cannot conflict.
    internal bool Update(BjxTenSoloFrame f, DungeonCombatPosition position)
    {
        bool sword = f.SwordHealth.HasValue && f.SwordDistance.HasValue;
        bool boss = f.BossBar != null && f.BossHealth > 0 && f.BossDistance.HasValue;
        if (phase == Phase.Watching)
        {
            if (ui.Now < quietUntil || f.BossMenuVisible || !sword && (!boss || f.SwordField == null)) return false;
            phase = Phase.Selecting;
            deadline = ui.Now.AddSeconds(14);
            selections = 0;
            ui.Log("BJX 钟不归已出现实名寒山剑，暂缓首领站位，准备转火");
            if (!sword) { ui.Click(f.SwordField); return true; }
        }
        if (phase == Phase.Selecting)
        {
            if (sword && f.SwordHealth > 0 && f.SwordDistance <= 35)
            {
                if (command(f,true))
                {
                    phase = Phase.Fighting;
                    missed = 0;
                    ui.Log("BJX 顶部目标确认寒山剑 " + f.SwordDistance + " 尺，已令侠客转火");
                    return true;
                }
            }
            else if (!sword && selections < 4 && f.SelectTarget != null && ui.Now < deadline)
            { ui.Click(f.SelectTarget); selections++; return true; }
            if (ui.Now < deadline && (!sword || f.SwordHealth > 0)) return true;
            BeginReturn("选择寒山剑的时限已到或剑已消失");
        }
        if (phase == Phase.Fighting)
        {
            if (sword && f.SwordHealth > 0) { missed = 0; return true; }
            if (!sword && ++missed < 2) return true;
            BeginReturn(sword ? "寒山剑血量归零" : "连续两帧已离开寒山剑目标");
        }
        if (phase == Phase.Returning)
        {
            if (ui.Now > deadline) throw new InvalidOperationException("转火寒山剑后未能重新确认钟不归及跟随位置");
            if (f.BossMenuVisible)
            {
                if (!following && f.BossFollow != null) { ui.Click(f.BossFollow); following = true; }
            }
            else if (boss && f.BossDistance <= 4)
            {
                if (command(f,false))
                {
                    phase = Phase.Watching;
                    quietUntil = ui.Now.AddSeconds(6);
                    position.StartCombat();
                    ui.Log("BJX 已重新选中近距钟不归并令侠客开战，恢复背后确认");
                    return false;
                }
            }
            else if (boss && !following) ui.Click(f.BossBar);
            else if (!boss && selections < 6 && f.SelectTarget != null)
            { ui.Click(f.SelectTarget); selections++; following = false; }
        }
        return true;
    }
    private void BeginReturn(string reason)
    {
        phase = Phase.Returning;
        deadline = ui.Now.AddSeconds(28);
        selections = 0; following = false;
        ui.Log("BJX " + reason + "，重新选择钟不归");
    }
}

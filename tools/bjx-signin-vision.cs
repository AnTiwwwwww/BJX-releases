using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

// Pixel and OCR evidence only. This module has no window, input, account or network APIs.
internal static class BjxSignInVision
{
    private const int Width = 1920, Height = 1080;
    private const int MenuX = 20, MenuY = 90, MenuWidth = 460, MenuHeight = 885;

    internal static BjxSignInFrame Analyze(Bitmap image, BjxLoginFrame page)
    {
        if (image == null) throw new ArgumentNullException("image");
        if (image.Width != Width || image.Height != Height)
            throw new InvalidOperationException("签到识别需要 1920×1080 客户区截图");
        byte[] rgb = new byte[Width * Height * 3];
        using (var copy = new Bitmap(Width, Height, PixelFormat.Format24bppRgb))
        {
            using (var graphics = Graphics.FromImage(copy)) graphics.DrawImageUnscaled(image, 0, 0);
            var pixels = copy.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] row = new byte[Width * 3];
                for (int y = 0; y < Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(pixels.Scan0, y * pixels.Stride), row, 0, row.Length);
                    int offset = y * row.Length;
                    for (int x = 0; x < row.Length; x += 3)
                    {
                        rgb[offset + x] = row[x + 2];
                        rgb[offset + x + 1] = row[x + 1];
                        rgb[offset + x + 2] = row[x];
                    }
                }
            }
            finally { copy.UnlockBits(pixels); }
        }
        return Analyze(rgb, page);
    }

    // Packed RGB24 in top-to-bottom row order, without row padding.
    internal static BjxSignInFrame Analyze(byte[] rgb, BjxLoginFrame page)
    {
        ValidatePixels(rgb);
        if (page == null) throw new ArgumentNullException("page");
        var result = new BjxSignInFrame { Page = page };
        int categories = 0;
        foreach (string name in new[] { "运营活动", "新内容", "江湖锦囊" })
            if (Has(page, "^" + name + "$", 0, 120, 180, 880)) categories++;
        if (!Has(page, "^花萼楼$", 0, 0, 450, 125) || categories < 2) return result;

        FindMarkers(rgb, result, false);
        FindMarkers(rgb, result, true);
        foreach (var word in page.Texts)
        {
            // Whole labels only: purchase/recharge descriptions containing 领取
            // must never turn into a claim action.
            if (Valid(word) && word.X >= 450 && word.Y >= 150 &&
                Regex.IsMatch(Clean(word.Text), "^(点击领取|签到领取|一?键签到)$") && GoldRatio(rgb, word) >= 0.35)
                result.GoldButtons.Add(word); // Preserve the Page.Texts object, including its window identity.
            // This is evidence of a disabled control, never an additional click label.
            if (Valid(word) && Regex.IsMatch(Clean(word.Text), "^一?键领取$") && DisabledButton(rgb, word))
                result.DisabledButtons.Add(word);
            if (Valid(word) && word.X >= 170 && word.X + word.Width <= 480 && word.Y >= 120 && word.Y < 1000 &&
                word.Width >= 60 && word.Height >= 24 && word.Height <= 90 && Clean(word.Text).Length >= 2 && SelectedFlower(rgb, word))
                result.SelectedMenus.Add(word);
        }
        RemoveSelectedTextBadges(result);

        // The user confirmed that the daily menu's red dot disappearing means
        // completion. This is a single-frame candidate; the flow requires two.
        var daily = Find(page, "^每日签到$", 170, 120, 310, 880);
        var fortune = Find(page, "^气运值[?？]?$", 600, 650, 650, 280);
        if (daily != null && fortune != null && Has(page, "^已累签[0-9]+次$", 1450, 500, 470, 250))
        {
            bool pending = false;
            foreach (var dot in result.RedDots)
                if (Beside(dot, daily)) { pending = true; break; }
            result.DailyDone = !pending;
            BjxLoginText cylinder;
            if (pending && Cylinder(rgb, fortune, page.Window, out cylinder))
            {
                result.DailyReady = true;
                result.DailyTarget = cylinder;
            }
        }
        return result;
    }

    private static void RemoveSelectedTextBadges(BjxSignInFrame frame)
    {
        // A selected title's glow can produce a yellow or red component inside its
        // letters. Only exclude that artifact after one menu has positive
        // white-flower evidence. Real badges merged into OCR sit by its right
        // edge (observed up to 27.5px inside), while missing/ambiguous OCR must
        // remain unresolved rather than silently dropping a notification.
        if (frame.SelectedMenus.Count != 1) return;
        foreach (var word in frame.SelectedMenus)
        {
            Predicate<BjxLoginText> textGlow = marker => {
                double x = marker.X + marker.Width / 2.0, y = marker.Y + marker.Height / 2.0;
                return x >= word.X && x < word.X + word.Width - 40 && y >= word.Y && y < word.Y + word.Height;
            };
            frame.NewBadges.RemoveAll(textGlow);
            frame.RedDots.RemoveAll(textGlow);
        }
    }

    private static bool Cylinder(byte[] rgb, BjxLoginText fortune, long window, out BjxLoginText target)
    {
        target = null;
        int x = fortune.X + fortune.Width / 2, y = fortune.Y + fortune.Height / 2;
        // Verified unsigned fixture: broad brown body, a continuous golden rim,
        // and pale sticks on both sides. The signed single stick has no brown
        // body and cannot pass these independent spatial samples.
        if (Ratio(rgb, x - 66, y - 158, 120, 95, 0) < 0.60 ||
            Ratio(rgb, x - 66, y - 192, 130, 24, 1) < 0.65 ||
            Ratio(rgb, x - 64, y - 263, 30, 45, 2) < 0.45 ||
            Ratio(rgb, x + 32, y - 263, 30, 45, 2) < 0.45) return false;
        target = new BjxLoginText { Text = "签筒", X = x - 66, Y = y - 158, Width = 120, Height = 95, Window = window };
        return true;
    }

    private static double Ratio(byte[] rgb, int x, int y, int width, int height, int kind)
    {
        if (x < 0 || y < 0 || x + width > Width || y + height > Height) return 0;
        int count = 0;
        for (int py = y; py < y + height; py++)
            for (int px = x; px < x + width; px++)
            {
                int offset = (py * Width + px) * 3;
                int r = rgb[offset], g = rgb[offset + 1], b = rgb[offset + 2];
                bool match = kind == 0 ? r >= 70 && r <= 200 && g >= 40 && g <= 150 && b >= 20 && b <= 110 && r - g >= 12 && g - b >= 5 :
                    kind == 1 ? r >= 150 && g >= 115 && b >= 60 && r - g >= 10 && g - b >= 18 :
                    r >= 160 && g >= 140 && b >= 90 && r - b >= 20 && g - b >= 10;
                if (match) count++;
            }
        return (double)count / (width * height);
    }

    private static bool Beside(BjxLoginText dot, BjxLoginText word)
    {
        double x = dot.X + dot.Width / 2.0, y = dot.Y + dot.Height / 2.0;
        return x >= word.X + word.Width - 25 && x <= word.X + word.Width + 80 &&
            Math.Abs(y - word.Y - word.Height / 2.0) <= Math.Max(32, word.Height / 2.0 + 18);
    }

    internal static double GoldRatio(byte[] rgb, BjxLoginText word)
    {
        ValidatePixels(rgb);
        if (!Valid(word)) return 0;
        int left = Math.Max(0, word.X - 40), top = Math.Max(0, word.Y - 8);
        int right = Math.Min(Width, word.X + word.Width + 40), bottom = Math.Min(Height, word.Y + word.Height + 8);
        int gold = 0, count = (right - left) * (bottom - top);
        for (int y = top; y < bottom; y++)
            for (int x = left; x < right; x++)
            {
                int offset = (y * Width + x) * 3;
                int r = rgb[offset], g = rgb[offset + 1], b = rgb[offset + 2];
                if (r >= 120 && g >= 110 && r - b >= 18 && g - b >= 12) gold++;
            }
        return count == 0 ? 0 : (double)gold / count;
    }

    private static bool DisabledButton(byte[] rgb, BjxLoginText word)
    {
        if (word.X < 1500 || word.Y < 930 || word.X + word.Width > 1880 || word.Y + word.Height > 1055 ||
            word.Width < 80 || word.Width > 220 || word.Height < 24 || word.Height > 60) return false;
        // The observed disabled button has a neutral gray panel around the text,
        // bounded on all four sides by the colored page. Gray letters alone, a
        // flat gray screen, and golden enabled controls cannot satisfy this.
        return GrayRatio(rgb, word.X - 40, word.Y - 8, word.Width + 80, word.Height + 16) >= 0.90 &&
            GrayRatio(rgb, word.X - 40, word.Y - 30, word.Width + 80, 6) <= 0.10 &&
            GrayRatio(rgb, word.X - 40, word.Y + word.Height + 18, word.Width + 80, 6) <= 0.10 &&
            GrayRatio(rgb, word.X - 116, word.Y - 8, 10, word.Height + 16) <= 0.10 &&
            GrayRatio(rgb, word.X + word.Width + 64, word.Y - 8, 10, word.Height + 16) <= 0.10;
    }

    private static double GrayRatio(byte[] rgb, int x, int y, int width, int height)
    {
        if (x < 0 || y < 0 || x + width > Width || y + height > Height) return 1;
        int count = 0;
        for (int py = y; py < y + height; py++)
            for (int px = x; px < x + width; px++)
            {
                int offset = (py * Width + px) * 3;
                int low = Math.Min(rgb[offset], Math.Min(rgb[offset + 1], rgb[offset + 2]));
                int high = Math.Max(rgb[offset], Math.Max(rgb[offset + 1], rgb[offset + 2]));
                if (low >= 65 && high <= 165 && high - low <= 10) count++;
            }
        return (double)count / (width * height);
    }

    private static bool SelectedFlower(byte[] rgb, BjxLoginText word)
    {
        int cy = word.Y + word.Height / 2;
        // Menu selection is a glowing white four-petal flower at the fixed
        // client column. Unselected entries use small cyan dots. Require all
        // four separated petals and a dark center/corners, not just white text.
        for (int y = Math.Max(132, cy - 12); y <= Math.Min(970, cy + 12); y++)
            for (int x = 196; x <= 200; x++)
                if (WhiteRatio(rgb, x - 10, y) >= 0.50 && WhiteRatio(rgb, x + 10, y) >= 0.50 &&
                    WhiteRatio(rgb, x, y - 10) >= 0.50 && WhiteRatio(rgb, x, y + 10) >= 0.50 &&
                    WhiteRatio(rgb, x, y) <= 0.35 && WhiteRatio(rgb, x - 10, y - 10) <= 0.20 &&
                    WhiteRatio(rgb, x + 10, y - 10) <= 0.20 && WhiteRatio(rgb, x - 10, y + 10) <= 0.20 &&
                    WhiteRatio(rgb, x + 10, y + 10) <= 0.20) return true;
        return false;
    }

    private static double WhiteRatio(byte[] rgb, int cx, int cy)
    {
        int count = 0;
        for (int y = cy - 3; y < cy + 3; y++)
            for (int x = cx - 3; x < cx + 3; x++)
            {
                int offset = (y * Width + x) * 3;
                int low = Math.Min(rgb[offset], Math.Min(rgb[offset + 1], rgb[offset + 2]));
                int high = Math.Max(rgb[offset], Math.Max(rgb[offset + 1], rgb[offset + 2]));
                if (low >= 225 && high - low <= 25) count++;
            }
        return (double)count / 36;
    }

    private static bool SolidRedDot(byte[] rgb, BjxLoginText dot)
    {
        double aspect = (double)dot.Width / dot.Height;
        if (dot.Width < 14 || dot.Height < 14 || aspect < 0.80 || aspect > 1.25) return false;
        int count = 0, total = 0;
        for (int y = dot.Y; y < dot.Y + dot.Height; y++)
            for (int x = dot.X; x < dot.X + dot.Width; x++)
            {
                double dx = (x + 0.5 - dot.X - dot.Width / 2.0) / (dot.Width * 0.30);
                double dy = (y + 0.5 - dot.Y - dot.Height / 2.0) / (dot.Height * 0.30);
                if (dx * dx + dy * dy > 1) continue;
                int offset = (y * Width + x) * 3;
                int r = rgb[offset], g = rgb[offset + 1], b = rgb[offset + 2];
                // A real dot has a filled warm-colored core, including its glow.
                // Orange text outlines have holes, strokes or elongated bounds.
                if (r >= 180 && g >= 65 && g <= 210 && b <= 180 && r - g >= 50 && g - b >= 18 && g - b <= 60) count++;
                total++;
            }
        return total > 0 && (double)count / total >= 0.85;
    }

    private static bool BrightNewBadge(byte[] rgb, BjxLoginText badge)
    {
        // Animated clouds can share a badge's gold hue and dimensions. A real
        // notification also has bright gold frame/glyph pixels; the captured
        // dim cloud components do not. Apply this after component merging.
        int bright = 0;
        for (int y = badge.Y; y < badge.Y + badge.Height; y++)
            for (int x = badge.X; x < badge.X + badge.Width; x++)
            {
                int offset = (y * Width + x) * 3;
                int r = rgb[offset], g = rgb[offset + 1], b = rgb[offset + 2];
                if (r >= 210 && g >= 170 && b <= 180 && r - g >= 8 && r - g <= 100 && g - b >= 45) bright++;
            }
        return (double)bright / (badge.Width * badge.Height) >= 0.20;
    }

    private static void FindMarkers(byte[] rgb, BjxSignInFrame result, bool badges)
    {
        bool[] remaining = new bool[MenuWidth * MenuHeight];
        for (int y = 0; y < MenuHeight; y++)
            for (int x = 0; x < MenuWidth; x++)
            {
                int offset = ((y + MenuY) * Width + x + MenuX) * 3;
                int r = rgb[offset], g = rgb[offset + 1], b = rgb[offset + 2];
                remaining[y * MenuWidth + x] = badges
                    ? x + MenuX >= 250 && y + MenuY >= 120 && r >= 140 && g >= 90 && b <= 165 && r - g >= 8 && r - g <= 100 && g - b >= 45
                    : r >= 180 && g >= 65 && g <= 155 && b <= 115 && r - g >= 60 && g - b >= 18 && g - b <= 60;
            }
        int[] queue = new int[remaining.Length];
        for (int first = 0; first < remaining.Length; first++)
        {
            if (!remaining[first]) continue;
            remaining[first] = false;
            int start = 0, end = 1, minX = first % MenuWidth, maxX = minX, minY = first / MenuWidth, maxY = minY;
            queue[0] = first;
            while (start < end)
            {
                int point = queue[start++], px = point % MenuWidth, py = point / MenuWidth;
                minX = Math.Min(minX, px); maxX = Math.Max(maxX, px);
                minY = Math.Min(minY, py); maxY = Math.Max(maxY, py);
                for (int ny = Math.Max(0, py - 1); ny <= Math.Min(MenuHeight - 1, py + 1); ny++)
                    for (int nx = Math.Max(0, px - 1); nx <= Math.Min(MenuWidth - 1, px + 1); nx++)
                    {
                        int next = ny * MenuWidth + nx;
                        if (!remaining[next]) continue;
                        remaining[next] = false;
                        queue[end++] = next;
                    }
            }
            int w = maxX - minX + 1, h = maxY - minY + 1;
            // A component cut by the menu viewport has unknown full geometry.
            // Background highlights crossing the old x460 boundary looked like
            // small badges. Inspect through the flow's x480 boundary and reject
            // edge-touching components instead of classifying their cropped shape.
            if (minX == 0 || minY == 0 || maxX == MenuWidth - 1 || maxY == MenuHeight - 1) continue;
            bool valid = badges
                ? w >= 18 && w <= 42 && h >= 18 && h <= 42 && end >= 120 && (double)w / h >= 0.65 && (double)w / h <= 1.5 && (double)end / (w * h) >= 0.50
                : w >= 8 && w <= 32 && h >= 8 && h <= 32 && end >= 40 && (double)w / h >= 0.6 && (double)w / h <= 1.7 && (double)end / (w * h) >= 0.4;
            if (!valid) continue;
            AddMarker(badges ? result.NewBadges : result.RedDots, new BjxLoginText {
                Text = badges ? "新" : "红点", X = minX + MenuX, Y = minY + MenuY, Width = w, Height = h, Window = result.Page.Window
            }, badges ? 42 : 32);
        }
        if (badges) result.NewBadges.RemoveAll(badge => !BrightNewBadge(rgb, badge));
        else result.RedDots.RemoveAll(dot => !SolidRedDot(rgb, dot));
    }

    private static void AddMarker(List<BjxLoginText> markers, BjxLoginText added, int maximumSize)
    {
        // A gradient can split one circular dot into disconnected pixel islands.
        // Merge overlapping geometry so that one notification remains one marker.
        foreach (var old in markers)
        {
            if (old.X >= added.X + added.Width || added.X >= old.X + old.Width ||
                old.Y >= added.Y + added.Height || added.Y >= old.Y + old.Height) continue;
            int x = Math.Min(old.X, added.X), y = Math.Min(old.Y, added.Y);
            int w = Math.Max(old.X + old.Width, added.X + added.Width) - x;
            int h = Math.Max(old.Y + old.Height, added.Y + added.Height) - y;
            if (w > maximumSize || h > maximumSize) continue;
            old.X = x; old.Y = y; old.Width = w; old.Height = h;
            return;
        }
        markers.Add(added);
    }

    private static bool Has(BjxLoginFrame page, string pattern, int x, int y, int width, int height)
    {
        return Find(page, pattern, x, y, width, height) != null;
    }

    private static BjxLoginText Find(BjxLoginFrame page, string pattern, int x, int y, int width, int height)
    {
        BjxLoginText found = null;
        foreach (var word in page.Texts)
        {
            if (!Valid(word)) continue;
            int cx = word.X + word.Width / 2, cy = word.Y + word.Height / 2;
            if (cx >= x && cx < x + width && cy >= y && cy < y + height && Regex.IsMatch(Clean(word.Text), pattern))
            {
                if (found != null) return null;
                found = word;
            }
        }
        return found;
    }

    private static string Clean(string text) { return Regex.Replace(text ?? "", "\\s+", ""); }
    private static bool Valid(BjxLoginText word)
    {
        return word != null && word.X >= 0 && word.Y >= 0 && word.Width > 0 && word.Height > 0 &&
            word.Width <= Width && word.Height <= Height && word.X <= Width - word.Width && word.Y <= Height - word.Height;
    }
    private static void ValidatePixels(byte[] rgb)
    {
        if (rgb == null || rgb.Length != Width * Height * 3)
            throw new InvalidOperationException("签到像素缓冲区必须为 1920×1080 RGB24");
    }
}

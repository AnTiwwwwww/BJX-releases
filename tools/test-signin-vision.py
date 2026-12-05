"""Replay private screenshots through Maa OCR and the production sign-in analyzer.

Usage: python -X utf8 tools/test-signin-vision.py --manifest debug/cases.json --output-dir debug/signin-vision
The manifest is an array of {label, path, client_rect:[x,y,w,h], expect:{...}}.
Paths may be relative to the manifest. client_rect is optional for a 1920x1080
client screenshot. Optional expectations: red_dots, new_badges, gold_buttons, disabled_buttons, selected_menus, selected_texts, daily_done,
daily_ready, promotion_footer. Optional ocr_path reuses already-filtered production OCR for an
unchanged 1920x1080 capture. check_stale_daily_dot enables the single-stick
negative test only for a fixture explicitly known to show that signed result.
Images/OCR stay under debug; no Controller, Agent, game or input API
is created. The C# helper calls bjx-signin-vision.cs rather than copying its rules.
"""
import argparse
import ctypes as c
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]


class OfflineOcr:
    """Maa 5.14.3 supports recognition with a resource and no controller."""

    def __init__(self, output):
        self.resource = self.tasker = None
        self.dll_dir = os.add_dll_directory(str(ROOT / "maafw"))
        self.lib = c.CDLL(str(ROOT / "maafw/MaaFramework.dll"))
        ptr, i32, i64, u64, text = c.c_void_p, c.c_int32, c.c_int64, c.c_uint64, c.c_char_p
        signatures = {
            "MaaGlobalSetOption": (c.c_bool, i32, ptr, u64),
            "MaaResourceCreate": (ptr,), "MaaResourceDestroy": (None, ptr),
            "MaaResourceSetOption": (c.c_bool, ptr, i32, ptr, u64),
            "MaaResourcePostBundle": (i64, ptr, text), "MaaResourceWait": (i32, ptr, i64),
            "MaaTaskerCreate": (ptr,), "MaaTaskerDestroy": (None, ptr),
            "MaaTaskerBindResource": (c.c_bool, ptr, ptr),
            "MaaTaskerPostRecognition": (i64, ptr, text, text, ptr),
            "MaaTaskerWait": (i32, ptr, i64),
            "MaaTaskerGetTaskDetail": (c.c_bool, ptr, i64, ptr, ptr, ptr, ptr),
            "MaaTaskerGetNodeDetail": (c.c_bool, ptr, i64, ptr, ptr, ptr, ptr),
            "MaaTaskerGetRecognitionDetail": (c.c_bool, ptr, i64, ptr, ptr, ptr, ptr, ptr, ptr, ptr),
            "MaaImageBufferCreate": (ptr,), "MaaImageBufferDestroy": (None, ptr),
            "MaaImageBufferSetEncoded": (c.c_bool, ptr, ptr, u64),
            "MaaStringBufferCreate": (ptr,), "MaaStringBufferDestroy": (None, ptr),
            "MaaStringBufferGet": (text, ptr),
        }
        for name, signature in signatures.items():
            function = getattr(self.lib, name)
            function.restype, function.argtypes = signature[0], list(signature[1:])
        try:
            level = i32(0)
            self.lib.MaaGlobalSetOption(4, c.byref(level), c.sizeof(level))
            log_dir = str(output / "maa-log").encode()
            self.lib.MaaGlobalSetOption(1, c.c_char_p(log_dir), len(log_dir))
            self.resource = self.lib.MaaResourceCreate()
            provider = i32(1)
            self.lib.MaaResourceSetOption(self.resource, 2, c.byref(provider), c.sizeof(provider))
            job = self.lib.MaaResourcePostBundle(self.resource, str(ROOT / "resource").encode())
            assert self.lib.MaaResourceWait(self.resource, job) == 3000, "OCR resource loading failed"
            self.tasker = self.lib.MaaTaskerCreate()
            assert self.lib.MaaTaskerBindResource(self.tasker, self.resource)
        except BaseException:
            self.close()
            raise

    def read(self, image, roi=None):
        stream = io.BytesIO()
        image.save(stream, format="PNG")
        encoded = stream.getvalue()
        buffer = self.lib.MaaImageBufferCreate()
        detail = self.lib.MaaStringBufferCreate()
        try:
            assert self.lib.MaaImageBufferSetEncoded(buffer, c.c_char_p(encoded), len(encoded))
            parameters = json.dumps({"roi": [0, 0, 1920, 1080] if roi is None else roi,
                                     "expected": ".*", "threshold": 0.65}).encode()
            task_id = self.lib.MaaTaskerPostRecognition(self.tasker, b"OCR", parameters, buffer)
            assert self.lib.MaaTaskerWait(self.tasker, task_id) == 3000, "Offline OCR failed"
            count, status = c.c_uint64(), c.c_int32()
            assert self.lib.MaaTaskerGetTaskDetail(self.tasker, task_id, None, None, c.byref(count), c.byref(status))
            nodes = (c.c_int64 * count.value)()
            assert self.lib.MaaTaskerGetTaskDetail(self.tasker, task_id, None, nodes, c.byref(count), c.byref(status))
            records = []
            for node in nodes:
                recognition, action, completed = c.c_int64(), c.c_int64(), c.c_bool()
                assert self.lib.MaaTaskerGetNodeDetail(self.tasker, node, None, c.byref(recognition), c.byref(action), c.byref(completed))
                hit, box = c.c_bool(), (c.c_int32 * 4)()
                assert self.lib.MaaTaskerGetRecognitionDetail(self.tasker, recognition.value, None, None, c.byref(hit), box, detail, None, None)
                data = json.loads(self.lib.MaaStringBufferGet(detail).decode())
                records.extend(data.get("all", []))
            return records
        finally:
            self.lib.MaaStringBufferDestroy(detail)
            self.lib.MaaImageBufferDestroy(buffer)

    def close(self):
        if self.tasker:
            self.lib.MaaTaskerDestroy(self.tasker)
            self.tasker = None
        if self.resource:
            self.lib.MaaResourceDestroy(self.resource)
            self.resource = None
        self.dll_dir.close()


HELPER = r'''
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;

internal static class SignInVisionReplay
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 1048576 };
    private static int checks;
    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); checks++; }
    private static BjxLoginText Text(string value, int x, int y, int w = 140, int h = 40)
    {
        return new BjxLoginText { Text = value, X = x, Y = y, Width = w, Height = h, Window = 7 };
    }
    private static BjxLoginFrame Page()
    {
        var page = new BjxLoginFrame { Window = 7, PasswordDialog = false };
        page.Texts.Add(Text("花萼楼", 40, 10));
        page.Texts.Add(Text("运营活动", 32, 230, 130));
        page.Texts.Add(Text("江湖锦囊", 36, 543, 128));
        return page;
    }
    private static byte[] Pixels(byte r, byte g, byte b)
    {
        var result = new byte[1920 * 1080 * 3];
        for (int i = 0; i < result.Length; i += 3) { result[i] = r; result[i+1] = g; result[i+2] = b; }
        return result;
    }
    private static void Paint(byte[] rgb, int x, int y, int width, int height, byte r, byte g, byte b)
    {
        for (int py = y; py < y + height; py++)
            for (int px = x; px < x + width; px++)
            {
                int offset = (py * 1920 + px) * 3;
                rgb[offset] = r; rgb[offset+1] = g; rgb[offset+2] = b;
            }
    }
    private static void Synthetic()
    {
        var gold = Pixels(172, 168, 131);
        var page = Page();
        var claim = Text("点击领取", 1550, 980);
        page.Texts.Add(claim);
        foreach (string paid in new[] { "充值领取", "购买领取", "立即购买", "充值", "领取" })
            page.Texts.Add(Text(paid, 1500, 700));
        var result = BjxSignInVision.Analyze(gold, page);
        Check(result.GoldButtons.Count == 1 && result.GoldButtons.Contains(claim), "Paid/ambiguous labels became free claim targets");
        Check(Object.ReferenceEquals(result.Page, page), "Analyzer replaced the original OCR page");
        Check(!result.DailyReady && result.DailyTarget == null, "No positive fixture may invent a daily target");
        page.Texts.RemoveAt(0);
        Check(BjxSignInVision.Analyze(gold, page).GoldButtons.Count == 0, "Claim text outside flower hall became clickable");
        page = Page(); page.Texts.Add(claim);
        Check(BjxSignInVision.Analyze(Pixels(101, 101, 101), page).GoldButtons.Count == 0, "Gray claim became clickable");
        var disabled = Text("键领取", 1700, 988, 114, 42);
        page = Page(); page.Texts.Add(disabled);
        var panel = Pixels(30, 45, 72);
        Paint(panel, 1608, 972, 264, 72, 101, 101, 101);
        result = BjxSignInVision.Analyze(panel, page);
        Check(result.DisabledButtons.Count == 1 && result.DisabledButtons.Contains(disabled) && result.GoldButtons.Count == 0,
            "A bounded disabled gray panel was lost or became a click target");
        disabled.Text = "一键领取";
        Check(BjxSignInVision.Analyze(panel, page).DisabledButtons.Contains(disabled), "The full disabled label was not recognized");
        Paint(panel, 1608, 972, 264, 72, 172, 168, 131);
        result = BjxSignInVision.Analyze(panel, page);
        Check(result.DisabledButtons.Count == 0 && result.GoldButtons.Count == 0, "An enabled/unknown one-key claim button became disabled or clickable");
        var noPanel = Pixels(30, 45, 72);
        Check(BjxSignInVision.Analyze(noPanel, page).DisabledButtons.Count == 0, "Missing button pixels became disabled evidence");
        Paint(noPanel, disabled.X, disabled.Y, disabled.Width, disabled.Height, 155, 155, 155);
        Check(BjxSignInVision.Analyze(noPanel, page).DisabledButtons.Count == 0, "Gray text without a surrounding panel became disabled evidence");
        Check(BjxSignInVision.Analyze(Pixels(101, 101, 101), page).DisabledButtons.Count == 0,
            "A flat gray background without button boundaries became disabled evidence");
        Paint(panel, 1608, 972, 264, 72, 101, 101, 101);
        disabled.Text = "已领取";
        Check(BjxSignInVision.Analyze(panel, page).DisabledButtons.Count == 0, "An unrelated gray label became a disabled control");
        disabled.Text = "键领取"; page.Texts.RemoveAt(0);
        Check(BjxSignInVision.Analyze(panel, page).DisabledButtons.Count == 0, "A gray control outside flower hall became disabled evidence");
        foreach (string excluded in new[] { "感恩回馈", "月度充消" })
        {
            page = Page();
            var batch = Text("键领取", 1700, 988, 112, 42);
            page.Texts.AddRange(new[] { Text(excluded, 1368, 129, 192, 55), Text("已达到最高档充时消费", 1440, 268, 288, 33), Text("充时奖励", 504, 700, 122, 36), batch });
            Paint(panel, 1608, 972, 264, 72, 172, 168, 131);
            Check(BjxSignInVision.Analyze(panel, page).GoldButtons.Count == 0, "An excluded batch regained a gold click candidate");
            Paint(panel, 1608, 972, 264, 72, 101, 101, 101);
            result = BjxSignInVision.Analyze(panel, page);
            Check(result.GoldButtons.Count == 0 && result.DisabledButtons.Contains(batch), "Disabled evidence became an excluded batch action");
        }
        page = Page();
        var menu = Text("升级历程", 218, 309, 148, 42);
        page.Texts.Add(menu);
        var flower = Pixels(30, 45, 72);
        foreach (var point in new[] { new[] {188,330}, new[] {208,330}, new[] {198,320}, new[] {198,340} })
            Paint(flower, point[0]-3, point[1]-3, 6, 6, 255, 255, 255);
        result = BjxSignInVision.Analyze(flower, page);
        Check(result.SelectedMenus.Count == 1 && result.SelectedMenus.Contains(menu), "Four white petals did not preserve the selected OCR menu identity");
        var cyan = Pixels(30, 45, 72);
        foreach (var point in new[] { new[] {188,330}, new[] {208,330}, new[] {198,320}, new[] {198,340} })
            Paint(cyan, point[0]-3, point[1]-3, 6, 6, 165, 216, 219);
        Check(BjxSignInVision.Analyze(cyan, page).SelectedMenus.Count == 0, "Unselected cyan dots became a selected menu");
        Check(BjxSignInVision.Analyze(Pixels(255, 255, 255), page).SelectedMenus.Count == 0,
            "A white background without separate petals became a selected menu");
        Paint(flower, 205, 327, 6, 6, 30, 45, 72);
        Check(BjxSignInVision.Analyze(flower, page).SelectedMenus.Count == 0, "An incomplete white shape became a selected flower");
        page = Page();
        menu = Text("好友招募", 178, 839, 182, 42);
        page.Texts.Add(menu);
        flower = Pixels(30, 45, 72);
        foreach (var point in new[] { new[] {188,860}, new[] {208,860}, new[] {198,850}, new[] {198,870} })
            Paint(flower, point[0]-3, point[1]-3, 6, 6, 255, 255, 255);
        Paint(flower, 250, 859, 32, 37, 220, 180, 70);
        result = BjxSignInVision.Analyze(flower, page);
        Check(result.SelectedMenus.Count == 1 && result.NewBadges.Count == 0,
            "A yellow glow deep inside a positively selected title became a new notification");
        page.Texts.Remove(menu);
        Check(BjxSignInVision.Analyze(flower, page).NewBadges.Count == 1,
            "A notification with missing menu OCR was silently dropped");
        page.Texts.Add(menu);
        var duplicate = Text("重复标题", 178, 839, 182, 42);
        page.Texts.Add(duplicate);
        result = BjxSignInVision.Analyze(flower, page);
        Check(result.SelectedMenus.Count == 2 && result.NewBadges.Count == 1,
            "Ambiguous selected-menu OCR silently removed a notification");
        page.Texts.Remove(duplicate);
        foreach (var point in new[] { new[] {188,860}, new[] {208,860}, new[] {198,850}, new[] {198,870} })
            Paint(flower, point[0]-3, point[1]-3, 6, 6, 165, 216, 219);
        result = BjxSignInVision.Analyze(flower, page);
        Check(result.SelectedMenus.Count == 0 && result.NewBadges.Count == 1,
            "A notification on an unselected menu was silently dropped");
        flower = Pixels(30, 45, 72);
        foreach (var point in new[] { new[] {188,860}, new[] {208,860}, new[] {198,850}, new[] {198,870} })
            Paint(flower, point[0]-3, point[1]-3, 6, 6, 255, 255, 255);
        menu.Width = 230; // Right edge 408; the real merged badge center is 380.5.
        Paint(flower, 365, 834, 31, 28, 220, 180, 70);
        result = BjxSignInVision.Analyze(flower, page);
        Check(result.SelectedMenus.Count == 1 && result.NewBadges.Count == 1,
            "A genuine badge 27.5px inside the selected OCR right edge was discarded");
        page = Page();
        var edge = Pixels(30, 45, 72);
        Paint(edge, 445, 300, 30, 28, 220, 180, 70);
        result = BjxSignInVision.Analyze(edge, page);
        Check(result.NewBadges.Count == 1 && result.NewBadges[0].X == 445 && result.NewBadges[0].Width == 30,
            "A complete badge inside the x480 menu boundary was cropped by the old x460 boundary");
        edge = Pixels(30, 45, 72);
        Paint(edge, 450, 300, 60, 28, 220, 180, 70);
        Check(BjxSignInVision.Analyze(edge, page).NewBadges.Count == 0,
            "A large background component clipped at the menu right boundary became a badge");
        edge = Pixels(30, 45, 72);
        Paint(edge, 365, 950, 30, 50, 220, 180, 70);
        Check(BjxSignInVision.Analyze(edge, page).NewBadges.Count == 0,
            "A large component clipped at the bottom boundary became a badge");
        edge = Pixels(30, 45, 72);
        Paint(edge, 368, 336, 28, 22, 155, 110, 55);
        Check(BjxSignInVision.Analyze(edge, page).NewBadges.Count == 0,
            "A dim gold cloud without bright badge frame/glyph pixels became a notification");
        page = Page();
        var selectedRed = Text("感恩回馈", 178, 887, 192, 54);
        page.Texts.Add(selectedRed);
        var selectedGlow = Pixels(30, 45, 72);
        foreach (var point in new[] { new[] {188,914}, new[] {208,914}, new[] {198,904}, new[] {198,924} })
            Paint(selectedGlow, point[0]-3, point[1]-3, 6, 6, 255, 255, 255);
        Paint(selectedGlow, 211, 913, 14, 14, 229, 94, 58);
        Paint(selectedGlow, 360, 890, 17, 17, 229, 94, 58);
        result = BjxSignInVision.Analyze(selectedGlow, page);
        Check(result.SelectedMenus.Count == 1 && result.RedDots.Count == 1 && result.RedDots[0].X == 360,
            "A selected-text red glow became a notification, or the genuine right-edge dot was lost");
        page.Texts.Remove(selectedRed);
        Check(BjxSignInVision.Analyze(selectedGlow, page).RedDots.Count == 2, "Missing menu OCR silently removed a red notification");
        page.Texts.Add(selectedRed); var secondRedSelection = Text("重复菜单", 178, 887, 192, 54); page.Texts.Add(secondRedSelection);
        Check(BjxSignInVision.Analyze(selectedGlow, page).RedDots.Count == 2, "Ambiguous selection silently removed a red notification");
        page.Texts.Remove(secondRedSelection);
        foreach (var point in new[] { new[] {188,914}, new[] {208,914}, new[] {198,904}, new[] {198,924} })
            Paint(selectedGlow, point[0]-3, point[1]-3, 6, 6, 165, 216, 219);
        Check(BjxSignInVision.Analyze(selectedGlow, page).RedDots.Count == 2, "Unselected menu evidence removed a red notification");
        page = Page();
        var daily = Text("每日签到", 220, 180);
        page.Texts.Add(daily);
        var fortune = Text("未知签文", 920, 400);
        page.Texts.Add(fortune);
        page.Texts.Add(Text("气运值？", 900, 740));
        page.Texts.Add(Text("已累签470次", 1560, 600, 180));
        Check(BjxSignInVision.Analyze(gold, page).DailyDone, "Confirmed daily context without a menu red dot was not a completion candidate");
        page.Texts.Remove(daily);
        Check(!BjxSignInVision.Analyze(gold, page).DailyDone, "Missing daily menu was treated as a disappeared red dot");
        page.Texts.Add(daily);
        page.Texts.RemoveAll(t => t.Text == "气运值？");
        Check(!BjxSignInVision.Analyze(gold, page).DailyDone, "Daily menu alone was mistaken for the selected daily page");
        bool invalid = false;
        try { BjxSignInVision.Analyze(new byte[3], page); } catch (InvalidOperationException) { invalid = true; }
        Check(invalid, "Malformed RGB buffer was accepted");
        using (var small = new Bitmap(100, 100))
        {
            invalid = false;
            try { BjxSignInVision.Analyze(small, page); } catch (InvalidOperationException) { invalid = true; }
            Check(invalid, "Non-client-sized image was accepted");
        }
        Console.WriteLine("PASS: " + checks + " synthetic production-analyzer safety assertions");
    }
    private static object Summary(BjxSignInFrame result)
    {
        var promotion = result.Page.PromotionContinue;
        return new {
            promotion_footer = promotion == null ? null : promotion.Text,
            promotion_click = promotion == null ? null : new[] { promotion.X + promotion.Width / 2, promotion.Y + promotion.Height / 2 },
            red_dots = result.RedDots.Select(t => new { box = new[] { t.X, t.Y, t.Width, t.Height }, window = t.Window }).ToArray(),
            new_badges = result.NewBadges.Select(t => new { box = new[] { t.X, t.Y, t.Width, t.Height }, window = t.Window }).ToArray(),
            gold_buttons = result.GoldButtons.Select(t => new { text = t.Text, box = new[] { t.X, t.Y, t.Width, t.Height }, index = result.Page.Texts.IndexOf(t) }).ToArray(),
            disabled_buttons = result.DisabledButtons.Select(t => new { text = t.Text, box = new[] { t.X, t.Y, t.Width, t.Height }, index = result.Page.Texts.IndexOf(t) }).ToArray(),
            selected_menus = result.SelectedMenus.Select(t => new { text = t.Text, box = new[] { t.X, t.Y, t.Width, t.Height }, index = result.Page.Texts.IndexOf(t) }).ToArray(),
            daily_done = result.DailyDone, daily_ready = result.DailyReady,
            daily_target = result.DailyTarget == null ? null : new[] { result.DailyTarget.X, result.DailyTarget.Y, result.DailyTarget.Width, result.DailyTarget.Height }
        };
    }
    private static object[] MarkerBindings(BjxSignInFrame frame)
    {
        // Inspect the actual flow helpers, without running its input loop or
        // duplicating menu association rules in this diagnostic tool.
        var runner = typeof(BjxSignInFlow).GetNestedType("Runner", BindingFlags.NonPublic);
        var menuMethod = runner.GetMethod("Menu", BindingFlags.NonPublic | BindingFlags.Static);
        var matchMethod = runner.GetMethod("MarkerMatches", BindingFlags.NonPublic | BindingFlags.Static);
        var menu = (List<BjxLoginText>)menuMethod.Invoke(null, new object[] { frame });
        return frame.RedDots.Concat(frame.NewBadges).Where(marker => marker.X >= 180).Select(marker => (object)new {
            kind = marker.Text, box = new[] { marker.X, marker.Y, marker.Width, marker.Height },
            matches = menu.Where(word => (bool)matchMethod.Invoke(null, new object[] { word, marker })).Select(word => new {
                text = word.Text, box = new[] { word.X, word.Y, word.Width, word.Height }
            }).ToArray()
        }).ToArray();
    }
    public static int Main(string[] args)
    {
        try { return Run(args); }
        catch (Exception error) { Console.Error.WriteLine("FAIL: " + error.GetType().Name + ": " + error.Message); return 1; }
    }
    private static int Run(string[] args)
    {
        if (args.Length == 1 && args[0] == "--synthetic") { Synthetic(); return 0; }
        var data = (Dictionary<string, object>)Json.DeserializeObject(File.ReadAllText(args[2]));
        var page = new BjxLoginFrame { Window = 7, PasswordDialog = false };
        foreach (var item in (object[])data["ocr"])
        {
            var row = (Dictionary<string, object>)item;
            if (Convert.ToDouble(row["score"], CultureInfo.InvariantCulture) < 0.65) continue;
            var box = ((object[])row["box"]).Select(v => Convert.ToInt32(v, CultureInfo.InvariantCulture)).ToArray();
            if (box.Length == 4) page.Texts.Add(Text((string)row["text"], box[0], box[1], box[2], box[3]));
        }
        byte[] rgb = File.ReadAllBytes(args[1]);
        var fromRgb = BjxSignInVision.Analyze(rgb, page);
        using (var image = (Bitmap)Image.FromFile(args[0]))
        {
            var fromBitmap = BjxSignInVision.Analyze(image, page);
            Check(Json.Serialize(Summary(fromRgb)) == Json.Serialize(Summary(fromBitmap)), "Bitmap and packed RGB analyzers disagree");
        }
        Check(fromRgb.GoldButtons.All(t => page.Texts.Any(word => Object.ReferenceEquals(word, t))), "Gold buttons lost their original OCR identities");
        Check(fromRgb.DisabledButtons.All(t => page.Texts.Any(word => Object.ReferenceEquals(word, t))), "Disabled buttons lost their original OCR identities");
        Check(fromRgb.SelectedMenus.All(t => page.Texts.Any(word => Object.ReferenceEquals(word, t))), "Selected menus lost their original OCR identities");
        Check(fromRgb.RedDots.All(t => t.Window == page.Window), "Red dots lost the screenshot window identity");
        Check(fromRgb.NewBadges.All(t => t.Window == page.Window), "New badges lost the screenshot window identity");
        Check(!fromRgb.DailyReady || (fromRgb.DailyTarget != null && fromRgb.DailyTarget.Window == page.Window), "Ready cylinder lost its verified target/window");
        if (data.ContainsKey("check_stale_daily_dot") && (bool)data["check_stale_daily_dot"])
        {
            Check(fromRgb.DailyDone, "The single-stick regression fixture is no longer a signed daily page");
            // Keep the actual signed-screen pixels, but add a pending menu dot.
            // The old single stick must not become a cylinder click target.
            var daily = page.Texts.Single(t => t.Text == "每日签到" && t.X >= 170 && t.X < 480);
            byte[] stale = (byte[])rgb.Clone();
            int cx = daily.X + daily.Width + 12, cy = daily.Y + 8;
            for (int y = cy - 8; y <= cy + 8; y++)
                for (int x = cx - 8; x <= cx + 8; x++)
                    if ((x-cx)*(x-cx)+(y-cy)*(y-cy) <= 64)
                    {
                        int offset = (y * 1920 + x) * 3;
                        stale[offset] = 229; stale[offset+1] = 94; stale[offset+2] = 58;
                    }
            var uncertain = BjxSignInVision.Analyze(stale, page);
            Check(!uncertain.DailyDone && !uncertain.DailyReady && uncertain.DailyTarget == null,
                "A signed single stick with a stale red dot became a blind draw target");
        }
        var output = new { result = Summary(fromRgb), checks = checks, menu_marker_bindings = MarkerBindings(fromRgb),
            claim_colors = page.Texts.Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Text, "^(点击领取|签到领取|一?键签到|一?键领取)$"))
                .Select(t => new { text = t.Text, ratio = BjxSignInVision.GoldRatio(rgb, t) }).ToArray() };
        File.WriteAllText(args[3], Json.Serialize(output), new UTF8Encoding(false));
        return 0;
    }
}
'''


def build_helper(output):
    helper = output / "SignInVisionReplay.cs"
    helper.write_text(HELPER, encoding="utf-8")
    program = output / "SignInVisionReplay.exe"
    compiler = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    sources = [ROOT / "tools" / name for name in
               ("bjx-accounts.cs", "bjx-login-flow.cs", "bjx-signin-flow.cs", "bjx-signin-vision.cs")]
    subprocess.run([str(compiler), "/nologo", "/target:exe", "/platform:x64", "/langversion:5", "/codepage:65001",
                    "/reference:System.Drawing.dll", "/reference:System.Web.Extensions.dll", "/out:" + str(program),
                    str(helper), *map(str, sources)], check=True, cwd=ROOT)
    subprocess.run([str(program), "--synthetic"], check=True, cwd=ROOT)
    return program


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True, type=Path)
    parser.add_argument("--output-dir", required=True, type=Path)
    options = parser.parse_args()
    manifest_path = options.manifest.resolve()
    output = options.output_dir.resolve()
    debug = (ROOT / "debug").resolve()
    if debug != output and debug not in output.parents:
        parser.error("Real screenshot/OCR artifacts must stay under this project's debug directory")
    cases = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    if not isinstance(cases, list) or not cases:
        parser.error("Manifest must be a nonempty array of screenshot cases")
    output.mkdir(parents=True, exist_ok=True)
    helper = build_helper(output)
    ocr = OfflineOcr(output) if any("ocr_path" not in case for case in cases) else None
    results = []
    try:
        for index, case in enumerate(cases, 1):
            label = case["label"]
            prefix = f"{index:02d}-" + re.sub(r"[^\w.-]", "_", label)
            source = Path(case["path"])
            if not source.is_absolute():
                source = manifest_path.parent / source
            with Image.open(source) as original:
                original_size = original.size
                rect = case.get("client_rect", [0, 0, *original.size])
                x, y, width, height = rect
                if min(x, y) < 0 or min(width, height) <= 0 or x + width > original.width or y + height > original.height:
                    raise ValueError("Client crop falls outside screenshot: " + label)
                if "client_rect" not in case and original.size != (1920, 1080):
                    raise ValueError("Non-client screenshot requires an explicit client_rect: " + label)
                normalized = original.convert("RGB").crop((x, y, x + width, y + height))
                if normalized.size != (1920, 1080):
                    normalized = normalized.resize((1920, 1080), Image.Resampling.LANCZOS)
            original_copy = output / (prefix + "-source" + source.suffix)
            if source.resolve() != original_copy.resolve():
                shutil.copy2(source, original_copy)
            png_path, rgb_path = output / (prefix + "-client.png"), output / (prefix + "-client.rgb")
            normalized.save(png_path)
            rgb_path.write_bytes(normalized.tobytes())
            if "ocr_path" in case:
                if original_size != (1920, 1080) or rect != [0, 0, 1920, 1080]:
                    raise ValueError("Captured OCR requires unchanged 1920x1080 client geometry: " + label)
                captured_path = Path(case["ocr_path"])
                if not captured_path.is_absolute():
                    captured_path = manifest_path.parent / captured_path
                captured = json.loads(captured_path.read_text(encoding="utf-8-sig"))
                if isinstance(captured, dict):
                    captured = captured["ocr"]
                # Production BjxLoginFrame already discarded low-confidence OCR.
                words = [{**word, "score": word.get("score", 1.0)} for word in captured]
            else:
                words = ocr.read(normalized)
            ocr_path = output / (prefix + "-ocr.json")
            ocr_path.write_text(json.dumps({"label": label, "original_size": original_size, "client_rect": rect,
                                           "normalized_size": [1920, 1080], "ocr": words,
                                           "check_stale_daily_dot": case.get("check_stale_daily_dot", False)}, ensure_ascii=False, indent=2), encoding="utf-8")
            result_path = output / (prefix + "-vision.json")
            subprocess.run([str(helper), str(png_path), str(rgb_path), str(ocr_path), str(result_path)], check=True, cwd=ROOT)
            data = json.loads(result_path.read_text(encoding="utf-8"))
            observed = data["result"]
            actual = {"red_dots": len(observed["red_dots"]), "new_badges": len(observed["new_badges"]), "gold_buttons": len(observed["gold_buttons"]),
                      "disabled_buttons": len(observed["disabled_buttons"]),
                      "selected_menus": len(observed["selected_menus"]), "selected_texts": [word["text"] for word in observed["selected_menus"]],
                      "daily_done": observed["daily_done"], "daily_ready": observed["daily_ready"],
                      "promotion_footer": observed["promotion_footer"]}
            for key, expected in case.get("expect", {}).items():
                assert key in actual, f"Unknown expectation {key}"
                assert actual[key] == expected, f"{label}: {key} expected {expected}, got {actual[key]}"
            results.append({"label": label, "actual": actual, "expect": case.get("expect", {}), "analyzer_checks": data["checks"]})
            print("PASS: " + label + "; " + json.dumps(actual, ensure_ascii=False), flush=True)
    finally:
        if ocr:
            ocr.close()
    (output / "results.json").write_text(json.dumps(results, ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"PASS: {len(results)} offline Maa OCR/production-vision replays; no Controller, Agent, game or input API", flush=True)


if __name__ == "__main__":
    main()

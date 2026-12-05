using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed partial class BjxMaaLoginUi : IBjxLoginUi, IDisposable
{
    private const string Dll = "MaaAgentServer.dll";
    private const string PasswordDialogClass = "XGLoginByPwdImpl";
    private const string UserCenterClass = "UserCenter";
    private const ulong FramePoolScreencap = 2, ScreenDcScreencap = 32;
    private readonly IntPtr context, tasker, controller, window;
    private readonly string expectedCharacter;
    internal bool ReadPeriodicIdentity;
    private IntPtr inputWindow, popupController, popupWindow;
    private bool popupUsesForegroundCapture;
    private readonly JavaScriptSerializer json = new JavaScriptSerializer();
    internal BjxMaaLoginUi(IntPtr ctx, bool requireForeground = true, string expectedCharacter = null)
    {
        context = ctx;
        this.expectedCharacter = expectedCharacter;
        tasker = MaaContextGetTasker(ctx);
        controller = MaaTaskerGetController(tasker);
        window = BoundControllerWindow(controller);
        BjxGameProcess.RequireWindow(window);
        BjxGameProcess.EnsureWindowedSize(window, 1920, 1080);
        inputWindow = SelectInputWindow();
        SetWindowPos(inputWindow, IntPtr.Zero, 0, 0, 0, 0, 0x0043);
        SetForegroundWindow(inputWindow);
        if (GetForegroundWindow() != inputWindow)
        {
            SetWindowPos(inputWindow, new IntPtr(-1), 0, 0, 0, 0, 0x0003);
            SetWindowPos(inputWindow, new IntPtr(-2), 0, 0, 0, 0, 0x0003);
            SetForegroundWindow(inputWindow);
        }
        Delay(800);
        inputWindow = WaitForCaptureWindow();
        if (!IsProtocolDialog(inputWindow)) Guard(requireForeground);
    }
    public DateTime Now { get { return DateTime.UtcNow; } }
    public bool Cancelled { get { return MaaTaskerStopping(tasker) != 0; } }
    public void Log(string message) { Console.WriteLine(message); }
    public void Delay(int milliseconds)
    {
        for (int elapsed = 0; elapsed < milliseconds; elapsed += 100)
        {
            if (Cancelled) throw new OperationCanceledException();
            Thread.Sleep(Math.Min(100, milliseconds - elapsed));
        }
    }
    public BjxLoginFrame Capture()
    {
        byte[] ignored;
        for (int attempt = 0; ; attempt++)
        {
            try { return CaptureCore(false, out ignored); }
            catch (InvalidOperationException)
            {
                if (attempt >= 2 || Cancelled) throw;
                // A verified SDK modal can disappear during its read-only foreground capture.
                // Discard the old controller. Input guards and credential operations are never retried here.
                IntPtr next = SelectInputWindow();
                if (next == inputWindow) throw;
                string nextClass = ClassName(next);
                if (next != window && nextClass != PasswordDialogClass && nextClass != UserCenterClass &&
                    nextClass != "LoginSuccess" && !IsProtocolDialog(next)) throw;
                DropPopup();
                Log("BJX 登录窗口在截图期间切换，重新读取当前窗口");
                Delay(100);
            }
        }
    }
    internal BjxLoginFrame CaptureWithPixels(out byte[] png)
    {
        return CaptureCore(true, out png);
    }
    internal BjxLoginFrame CaptureForTea(out byte[] png)
    {
        return CaptureCore(true, out png, true);
    }
    private BjxLoginFrame CaptureCore(bool includePixels, out byte[] png, bool tea = false, bool tenSolo = false, string walkingToast = null, string fightCharacter = null, bool afterChatClick = false)
    {
        png = null;
        inputWindow = WaitForCaptureWindow();
        if (IsProtocolDialog(inputWindow))
        {
            DropPopup();
            if (includePixels) throw new InvalidOperationException("无界正在等待手动确认用户协议与隐私政策");
            return new BjxLoginFrame { Window = inputWindow.ToInt64(), ProtocolDialog = true };
        }
        if (ClassName(inputWindow) == "LoginSuccess") return new BjxLoginFrame { Window = inputWindow.ToInt64() };
        IntPtr image = MaaImageBufferCreate();
        IntPtr detail = MaaStringBufferCreate();
        try
        {
            if (inputWindow == window)
            {
                DropPopup();
                CaptureBoundGame(image);
            }
            else CapturePopup(image);
            DateTime capturedAt = DateTime.UtcNow;
            if (MaaImageBufferWidth(image) != 1920 || MaaImageBufferHeight(image) != 1080)
                throw new InvalidOperationException("登录截图必须为 1920×1080，请检查控制器缩放");
            if (fightCharacter!=null && inputWindow==window) CheckFightInjury(image,detail,fightCharacter);
            if (ReadCaveGateInjury && expectedCharacter!=null && !includePixels && inputWindow==window)
            {
                var injured=ReadInjuredPortrait(image,detail,expectedCharacter);
                if (injured!=null)
                {
                    injured.CapturedAt=capturedAt;
                    Log("BJX 入本接续时已从右下重伤图案与本人气血核实角色");
                    return injured;
                }
            }
            // Preserve the exact frame containing the transient toast for all HUD, lock and role checks below.
            BjxLoginText transition = walkingToast != null && inputWindow == window
                ? CaptureWalkingToast(image,detail,walkingToast,ref capturedAt) : null;
            if (Environment.GetEnvironmentVariable("BJX_SESSION_CAPTURE") == "1") SaveDiagnosticFrame(image);
            // Pixels and OCR must describe the same frame, with no second screenshot for colour checks.
            if (includePixels) png = EncodedFrame(image);
            long id = MaaContextRunRecognitionDirect(context, Utf8("OCR"),
                Utf8("{\"roi\":[0,0,1920,1080],\"expected\":\".*\",\"threshold\":0.65}"), image);
            byte hit;
            Rect box;
            if (MaaTaskerGetRecognitionDetail(tasker, id, IntPtr.Zero, IntPtr.Zero, out hit, out box,
                detail, IntPtr.Zero, IntPtr.Zero) == 0)
                throw new InvalidOperationException("登录文字识别失败");
            var frame = new BjxLoginFrame { Window = inputWindow.ToInt64(), LoginPopup = inputWindow != window,
                PasswordDialog = ClassName(inputWindow) == PasswordDialogClass, CapturedAt=capturedAt };
            var data = json.DeserializeObject(ReadUtf8(MaaStringBufferGet(detail))) as Dictionary<string, object>;
            if (data == null || !data.ContainsKey("all")) return frame;
            foreach (object item in (IEnumerable)data["all"])
            {
                var record = item as Dictionary<string, object>;
                if (record == null || !record.ContainsKey("text") || !record.ContainsKey("box")) continue;
                if (record.ContainsKey("score") && Convert.ToDouble(record["score"], CultureInfo.InvariantCulture) < 0.65) continue;
                var values = new List<int>();
                foreach (object value in (IEnumerable)record["box"]) values.Add(Convert.ToInt32(value, CultureInfo.InvariantCulture));
                if (values.Count != 4) continue;
                frame.Texts.Add(new BjxLoginText { Text = ((string)record["text"]).Trim(), X = values[0], Y = values[1], Width = values[2], Height = values[3], Window = frame.Window });
            }
            var chat = inputWindow == window ? ReadChatArrow(image) : BjxChatArrow.Unknown;
            if (inputWindow == window) frame.SeparateChatRows(chat == BjxChatArrow.Down);
            if (ReadingRoyaleMartial && inputWindow == window && BjxHudPreparation.MartialPage(frame))
            {
                foreach (var word in ReadRegion(frame,image,detail,0,152,253,786))
                    BjxTenSoloVision.ReplaceNearbyReading(frame,word);
            }
            if (inputWindow == window && frame.TitleLayout)
            {
                // The glowing login label disappears in whole-screen OCR. Re-read the same image.
                if (frame.TitleConnect == null)
                    frame.Texts.AddRange(ReadRegion(frame, image, detail, 857, 710, 205, 72).Where(t => t.Text == "登录游戏"));
                IntPtr pixels = MaaImageBufferGetRawData(image);
                int channels = MaaImageBufferChannels(image);
                if (pixels != IntPtr.Zero && (channels == 3 || channels == 4))
                    frame.TitleAgreementChecked = BjxLoginFrame.HasTitleCheckmark(delegate(int x, int y) {
                        int at = (y * 1920 + x) * channels;
                        return Math.Min(Marshal.ReadByte(pixels, at), Math.Min(Marshal.ReadByte(pixels, at + 1), Marshal.ReadByte(pixels, at + 2)));
                    });
            }
            // Full-frame OCR can miss every top label against trees, as well as the small level.
            // A coherent name/health panel can trigger same-image ROI reads, but cannot prove
            // Main or identity: those still require three exact labels and the exact CSV name.
            if (frame.NeedsHudLabelRead)
            {
                AddHudLabel(frame, image, detail, "花萼楼", 1300, 60, 110, 40);
                AddHudLabel(frame, image, detail, "行记", 1390, 60, 80, 40);
                AddHudLabel(frame, image, detail, "背包", 1550, 60, 85, 40);
                AddHudLabel(frame, image, detail, "菜单", 1835, 55, 85, 45);
            }
            // Do not substitute OCR aliases or guessed button coordinates when foliage obscures small glyphs.
            if (frame.NeedsEnlargedFlowerLabel) AddEnlargedFlowerLabel(frame, image, detail);
            if (expectedCharacter!=null || tenSolo && TenSoloScripted)
                frame.RecheckDungeonPartyTabs((x,y,w,h)=>ReadRegion(frame,image,detail,x,y,w,h));
            if (expectedCharacter != null)
            {
                byte[] source = png;
                frame.RecheckDungeonResume(expectedCharacter, (x,y,w,h) => ReadRegion(frame,image,detail,x,y,w,h), label => {
                    if (source == null) source = EncodedFrame(image);
                    var region = label == "退出" ? new System.Drawing.Rectangle(1624,62,65,34) : new System.Drawing.Rectangle(1843,57,69,38);
                    AddWhiteHudLabel(frame,source,detail,label,region);
                });
            }
            if (frame.NeedsTopLeftLevel)
                frame.AddTopLeftLevelEvidence(ReadRegion(frame, image, detail, 122, 70, 46, 32));
            if (frame.NeedsTopLeftLevel)
                frame.AddTopLeftLevelEvidence(ReadRegion(frame, image, detail, 110, 68, 80, 42));
            if (expectedCharacter != null && frame.Main && !BjxLoginFlow.OwnCharacterMatches(frame, expectedCharacter))
                frame.AddPortraitEvidence(expectedCharacter,
                    ReadRegion(frame, image, detail, 175, 12, 150, 40),
                    ReadRegion(frame, image, detail, 110, 68, 80, 42));
            if (expectedCharacter != null && frame.Main && !frame.LoginPopup && (ReadPeriodicIdentity
                ? !BjxLoginFlow.OwnPortraitMatches(frame,expectedCharacter) : !BjxLoginFlow.OwnCharacterMatches(frame, expectedCharacter)))
                frame.AddBottomCharacterEvidence(expectedCharacter,
                    ReadRegion(frame, image, detail, 906, 995, 137, 32),
                    ReadRegion(frame, image, detail, 868, 1025, 215, 23));
            if (tea && !frame.PasswordDialog && frame.Texts.Any(t => t.Text == "红尘侠影" && t.X < 450 && t.Y < 90))
            {
                // 侠客名在竖排中紧挨职责图标，分区识别可避开图标被误读成姓名前缀。
                var names = ReadRegion(frame, image, detail, 0, 207, 1920, 126);
                if (names.Count > 0)
                {
                    frame.Texts.RemoveAll(t => t.Y >= 155 && t.Y <= 310 && t.Height > t.Width &&
                        names.Any(name => Math.Abs(name.X - t.X) < 25 && name.Height > name.Width));
                    frame.Texts.AddRange(names);
                }
            }
            if (tea && frame.Texts.Any(t => t.Text == "开始翻阅" || t.Text.StartsWith("喝茶次数", StringComparison.Ordinal)))
            {
                // 左侧蓝色茶饼余额和右侧紫色茶饼余额离得很近，分别保留左侧数字的读数。
                frame.Texts.RemoveAll(t => t.X >= 1520 && t.X < 1573 && t.Y < 72);
                var balance = ReadRegion(frame, image, detail, 1531, 12, 41, 60)
                    .Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.Text, "^[0-9]{1,4}$")).ToList();
                // The wider crop avoids the icon edge clipping zero. Its answer can
                // confirm depletion, but cannot make an unknown positive balance spendable.
                if (balance.Count == 0)
                    balance.AddRange(ReadRegion(frame, image, detail, 1522, 15, 44, 55).Where(t => t.Text == "0"));
                frame.Texts.AddRange(balance);

                // Only use the purple balance to establish that an ignored click is safe to retry.
                frame.Texts.RemoveAll(t => t.X >= 1625 && t.X < 1696 && t.Y < 75);
                if (balance.Count == 1 && balance[0].Text != "0")
                    frame.Texts.AddRange(ReadRegion(frame, image, detail, 1630, 20, 66, 55));
            }
            if (transition!=null && tenSolo && TenSoloScripted && TenSoloPortrait!=null)
                RecheckDungeonHudHealth(frame,image,detail,png);
            if (tenSolo) AddTenSoloEvidence(frame, image, png, detail,transition!=null && transition.Text=="已关闭自动前进");
            if (transition != null) BjxTenSoloVision.ReplaceNearbyReading(frame,transition);
            if (inputWindow == window && walkingToast == null && fightCharacter == null &&
                AdjustChat(frame, chat, afterChatClick))
                return CaptureCore(includePixels, out png, tea, tenSolo, null, null, true);
            return frame;
        }
        finally { MaaStringBufferDestroy(detail); MaaImageBufferDestroy(image); }
    }
    private void CaptureBoundGame(IntPtr image)
    {
        if (MaaControllerWait(controller, MaaControllerPostScreencap(controller)) != 3000 || MaaControllerCachedImage(controller, image) == 0)
            throw new InvalidOperationException("登录画面截图失败，请检查无界窗口");
    }
    private void AddHudLabel(BjxLoginFrame frame, IntPtr image, IntPtr detail, string label, int x, int y, int width, int height)
    {
        if (frame.Texts.Any(t => t.X >= 1250 && t.Y < 120 && t.Text == label)) return;
        var matches = ReadRegion(frame, image, detail, x, y, width, height).Where(t => t.Text == label).ToList();
        if (matches.Count == 1) frame.Texts.Add(matches[0]);
    }
    private List<BjxLoginText> ReadRegion(BjxLoginFrame frame, IntPtr image, IntPtr detail, int x, int y, int width, int height)
    {
        var matches = new List<BjxLoginText>();
        long id = MaaContextRunRecognitionDirect(context, Utf8("OCR"), Utf8(json.Serialize(new {
            roi = new[] { x, y, width, height }, expected = ".*", threshold = 0.65
        })), image);
        byte hit; Rect box;
        if (MaaTaskerGetRecognitionDetail(tasker, id, IntPtr.Zero, IntPtr.Zero, out hit, out box,
            detail, IntPtr.Zero, IntPtr.Zero) == 0) return matches;
        var data = json.DeserializeObject(ReadUtf8(MaaStringBufferGet(detail))) as Dictionary<string, object>;
        if (data == null || !data.ContainsKey("all")) return matches;
        foreach (object item in (IEnumerable)data["all"])
        {
            var record = item as Dictionary<string, object>;
            if (record == null || !record.ContainsKey("text") || !record.ContainsKey("box")) continue;
            if (record.ContainsKey("score") && Convert.ToDouble(record["score"], CultureInfo.InvariantCulture) < 0.65) continue;
            string observed = ((string)record["text"]).Trim();
            var values = new List<int>();
            foreach (object value in (IEnumerable)record["box"]) values.Add(Convert.ToInt32(value, CultureInfo.InvariantCulture));
            if (values.Count != 4) continue;
            double cx = values[0] + values[2] / 2.0, cy = values[1] + values[3] / 2.0;
            if (cx < x || cx >= x + width || cy < y || cy >= y + height) continue;
            matches.Add(new BjxLoginText { Text = observed, X = values[0], Y = values[1], Width = values[2], Height = values[3], Window = frame.Window });
        }
        return matches;
    }
    private static byte[] EncodedFrame(IntPtr image)
    {
        IntPtr encoded = MaaImageBufferGetEncoded(image);
        byte[] source = new byte[checked((int)MaaImageBufferGetEncodedSize(image))];
        Marshal.Copy(encoded, source, 0, source.Length);
        return source;
    }
    private void AddEnlargedFlowerLabel(BjxLoginFrame frame, IntPtr image, IntPtr detail)
    {
        byte[] source = EncodedFrame(image);
        ReadEnlargedFlower(frame, detail, source, false);
        if (frame.NeedsEnlargedFlowerLabel) ReadEnlargedFlower(frame, detail, source, true);
    }
    private void ReadEnlargedFlower(BjxLoginFrame frame, IntPtr detail, byte[] source, bool whiteOnly)
    {
        byte[] enlarged = BjxLoginHudPixels.PrepareFlowerLabel(source, whiteOnly);
        if (enlarged == null) return;
        IntPtr localImage = MaaImageBufferCreate();
        GCHandle pinned = GCHandle.Alloc(enlarged, GCHandleType.Pinned);
        try
        {
            if (MaaImageBufferSetEncoded(localImage, pinned.AddrOfPinnedObject(), (ulong)enlarged.Length) == 0) return;
            frame.AddEnlargedFlowerEvidence(ReadRegion(frame, localImage, detail, 0, 0, 366, 156));
        }
        finally { pinned.Free(); MaaImageBufferDestroy(localImage); }
    }
    public void Click(BjxLoginText target)
    {
        Guard(true);
        ClickGuarded(target);
    }
    // 关闭等待受进程模块的总截止时间约束，不在回调里再等待30秒焦点。
    internal bool TryConfirmClose()
    {
        BjxLoginFrame frame = Capture();
        BjxLoginText confirm = BjxLoginFlow.CloseConfirmation(frame);
        if (confirm == null || inputWindow != window || GetForegroundWindow() != inputWindow) return false;
        Guard(false);
        if (GetForegroundWindow() != inputWindow) return false;
        ClickGuarded(confirm);
        Log("BJX 已确认退出游戏，等待原进程结束");
        return true;
    }
    private void ClickGuarded(BjxLoginText target)
    {
        if (target.Window != 0 && target.Window != inputWindow.ToInt64())
            throw new InvalidOperationException("登录窗口已经变化，停止使用旧识别位置");
        if (target.Width <= 0 || target.Height <= 0 || target.X < 0 || target.Y < 0 ||
            target.X + target.Width > 1920 || target.Y + target.Height > 1080)
            throw new InvalidOperationException("登录识别目标超出窗口");
        int status = inputWindow == window
            ? MaaControllerWait(controller, MaaControllerPostClick(controller, target.X + target.Width / 2, target.Y + target.Height / 2))
            : LocalMaa.MaaControllerWait(popupController, LocalMaa.MaaControllerPostClick(popupController, target.X + target.Width / 2, target.Y + target.Height / 2));
        if (status != 3000)
            throw new InvalidOperationException("登录点击失败");
    }
    public void Escape()
    {
        PressGameKey(27, "打开游戏菜单失败");
    }
    internal void PressGameKey(int key, string failure = "循环按键发送失败")
    {
        Guard(true);
        if (inputWindow != window) throw new InvalidOperationException("登录弹窗中不执行游戏按键");
        if (Cancelled) throw new OperationCanceledException();
        if (MaaControllerWait(controller, MaaControllerPostClickKey(controller, key)) != 3000)
            throw new InvalidOperationException(failure);
    }
    internal void ScrollSignInMenu(bool down)
    {
        Guard(true);
        if (inputWindow != window) throw new InvalidOperationException("登录弹窗中不滚动签到菜单");
        // Short, slower swipes keep adjacent menu viewports overlapping; the flow
        // waits for the viewport to settle before using a fresh click target.
        int start = down ? 730 : 480, end = down ? 480 : 730;
        if (MaaControllerWait(controller, MaaControllerPostSwipe(controller, 320, start, 320, end, 800)) != 3000)
            throw new InvalidOperationException("签到菜单滚动失败");
    }
    internal void SwipeTeaCards(bool towardsRight)
    {
        Guard(true);
        if (inputWindow != window) throw new InvalidOperationException("登录弹窗中不滚动侠客列表");
        int start = towardsRight ? 1480 : 440, end = towardsRight ? 440 : 1480;
        if (MaaControllerWait(controller, MaaControllerPostSwipe(controller, start, 525, end, 525, 650)) != 3000)
            throw new InvalidOperationException("滚动侠客列表失败");
    }
    public void Fill(BjxLoginText target, string value)
    {
        Click(target);
        Delay(150);
        Guard(true);
        // Maa 的 InputText 会记录明文。密码不进入 Pipeline、命令行、剪贴板或 Maa 输入日志。
        try
        {
            Send(new[] { Key(17, false), Key(65, false), Key(65, true), Key(17, true) });
            Guard(true);
            var input = new List<Input>();
            input.Add(Key(8, false)); input.Add(Key(8, true));
            foreach (char character in value)
            {
                input.Add(Unicode(character, false)); input.Add(Unicode(character, true));
            }
            Send(input.ToArray());
        }
        finally { try { Send(new[] { Key(65, true), Key(17, true) }); } catch { } }
        Delay(150);
    }
    private void Guard(bool input)
    {
        CheckInputTarget();
        if (!input || GetForegroundWindow() == inputWindow) return;

        Log("BJX 等待无界窗口回到前台，30秒内可继续，期间不发送键鼠");
        DateTime until = DateTime.UtcNow.AddSeconds(30);
        while (GetForegroundWindow() != inputWindow && DateTime.UtcNow < until)
        {
            CheckInputTarget();
            Delay(100);
        }
        // 即使前台在进入循环之前就已恢复，也要丢弃旧窗口或尺寸的坐标。
        CheckInputTarget();
        if (GetForegroundWindow() != inputWindow)
            throw new InvalidOperationException("等待游戏前台超时；请切回无界后重试");
    }
    private void CheckInputTarget()
    {
        if (Cancelled) throw new OperationCanceledException();
        BjxGameProcess.RequireWindow(window);
        IntPtr current = SelectInputWindow();
        if (IsProtocolDialog(current)) throw new BjxLoginWindowChangedException();
        if (current != inputWindow || !HasExpectedClientSize(inputWindow))
        {
            string popup = current != window ? ClassName(current) : "";
            if (inputWindow == window &&
                (current == window || popup == UserCenterClass || popup == PasswordDialogClass || popup == "LoginSuccess"))
                throw new BjxLoginWindowChangedException();
            throw new InvalidOperationException("无界客户区已改变，停止本次输入");
        }
    }
    internal static bool HasExpectedClientSize(IntPtr handle)
    {
        int[] size = BjxGameProcess.ClientSizeInPixels(handle);
        return size[0] == 1920 && size[1] == 1080;
    }
    private IntPtr WaitForCaptureWindow()
    {
        DateTime until = DateTime.UtcNow.AddSeconds(3);
        while (true)
        {
            if (Cancelled) throw new OperationCanceledException();
            BjxGameProcess.RequireWindow(window);
            IntPtr candidate = SelectInputWindow();
            // A new SDK window can appear before its client area has reached the final size.
            if (ClassName(candidate) == "LoginSuccess" || IsProtocolDialog(candidate) ||
                (HasExpectedClientSize(candidate) && SelectInputWindow() == candidate))
                return candidate;
            if (DateTime.UtcNow >= until)
                throw new InvalidOperationException("无界登录窗口未稳定到 1920×1080，已停止截图");
            Delay(100);
        }
    }
    private IntPtr SelectInputWindow()
    {
        IntPtr popup = GetLastActivePopup(window);
        if (popup == IntPtr.Zero || popup == window || !IsWindowVisible(popup)) return window;
        uint parentPid, popupPid;
        GetWindowThreadProcessId(window, out parentPid); GetWindowThreadProcessId(popup, out popupPid);
        string popupClass = ClassName(popup);
        if (!IsWindow(popup) || GetLastActivePopup(window) != popup) return window;
        if (parentPid != popupPid)
            throw new InvalidOperationException("检测到无法核实归属的登录弹窗，停止输入（窗口类：" + popupClass + "）");
        IntPtr owner = popup;
        for (int count = 0; count < 16 && owner != window && owner != IntPtr.Zero; count++) owner = GetWindow(owner, 4);
        if (owner != window)
        {
            if (!IsWindow(popup) || GetLastActivePopup(window) != popup) return window;
            throw new InvalidOperationException("登录弹窗不属于当前绑定无界，停止输入");
        }
        return popup;
    }
    private static string ClassName(IntPtr handle)
    {
        var name = new StringBuilder(256); GetClassName(handle, name, name.Capacity); return name.ToString();
    }
    private bool IsProtocolDialog(IntPtr candidate)
    {
        // SelectInputWindow already verified this modal's process and owner chain. It only permits waiting.
        return candidate != window && ClassName(candidate) == "ProtocolConfirm";
    }
    private void CapturePopup(IntPtr image)
    {
        if (popupWindow != inputWindow)
        {
            DropPopup();
            string library = Path.Combine(BjxSessionActions.Project, "maafw", "MaaFramework.dll");
            if (LoadLibraryEx(library, IntPtr.Zero, 0x1100) == IntPtr.Zero)
                throw new InvalidOperationException("无法加载登录窗口截图组件");
            if (!TryConnectPopup(FramePoolScreencap))
            {
                string popupClass = ClassName(inputWindow);
                if (popupClass != PasswordDialogClass && popupClass != UserCenterClass)
                    throw new InvalidOperationException("无法连接当前无界的登录弹窗（窗口类：" + popupClass + "）");
                Guard(true);
                if (!TryConnectPopup(ScreenDcScreencap))
                    throw new InvalidOperationException("无法连接无界登录弹窗的前台截图（窗口类：" + popupClass + "）");
                Log("BJX 登录弹窗已切换为前台截图（" + popupClass + "）");
            }
        }
        if (popupUsesForegroundCapture) Guard(true);
        IntPtr localImage = LocalMaa.MaaImageBufferCreate();
        try
        {
            if (LocalMaa.MaaControllerWait(popupController, LocalMaa.MaaControllerPostScreencap(popupController)) != 3000 ||
                LocalMaa.MaaControllerCachedImage(popupController, localImage) == 0)
                throw new InvalidOperationException("无法截取当前登录弹窗");
            if (popupUsesForegroundCapture)
            {
                Guard(false);
                if (GetForegroundWindow() != inputWindow)
                    throw new InvalidOperationException("截图时无界登录弹窗已离开前台，已停止登录");
            }
            IntPtr encoded = LocalMaa.MaaImageBufferGetEncoded(localImage);
            if (MaaImageBufferSetEncoded(image, encoded, LocalMaa.MaaImageBufferGetEncodedSize(localImage)) == 0)
                throw new InvalidOperationException("无法读取登录弹窗图片");
        }
        finally { LocalMaa.MaaImageBufferDestroy(localImage); }
    }
    private bool TryConnectPopup(ulong captureMethod)
    {
        IntPtr candidate = LocalMaa.MaaWin32ControllerCreate(inputWindow, captureMethod, 1, 1);
        if (candidate == IntPtr.Zero) return false;
        try
        {
            byte raw = 1;
            if (LocalMaa.MaaControllerSetOption(candidate, 3, ref raw, 1) == 0 ||
                LocalMaa.MaaControllerWait(candidate, LocalMaa.MaaControllerPostConnection(candidate)) != 3000)
                return false;
            popupController = candidate;
            popupWindow = inputWindow;
            popupUsesForegroundCapture = captureMethod == ScreenDcScreencap;
            return true;
        }
        finally { if (popupController != candidate) LocalMaa.MaaControllerDestroy(candidate); }
    }
    private void DropPopup()
    {
        if (popupController != IntPtr.Zero) LocalMaa.MaaControllerDestroy(popupController);
        popupController = popupWindow = IntPtr.Zero;
        popupUsesForegroundCapture = false;
    }
    public void Dispose() { DropPopup(); }
    private static void SaveDiagnosticFrame(IntPtr image)
    {
        // 仅开发验收显式开启。含可见账号的截图只保存在本机被Git忽略的debug目录。
        string directory = Path.Combine(BjxSessionActions.Project, "debug", "login-capture");
        Directory.CreateDirectory(directory);
        string target = Path.Combine(directory, "last-frame.png");
        IntPtr encoded = MaaImageBufferGetEncoded(image);
        byte[] bytes = new byte[checked((int)MaaImageBufferGetEncodedSize(image))];
        Marshal.Copy(encoded, bytes, 0, bytes.Length);
        string temporary = target + ".tmp";
        File.WriteAllBytes(temporary, bytes);
        if (File.Exists(target)) File.Replace(temporary, target, null); else File.Move(temporary, target);
    }
    internal static IntPtr BoundWindow(IntPtr context)
    {
        IntPtr tasker = MaaContextGetTasker(context);
        return BoundControllerWindow(MaaTaskerGetController(tasker));
    }
    private static IntPtr BoundControllerWindow(IntPtr controller)
    {
        IntPtr info = MaaStringBufferCreate();
        try
        {
            if (controller == IntPtr.Zero || MaaControllerGetInfo(controller, info) == 0)
                throw new InvalidOperationException("无法读取绑定的无界窗口");
            var data = new JavaScriptSerializer().DeserializeObject(ReadUtf8(MaaStringBufferGet(info))) as Dictionary<string, object>;
            if (data == null || !data.ContainsKey("type") || (string)data["type"] != "win32" || !data.ContainsKey("hwnd"))
                throw new InvalidOperationException("当前连接不是无界 Windows 窗口");
            return new IntPtr(Convert.ToInt64(data["hwnd"], CultureInfo.InvariantCulture));
        }
        finally { MaaStringBufferDestroy(info); }
    }
    internal static byte[] Utf8(string value) { return Encoding.UTF8.GetBytes(value + "\0"); }
    internal static string ReadUtf8(IntPtr pointer)
    {
        if (pointer == IntPtr.Zero) return "";
        int size = 0;
        while (Marshal.ReadByte(pointer, size) != 0) size++;
        byte[] bytes = new byte[size]; Marshal.Copy(pointer, bytes, 0, size);
        return Encoding.UTF8.GetString(bytes);
    }
    [StructLayout(LayoutKind.Sequential)] private struct Rect { internal int X, Y, Width, Height; }
    // x64 INPUT = DWORD type + 4-byte padding + 32-byte union.
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input
    {
        [FieldOffset(0)] internal uint Type;
        [FieldOffset(8)] internal ushort Key;
        [FieldOffset(10)] internal ushort Scan;
        [FieldOffset(12)] internal uint Flags;
    }
    private static Input Key(ushort key, bool up) { return new Input { Type = 1, Key = key, Flags = up ? 2U : 0U }; }
    private static Input Unicode(char c, bool up) { return new Input { Type = 1, Scan = c, Flags = 4U | (up ? 2U : 0U) }; }
    internal static bool TrySendShiftC(IntPtr boundWindow)
    {
        const ushort leftShift = 0xA0, c = 0x43;
        Input[] down = { Key(leftShift, false), Key(c, false) };
        Input[] up = { Key(c, true), Key(leftShift, true) };
        int size = Marshal.SizeOf(typeof(Input));
        if (GetForegroundWindow() != boundWindow) return false;
        uint pressed = SendInput((uint)down.Length, down, size);
        if (pressed > 0)
        {
            try { if (pressed == down.Length) Thread.Sleep(40); }
            finally { SendInput((uint)up.Length, up, size); }
        }
        if (pressed != down.Length) throw new InvalidOperationException("系统拒绝吃鸡组合键输入");
        return true;
    }
    private static void Send(Input[] input)
    {
        if (SendInput((uint)input.Length, input, Marshal.SizeOf(typeof(Input))) != input.Length)
            throw new InvalidOperationException("系统拒绝登录键盘输入，请检查权限");
    }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, Input[] input, int size);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr MaaContextGetTasker(IntPtr context);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern byte MaaTaskerStopping(IntPtr tasker);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern long MaaTaskerPostStop(IntPtr tasker);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaTaskerGetController(IntPtr tasker);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte MaaControllerGetInfo(IntPtr controller, IntPtr buffer);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostScreencap(IntPtr controller);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostClick(IntPtr controller, int x, int y);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostSwipe(IntPtr controller, int x1, int y1, int x2, int y2, int duration);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaControllerPostClickKey(IntPtr controller, int key);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int MaaControllerWait(IntPtr controller, long id);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte MaaControllerCachedImage(IntPtr controller, IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaImageBufferCreate();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void MaaImageBufferDestroy(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int MaaImageBufferWidth(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern int MaaImageBufferHeight(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte MaaImageBufferSetEncoded(IntPtr image, IntPtr encoded, ulong size);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaImageBufferGetEncoded(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern ulong MaaImageBufferGetEncodedSize(IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaStringBufferCreate();
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern void MaaStringBufferDestroy(IntPtr buffer);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr MaaStringBufferGet(IntPtr buffer);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern long MaaContextRunRecognitionDirect(IntPtr context, byte[] type, byte[] param, IntPtr image);
    [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] private static extern byte MaaTaskerGetRecognitionDetail(IntPtr tasker, long id, IntPtr name, IntPtr algorithm, out byte hit, out Rect box, IntPtr detail, IntPtr raw, IntPtr draws);

    // SDK 弹窗拥有独立 HWND。为它创建本地控制器；不将远程 Agent 句柄传给本地库。
    private static class LocalMaa
    {
        private const string Library = "MaaFramework.dll";
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr MaaWin32ControllerCreate(IntPtr window, ulong capture, ulong mouse, ulong keyboard);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void MaaControllerDestroy(IntPtr controller);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern byte MaaControllerSetOption(IntPtr controller, int option, ref byte value, ulong size);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern long MaaControllerPostConnection(IntPtr controller);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int MaaControllerWait(IntPtr controller, long id);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern long MaaControllerPostScreencap(IntPtr controller);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern long MaaControllerPostClick(IntPtr controller, int x, int y);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern byte MaaControllerCachedImage(IntPtr controller, IntPtr image);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr MaaImageBufferCreate();
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void MaaImageBufferDestroy(IntPtr image);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr MaaImageBufferGetEncoded(IntPtr image);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern ulong MaaImageBufferGetEncodedSize(IntPtr image);
    }
}

// Deterministic OCR input derived from one captured frame; originals remain unchanged, with no UI action.
internal static class BjxLoginHudPixels
{
    internal static byte[] PrepareFlowerLabel(byte[] png, bool whiteOnly)
    {
        return PrepareHudLabel(png, new System.Drawing.Rectangle(1300, 60, 110, 40), whiteOnly);
    }
    internal static byte[] PrepareHudLabel(byte[] png, System.Drawing.Rectangle region, bool whiteOnly)
    {
        using (var input = new MemoryStream(png))
        using (var source = new System.Drawing.Bitmap(input))
        {
            if (source.Width != 1920 || source.Height != 1080) return null;
            using (var crop = source.Clone(region, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var enlarged = new System.Drawing.Bitmap(crop.Width * 3 + 36, crop.Height * 3 + 36, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
            using (var graphics = System.Drawing.Graphics.FromImage(enlarged))
            using (var attributes = new System.Drawing.Imaging.ImageAttributes())
            using (var output = new MemoryStream())
            {
                for (int y = 0; y < crop.Height; y++)
                    for (int x = 0; x < crop.Width; x++)
                    {
                        System.Drawing.Color pixel = crop.GetPixel(x, y);
                        int gray = (pixel.R * 299 + pixel.G * 587 + pixel.B * 114 + 500) / 1000;
                        if (whiteOnly)
                        {
                            int low = Math.Min(pixel.R, Math.Min(pixel.G, pixel.B));
                            int high = Math.Max(pixel.R, Math.Max(pixel.G, pixel.B));
                            gray = low > 155 && high - low < 42 ? 255 : 0;
                        }
                        crop.SetPixel(x, y, System.Drawing.Color.FromArgb(gray, gray, gray));
                    }
                graphics.Clear(System.Drawing.Color.Black);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                attributes.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                graphics.DrawImage(crop, new System.Drawing.Rectangle(18, 18, crop.Width * 3, crop.Height * 3), 0, 0, crop.Width, crop.Height,
                    System.Drawing.GraphicsUnit.Pixel, attributes);
                enlarged.Save(output, System.Drawing.Imaging.ImageFormat.Png);
                return output.ToArray();
            }
        }
    }
}

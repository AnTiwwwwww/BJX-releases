using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

// Reuse BJX's bound-window, foreground and cancellation guards for every input.
internal sealed class BjxMaaSignInUi : IBjxSignInUi, IDisposable
{
    private readonly BjxMaaLoginUi ui;
    private readonly string captureSession = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
    private int captureIndex;
    internal BjxMaaSignInUi(IntPtr context) { ui = new BjxMaaLoginUi(context); }
    public DateTime Now { get { return ui.Now; } }
    public bool Cancelled { get { return ui.Cancelled; } }
    public void Click(BjxLoginText target) { ui.Click(target); Trace("click", target); }
    public void Escape() { ui.Escape(); Trace("escape", null); }
    public void ScrollMenu(bool down) { ui.ScrollSignInMenu(down); Trace(down ? "scroll-down" : "scroll-up", null); }
    public void Delay(int milliseconds) { ui.Delay(milliseconds); }
    public void Log(string message) { ui.Log(message); }
    public BjxSignInFrame Capture()
    {
        byte[] png;
        BjxLoginFrame page = ui.CaptureWithPixels(out png);
        if (page.PasswordDialog || png == null || png.Length == 0)
            throw new InvalidOperationException("签到需要已登录的无界主界面，当前是登录弹窗");
        if (Environment.GetEnvironmentVariable("BJX_SESSION_CAPTURE") == "1")
        {
            // Opt-in development acceptance only; never exported with a beta package.
            string directory = Path.Combine(BjxSessionActions.Project, "debug", "signin-capture", captureSession);
            Directory.CreateDirectory(directory);
            string stem = Path.Combine(directory, (++captureIndex).ToString("D4"));
            File.WriteAllBytes(stem + ".png", png);
            File.WriteAllText(stem + ".json", new JavaScriptSerializer().Serialize(page.Texts.Select(t => new { text = t.Text, box = new[] { t.X, t.Y, t.Width, t.Height } }).ToArray()));
        }
        using (var stream = new MemoryStream(png, false))
        using (var bitmap = new Bitmap(stream))
            return BjxSignInVision.Analyze(bitmap, page);
    }
    public void Dispose() { ui.Dispose(); }
    private void Trace(string action, BjxLoginText target)
    {
        if (Environment.GetEnvironmentVariable("BJX_SESSION_CAPTURE") != "1") return;
        string directory = Path.Combine(BjxSessionActions.Project, "debug", "signin-capture", captureSession);
        Directory.CreateDirectory(directory);
        File.AppendAllText(Path.Combine(directory, "actions.jsonl"), new JavaScriptSerializer().Serialize(new {
            utc = DateTime.UtcNow.ToString("o"), frame = captureIndex, action = action,
            text = target == null ? null : target.Text,
            box = target == null ? null : new[] { target.X, target.Y, target.Width, target.Height }
        }) + Environment.NewLine);
    }
}

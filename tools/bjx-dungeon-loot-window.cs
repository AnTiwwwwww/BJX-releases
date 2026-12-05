using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class BjxDungeonLootWindow : Form
{
    private sealed class MainWindowHandle : IWin32Window
    {
        public IntPtr Handle { get; private set; }
        public MainWindowHandle(IntPtr handle) { Handle = handle; }
    }

    internal sealed class Report
    {
        public string run_id { get; set; }
        public string finished_at { get; set; }
        public string title { get; set; }
        public string body { get; set; }
        public DateTimeOffset Finished;
    }

    private readonly IntPtr owner;
    private readonly string directory;
    private readonly ListView history = new ListView();
    private readonly TextBox detail = new TextBox();
    private readonly Label caption = new Label();
    private readonly Label status = new Label();
    private readonly Timer refresh = new Timer { Interval = 2000 };
    private DateTime? lastDirectoryWrite;
    private readonly Dictionary<string, Report> cache = new Dictionary<string, Report>(StringComparer.OrdinalIgnoreCase);

    private BjxDungeonLootWindow(IntPtr ownerHandle)
    {
        owner = ownerHandle;
        directory = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "debug", "dungeon-loot"));
        Text = "BJX · 副本掉落汇总";
        Font = SystemFonts.MessageBoxFont;
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.Manual;
        Size = new Size(960, 625);
        MinimumSize = new Size(650, 390);
        ShowInTaskbar = false;
        Icon = SystemIcons.Application;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var split = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 7, Size = new Size(930, 540),
            SplitterDistance = 400, Panel1MinSize = 195, Panel2MinSize = 240 };
        history.AccessibleName = "副本运行记录";
        history.Dock = DockStyle.Fill;
        history.View = View.Details;
        history.FullRowSelect = true;
        history.MultiSelect = false;
        history.HideSelection = false;
        history.Columns.Add("完成时间", 145);
        history.Columns.Add("角色与副本", 235);
        history.SelectedIndexChanged += delegate { ShowSelection(); };
        history.Resize += delegate { history.Columns[1].Width = Math.Max(120, history.ClientSize.Width - history.Columns[0].Width - 6); };
        split.Panel1.Controls.Add(history);
        var panel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(6, 0, 0, 0) };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        caption.AutoSize = true;
        caption.Margin = new Padding(0, 2, 0, 8);
        detail.AccessibleName = "首领掉落明细";
        detail.Dock = DockStyle.Fill;
        detail.Multiline = true;
        detail.ReadOnly = true;
        detail.ScrollBars = ScrollBars.Vertical;
        detail.BackColor = SystemColors.Window;
        panel.Controls.Add(caption, 0, 0);
        panel.Controls.Add(detail, 0, 1);
        split.Panel2.Controls.Add(panel);
        status.AutoSize = true;
        status.Margin = new Padding(0, 8, 0, 0);
        layout.Controls.Add(split, 0, 0);
        layout.Controls.Add(status, 0, 1);
        Controls.Add(layout);

        Shown += delegate { RefreshHistory(); refresh.Start(); };
        refresh.Tick += delegate {
            if (!IsWindow(owner)) { Close(); return; }
            RefreshHistory();
        };
        FormClosed += delegate { refresh.Dispose(); };
        KeyPreview = true;
        KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
    }

    private void RefreshHistory()
    {
        try
        {
            var folder = new DirectoryInfo(directory);
            if (!folder.Exists)
            {
                if (history.Items.Count > 0) { history.Items.Clear(); ShowSelection(); }
                cache.Clear();
                lastDirectoryWrite = null;
                status.Text = "还没有副本掉落记录。";
                return;
            }
            DateTime changed = folder.LastWriteTimeUtc;
            if (lastDirectoryWrite == changed) return;
            string selected = history.SelectedItems.Count == 0 ? null : history.SelectedItems[0].Name;
            bool onLatest = history.Items.Count == 0 || selected == null || selected == history.Items[0].Name;
            var reports = new List<Report>();
            int unreadable = 0;
            foreach (var file in folder.EnumerateFiles("*.summary.json"))
            {
                string id = file.Name.Substring(0, file.Name.Length - ".summary.json".Length);
                Guid guid;
                if (!Guid.TryParse(id, out guid)) continue;
                Report report;
                if (!cache.TryGetValue(id, out report))
                {
                    report = ReadReport(file, id);
                    if (report == null) { unreadable++; continue; }
                    cache[id] = report;
                }
                reports.Add(report);
            }
            lastDirectoryWrite = unreadable == 0 ? (DateTime?)changed : null;
            var ordered = reports.OrderByDescending(r => r.Finished).ThenBy(r => r.run_id, StringComparer.Ordinal).ToArray();
            if (!ordered.Select(r => r.run_id).SequenceEqual(history.Items.Cast<ListViewItem>().Select(i => i.Name)))
            {
                history.BeginUpdate();
                try
                {
                    history.Items.Clear();
                    foreach (var report in ordered)
                    {
                        var row = new ListViewItem(report.Finished.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")) { Name = report.run_id, Tag = report };
                        row.SubItems.Add(report.title);
                        history.Items.Add(row);
                    }
                    if (history.Items.Count > 0)
                    {
                        var current = onLatest || !history.Items.ContainsKey(selected) ? history.Items[0] : history.Items[selected];
                        current.Selected = true;
                        current.Focused = true;
                        current.EnsureVisible();
                    }
                }
                finally { history.EndUpdate(); }
                ShowSelection();
            }
            status.Text = reports.Count == 0 ? "还没有副本掉落记录。" : "共 " + reports.Count + " 次运行，完成新一轮后自动更新。";
            if (unreadable > 0) status.Text += " 有 " + unreadable + " 份记录暂时无法读取。";
        }
        catch (IOException) { status.Text = "暂时无法读取掉落记录，正在重试。"; lastDirectoryWrite = null; }
        catch (UnauthorizedAccessException) { status.Text = "当前用户无法读取掉落记录。"; lastDirectoryWrite = null; }
    }

    private static Report ReadReport(FileInfo file, string id)
    {
        if (file.Length > 2 * 1024 * 1024) return null;
        try
        {
            var report = new JavaScriptSerializer().Deserialize<Report>(File.ReadAllText(file.FullName));
            if (report == null || !String.Equals(report.run_id, id, StringComparison.OrdinalIgnoreCase) ||
                String.IsNullOrWhiteSpace(report.title) || String.IsNullOrWhiteSpace(report.body) ||
                !DateTimeOffset.TryParse(report.finished_at, CultureInfo.InvariantCulture, DateTimeStyles.None, out report.Finished)) return null;
            return report;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    private void ShowSelection()
    {
        var report = history.SelectedItems.Count == 0 ? null : (Report)history.SelectedItems[0].Tag;
        caption.Text = report == null ? "掉落明细" : report.title;
        detail.Text = report == null ? "" : report.body.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
    }

    internal static int Open(string value)
    {
        long number;
        if (!Int64.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number) || number <= 0) return 2;
        var owner = new IntPtr(number);
        if (!IsWindow(owner)) return 2;
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using (var form = new BjxDungeonLootWindow(owner))
        {
            var area = Screen.FromHandle(owner).WorkingArea;
            form.Size = new Size(Math.Min(form.Width, area.Width), Math.Min(form.Height, area.Height));
            form.Location = new Point(area.Left + (area.Width - form.Width) / 2, area.Top + (area.Height - form.Height) / 2);
            form.Show(new MainWindowHandle(owner));
            Application.Run(form);
        }
        return 0;
    }

    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool SetProcessDPIAware();
}

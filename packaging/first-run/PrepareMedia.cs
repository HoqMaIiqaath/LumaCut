using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class PrepareMedia
{
    private static readonly string Tools = AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string AppRoot = Directory.GetParent(Tools.TrimEnd('\\')).FullName;
    private static readonly string Runtime = Path.Combine(AppRoot, "runtime");
    private static readonly string Ready = Path.Combine(Runtime, ".ready");
    // The progress window can retry without downloading verified archives again.
    // Closing it (including Cancel) removes this process's entire private workspace.
    private static readonly string Workspace = Path.Combine(AppRoot, ".prepare-" + Guid.NewGuid().ToString("N"));

    [STAThread]
    private static int Main(string[] args)
    {
        if (File.Exists(Ready)) return 0;
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        try
        {
            if (Array.IndexOf(args, "--quiet") >= 0)
            {
                try { Prepare((s, n, total) => { }, CancellationToken.None); return 0; }
                catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var dialog = new ProgressWindow()) { Application.Run(dialog); return dialog.ExitCode; }
        }
        finally { if (Directory.Exists(Workspace)) Directory.Delete(Workspace, true); }
    }

    internal static void Prepare(Action<string, long, long> report, CancellationToken cancel)
    {
        if (File.Exists(Ready)) return;
        string cache = Directory.CreateDirectory(Path.Combine(Workspace, "downloads")).FullName;
        string stage = Directory.CreateDirectory(Path.Combine(Workspace, "runtime")).FullName;
        try
        {
            var media = ReleaseAssets.Read(Path.Combine(Tools, "media-assets.json"));
            var unpacker = ReleaseAssets.Read(Path.Combine(Tools, "tools.json"))["sevenZip"];
            string decoder = Fetch(unpacker, "解压工具", cache, report, cancel);
            foreach (string key in new[] {"mpv", "ffmpeg", "vulkan"})
            {
                string label = key == "mpv" ? "mpv 播放器" : key == "ffmpeg" ? "FFmpeg 编码器" : "Vulkan 加载器";
                string archive = Fetch(media[key], label, cache, report, cancel);
                report("正在展开 " + label, 0, -1);
                ReleaseAssets.Extract(decoder, media[key], archive, stage);
                cancel.ThrowIfCancellationRequested();
            }
            string notices = Path.Combine(Tools, "notices");
            foreach (string file in Directory.GetFiles(notices, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(stage, file.Substring(notices.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
            }
            File.WriteAllText(Path.Combine(stage, ".ready"), "");
            // Two concurrent first launches may finish together. Only complete
            // directories become visible; the losing launch can use the winner.
            try { Directory.Move(stage, Runtime); }
            catch (IOException) { if (!File.Exists(Ready)) throw; }
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static string Fetch(ReleaseAsset item, string name, string cache,
        Action<string, long, long> report, CancellationToken cancel)
    {
        string label = "正在下载 " + name;
        report(label, 0, -1);
        return ReleaseAssets.Fetch(item, cache, (bytes, total) => report(label, bytes, total), cancel,
            attempt => report(string.Format("连接中断，重试 {0}（{1}/{2}）", name, attempt, ReleaseAssets.Attempts), 0, -1));
    }
}

internal sealed class ProgressWindow : Form
{
    private readonly Label state = new Label();
    private readonly ProgressBar progress = new ProgressBar();
    private readonly Button action = new Button();
    private CancellationTokenSource operation;
    internal int ExitCode { get; private set; }

    internal ProgressWindow()
    {
        ExitCode = 2;
        Text = "LumaCut";
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = SystemFonts.MessageBoxFont;
        ClientSize = new Size(422, 156);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MaximizeBox = false;
        MinimizeBox = false;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        var rows = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4,
            Padding = new Padding(15, 12, 15, 12) };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        foreach (int share in new[] { 26, 23, 16, 35 })
            rows.RowStyles.Add(new RowStyle(SizeType.Percent, share));
        var note = new Label { Text = "首次下载约 107 MiB 的媒体组件，之后可离线使用。", Dock = DockStyle.Fill };
        state.Dock = DockStyle.Fill;
        progress.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        progress.Height = 9;
        action.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        action.Size = new Size(82, 29);
        action.Click += delegate { if (operation == null) Start(); else Cancel(); };
        foreach (var item in new Control[] { note, state, progress, action })
            rows.Controls.Add(item);
        Controls.Add(rows);
        ResumeLayout(false);
        Shown += delegate { Start(); };
        FormClosing += delegate(object sender, FormClosingEventArgs e)
        {
            if (operation != null) { e.Cancel = true; Cancel(); }
        };
    }

    private async void Start()
    {
        operation = new CancellationTokenSource();
        var token = operation.Token;
        action.Enabled = true;
        action.Text = "取消";
        var ui = SynchronizationContext.Current;
        try
        {
            await Task.Run(() => PrepareMedia.Prepare((label, done, total) =>
            {
                ui.Post(_ =>
                {
                    if (IsDisposed || token.IsCancellationRequested) return;
                    progress.Style = total > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
                    if (total > 0) progress.Value = (int)Math.Min(100, 100 * done / total);
                    state.Text = total > 0 ? string.Format("{0}   {1:F1} / {2:F1} MiB", label,
                        done / 1048576d, total / 1048576d) : label + "…";
                }, null);
            }, token));
            ExitCode = 0;
        }
        catch (OperationCanceledException) { ExitCode = 2; }
        catch (Exception e)
        {
            ExitCode = 1;
            progress.Style = ProgressBarStyle.Continuous;
            progress.Value = 0;
            state.Text = "媒体组件尚未准备好。";
            action.Text = "重试";
            MessageBox.Show(this, e.Message, "无法准备媒体组件", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { operation.Dispose(); operation = null; }
        if (ExitCode != 1) Close();
    }

    private void Cancel()
    {
        action.Enabled = false;
        state.Text = "正在取消…";
        operation.Cancel();
    }
}

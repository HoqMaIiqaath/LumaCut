using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Forms.Integration;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

namespace LumaCut
{
    public static class App
    {
        static Appearance appearance;

        internal static Appearance Theme
        {
            get
            {
                if (appearance == null) ConfigureAppearance(Appearance.DefaultSettingsFile);
                return appearance;
            }
        }

        public static void ConfigureAppearance(string settingsFile)
        {
            if (appearance != null) throw new InvalidOperationException("外观已初始化。");
            appearance = new Appearance(settingsFile);
            if (Application.Current != null)
                Application.Current.Exit += delegate { appearance.Dispose(); };
        }

        [STAThread]
        public static void Main(string[] args)
        {
            try
            {
                var app = new Application
                {
                    ShutdownMode = ShutdownMode.OnMainWindowClose
                };
                var editor = new Editor();
                app.MainWindow = editor.Window;
                if (args.Length > 0)
                    editor.Window.ContentRendered += (a, b) => editor.OpenFile(args[0]);
                app.Run(editor.Window);
            }
            catch (Exception e)
            {
                MessageBox.Show(e.GetBaseException().Message, "LumaCut 无法启动", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        public static Window Load(string resource)
        {
            using (var s = typeof(App).Assembly.GetManifestResourceStream(resource))
            {
                if (s == null)
                    throw new FileNotFoundException(resource);
                var w = (Window)XamlReader.Load(s);
                Theme.AttachWindow(w);
#if !NET10_0_OR_GREATER
                w.Resources.MergedDictionaries.Add(ReadDictionary("EditorStyles.xaml"));
#endif
                return w;
            }
        }

        internal static ResourceDictionary ReadDictionary(string name)
        {
            using (var stream = typeof(App).Assembly.GetManifestResourceStream(name))
            {
                if (stream == null) throw new FileNotFoundException(name);
                return (ResourceDictionary)XamlReader.Load(stream);
            }
        }

        public static BitmapImage Image(byte[] bytes)
        {
            using (var s = new MemoryStream(bytes))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.StreamSource = s;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
        }
    }

    public sealed class Editor
    {
        public readonly Window Window;
        readonly Player player = new Player();
        readonly Timeline timeline = new Timeline();
        readonly Cuts cuts = new Cuts();
        readonly string recordFile;
        readonly System.Windows.Forms.Panel surface = new System.Windows.Forms.Panel();
        readonly WindowsFormsHost host = new WindowsFormsHost();
        readonly DispatcherTimer clock;
        readonly Popup help;
        IInputElement helpReturnFocus;
        bool keyboardNavigation;
        MediaInfo info;
        string problem = "", lastOutput;
        int generation;
        bool opening, preview, closed, readySeen, closeAfterExport;
        double previewOrigin;
        int previewClip;
        CancellationTokenSource export, filmstrip;
        double progress;
        T Control<T>(string name)
            where T : FrameworkElement
        {
            return (T)Window.FindName(name);
        }

        void BindButton(string name, Action act)
        {
            Control<Button>(name).Click += (a, b) => act();
        }

        bool Busy
        {
            get
            {
                return opening || export != null;
            }
        }

        bool Editable
        {
            get
            {
                return info != null && !Busy && !preview && player.Ready;
            }
        }

        public Editor() : this(EditRecord.Location) { }

        internal Editor(string recordFile)
        {
            this.recordFile = recordFile;
            Window = App.Load("Window.xaml");
            Window.Width = Math.Min(Window.Width, SystemParameters.WorkArea.Width);
            Window.Height = Math.Min(Window.Height, SystemParameters.WorkArea.Height);
            AttachVideoAndTimeline();
            BindCommands();
            help = Control<Popup>("HelpPopup");
            BindHelp();
            new AppearanceMenu(Control<Button>("AppearanceButton"), App.Theme, ShowStatus);
            App.Theme.Changed += timeline.InvalidateVisual;
            BindTimeline();
            EnableFileDrop();
            clock = new DispatcherTimer(TimeSpan.FromMilliseconds(45), DispatcherPriority.Background, (a, b) => Tick(), Window.Dispatcher);
            clock.Stop();
            Window.PreviewKeyDown += HandleShortcut;
            Window.PreviewMouseDown += (a, b) => keyboardNavigation = false;
            Window.Closing += Closing;
            Window.Closed += (a, b) =>
            {
                closed = true;
                App.Theme.Changed -= timeline.InvalidateVisual;
                generation++;
                if (filmstrip != null)
                    filmstrip.Cancel();
                clock.Stop();
                player.Dispose();
                host.Dispose();
            };
            Refresh();
        }

        void AttachVideoAndTimeline()
        {
            host.Child = surface;
            surface.BackColor = System.Drawing.Color.FromArgb(14, 15, 16);
            host.Visibility = Visibility.Collapsed;
            Control<ContentControl>("PlayerHost").Content = host;
            Control<ContentControl>("TimelineHost").Content = timeline;
        }

        void BindCommands()
        {
            BindButton("OpenButton", ChooseFile);
            BindButton("EmptyOpenButton", ChooseFile);
            BindButton("PlayButton", TogglePlay);
            BindButton("InButton", MarkIn);
            BindButton("OutButton", MarkOut);
            BindButton("DeleteButton", Remove);
            BindButton("PreviewButton", Preview);
            BindButton("ExportButton", Export);
            BindButton("CancelButton", CancelExport);
            BindButton("ResultButton", OpenResult);
            BindButton("PrevFrameButton", () => Step(-1));
            BindButton("NextFrameButton", () => Step(1));
            BindButton("ZoomInButton", () => timeline.Zoom(2));
            BindButton("ZoomOutButton", () => timeline.Zoom(.5));
            BindButton("FitButton", () => timeline.Fit());
        }

        void BindHelp()
        {
            var close = Control<Button>("CloseHelpButton");
            help.CustomPopupPlacementCallback = (size, target, offset) => new[] {
                new CustomPopupPlacement(new Point(target.Width - size.Width, target.Height + 4), PopupPrimaryAxis.Horizontal),
                new CustomPopupPlacement(new Point(target.Width - size.Width, -size.Height - 4), PopupPrimaryAxis.Horizontal)
            };
            help.Opened += (a, b) => close.Focus();
            help.Child.PreviewKeyDown += (a, e) =>
            {
                if (e.Key != Key.F1 && e.Key != Key.Escape)
                    return;
                CloseHelp();
                e.Handled = true;
            };
            BindButton("CloseHelpButton", CloseHelp);
            BindButton("HelpButton", ToggleHelp);
        }

        void ToggleHelp()
        {
            if (help.IsOpen)
            {
                CloseHelp();
                return;
            }
            helpReturnFocus = Keyboard.FocusedElement;
            help.IsOpen = true;
        }

        void CloseHelp()
        {
            help.IsOpen = false;
            Keyboard.Focus(helpReturnFocus ?? Control<Button>("HelpButton"));
        }

        void BindTimeline()
        {
            timeline.SeekRequested += Seek;
            timeline.SelectionChanged += i =>
            {
                if (!Busy && !preview)
                {
                    cuts.Selected = i;
                    Refresh();
                }
            };
            timeline.TrimRequested += (index, isStart, seconds) =>
            {
                if (!Editable)
                    return;
                string error = cuts.Trim(index, isStart, seconds);
                if (error == null)
                    Seek(seconds);
                Changed(error);
            };
            var menu = AppearanceMenu.CreateMenu(App.Theme);
            AddMenu(menu, "入点移到播放头", "Shift+I", () => SetBoundary(true));
            AddMenu(menu, "出点移到播放头", "Shift+O", () => SetBoundary(false));
            menu.Items.Add(new Separator());
            AddMenu(menu, "撤销", "Ctrl+Z", () => History(false));
            AddMenu(menu, "重做", "Ctrl+Y", () => History(true));
            timeline.ContextMenu = menu;
        }

        void EnableFileDrop()
        {
            Window.AllowDrop = true;
            Window.PreviewDragOver += (a, b) =>
            {
                b.Effects = !Busy && b.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
                b.Handled = true;
            };
            Window.Drop += (a, b) =>
            {
                if (!Busy && b.Data.GetDataPresent(DataFormats.FileDrop))
                    DropFiles((string[])b.Data.GetData(DataFormats.FileDrop));
            };
            surface.AllowDrop = true;
            surface.DragEnter += (a, b) =>
            {
                if (!Busy && b.Data.GetDataPresent(System.Windows.Forms.DataFormats.FileDrop))
                    b.Effect = System.Windows.Forms.DragDropEffects.Copy;
            };
            surface.DragDrop += (a, b) =>
            {
                if (!Busy)
                    DropFiles((string[])b.Data.GetData(System.Windows.Forms.DataFormats.FileDrop));
            };
        }

        void AddMenu(ContextMenu menu, string text, string shortcut, Action action)
        {
            var item = new MenuItem
            {
                Header = text,
                InputGestureText = shortcut
            };
            item.Click += (a, b) => action();
            menu.Items.Add(item);
        }

        void DropFiles(string[] paths)
        {
            if (paths == null || paths.Length != 1)
            {
                ShowStatus("每次打开一个视频，可从中保留多段。");
                return;
            }

            OpenFile(paths[0]);
        }

        void ShowStatus(string message)
        {
            Control<TextBlock>("StatusText").Text = message ?? "";
            Control<TextBlock>("EmptyHint").Text = String.IsNullOrEmpty(message) ? "或将视频拖到这里" : message;
        }

        void OpenResult()
        {
            if (String.IsNullOrEmpty(lastOutput))
                return;
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(lastOutput) { UseShellExecute = true });
            }
            catch (Win32Exception ex)
            {
                MessageBox.Show(Window, "无法打开成片：" + ex.Message + "\n" + lastOutput, "打开成片", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        void ChooseFile()
        {
            if (Busy)
                return;
            var d = new OpenFileDialog
            {
                Title = "打开视频",
                Filter = "视频文件|*.mp4;*.mkv;*.mov;*.webm;*.m4v;*.avi;*.ts;*.mts;*.m2ts;*.mpg;*.mpeg;*.flv;*.wmv;*.mxf;*.vob;*.m2v;*.ogg;*.ogv;*.3gp|所有文件|*.*"
            };
            if (d.ShowDialog(Window) == true)
                OpenFile(d.FileName);
        }

        public async void OpenFile(string path)
        {
            if (Busy || closed)
                return;
            int g = generation;
            opening = true;
            string msg = "";
            if (info != null)
                player.Pause();
            ShowStatus("正在读取视频…");
            Refresh();
            try
            {
                var m = await Task.Run(() => Media.Probe(Path.GetFullPath(path)));
                if (closed || g != generation)
                    return;
                host.Visibility = Visibility.Visible;
                Control<FrameworkElement>("EmptyPanel").Visibility = Visibility.Collapsed;
                Control<ContentControl>("PlayerHost").UpdateLayout();
                player.Open(surface.Handle, m.Path);
                info = m;
                preview = false;
                readySeen = false;
                problem = "";
                lastOutput = null;
                cuts.Reset(m.Duration, m.Fps);
                g = ++generation;
                if (filmstrip != null)
                    filmstrip.Cancel();
                clock.Start();
                try
                {
                    var saved = EditRecord.LoadFrom(recordFile, m.Path, m.Duration);
                    if (saved != null && saved.Count > 0)
                    {
                        cuts.Items.AddRange(saved);
                        cuts.Selected = 0;
                        msg = "已恢复上次的选区";
                    }
                }
                catch (Exception)
                {
                    msg = "上次的选区记录无法读取，可重新选段。";
                }

                timeline.SetMedia(m.Duration, m.Fps);
                timeline.SetPosition(0);
                Window.Title = Path.GetFileName(m.Path) + " · LumaCut";
                var metadata = Control<TextBlock>("MetaText");
                metadata.Text = MediaInfo.DescribeVideo(m.Width, m.Height, m.Fps, m.ColorLabel);
                metadata.ToolTip = m.Path;
                if (String.IsNullOrEmpty(msg))
                    msg = m.Warning;
                Thumbnails(m, g);
            }
            catch (Exception ex)
            {
                msg = "打开失败：" + ex.Message;
                if (info == null)
                {
                    host.Visibility = Visibility.Collapsed;
                    Control<FrameworkElement>("EmptyPanel").Visibility = Visibility.Visible;
                }

                if (!closed)
                    MessageBox.Show(Window, msg, "打开视频", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                if (!closed)
                {
                    opening = false;
                    ShowStatus(msg);
                    Refresh();
                }
            }
        }

        async void Thumbnails(MediaInfo m, int g)
        {
            const int count = 10;
            var job = new CancellationTokenSource();
            filmstrip = job;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    if (g != generation || closed)
                        return;
                    double t = Math.Min(m.Duration * .995, (i + .5) * m.Duration / count);
                    var img = await Task.Run(() => App.Image(Media.Frame(m, t, 176, m.IsHdr && m.CanConvert, job.Token)));
                    if (g != generation || closed)
                        return;
                    timeline.SetThumbnail(i, count, img);
                }
            }
            catch (OperationCanceledException)
            {
            }
            catch (IOException)
            {
            }
            catch (InvalidOperationException)
            {
            }
            finally
            {
                if (filmstrip == job)
                    filmstrip = null;
                job.Dispose();
            }
        }

        void Refresh()
        {
            readySeen = player.Ready;
            bool has = info != null;
            bool edit = has && readySeen && !Busy && !preview;
            foreach (var n in new[]
            {
                "InButton",
                "OutButton",
                "PrevFrameButton",
                "NextFrameButton",
                "ZoomInButton",
                "ZoomOutButton",
                "FitButton"
            })
                Control<Button>(n).IsEnabled = edit;
            Control<Button>("OpenButton").IsEnabled = !Busy;
            Control<Button>("EmptyOpenButton").IsEnabled = !Busy;
            Control<Button>("DeleteButton").IsEnabled = edit && cuts.Selected >= 0;
            Control<Button>("PreviewButton").IsEnabled = has && !Busy && (preview || (readySeen && cuts.Items.Count > 0));
            string previewLabel = "预览成片";
            if (preview)
                previewLabel = "返回原片";
            else if (cuts.Items.Count > 0)
                previewLabel += " · " + Timecode.Length(cuts.Total);
            Control<Button>("PreviewButton").Content = previewLabel;
            Control<Button>("PreviewButton").ToolTip = preview ? "返回原片 (P / Esc)" : "按选区顺序连续预览 (P)";
            if (has)
                Control<TextBlock>("DurationText").Text = Timecode.Format(preview ? cuts.Total : info.Duration);
            Control<Button>("ExportButton").IsEnabled = has && !Busy && cuts.Items.Count > 0 && cuts.Draft == null && (info.CanKeep || info.CanConvert);
            Control<Button>("PlayButton").IsEnabled = has && readySeen && !Busy;
            Control<Button>("ResultButton").Visibility = lastOutput != null && !Busy ? Visibility.Visible : Visibility.Collapsed;
            int activeClip = preview ? previewClip : cuts.Selected;
            ShowClipInfo(activeClip);
            timeline.SetClips(cuts.Items, activeClip);
            timeline.SetDraft(cuts.Draft);
            timeline.IsEnabled = edit;
        }

        void ShowClipInfo(int index)
        {
            string selection = "";
            if (index >= 0 && index < cuts.Items.Count)
            {
                var clip = cuts.Items[index];
                selection = String.Format("片段 {0}/{1}    {2} – {3}", index + 1, cuts.Items.Count,
                    Timecode.Format(clip.Start), Timecode.Format(clip.End));
            }
            Control<TextBlock>("SelectionText").Text = selection;
        }

        void Tick()
        {
            if (export != null)
            {
                Control<ProgressBar>("ExportProgress").Value = 100 * Interlocked.CompareExchange(ref progress, 0, 0);
                return;
            }

            if (info == null || opening)
                return;
            string e = player.Error;
            if (!String.IsNullOrEmpty(e) && e != problem)
            {
                problem = e;
                if (preview)
                {
                    preview = false;
                    try
                    {
                        // A broken IPC connection cannot service ReturnToSource; recreate only the player.
                        player.Open(surface.Handle, info.Path, previewOrigin);
                        problem = "";
                        ShowStatus("成片预览已中断，正在重新打开原片：" + e);
                    }
                    catch (IOException ex)
                    {
                        ShowStatus("无法重新打开原片：" + ex.Message);
                    }
                    Refresh();
                }
                else
                    ShowStatus("播放失败：" + e);
            }

            bool ready = player.Ready;
            if (ready != readySeen)
            {
                readySeen = ready;
                Refresh();
            }

            if (!ready)
                return;
            double p = player.Position;
            if (Double.IsNaN(p) || Double.IsInfinity(p))
                return;
            if (preview && player.Ended)
            {
                EndPreview(previewOrigin);
                return;
            }

            double elapsed = Math.Max(0, Math.Min(preview ? cuts.Total : info.Duration, p));
            if (preview)
            {
                int index;
                double source = cuts.SourceAt(elapsed, out index);
                timeline.SetPosition(source);
                if (index != previewClip)
                {
                    previewClip = index;
                    timeline.SetActiveClip(index);
                    ShowClipInfo(index);
                }
            }
            else
                timeline.SetPosition(elapsed);
            var timer = Control<TextBlock>("TimeText");
            string ts = Timecode.Format(elapsed);
            if (timer.Text != ts)
                timer.Text = ts;
            var btn = Control<Button>("PlayButton");
            string label = player.IsPlaying ? "暂停" : "播放";
            if (!Equals(btn.Content, label))
                btn.Content = label;
        }

        void TogglePlay()
        {
            if (info == null || Busy || !player.Ready)
                return;
            if (player.IsPlaying)
                player.Pause();
            else
            {
                if (!preview && player.Position >= info.Duration - .02)
                    player.Seek(0);
                player.Play();
            }
        }

        void Seek(double s)
        {
            if (!Editable)
                return;
            player.Pause();
            player.Seek(Math.Max(0, Math.Min(info.Duration, s)));
            timeline.SetPosition(s);
        }

        void Step(int d)
        {
            if (!Editable)
                return;
            player.Pause();
            player.Step(d);
        }

        void MarkIn()
        {
            if (!Editable)
                return;
            ShowStatus(cuts.MarkIn(player.Position));
            Refresh();
        }

        void MarkOut()
        {
            if (!Editable)
                return;
            Changed(cuts.MarkOut(player.Position));
        }

        void SetBoundary(bool start)
        {
            if (Editable)
                Changed(cuts.Trim(cuts.Selected, start, player.Position));
        }

        void Changed(string error)
        {
            if (error == null)
            {
                Save();
            }
            else
                ShowStatus(error);
            Refresh();
        }

        void Save()
        {
            try
            {
                EditRecord.SaveTo(recordFile, info.Path, cuts.Snapshot());
                ShowStatus("");
            }
            catch (Exception e)
            {
                ShowStatus("选区可正常导出，但未能保存编辑记录：" + e.Message);
            }
        }

        void Remove()
        {
            if (Editable && cuts.Remove())
                Changed(null);
        }

        void History(bool forward)
        {
            if (Editable && cuts.History(forward))
                Changed(null);
        }

        void Preview()
        {
            if (info == null || Busy)
                return;
            if (preview)
            {
                EndPreview(PreviewSourcePosition());
                return;
            }

            if (!player.Ready || cuts.Items.Count == 0)
                return;
            problem = "";
            previewOrigin = player.Position;
            preview = true;
            previewClip = 0;
            timeline.SetPosition(cuts.Items[0].Start);
            player.Preview(cuts.Snapshot());
            Control<TextBlock>("TimeText").Text = Timecode.Format(0);
            ShowStatus("");
            Refresh();
        }

        double PreviewSourcePosition()
        {
            return player.Ready ? cuts.SourceAt(player.Position) : previewOrigin;
        }

        void EndPreview(double target)
        {
            preview = false;
            target = Math.Max(0, Math.Min(info.Duration, target));
            player.ReturnToSource(target);
            Control<TextBlock>("TimeText").Text = Timecode.Format(target);
            timeline.SetPosition(target);
            ShowStatus("");
            Refresh();
        }

        void HandleShortcut(object sender, KeyEventArgs e)
        {
            if (!Window.IsActive || Keyboard.FocusedElement is TextBox ||
                Control<Button>("AppearanceButton").ContextMenu.IsOpen || timeline.ContextMenu.IsOpen)
                return;
            var key = e.Key == Key.ImeProcessed ? e.ImeProcessedKey : e.Key;
            if (key == Key.Tab)
            {
                keyboardNavigation = true;
                return;
            }
            if (help.IsOpen)
            {
                if (key == Key.Escape || key == Key.F1)
                {
                    CloseHelp();
                    e.Handled = true;
                }
                return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (key == Key.O)
                    ChooseFile();
                else if (key == Key.Z)
                    History(false);
                else if (key == Key.Y)
                    History(true);
                else if (key == Key.E)
                    Export();
                else
                    return;
            }
            else if (Keyboard.Modifiers == ModifierKeys.Shift && (key == Key.I || key == Key.O))
            {
                SetBoundary(key == Key.I);
            }
            else if (Keyboard.Modifiers == ModifierKeys.None)
            {
                switch (key)
                {
                    case Key.Space:
                        if (keyboardNavigation && Keyboard.FocusedElement is ButtonBase)
                            return;
                        TogglePlay();
                        break;
                    case Key.F1:
                        ToggleHelp();
                        break;
                    case Key.D0:
                    case Key.NumPad0:
                        if (Editable)
                            timeline.Fit();
                        break;
                    case Key.I:
                        MarkIn();
                        break;
                    case Key.O:
                        MarkOut();
                        break;
                    case Key.P:
                        Preview();
                        break;
                    case Key.Delete:
                        Remove();
                        break;
                    case Key.Left:
                        Step(-1);
                        break;
                    case Key.Right:
                        Step(1);
                        break;
                    case Key.Home:
                        Seek(0);
                        break;
                    case Key.End:
                        if (info != null)
                            Seek(info.Duration);
                        break;
                    case Key.Escape:
                        if (preview)
                            EndPreview(PreviewSourcePosition());
                        else if (cuts.Draft != null)
                        {
                            cuts.Draft = null;
                            ShowStatus("");
                            Refresh();
                        }
                        else
                            return;
                        break;
                    default:
                        return;
                }
            }
            else
                return;
            e.Handled = true;
        }

        void CancelExport()
        {
            if (export != null)
            {
                export.Cancel();
                Control<TextBlock>("ProgressLabel").Text = "正在取消…";
                Control<Button>("CancelButton").IsEnabled = false;
            }
        }

        void Closing(object sender, CancelEventArgs e)
        {
            if (export != null)
            {
                e.Cancel = true;
                if (!closeAfterExport && MessageBox.Show(Window, "取消当前导出并退出？", "LumaCut", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    closeAfterExport = true;
                    CancelExport();
                }
            }
        }

        async void Export()
        {
            if (Busy || info == null || cuts.Items.Count == 0 || cuts.Draft.HasValue || (!info.CanKeep && !info.CanConvert))
                return;
            double frame = preview ? PreviewSourcePosition() : player.Position;
            if (preview)
                EndPreview(frame);
            else
                player.Pause();
            var opts = new ExportOptions(Window, info, cuts, frame);
            if (!opts.Choose())
                return;
            var m = info;
            var segments = cuts.Snapshot();
            bool sdr = opts.ToSdr;
            var dest = opts.Destination;
            progress = 0;
            export = new CancellationTokenSource();
            var token = export.Token;
            Control<ProgressBar>("ExportProgress").Value = 0;
            Control<Button>("CancelButton").IsEnabled = true;
            Control<FrameworkElement>("ProgressPanel").Visibility = Visibility.Visible;
            Control<TextBlock>("ProgressLabel").Text = "正在导出";
            ShowStatus("");
            Refresh();
            try
            {
                await Task.Run(() => Media.Export(m, segments, dest, sdr, p => Interlocked.Exchange(ref progress, p), token));
                lastOutput = dest;
                ShowStatus("");
                Control<Button>("ResultButton").ToolTip = dest;
            }
            catch (OperationCanceledException)
            {
                ShowStatus("已取消导出。");
            }
            catch (Exception ex)
            {
                ShowStatus("导出失败：" + ex.Message);
                MessageBox.Show(Window, ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                export.Dispose();
                export = null;
                Control<FrameworkElement>("ProgressPanel").Visibility = Visibility.Collapsed;
                Refresh();
                if (closeAfterExport)
                    Window.Close();
            }
        }
    }
}

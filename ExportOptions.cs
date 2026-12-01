using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LumaCut
{
    public sealed class ExportOptions
    {
        const string FieldGap = "\u2003";
        readonly Window w, owner;
        readonly MediaInfo info;
        readonly double frame;
        bool closed;
        int request;
        CancellationTokenSource render;
        public bool ToSdr { get; private set; }
        public string Destination { get; private set; }

        T Find<T>(string name)
            where T : FrameworkElement
        {
            return (T)w.FindName(name);
        }

        public ExportOptions(Window parent, MediaInfo m, Cuts edits, double pos)
        {
            w = App.Load("ExportWindow.xaml");
            w.Owner = parent;
            owner = parent;
            info = m;
            frame = Math.Max(0, Math.Min(Math.Max(0, m.Duration - 1 / Math.Max(1, m.Fps)), pos));
            w.Closed += (a, b) =>
            {
                closed = true;
                StopFrame();
            };
            Find<TextBlock>("Summary").Text = "总时长 " + Timecode.Length(edits.Total);
            Find<FrameworkElement>("Colors").Visibility = m.IsHdr ? Visibility.Visible : Visibility.Collapsed;
            var k = Find<RadioButton>("Keep");
            var s = Find<RadioButton>("Sdr");
            if (m.BaseHdrFormat != null)
                k.Content = "导出为 " + m.BaseHdrFormat;
            k.IsEnabled = m.CanKeep;
            s.IsEnabled = m.CanConvert;
            k.IsChecked = m.CanKeep;
            s.IsChecked = !m.CanKeep && m.CanConvert;
            DescribeOutput(s.IsChecked == true);
            var note = Find<TextBlock>("Warning");
            if (m.BaseHdrFormat != null)
            {
                note.Text = "不保留动态元数据。";
                note.SetResourceReference(TextBlock.ForegroundProperty, "OnSurfaceVariant");
                note.Visibility = Visibility.Visible;
            }
            else if (!String.IsNullOrEmpty(m.Warning))
            {
                note.Text = m.Warning;
                note.Visibility = Visibility.Visible;
            }

            s.Checked += (a, b) => { DescribeOutput(true); ShowFrame(); };
            s.Unchecked += (a, b) =>
            {
                DescribeOutput(false);
                StopFrame();
                Find<FrameworkElement>("PreviewArea").Visibility = Visibility.Collapsed;
            };
            w.ContentRendered += (a, b) =>
            {
                if (s.IsChecked == true)
                    ShowFrame();
            };
            Find<Button>("Continue").Click += (a, b) =>
            {
                ToSdr = s.IsChecked == true;
                w.DialogResult = true;
            };
        }

        void DescribeOutput(bool toSdr)
        {
            var color = toSdr ? "SDR（Rec.709）" : (info.BaseHdrFormat ?? info.ColorLabel);
            if (color != null)
                color = color.Replace(" · ", " ");
            // The 4:2:0 export pads an odd dimension by one pixel.
            int width = info.Width + info.Width % 2;
            int height = info.Height + info.Height % 2;
            var description = MediaInfo.DescribeVideo(width, height, info.Fps, color, FieldGap);
            Find<TextBlock>("VideoDesc").Text = "MP4" + FieldGap + description;
        }

        void StopFrame()
        {
            request++;
            if (render != null)
                render.Cancel();
        }

        async void ShowFrame()
        {
            StopFrame();
            int n = request;
            var job = new CancellationTokenSource();
            render = job;
            Find<FrameworkElement>("PreviewArea").Visibility = Visibility.Visible;
            Find<Image>("PreviewFrame").Source = null;
            Find<TextBlock>("PreviewMsg").Text = "正在生成 SDR 预览…";
            Find<TextBlock>("PreviewNote").Text = "SDR 预览" + FieldGap + Timecode.Format(frame);
            try
            {
                var img = await Task.Run(() => App.Image(Media.Frame(info, frame, 744, true, job.Token)));
                if (closed || n != request)
                    return;
                Find<Image>("PreviewFrame").Source = img;
                Find<TextBlock>("PreviewMsg").Text = "";
            }
            catch (Exception ex)
            {
                if (closed || n != request)
                    return;
                Find<TextBlock>("PreviewMsg").Text = "无法生成 SDR 预览";
                Find<TextBlock>("PreviewMsg").ToolTip = ex.Message;
            }
            finally
            {
                if (render == job)
                    render = null;
                job.Dispose();
            }
        }

        public bool Choose()
        {
            if (w.ShowDialog() != true)
                return false;
            string dir = Path.GetDirectoryName(info.Path);
            string stem = Path.GetFileNameWithoutExtension(info.Path) + "_选段";
            string format = ToSdr ? "SDR" : info.BaseHdrFormat;
            if (format != null)
                stem += "_" + format;
            string name = stem + ".mp4";
            int i = 2;
            while (File.Exists(Path.Combine(dir, name)))
                name = stem + "_" + (i++) + ".mp4";
            var save = new SaveFileDialog
            {
                Title = "保存成片",
                Filter = "MP4 视频|*.mp4",
                DefaultExt = ".mp4",
                AddExtension = true,
                OverwritePrompt = false,
                FileName = name,
                InitialDirectory = dir
            };
            save.FileOk += (a, b) =>
            {
                if (File.Exists(save.FileName))
                {
                    b.Cancel = true;
                    MessageBox.Show("这个文件已经存在。请换一个文件名，原文件会保留。", "选择保存位置", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            };
            if (save.ShowDialog(owner) != true)
                return false;
            Destination = save.FileName;
            return true;
        }
    }
}

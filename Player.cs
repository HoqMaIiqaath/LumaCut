using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace LumaCut
{
    // Open/Preview switch between the original timeline and an EDL of retained clips.
    // Position always uses the active timeline's clock, never the wall clock.
    public sealed class Player : IDisposable
    {
        private Session session;
        private string source;
        public bool Ready { get { return session != null && session.Ready; } }
        public bool Ended { get { return session != null && session.Ended; } }
        public bool IsPlaying { get { return session != null && session.IsPlaying; } }
        public double Position { get { return session == null ? 0 : session.Position; } }
        public string Error { get { return session == null ? "" : session.Error; } }

        public void Open(IntPtr hwnd, string path)
        {
            Open(hwnd, path, 0);
        }

        public void Open(IntPtr hwnd, string path, double startSeconds)
        {
            if (hwnd == IntPtr.Zero) throw new ArgumentException("播放器窗口尚未创建。");
            path = Path.GetFullPath(path);
            if (!File.Exists(path)) throw new FileNotFoundException("找不到录像。", path);
            Dispose();
            source = path;
            session = new Session(hwnd);
            session.Load(source, Math.Max(0, startSeconds), false);
        }

        public void ReturnToSource(double seconds)
        {
            if (session != null) session.Load(source, Math.Max(0, seconds), false);
        }

        public void Preview(IList<Clip> clips)
        {
            if (session == null || clips == null || clips.Count == 0) return;
            // EDL lengths count UTF-8 bytes, not UTF-16 characters. This notation also
            // keeps commas and semicolons in the filename from becoming segment delimiters.
            string byteCount = Encoding.UTF8.GetByteCount(source).ToString(CultureInfo.InvariantCulture);
            string file = "%" + byteCount + "%" + source;
            List<string> parts = new List<string>(clips.Count);
            foreach (Clip clip in clips)
            {
                if (!(clip.Start >= 0 && clip.End > clip.Start) || double.IsInfinity(clip.End))
                    throw new ArgumentException("片段的结束时间必须晚于开始时间。");
                parts.Add(file + "," + Seconds(clip.Start) + "," + Seconds(clip.End - clip.Start));
            }
            session.Load("edl://" + string.Join(";", parts), 0, true);
        }
        private static string Seconds(double value) { return value.ToString("0.#########", CultureInfo.InvariantCulture); }
        public void Seek(double seconds) { if (session != null) session.Seek(seconds); }
        public void Play() { if (session != null) session.SetPlaying(true); }
        public void Pause() { if (session != null) session.SetPlaying(false); }
        public void Step(int direction) { if (session != null && direction != 0) session.Step(direction); }
        public void Dispose()
        {
            Session old = session;
            session = null;
            if (old != null) old.Stop();
        }

        // The UI submits commands and reads a snapshot under gate. One worker writes IPC;
        // a separate reader consumes events, including those emitted while the video is paused.
        // No UI operation waits for decoding, a pipe round trip, or an earlier seek.
        private sealed class Session
        {
            private readonly object gate = new object();
            private readonly BlockingCollection<Action> work = new BlockingCollection<Action>();
            private readonly AutoResetEvent loaded = new AutoResetEvent(false);
            private readonly ManualResetEvent seekSettled = new ManualResetEvent(true);
            private readonly string channel = "LumaCut-" + Guid.NewGuid().ToString("N");
            private Process process;
            private StreamWriter writer;
            private bool closed, ready, playing, ended, loading;
            private double position, seekTarget = -1;
            private long ignorePositionUntil;
            // generation is the latest timeline requested by the UI; activeGeneration is
            // the one sent to mpv. seekVersion coalesces pointer drags within that timeline.
            private int generation, activeGeneration, seekVersion;
            private bool hasLoaded;
            private string failure = "";
            private readonly JsonCodec encoder = new JsonCodec();
            private readonly IntPtr hwnd;
            public Session(IntPtr handle)
            {
                hwnd = handle;
                Thread worker = new Thread(Run) { IsBackground = true, Name = "LumaCut playback" };
                worker.Start();
            }
            public bool Ready { get { lock (gate) return ready; } }
            public bool Ended { get { lock (gate) return ready && ended; } }
            public bool IsPlaying { get { lock (gate) return ready && playing && !ended; } }
            public double Position { get { lock (gate) return position; } }
            public string Error { get { lock (gate) return failure; } }

            // Commands are serialized off the dispatcher. A new load supersedes outstanding
            // work but won't consume the file-loaded event from the preceding load.
            public void Load(string file, double start, bool play)
            {
                int id;
                lock (gate) {
                    if (closed) return;
                    id = ++generation;
                    ready = playing = ended = false;
                    position = start;
                    seekTarget = -1;
                    failure = "";
                }
                Enqueue(delegate {
                    if (!Current(id)) return;
                    lock (gate) {
                        loading = true;
                        activeGeneration = id;
                        hasLoaded = false;
                        loaded.Reset();
                    }
                    Send("set_property", "pause", true);
                    // Open at the return frame. Loading at zero and seeking afterwards
                    // briefly exposes the first frame and its clock to the editor.
                    if (start > 0)
                        Send("loadfile", file, "replace", -1, new Dictionary<string, string> { { "start", Seconds(start) } });
                    else
                        Send("loadfile", file, "replace");
                    if (!loaded.WaitOne(TimeSpan.FromSeconds(25))) {
                        // A second load must not mistake a late completion for its own.
                        throw new IOException("预览读取超时，请重新打开录像。");
                    }
                    if (!Current(id) || !hasLoaded) return;
                    Send("set_property", "pause", !play);
                    lock (gate) {
                        if (generation != id) return;
                        ready = true;
                        playing = play;
                    }
                });
            }
            public void Seek(double seconds)
            {
                if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return;
                double target = Math.Max(0, seconds);
                int id, token;
                lock (gate) {
                    id = generation;
                    token = ++seekVersion;
                    position = target;
                    ended = false;
                    seekTarget = target;
                    ignorePositionUntil = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 2;
                }
                Enqueue(delegate {
                    lock (gate) {
                        if (token != seekVersion || !ready || !Current(id)) return;
                    }
                    SendExactSeek(target);
                });
            }
            public void SetPlaying(bool play)
            {
                int id;
                lock (gate) { id = generation; }
                Enqueue(delegate {
                    bool rewind;
                    lock (gate) {
                        if (!Current(id) || !ready) return;
                        rewind = play && ended;
                        playing = play;
                        if (play) ended = false;
                    }
                    if (rewind) SendExactSeek(0);
                    Send("set_property", "pause", !play);
                });
            }
            public void Step(int direction)
            {
                int id;
                lock (gate) id = generation;
                Enqueue(delegate {
                    lock (gate) {
                        if (!Current(id) || !ready) return;
                        ended = false;
                        playing = false;
                    }
                    // A frame-step immediately following an exact seek is otherwise discarded
                    // while mpv is still decoding from the previous keyframe.
                    seekSettled.WaitOne(1500);
                    Send(direction > 0 ? "frame-step" : "frame-back-step");
                });
            }
            private bool Current(int id) { lock (gate) return !closed && id == generation; }
            private void Enqueue(Action action)
            {
                lock (gate) { if (!closed && !work.IsAddingCompleted) work.Add(action); }
            }
            private static string Executable()
            {
                DirectoryInfo dir = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
                for (int depth = 0; dir != null; ++depth, dir = dir.Parent)
                {
                    // SDK builds run deeper than the portable and classic bin layouts.
                    // Beyond those layouts, only use a runtime belonging to this project's root.
                    if (depth >= 3 && !File.Exists(Path.Combine(dir.FullName, "LumaCut.csproj"))) continue;
                    string path = Path.Combine(dir.FullName, "runtime", "mpv", "mpv.exe");
                    if (File.Exists(path)) return path;
                }
                throw new FileNotFoundException("找不到 runtime\\mpv\\mpv.exe，请保留软件的 runtime 文件夹。");
            }
            private void Run()
            {
                try {
                    string args = "--no-config --no-terminal --no-osc --no-input-default-bindings --input-cursor=no " +
                        "--osd-level=0 --idle=yes --pause --keep-open=yes --force-window=yes " +
                        "--no-resume-playback --no-save-position-on-quit --no-ytdl --no-sub-auto --sub-visibility=no " +
                        "--audio-file-auto=no --autoload-files=no --vo=gpu-next --hwdec=auto-copy " +
                        "--target-colorspace-hint=auto --tone-mapping=bt.2390 " +
                        "--wid=" + unchecked((uint)hwnd.ToInt64()).ToString(CultureInfo.InvariantCulture) +
                        " --input-ipc-server=\\\\.\\pipe\\" + channel;
                    ProcessStartInfo start = new ProcessStartInfo(Executable(), args) {
                        UseShellExecute = false, CreateNoWindow = true
                    };
                    lock (gate) {
                        if (closed) return;
                        process = Process.Start(start);
                    }
                    // An overlapped Windows pipe lets the writer issue a seek while the event
                    // reader is blocked waiting for the next frame of an already paused video.
                    using (NamedPipeClientStream client = new NamedPipeClientStream(".", channel, PipeDirection.InOut, PipeOptions.Asynchronous))
                    {
                        Stopwatch connecting = Stopwatch.StartNew();
                        for (;;) {
                            lock (gate) {
                                if (closed) return;
                                if (process.HasExited) throw new IOException("播放器未能启动（退出码 " + process.ExitCode + "）。");
                            }
                            try { client.Connect(180); break; }
                            catch (TimeoutException) { if (connecting.ElapsedMilliseconds > 12000) throw new IOException("连接播放器超时。"); }
                        }
                        writer = new StreamWriter(client, new UTF8Encoding(false), 4096, true) { AutoFlush = true, NewLine = "\n" };
                        Thread reader = new Thread(ReadEvents) { IsBackground = true, Name = "LumaCut playback events" };
                        reader.Start(client);
                        Send("observe_property", 1, "time-pos");
                        Send("observe_property", 2, "pause");
                        Send("observe_property", 3, "eof-reached");
                        foreach (Action action in work.GetConsumingEnumerable()) {
                            lock (gate) { if (closed) break; }
                            action();
                        }
                    }
                }
                catch (Exception e) { Fail(e.Message); }
                finally { Stop(); }
            }
            private void Send(params object[] command)
            {
                writer.WriteLine(encoder.Write(new Dictionary<string, object> { { "command", command } }));
            }

            private void SendExactSeek(double target)
            {
                seekSettled.Reset();
                Send("seek", target, "absolute+exact");
            }
            private void ReadEvents(object state)
            {
                try {
                    var parser = new JsonCodec();
                    using (StreamReader reader = new StreamReader((Stream)state, Encoding.UTF8, false, 4096, true)) {
                        string line;
                        while ((line = reader.ReadLine()) != null) {
                            Dictionary<string, object> msg = parser.PlayerEvent(line);
                            OnEvent(msg);
                        }
                    }
                    Fail("播放器已退出，请重新打开录像。");
                }
                catch (Exception e) { Fail(e.Message); }
            }
            private void OnEvent(Dictionary<string, object> message)
            {
                object value;
                string evt = message.TryGetValue("event", out value) ? value as string : null;
                lock (gate) {
                    if (closed) return;
                    if (evt == "playback-restart") {
                        seekSettled.Set();
                        return;
                    }
                    if (evt == "file-loaded") {
                        hasLoaded = true;
                        loading = false;
                        loaded.Set();
                        return;
                    }
                    if (evt == "end-file" && message.TryGetValue("reason", out value) && (string)value == "error") {
                        if (activeGeneration == generation) {
                            message.TryGetValue("file_error", out value);
                            failure = "无法预览这个文件：" + Convert.ToString(value);
                            ready = playing = false;
                        }
                        if (loading) {
                            loading = false;
                            hasLoaded = false;
                            loaded.Set();
                        }
                        return;
                    }
                    if (evt != "property-change" || activeGeneration != generation || loading ||
                        !message.TryGetValue("data", out value) || value == null) return;
                    string name = message["name"] as string;
                    if (name == "time-pos") {
                        double now = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                        if (seekTarget >= 0 && Math.Abs(now - seekTarget) > .08 && Stopwatch.GetTimestamp() < ignorePositionUntil) return;
                        position = now;
                        seekTarget = -1;
                    } else if (name == "pause") playing = !Convert.ToBoolean(value);
                    else if (name == "eof-reached") ended = Convert.ToBoolean(value);
                }
            }
            private void Fail(string message)
            {
                lock (gate) { if (closed) return; failure = message; }
                Stop();
            }
            public void Stop()
            {
                Process owned;
                lock (gate) {
                    if (closed) return;
                    closed = true;
                    ready = playing = false;
                    work.CompleteAdding();
                    loaded.Set();
                    seekSettled.Set();
                    owned = process;
                }
                if (owned != null) {
                    try { if (!owned.HasExited) owned.Kill(); }
                    catch (InvalidOperationException) { }
                    finally { owned.Dispose(); }
                }
            }
        }
    }
}

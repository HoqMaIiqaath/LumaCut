using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using LumaCut;

internal static class PlayerCheck
{
    private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

    private static void Assert(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine(description);
    }

    private static void Until(Player player, Func<bool> matches, string description)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 12000) {
            Application.DoEvents();
            if (!String.IsNullOrEmpty(player.Error)) throw new IOException(description + ": " + player.Error);
            if (matches()) {
                Console.WriteLine(description);
                return;
            }
            Thread.Sleep(15);
        }

        var diagnostics = new StringBuilder(description + ": timed out");
        diagnostics.AppendFormat("; ready={0}, playing={1}, position={2}", player.Ready, player.IsPlaying, player.Position);
        if (player.Ready) {
            foreach (string key in new[] { "time-pos", "pause", "seeking", "duration", "eof-reached", "current-vo", "vo-configured" })
                diagnostics.AppendFormat("; {0}={1}", key, Json.Serialize(Inspect(player, "get_property", key)));
        }
        throw new TimeoutException(diagnostics.ToString());
    }

    // Use a second connection: time-pos and the rendered frame here are decoder observations,
    // independent of the optimistic UI position returned immediately after a drag.
    private static Dictionary<string, object> Inspect(Player player, params object[] command)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.NonPublic;
        object session = typeof(Player).GetField("session", fields).GetValue(player);
        string address = (string)session.GetType().GetField("channel", fields).GetValue(session);
        using (var pipe = new NamedPipeClientStream(".", address, PipeDirection.InOut)) {
            pipe.Connect(2000);
            using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), 4096, true))
            using (var reader = new StreamReader(pipe, Encoding.UTF8, false, 4096, true)) {
                writer.AutoFlush = true;
                writer.NewLine = "\n";
                writer.WriteLine(Json.Serialize(new { command = command, request_id = 7 }));
                string line;
                while ((line = reader.ReadLine()) != null) {
                    var message = Json.Deserialize<Dictionary<string, object>>(line);
                    if (message.ContainsKey("request_id") && Convert.ToInt32(message["request_id"]) == 7)
                        return message;
                }
            }
        }
        throw new IOException("mpv closed the QA pipe before sending a response.");
    }

    private static object Property(Player p, string name) { return Inspect(p, "get_property", name)["data"]; }
    private static double Clock(Player p) { return Convert.ToDouble(Property(p, "time-pos")); }

    private static void CheckSource(Player p, IntPtr hwnd, string source)
    {
        p.Open(hwnd, source);
        Until(p, () => p.Ready, "Source loaded");
        Assert(Convert.ToString(Property(p, "video-format")).Length > 0, "Video decoder active");
        Assert(Property(p, "audio-params") != null, "Audio decoded");
        Inspect(p, "set_property", "mute", true);
        Assert(!p.Ended && !p.IsPlaying, "Initial pause is not EOF");

        p.Seek(3);
        Assert(Math.Abs(p.Position - 3) < .06, "UI seek feedback");
        Until(p, () => Math.Abs(Clock(p) - 3) < .06 && !Convert.ToBoolean(Property(p, "seeking")), "Decoder seek 3 seconds");
        p.Step(1);
        Until(p, () => Clock(p) > 3.007, "Frame step forward");
        p.Step(-1);
        Until(p, () => Clock(p) < 3.007, "Frame step back");
    }

    private static void CheckPreview(Player p, string capture)
    {
        p.Preview(new[] { new Clip(.1, .9), new Clip(3.1, 4.2) });
        Until(p, () => p.Ready && p.IsPlaying, "EDL playback started");
        Assert(Math.Abs(Convert.ToDouble(Property(p, "duration")) - 1.9) < .04, "EDL duration 1.9 seconds");
        Until(p, () => p.Position > 1.02, "Passed segment boundary on EDL clock");
        var shot = Inspect(p, "screenshot-to-file", capture, "video");
        Assert((string)shot["error"] == "success", "Preview frame captured");
        using (var frame = new Bitmap(capture)) {
            Color center = frame.GetPixel(frame.Width / 2, frame.Height / 2);
            Assert(center.B > center.R + 100 && center.B > center.G + 100, "Blue frame: preview jumped to clip two");
        }
        Until(p, () => p.Ended && !p.IsPlaying && p.Position > 1.78, "Preview reached EOF at 1.9 seconds");

        const double returnTime = 3.5;
        p.ReturnToSource(returnTime);
        Until(p, () => {
            if (Math.Abs(p.Position - returnTime) > .04)
                throw new InvalidOperationException("Return exposed an intermediate position: " + p.Position);
            return p.Ready && !p.IsPlaying && Math.Abs(Clock(p) - returnTime) < .04;
        }, "Source clock and decoder returned directly to 3.5 seconds");

        p.ReturnToSource(2.5);
        p.Seek(1.25);
        Until(p, () => p.Ready && !p.Ended && !p.IsPlaying && Math.Abs(Clock(p) - 1.25) < .06, "Source seek survived transition");
        p.Preview(new[] { new Clip(1, 2) });
        p.ReturnToSource(.5);
        Until(p, () => p.Ready && !p.IsPlaying && Math.Abs(Clock(p) - .5) < .06, "Rapid transition keeps latest source");
    }

    private static void CheckHdr(Player p, IntPtr hwnd, string source)
    {
        p.Open(hwnd, source);
        Until(p, () => p.Ready, "Reopen replaces old player");
        var video = (Dictionary<string, object>)Property(p, "video-params");
        Assert((string)video["gamma"] == "pq" && (string)video["primaries"] == "bt.2020" &&
               (string)video["colorlevels"] == "full", "Decoder interprets full-range BT.2020/PQ");
        Assert((string)Property(p, "current-vo") == "gpu-next", "gpu-next renderer active");
    }

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length != 3) {
            Console.Error.WriteLine("Run qa/test-player.ps1 to generate the SDR and PQ samples.");
            return 2;
        }

        try {
            using (var form = new Form { ShowInTaskbar = false, Text = "LumaCut playback QA", Width = 480, Height = 300 })
            using (var player = new Player()) {
                var panel = new Panel { Dock = DockStyle.Fill, BackColor = Color.Black };
                form.Controls.Add(panel);
                form.Show();
                CheckSource(player, panel.Handle, args[0]);
                CheckPreview(player, args[1]);
                CheckHdr(player, panel.Handle, args[2]);
            }
            return 0;
        }
        catch (Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        }
    }
}

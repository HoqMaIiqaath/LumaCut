using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Drawing;
using LumaCut;

class MediaQa
{
    static void Check(bool result, string message)
    {
        if (!result)
            throw new Exception(message);
    }

    static byte[] Decode(string file, double t, string tail)
    {
        var p = Process.Start(new ProcessStartInfo("ffmpeg.exe", "-nostdin -v error -ss " + t.ToString(System.Globalization.CultureInfo.InvariantCulture) + " -i \"" + file + "\" " + tail + " pipe:1") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true });
        using (p)
        using (var b = new MemoryStream())
        {
            p.StandardOutput.BaseStream.CopyTo(b);
            p.WaitForExit();
            Check(p.ExitCode == 0, "ffmpeg decode");
            return b.ToArray();
        }
    }

    static int Tone(string file, double t)
    {
        var b = Decode(file, t, "-t 0.15 -map 0:a:0 -ac 1 -ar 48000 -f s16le");
        int n = 0;
        for (int i = 2; i < b.Length; i += 2)
            if (BitConverter.ToInt16(b, i - 2) <= 0 && BitConverter.ToInt16(b, i) > 0)
                n++;
        return (int)Math.Round(n / (b.Length / 96000.0));
    }

    static int LumaError(byte[] a, byte[] b)
    {
        Check(a.Length == b.Length && a.Length > 0, "frame dimensions differ");
        long sum = 0;
        for (int i = 0; i < a.Length; i++)
            sum += Math.Abs((int)a[i] - b[i]);
        return (int)Math.Round((double)sum / a.Length);
    }

    static int Main(string[] args)
    {
        try
        {
            Test(args);
            return 0;
        }
        catch (Exception ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
                Console.Error.WriteLine(e.GetType().Name + ": " + e.Message);
            return 1;
        }
    }

    static void Test(string[] args)
    {
        string root = args[0], scratch = args[1];
        var sd = Media.Probe(Path.Combine(root, "three-scenes.mp4"));
        var pq = Media.Probe(Path.Combine(root, "pq-full.mp4"));
        var hlg = Media.Probe(Path.Combine(root, "hlg-noaudio.mp4"));
        Check(!sd.IsHdr && sd.CanKeep && !sd.CanConvert, "SDR probe");
        Check(pq.IsHdr && pq.CanConvert && pq.CanKeep && pq.MasterDisplay != null && pq.MaxCll == "1000,400", "PQ probe");
        Check(hlg.IsHdr && hlg.CanConvert && hlg.Audio.Length == 0, "HLG probe");
        var ordered = new[]
        {
            new Clip(2.2, 2.7),
            new Clip(.2, .7)
        };
        string montage = Path.Combine(scratch, "倒序选段 (两段).mp4");
        Media.Export(sd, ordered, montage, false, null, CancellationToken.None);
        var result = Media.Probe(montage);
        Check(Math.Abs(result.Duration - 1) < .005, "SDR duration " + result.Duration);
        var colors = new List<Color>();
        foreach (double t in new[]
        {
            .2,
            .8
        })
            using (var stream = new MemoryStream(Media.Frame(result, t, 160, false)))
            using (var img = new Bitmap(stream))
                colors.Add(img.GetPixel(60, 60));
        Check(colors[0].B > 200 && colors[0].R < 30 && colors[1].R > 200 && colors[1].B < 30, "scene order");
        var tones = new[]
        {
            Tone(montage, .1),
            Tone(montage, .65)
        };
        Check(Math.Abs(tones[0] - 990) < 12 && Math.Abs(tones[1] - 330) < 12, "sound order");
        Console.WriteLine("SDR ordered cuts: " + result.Duration + " s, blue/red; audio " + tones[0] + "/" + tones[1] + " Hz");
        string fromPq = Path.Combine(scratch, "原片 PQ → SDR.mp4");
        Media.Export(pq, new[] { new Clip(.4, 1.0), new Clip(2.1, 2.5) }, fromPq, true, null, CancellationToken.None);
        var mapped = Media.Probe(fromPq);
        Check(mapped.Transfer == "bt709" && mapped.Matrix == "bt709" && mapped.Primaries == "bt709" && mapped.Range == "tv" && mapped.MasterDisplay == null && mapped.MaxCll == null, "SDR conversion tags");
        Check(mapped.Audio.Length == 1 && Math.Abs(mapped.Duration - 1) < .005, "SDR audio and duration");
        // At t=0 in output the frame corresponds to t=.4 in the selected source.
        string pix = "-an -frames:v 1 -vf scale=160:90 -pix_fmt rgb24 -f rawvideo";
        var pixels = Decode(fromPq, 0, pix);
        var bypassed = Decode(pq.Path, .4, pix);
        byte[] preview = Media.Frame(pq, .4, 160, true);
        using (var stream = new MemoryStream(preview))
        using (var img = new Bitmap(stream))
        {
            var approx = new byte[pixels.Length];
            int j = 0;
            for (int y = 0; y < img.Height; y++)
                for (int x = 0; x < img.Width; x++)
                {
                    Color c = img.GetPixel(x, y);
                    approx[j++] = c.R;
                    approx[j++] = c.G;
                    approx[j++] = c.B;
                }

            int mae = LumaError(approx, pixels), bypass = LumaError(bypassed, pixels);
            Check(mae < 12 && bypass > 12, "tone mapping/pixel check: preview=" + mae + " bypass=" + bypass);
            Console.WriteLine("PQ full -> limited 709: RGB mean error vs SDR preview " + mae + " /255; unmapped source " + bypass + " /255");
        }

        string kept = Path.Combine(scratch, "PQ keep.mp4");
        Media.Export(pq, new[] { new Clip(.3, .8) }, kept, false, null, CancellationToken.None);
        var k = Media.Probe(kept);
        Check(k.Transfer == pq.Transfer && k.Matrix == pq.Matrix && k.Primaries == pq.Primaries && k.Range == "pc" && k.HighDepth && k.MasterDisplay == pq.MasterDisplay && k.MaxCll == pq.MaxCll, "PQ keep");
        string hlgOut = Path.Combine(scratch, "HLG to sdr.mp4");
        Media.Export(hlg, new[] { new Clip(.5, 1.5) }, hlgOut, true, null, CancellationToken.None);
        var h = Media.Probe(hlgOut);
        Check(h.Transfer == "bt709" && h.Audio.Length == 0 && Math.Abs(h.Duration - 1) < .005, "HLG/no audio");
        Console.WriteLine("PQ keep: 10-bit, full range + mastering + MaxCLL preserved. HLG: 1 s, 709, no audio.");
        DynamicHdrQa.Run(root, scratch);
        bool refused = false;
        try
        {
            Media.Export(sd, ordered, montage, false, null, CancellationToken.None);
        }
        catch (IOException)
        {
            refused = true;
        }

        Check(refused, "refuse existing output");
        string cancel = Path.Combine(scratch, "cancel.mp4");
        using (var cancelJob = new CancellationTokenSource())
        {
            bool stopped = false;
            try
            {
                Media.Export(sd, ordered, cancel, false, delegate (double p)
                {
                    if (p > 0)
                        cancelJob.Cancel();
                }, cancelJob.Token);
            }
            catch (OperationCanceledException)
            {
                stopped = true;
            }

            Check(stopped && !File.Exists(cancel) && Directory.GetDirectories(scratch, ".lumacut-*").Length == 0, "cancel cleanup");
        }

        Console.WriteLine("Existing output refused; cancellation left no exported or intermediate files.");
    }
}

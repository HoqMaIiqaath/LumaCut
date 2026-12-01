using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using LumaCut;

internal static class DynamicHdrQa
{
    static void Check(bool result, string message)
    {
        if (!result) throw new InvalidDataException(message);
    }

    // Inspect every decoded frame, not just the first packets used by Media.Probe.
    static string Inspect(string path)
    {
        var args = new[] { "-v", "error", "-select_streams", "v:0", "-show_entries",
            "stream=codec_tag_string,profile,pix_fmt:stream_side_data:frame_side_data=side_data_type",
            "-of", "compact", path };
        return Encoding.UTF8.GetString(FfmpegProcess.Run("ffprobe.exe", args, null, CancellationToken.None));
    }

    static byte[] BasePixels(string path, string time)
    {
        var args = new[] { "-v", "error", "-ss", time, "-i", path, "-an", "-frames:v", "1",
            "-pix_fmt", "yuv420p10le", "-f", "rawvideo", "pipe:1" };
        return FfmpegProcess.Run("ffmpeg.exe", args, null, CancellationToken.None);
    }

    static double MeanSampleError(byte[] a, byte[] b)
    {
        Check(a.Length == b.Length && a.Length == 160 * 90 * 3, "Missing or resized 10-bit YUV frame");
        long sum = 0;
        for (int i = 0; i < a.Length; i += 2)
            sum += Math.Abs(BitConverter.ToUInt16(a, i) - BitConverter.ToUInt16(b, i));
        return sum * 2.0 / a.Length;
    }

    static void TestClip(string root, string scratch, string name, string format, bool dolby)
    {
        var source = Media.Probe(Path.Combine(root, name + ".mp4"));
        string input = Inspect(source.Path);
        string frameMetadata = dolby ? "Dolby Vision RPU Data" : "2094-40";
        Check(input.Contains(frameMetadata) && (!dolby || input.Contains("DOVI configuration record")),
            name + ": fixture lacks its dynamic metadata");
        Check(source.CanKeep && source.CanConvert && source.BaseHdrFormat == format, name + ": export choices");
        if (format == "HDR10")
            Check(source.MasterDisplay != null && source.MaxCll == "1000,400", name + ": static metadata missing");

        string path = Path.Combine(scratch, name + "-base.mp4");
        var cuts = new[] { new Clip(.25, .75), new Clip(1.25, 1.75) };
        Media.Export(source, cuts, path, false, null, CancellationToken.None);
        var output = Media.Probe(path);
        Check(output.IsHdr && output.CanKeep && output.BaseHdrFormat == null && Math.Abs(output.Duration - 1) < .005,
            name + ": expected two cuts joined as ordinary HDR");
        string trc = format == "HLG" ? "arib-std-b67" : "smpte2084";
        Check(output.Transfer == trc && output.Primaries == "bt2020" && output.Matrix == "bt2020nc" &&
              output.Range == source.Range && output.MasterDisplay == source.MasterDisplay && output.MaxCll == source.MaxCll,
            name + ": incorrect HDR tags or static metadata");
        string metadata = Inspect(path);
        Check(metadata.Contains("codec_tag_string=hvc1") && metadata.Contains("pix_fmt=yuv420p10le") &&
              !metadata.Contains("Dolby Vision") && !metadata.Contains("DOVI") && !metadata.Contains("2094-40") &&
              !metadata.Contains("HDR10+"), name + ": unexpected output format or dynamic metadata");

        double first = MeanSampleError(BasePixels(source.Path, "0.25"), BasePixels(path, "0"));
        double second = MeanSampleError(BasePixels(source.Path, "1.25"), BasePixels(path, "0.5"));
        Check(first < 10 && second < 10, name + ": base-layer pixels changed (" + first + ", " + second + ")");
        Console.WriteLine("{0} -> {1}, Main10; base sample error {2:F2}, {3:F2} / 1023", name, format, first, second);
    }

    static void RejectConfig(string root, string scratch, string name, int profile, int compatibility, bool basePresent)
    {
        // Change only the known fixture's decoder record. Its pictures and RPU stay valid;
        // the disagreement must not turn the test input into eligible HLG or HDR10.
        byte[] data = File.ReadAllBytes(Path.Combine(root, "dv84-hlg.mp4"));
        int box = Encoding.ASCII.GetString(data).IndexOf("dvvC", StringComparison.Ordinal);
        Check(box >= 4, "Missing dvvC in the test input");
        data[box + 6] = (byte)(profile << 1);
        data[box + 7] = (byte)((data[box + 7] & 0xfe) | (basePresent ? 1 : 0));
        data[box + 8] = (byte)(compatibility << 4);
        string path = Path.Combine(scratch, name + ".mp4");
        File.WriteAllBytes(path, data);
        var info = Media.Probe(path);
        Check(!info.CanKeep && !info.CanConvert && info.BaseHdrFormat == null, name + ": unsupported export enabled");
    }

    internal static void Run(string root, string scratch)
    {
        TestClip(root, scratch, "dv84-hlg", "HLG", true);
        TestClip(root, scratch, "dv81-pq", "HDR10", true);
        TestClip(root, scratch, "hdr10plus", "HDR10", false);
        RejectConfig(root, scratch, "dv-without-base", 8, 4, false);
        RejectConfig(root, scratch, "p5-with-hlg-flag", 5, 4, true);
        RejectConfig(root, scratch, "pq-flag-with-hlg-pictures", 8, 1, true);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;

namespace LumaCut
{
    public sealed class MediaInfo
    {
        public string Path, ColorLabel, Warning;
        public int Width, Height;
        public double Duration, Fps;
        public bool IsHdr, CanKeep, CanConvert;
        internal int Video;
        internal int[] Audio;
        internal string Transfer, Primaries, Matrix, Range, MasterDisplay, MaxCll;
        internal bool HighDepth, UseDolbyBaseLayer;

        public static string DescribeVideo(int width, int height, double fps, string color)
        {
            string description = String.Format("{0} × {1}   ·   {2:0.##} fps", width, height, fps);
            return String.IsNullOrEmpty(color) ? description : description + "   ·   " + color;
        }
    }

    internal static class VideoProbe
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static double Ratio(string text)
        {
            var p = text.Split('/');
            double n, d;
            if (!double.TryParse(p[0], NumberStyles.Float, Inv, out n))
                return 0;
            if (p.Length == 1)
                return n;
            return double.TryParse(p[1], NumberStyles.Float, Inv, out d) && d != 0 ? n / d : 0;
        }

        static string Attr(XmlNode node, string name)
        {
            if (node == null)
                return "";
            var a = node.Attributes[name];
            if (a != null)
                return a.Value;
            // New ffprobe XML writes side data as key/value children; older versions use attributes.
            if (node.Name == "side_data")
            {
                var value = node.SelectSingleNode("side_datum[@key='" + name + "']/@value");
                if (value != null)
                    return value.Value;
                if (name == "side_data_type" && node.Attributes["type"] != null)
                    return node.Attributes["type"].Value;
            }

            return "";
        }

        static int Int(XmlNode n, string k)
        {
            return (int)Ratio(Attr(n, k));
        }

        static bool Finite(double v)
        {
            return !double.IsNaN(v) && !double.IsInfinity(v);
        }

        public static MediaInfo Probe(string path)
        {
            var src = Path.GetFullPath(path);
            if (!File.Exists(src))
                throw new FileNotFoundException("找不到原片。", src);
            var args = new[]
            {
                "-v",
                "error",
                "-read_intervals",
                "%+#48",
                "-show_format",
                "-show_streams",
                "-show_frames",
                "-show_entries",
                "stream=index,codec_type,width,height,pix_fmt,bits_per_raw_sample,avg_frame_rate,r_frame_rate,duration,color_range,color_space,color_transfer,color_primaries:stream_disposition=default,attached_pic:stream_side_data:format=duration:frame=stream_index:frame_side_data",
                "-of",
                "xml",
                src
            };
            var doc = new XmlDocument();
            doc.XmlResolver = null;
            using (var buf = new MemoryStream(FfmpegProcess.Run("ffprobe.exe", args, null, CancellationToken.None)))
                doc.Load(buf);
            var streams = doc.SelectNodes("/ffprobe/streams/stream").Cast<XmlNode>();
            var v = streams
                .Where(n => Attr(n, "codec_type") == "video" && Int(n.SelectSingleNode("disposition"), "attached_pic") == 0)
                .OrderByDescending(n => Int(n.SelectSingleNode("disposition"), "default"))
                .FirstOrDefault();
            if (v == null)
                throw new InvalidDataException("该文件没有可剪辑的视频画面。");
            var info = new MediaInfo
            {
                Path = src,
                Video = Int(v, "index"),
                Width = Int(v, "width"),
                Height = Int(v, "height"),
                Audio = streams.Where(n => Attr(n, "codec_type") == "audio").Select(n => Int(n, "index")).ToArray(),
                Fps = Ratio(Attr(v, "avg_frame_rate")),
                Duration = Ratio(Attr(v, "duration")),
                Transfer = Attr(v, "color_transfer"),
                Primaries = Attr(v, "color_primaries"),
                Matrix = Attr(v, "color_space"),
                Range = Attr(v, "color_range"),
                HighDepth = Int(v, "bits_per_raw_sample") > 8 || Regex.IsMatch(Attr(v, "pix_fmt"), @"(p0?(10|12|14|16)|48|64)(le|be)$"),
                CanKeep = true,
                Warning = ""
            };
            if (info.Duration <= 0)
                info.Duration = Ratio(Attr(doc.SelectSingleNode("/ffprobe/format"), "duration"));
            if (info.Fps <= 0)
                info.Fps = Ratio(Attr(v, "r_frame_rate"));
            if (!Finite(info.Duration) || info.Duration <= 0 || !Finite(info.Fps) || info.Fps <= 0 || info.Width < 1 || info.Height < 1)
                throw new InvalidDataException("未能读取视频的尺寸、帧率或时长。");
            var sides = v.SelectNodes(".//side_data").Cast<XmlNode>().Concat(doc.SelectNodes("/ffprobe/frames/frame[@stream_index='" + info.Video + "']//side_data").Cast<XmlNode>()).ToList();
            var mat = sides.FirstOrDefault(n => Attr(n, "side_data_type") == "Display Matrix");
            if ((Math.Abs(Int(mat, "rotation")) % 180) == 90)
            {
                int w = info.Width;
                info.Width = info.Height;
                info.Height = w;
            }

            var mastering = sides.FirstOrDefault(n => Attr(n, "side_data_type").Contains("Mastering display"));
            if (mastering != null)
                info.MasterDisplay = Mastering(mastering);
            var cll = sides.FirstOrDefault(n => Attr(n, "side_data_type").Contains("Content light"));
            if (cll != null)
                info.MaxCll = Int(cll, "max_content") + "," + Int(cll, "max_average");
            bool pq = info.Transfer == "smpte2084", hlg = info.Transfer == "arib-std-b67";
            info.IsHdr = pq || hlg;
            info.CanConvert = info.IsHdr && info.Primaries == "bt2020" && (info.Matrix == "bt2020nc" || info.Matrix == "bt2020c" || info.Matrix == "gbr");
            info.ColorLabel = DescribeTransfer(info.Transfer);
            if (info.IsHdr && !info.CanConvert)
                info.Warning = "HDR 的色域或颜色矩阵未能确认，不自动转换为 SDR。";
            var dv = sides.FirstOrDefault(n => Attr(n, "dv_profile") != "" || Attr(n, "side_data_type").Contains("DOVI configuration"));
            if (dv != null || sides.Any(n => Attr(n, "side_data_type").IndexOf("Dolby Vision", StringComparison.OrdinalIgnoreCase) >= 0))
            {
                int profile = Int(dv, "dv_profile"), compat = Int(dv, "dv_bl_signal_compatibility_id");
                info.IsHdr = true;
                info.CanKeep = false;
                info.CanConvert = info.CanConvert && ((compat == 1 && pq) || (compat == 4 && hlg));
                info.UseDolbyBaseLayer = info.CanConvert;
                info.ColorLabel = "Dolby Vision" + (profile > 0 ? " P" + profile : "");
                info.Warning = info.CanConvert ? "导出 SDR 时使用兼容基础层，不保留杜比动态元数据。" : "此杜比视界素材没有已确认的兼容基础层，暂不支持精确剪辑导出。";
            }
            else if (sides.Any(n => Attr(n, "side_data_type").Contains("2094-40") || Attr(n, "side_data_type").Contains("HDR10+")))
            {
                info.ColorLabel = "HDR10+";
                info.CanKeep = false;
                info.Warning = "可从 HDR10 基础画面转 SDR；不重建 HDR10+ 动态元数据。";
            }

            return info;
        }

        static string DescribeTransfer(string transfer)
        {
            switch (transfer)
            {
                case "smpte2084": return "PQ · HDR";
                case "arib-std-b67": return "HLG · HDR";
                case "bt709": return "SDR · Rec.709";
                case "":
                case "unknown":
                case "unspecified": return "";
                default: return "原片色彩 · " + transfer;
            }
        }

        static string Mastering(XmlNode n)
        {
            var parts = new List<string>();
            foreach (string channel in new[]
            {
                "green",
                "blue",
                "red",
                "white_point"
            })
            {
                string x = Attr(n, channel + "_x"), y = Attr(n, channel + "_y");
                if (x == "" || y == "")
                    return null;
                parts.Add((channel == "white_point" ? "WP" : channel.Substring(0, 1).ToUpperInvariant()) + "(" + Math.Round(Ratio(x) * 50000) + "," + Math.Round(Ratio(y) * 50000) + ")");
            }

            if (Attr(n, "max_luminance") == "" || Attr(n, "min_luminance") == "")
                return null;
            return string.Concat(parts) + "L(" + Math.Round(Ratio(Attr(n, "max_luminance")) * 10000) + "," + Math.Round(Ratio(Attr(n, "min_luminance")) * 10000) + ")";
        }
    }
}

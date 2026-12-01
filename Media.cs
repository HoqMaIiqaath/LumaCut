using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace LumaCut
{
    public static class Media
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        // Use static source metadata for the knee: an isolated preview frame and the same
        // frame in a long export must not use different temporal peak histories.
        const string Tone = "libplacebo=format=yuv420p:colorspace=bt709:color_primaries=bt709:color_trc=bt709:range=tv:tonemapping=bt.2390:gamut_mode=perceptual:peak_detect=0,format=yuv420p";
        const string ClearStaticHdr = "sidedata=delete:MASTERING_DISPLAY_METADATA,sidedata=delete:CONTENT_LIGHT_LEVEL";
        const string ClearDynamicHdr = "sidedata=delete:DYNAMIC_HDR_PLUS,sidedata=delete:DOVI_RPU_BUFFER,sidedata=delete:DOVI_METADATA";
        static string Num(double v)
        {
            return v.ToString("0.#########", Inv);
        }

        public static MediaInfo Probe(string path)
        {
            return VideoProbe.Probe(path);
        }

        static List<string> CommonArguments()
        {
            return new List<string>
            {
                "-hide_banner",
                "-v",
                "error",
                "-nostdin",
                "-nostats",
                "-threads",
                "4"
            };
        }

        static void AddColorTag(List<string> args, string key, string value)
        {
            if (!string.IsNullOrEmpty(value) && value != "unknown" && value != "unspecified" && value != "reserved")
                args.AddRange(new[] { key, value });
        }

        public static byte[] Frame(MediaInfo info, double seconds, int width, bool toSdr)
        {
            return Frame(info, seconds, width, toSdr, CancellationToken.None);
        }

        public static byte[] Frame(MediaInfo info, double seconds, int width, bool toSdr, CancellationToken token)
        {
            if (width < 2)
                throw new ArgumentOutOfRangeException("width");
            double t = Math.Max(0, Math.Min(seconds, Math.Max(0, info.Duration - 1 / info.Fps)));
            var a = CommonArguments();
            a.AddRange(new[] { "-ss", Num(t), "-i", info.Path, "-map", "0:" + info.Video, "-frames:v", "1", "-an" });
            // WPF/WIC JPEG readers interpret YCbCr with the conventional JPEG (601)
            // matrix. Convert here rather than writing 709 samples into that JPEG.
            string scale = "scale=" + width + ":-2:out_range=full:out_color_matrix=bt601,format=yuvj444p";
            string filter = toSdr && info.CanConvert ? ToneFor(info) + "," + scale : scale;
            a.AddRange(new[] { "-vf", filter, "-c:v", "mjpeg", "-threads", "1", "-q:v", "3", "-f", "image2pipe", "pipe:1" });
            var jpeg = FfmpegProcess.Run("ffmpeg.exe", a, null, token);
            if (jpeg.Length == 0)
                throw new IOException("未能读取这一帧。");
            return jpeg;
        }

        static string ToneFor(MediaInfo info)
        {
            return info.UseDolbyBaseLayer ? Tone.Replace(",format=", ":apply_dolbyvision=0,format=") : Tone;
        }

        static void Progress(string line, double offset, double total, Action<double> f)
        {
            if (f == null || !line.StartsWith("out_time_us="))
                return;
            long us;
            if (long.TryParse(line.Substring(12), out us))
                f(Math.Max(0, Math.Min(.96, .96 * (offset + us / 1000000.0) / total)));
        }

        static void EncodeSegment(MediaInfo info, Clip clip, bool toSdr, string intermediatePath, double offset, double total, Action<double> progress, CancellationToken token)
        {
            var args = CommonArguments();
            args.AddRange(new[] { "-n", "-ss", Num(clip.Start), "-i", info.Path, "-t", Num(clip.End - clip.Start), "-map", "0:" + info.Video });
            foreach (int audio in info.Audio)
                args.AddRange(new[] { "-map", "0:" + audio });
            args.AddRange(new[] { "-map_metadata", "-1", "-map_chapters", "-1" });
            var filters = new List<string>();
            if (toSdr)
            {
                filters.Add(ToneFor(info));
                filters.Add(ClearStaticHdr);
            }
            if (toSdr || info.BaseHdrFormat != null)
                filters.Add(ClearDynamicHdr);
            if (info.Width % 2 != 0 || info.Height % 2 != 0)
                filters.Add("pad=ceil(iw/2)*2:ceil(ih/2)*2");
            if (filters.Count > 0)
                args.AddRange(new[] { "-vf", string.Join(",", filters) });
            bool main10 = !toSdr && (info.IsHdr || info.HighDepth);
            args.AddRange(new[] {
                "-c:v", main10 ? "libx265" : "libx264",
                "-preset", "veryfast", "-crf", "17", "-threads", "6",
                "-pix_fmt", main10 ? "yuv420p10le" : "yuv420p",
                "-fps_mode", "vfr", "-video_track_timescale", "90000"
            });
            if (main10)
            {
                var x265 = new List<string>
                {
                    "log-level=error",
                    "pools=4",
                    "frame-threads=2",
                    "repeat-headers=1"
                };
                if (!string.IsNullOrEmpty(info.MasterDisplay))
                    x265.Add("master-display=" + info.MasterDisplay);
                if (!string.IsNullOrEmpty(info.MaxCll))
                    x265.Add("max-cll=" + info.MaxCll);
                args.AddRange(new[] { "-x265-params", string.Join(":", x265), "-tag:v", "hvc1" });
                // Frame side data is removed above. Also prevent the encoder and
                // MOV muxer from advertising a Dolby configuration on the base layer.
                if (info.BaseHdrFormat != null && info.UseDolbyBaseLayer)
                    args.AddRange(new[] { "-dolbyvision", "0", "-bsf:v", "dovi_rpu=strip=1" });
            }

            AddColorTag(args, "-color_range", toSdr ? "tv" : info.Range);
            AddColorTag(args, "-color_trc", toSdr ? "bt709" : info.Transfer);
            AddColorTag(args, "-colorspace", toSdr ? "bt709" : info.Matrix);
            AddColorTag(args, "-color_primaries", toSdr ? "bt709" : info.Primaries);
            // PCM intermediates avoid splicing an AAC encoder's priming samples at every cut.
            if (info.Audio.Length > 0)
                args.AddRange(new[] { "-c:a", "pcm_s24le" });
            args.AddRange(new[] { "-progress", "pipe:1", intermediatePath });
            FfmpegProcess.Run("ffmpeg.exe", args, delegate (string l)
            {
                Progress(l, offset, total, progress);
            }, token);
        }

        public static void Export(MediaInfo info, IList<Clip> clips, string destination, bool toSdr, Action<double> progress, CancellationToken token)
        {
            if (info == null || clips == null || clips.Count == 0)
                throw new ArgumentException("尚未添加片段。");
            if (toSdr && !info.CanConvert)
                throw new InvalidOperationException("当前素材不能按 HDR 转为 SDR。");
            if (!toSdr && !info.CanKeep)
                throw new InvalidOperationException(info.Warning);
            string dest = Path.GetFullPath(destination), folder = Path.GetDirectoryName(dest);
            if (!string.Equals(Path.GetExtension(dest), ".mp4", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请使用 .mp4 扩展名。");
            if (File.Exists(dest) || string.Equals(dest, info.Path, StringComparison.OrdinalIgnoreCase))
                throw new IOException("输出文件已存在，请另存为新文件。");
            foreach (Clip c in clips)
                if (!(c.Start >= 0 && c.End > c.Start && c.End <= info.Duration + .001))
                    throw new ArgumentOutOfRangeException("clips", "片段超出了原片时间范围。");
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("输出目录不存在。");
            token.ThrowIfCancellationRequested();
            string work = Path.Combine(folder, ".lumacut-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work);
            try
            {
                double total = clips.Sum(c => c.End - c.Start), offset = 0;
                var names = new List<string>();
                for (int i = 0; i < clips.Count; i++)
                {
                    Clip c = clips[i];
                    string name = i.ToString("D6", Inv) + ".mov";
                    EncodeSegment(info, c, toSdr, Path.Combine(work, name), offset, total, progress, token);
                    names.Add("file '" + name + "'");
                    offset += c.End - c.Start;
                    if (progress != null)
                        progress(.96 * offset / total);
                }

                string manifest = Path.Combine(work, "segments.txt"), product = Path.Combine(work, "export.mp4");
                File.WriteAllLines(manifest, names, new UTF8Encoding(false));
                // An absolute manifest path containing '#' is interpreted as a URL fragment
                // when FFmpeg resolves relative media paths. Keep all concat URLs local.
                var join = CommonArguments();
                join.AddRange(new[] { "-n", "-f", "concat", "-safe", "1", "-i", "segments.txt", "-map", "0:v:0", "-map", "0:a?", "-c:v", "copy" });
                if (info.Audio.Length > 0)
                    join.AddRange(new[] { "-c:a", "aac", "-b:a", "256k" });
                join.AddRange(new[] { "-movflags", "+faststart", "-map_chapters", "-1", product });
                FfmpegProcess.Run("ffmpeg.exe", join, null, token, work);
                token.ThrowIfCancellationRequested();
                File.Move(product, dest);
                if (progress != null)
                    progress(1);
            }
            finally
            {
                // Only files produced by this job live here. Never recursively remove user data.
                foreach (string f in Directory.GetFiles(work))
                    File.Delete(f);
                Directory.Delete(work, false);
            }
        }
    }
}

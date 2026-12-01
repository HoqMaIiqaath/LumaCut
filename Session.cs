using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace LumaCut
{
    public sealed class Clip
    {
        public double Start, End;
        public Clip()
        {
        }

        public Clip(double start, double end)
        {
            Start = start;
            End = end;
        }

        public Clip Copy()
        {
            return new Clip(Start, End);
        }
    }

    public static class Timecode
    {
        public static string Format(double value)
        {
            var t = TimeSpan.FromMilliseconds(Math.Round(Math.Max(0, value) * 1000));
            return (t.TotalHours >= 1 ? ((int)t.TotalHours).ToString() + ":" + t.Minutes.ToString("00") : t.Minutes.ToString("00")) + ":" + t.Seconds.ToString("00") + "." + t.Milliseconds.ToString("000");
        }

        public static string Length(double value)
        {
            if (value < 60)
                return value.ToString("0.##", CultureInfo.InvariantCulture) + " 秒";
            return ((int)(value / 60)).ToString() + " 分 " + (value % 60).ToString("0.#", CultureInfo.InvariantCulture) + " 秒";
        }
    }

    public sealed class Cuts
    {
        // A decoder timestamp and a calculated frame boundary may differ by a microsecond.
        const double TimestampPrecision = .000001;
        public readonly List<Clip> Items = new List<Clip>();
        public int Selected = -1;
        public double? Draft;
        public double Duration, Fps;
        readonly Stack<List<Clip>> undo = new Stack<List<Clip>>(), redo = new Stack<List<Clip>>();
        public double Total
        {
            get
            {
                return Items.Sum(c => c.End - c.Start);
            }
        }

        public double Minimum
        {
            get
            {
                return 1.0 / Fps;
            }
        }

        public void Reset(double duration, double fps)
        {
            Duration = duration;
            Fps = fps;
            Selected = -1;
            Draft = null;
            Items.Clear();
            undo.Clear();
            redo.Clear();
        }

        public List<Clip> Snapshot()
        {
            return Items.Select(c => c.Copy()).ToList();
        }

        void Record()
        {
            undo.Push(Snapshot());
            redo.Clear();
        }

        public bool History(bool forward)
        {
            var from = forward ? redo : undo;
            var to = forward ? undo : redo;
            if (from.Count == 0)
                return false;
            to.Push(Snapshot());
            Items.Clear();
            Items.AddRange(from.Pop());
            Draft = null;
            Selected = Math.Min(Items.Count - 1, Math.Max(Selected, 0));
            return true;
        }

        double AlignBoundary(double value)
        {
            value = Math.Max(0, Math.Min(Duration, value));
            foreach (var clip in Items)
            {
                if (Math.Abs(value - clip.Start) <= TimestampPrecision) return clip.Start;
                if (Math.Abs(value - clip.End) <= TimestampPrecision) return clip.End;
            }
            return value;
        }

        bool HasFrame(double start, double end)
        {
            return end - start >= Minimum - TimestampPrecision;
        }

        // A clip owns [Start, End). Its End can start the next clip without a gap.
        string CheckInPoint(double start, out double availableUntil)
        {
            availableUntil = Duration;
            foreach (var clip in Items)
            {
                if (clip.End <= start) continue;
                if (start >= clip.Start) return "入点不能放在已有片段内。";
                availableUntil = clip.Start;
                break;
            }
            if (!HasFrame(start, availableUntil)) return "此处不足一帧。";
            return null;
        }

        public string MarkIn(double seconds)
        {
            double start = AlignBoundary(seconds);
            double availableUntil;
            var error = CheckInPoint(start, out availableUntil);
            if (error == null) Draft = start;
            return error;
        }

        public string MarkOut(double seconds)
        {
            if (!Draft.HasValue) return "请先标入点。";
            return Add(Draft.Value, seconds);
        }

        public string Add(double start, double end)
        {
            start = AlignBoundary(start);
            end = AlignBoundary(end);
            double availableUntil;
            var error = CheckInPoint(start, out availableUntil);
            if (error != null) return error;
            if (!HasFrame(start, end)) return "出点须在入点之后，至少相隔一帧。";
            if (end > availableUntil) return "出点不能越过下一片段的入点。";
            Record();
            var item = new Clip(start, end);
            int pos = Items.FindIndex(c => c.Start > start);
            if (pos < 0)
                pos = Items.Count;
            Items.Insert(pos, item);
            Selected = pos;
            Draft = null;
            return null;
        }

        public string Trim(int index, bool start, double value)
        {
            if (index < 0 || index >= Items.Count)
                return "请点选要调整的片段。";
            var item = Items[index];
            double previousEnd = index == 0 ? 0 : Items[index - 1].End;
            double lower = start ? previousEnd : item.Start + Minimum;
            double nextStart = index == Items.Count - 1 ? Duration : Items[index + 1].Start;
            double upper = start ? item.End - Minimum : nextStart;
            if (!(value >= lower - TimestampPrecision && value <= upper + TimestampPrecision))
                return "端点不能跨过另一端或相邻片段。";
            value = Math.Min(upper, Math.Max(lower, value));
            double newStart = start ? value : item.Start;
            double newEnd = start ? item.End : value;
            if (Draft.HasValue && newEnd > Draft.Value && !HasFrame(Draft.Value, newStart))
                return "调整会占用待选入点。按 Esc 取消入点后可重试。";
            if (newStart == item.Start && newEnd == item.End)
            {
                Selected = index;
                return null;
            }
            Record();
            item.Start = newStart;
            item.End = newEnd;
            Selected = index;
            return null;
        }

        public bool Remove()
        {
            if (Selected < 0 || Selected >= Items.Count)
                return false;
            Record();
            Items.RemoveAt(Selected);
            Selected = Math.Min(Selected, Items.Count - 1);
            return true;
        }

        public double SourceAt(double preview)
        {
            int clipIndex;
            return SourceAt(preview, out clipIndex);
        }

        public double SourceAt(double preview, out int clipIndex)
        {
            double remaining = Math.Max(0, preview);
            for (int i = 0; i < Items.Count; i++)
            {
                var clip = Items[i];
                double length = clip.End - clip.Start;
                // A decoder timestamp rounded onto a cut belongs to the incoming clip.
                if (remaining < length - TimestampPrecision)
                {
                    clipIndex = i;
                    return clip.Start + remaining;
                }
                remaining = Math.Max(0, remaining - length);
            }

            clipIndex = Items.Count - 1;
            return clipIndex < 0 ? 0 : Items[clipIndex].End;
        }
    }

    // Restore only the last source, and only while its identity on disk still matches.
    public sealed class EditRecord
    {
        public string Source;
        public string PortableSource;
        public long Bytes, Modified;
        public List<Clip> Ranges;
        internal static string Location
        {
            get
            {
                return AppPaths.DataFile("last-edit.json");
            }
        }

        public static void Save(string path, List<Clip> ranges)
        {
            SaveTo(Location, path, ranges);
        }

        internal static void SaveTo(string dest, string path, List<Clip> ranges)
        {
            var f = new FileInfo(path);
            var state = new EditRecord
            {
                Source = f.FullName,
                PortableSource = AppPaths.PortableMediaPath(f.FullName),
                Bytes = f.Length,
                Modified = f.LastWriteTimeUtc.Ticks,
                Ranges = ranges
            };
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            string tmp = dest + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tmp, new JsonCodec().Write(state), new UTF8Encoding(false));
            if (File.Exists(dest))
                File.Replace(tmp, dest, null);
            else
                File.Move(tmp, dest);
        }

        public static List<Clip> Load(string path, double duration)
        {
            return LoadFrom(Location, path, duration);
        }

        internal static List<Clip> LoadFrom(string record, string path, double duration)
        {
            if (!File.Exists(record))
                return null;
            var s = new JsonCodec().Read<EditRecord>(File.ReadAllText(record));
            var f = new FileInfo(path);
            if (s == null || s.Ranges == null || f.Length != s.Bytes || f.LastWriteTimeUtc.Ticks != s.Modified)
                return null;
            if (!String.Equals(f.FullName, s.Source, StringComparison.OrdinalIgnoreCase))
            {
                // Only a file that travels with this portable copy can match after a drive-letter change.
                if (s.PortableSource == null ||
                    !String.Equals(s.PortableSource, AppPaths.PortableMediaPath(f.FullName), StringComparison.OrdinalIgnoreCase))
                    return null;
            }
            double prev = 0;
            foreach (var r in s.Ranges)
            {
                if (r == null || !(r.Start >= prev && r.End > r.Start && r.End <= duration + .0001))
                    return null;
                prev = r.End;
            }

            return s.Ranges;
        }
    }
}

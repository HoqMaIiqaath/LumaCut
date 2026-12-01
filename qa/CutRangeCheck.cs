using System;
using System.IO;
using LumaCut;

internal static class CutRangeCheck
{
    static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
    }

    static Cuts Project()
    {
        var cuts = new Cuts();
        cuts.Reset(8, 25);
        Require(cuts.Add(2, 4) == null, "seed range");
        return cuts;
    }

    static void MarkInsideAndAcross()
    {
        var cuts = Project();
        Require(cuts.MarkOut(5) != null, "out-point without an in-point");
        Require(cuts.MarkIn(2) != null && cuts.Draft == null, "clip start is occupied");
        Require(cuts.MarkIn(3) != null && cuts.Draft == null, "clip interior is occupied");
        Require(cuts.MarkIn(1.98) != null && cuts.Draft == null, "too little room before next clip");
        Require(cuts.MarkIn(1) == null, "free in-point");
        Require(cuts.MarkIn(3) != null && cuts.Draft == 1, "invalid replacement keeps the draft");
        Require(cuts.MarkOut(.5) != null && cuts.Draft == 1, "reversed out-point keeps the draft");
        Require(cuts.MarkOut(3) != null && cuts.Draft == 1, "out-point inside another clip");
        Require(cuts.MarkOut(5) != null && cuts.Draft == 1, "out-point across another clip");
        Require(cuts.Items.Count == 1, "rejected marks did not add a clip");
        Require(cuts.MarkOut(2) == null && cuts.Draft == null, "can end at next clip's start");
        Require(cuts.MarkIn(4) == null && cuts.MarkOut(5) == null, "can start at previous clip's end");
        Require(cuts.Items.Count == 3 && cuts.Total == 4, "three adjacent selections");
    }

    static void OneFrameAndPrecision()
    {
        var cuts = Project();
        Require(cuts.MarkIn(8) != null && cuts.MarkIn(7.961) != null, "less than one frame remains");
        Require(cuts.MarkIn(7.96) == null && cuts.MarkOut(8) == null, "last complete frame");
        Require(cuts.MarkIn(1.96) == null && cuts.MarkOut(2) == null, "one frame before a clip");

        cuts.Reset(10, 30000.0 / 1001);
        double boundary = 22 / cuts.Fps;
        Require(cuts.Add(0, boundary) == null, "fractional frame boundary");
        double fromPlayer = Math.Round(boundary, 6);
        Require(cuts.MarkIn(fromPlayer) == null && cuts.Draft == boundary, "aligned player timestamp");
        Require(cuts.MarkOut(fromPlayer + 1 / cuts.Fps) == null, "one NTSC frame");
        Require(cuts.Items[0].End == cuts.Items[1].Start, "no microscopic overlap or gap on reload");
    }

    static void TrimAndHistory()
    {
        var cuts = Project();
        Require(cuts.MarkIn(5) == null, "draft after selected clip");
        Require(cuts.Trim(0, false, 5.5) != null && cuts.Items[0].End == 4, "trim crossing draft refused");
        Require(cuts.Trim(0, false, 5) == null && cuts.Draft == 5, "trim can meet draft exactly");
        Require(cuts.MarkOut(6) == null, "finish after trim");
        Require(cuts.History(false) && cuts.Items.Count == 1 && cuts.Items[0].End == 5, "undo add");
        Require(cuts.History(true) && cuts.Items.Count == 2, "redo add");
        Require(cuts.Trim(1, true, 4) != null, "trim cannot overlap an adjacent selection");
    }

    static void CheckPreviewAt(Cuts cuts, double elapsed, double expectedSource, int expectedClip)
    {
        int selected = cuts.Selected;
        int clipIndex;
        double source = cuts.SourceAt(elapsed, out clipIndex);
        Require(source == expectedSource && clipIndex == expectedClip,
            String.Format("preview at {0}: expected {1} in clip {2}, got {3} in clip {4}",
                elapsed, expectedSource, expectedClip, source, clipIndex));
        Require(cuts.Selected == selected, "preview must not change the edit selection");
    }

    static void PreviewAcrossCuts()
    {
        var cuts = new Cuts();
        cuts.Reset(10, 25);
        CheckPreviewAt(cuts, 0, 0, -1);
        Require(cuts.Add(2, 4) == null && cuts.Add(5, 6) == null && cuts.Add(6, 8) == null,
            "three clips with a gap and a shared boundary");
        cuts.Selected = 1;
        CheckPreviewAt(cuts, 0, 2, 0);
        CheckPreviewAt(cuts, 1.5, 3.5, 0);
        CheckPreviewAt(cuts, 2, 5, 1);
        CheckPreviewAt(cuts, 3, 6, 2);
        CheckPreviewAt(cuts, cuts.Total, 8, 2);
    }

    static void MovePortableEdits()
    {
        string first = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "便携 A");
        string moved = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "便携 B");
        Directory.CreateDirectory(first);
        string source = Path.Combine(first, "sample.mp4");
        File.WriteAllText(source, "edit record identity fixture");
        string oldHome = Environment.GetEnvironmentVariable("LUMACUT_PORTABLE_HOME");
        try
        {
            Environment.SetEnvironmentVariable("LUMACUT_PORTABLE_HOME", first);
            EditRecord.Save(source, Project().Snapshot());
            Directory.Move(first, moved);
            Environment.SetEnvironmentVariable("LUMACUT_PORTABLE_HOME", moved);
            string video = Path.Combine(moved, "sample.mp4");
            var clips = EditRecord.Load(video, 8);
            Require(clips != null && clips.Count == 1 && clips[0].Start == 2 && clips[0].End == 4, "restore after moving the portable folder");

            string other = Path.Combine(Directory.CreateDirectory(Path.Combine(moved, "other")).FullName, "sample.mp4");
            File.Copy(video, other);
            Require(EditRecord.Load(other, 8) == null, "same filename in a different folder must not match");
            File.SetLastWriteTimeUtc(video, File.GetLastWriteTimeUtc(video).AddMinutes(1));
            Require(EditRecord.Load(video, 8) == null, "modified media must not recover stale cuts");
        }
        finally { Environment.SetEnvironmentVariable("LUMACUT_PORTABLE_HOME", oldHome); }
    }

    public static int Main()
    {
        try
        {
            MarkInsideAndAcross();
            OneFrameAndPrecision();
            TrimAndHistory();
            PreviewAcrossCuts();
            MovePortableEdits();
            Console.WriteLine("PASS: cut ranges, history, preview positions and portable recovery.");
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 1;
        }
    }
}

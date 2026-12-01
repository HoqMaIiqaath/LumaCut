"""Generate the three synthetic HDR regression clips in a new directory."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile


FRAMES = 24
MASTERING = "G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1)"


def write_json(file, data):
    file.write_text(json.dumps(data), encoding="utf-8")


def generate(work, output):
    def run(*args):
        subprocess.run(args, cwd=work, check=True)

    def encode(target, transfer, extra):
        trc = "smpte2084" if transfer == 16 else "arib-std-b67"
        source = ("testsrc2=size=160x90:rate=12:duration=2,format=yuv420p10le,"
                  f"setparams=color_primaries=bt2020:color_trc={trc}:colorspace=bt2020nc:range=tv")
        params = ["pools=1", "bframes=0", "info=0", "log-level=error", "keyint=12",
                  "colorprim=9", f"transfer={transfer}", "colormatrix=9", *extra]
        if transfer == 16:
            params += ["master-display=" + MASTERING, "max-cll=1000,400"]
        run("ffmpeg", "-v", "error", "-f", "lavfi", "-i", source, "-c:v", "libx265",
            "-x265-params", ":".join(params), "-tag:v", "hvc1", str(target))

    for name, transfer, profile in [("dv84-hlg", 18, "8.4"), ("dv81-pq", 16, "8.1")]:
        base, rpu, hevc = name + "-base.hevc", name + ".bin", name + ".hevc"
        config = {"profile": profile, "length": FRAMES, "cm_version": "V40"}
        if profile == "8.1":
            config["level6"] = {"max_display_mastering_luminance": 1000,
                                "min_display_mastering_luminance": 1,
                                "max_content_light_level": 1000, "max_frame_average_light_level": 400}
        write_json(work / "dovi.json", config)
        encode(base, transfer, [])
        run("dovi_tool", "generate", "-j", "dovi.json", "-o", rpu)
        run("dovi_tool", "inject-rpu", "-i", base, "--rpu-in", rpu, "-o", hevc)
        run("MP4Box", "-p=0", "-add", f"{hevc}:fps=12:dvp={profile}", "-new", str(output / (name + ".mp4")))

    frames = []
    for i in range(FRAMES):
        frames.append({
            "LuminanceParameters": {"AverageRGB": 900 + i * 20, "MaxScl": [9000, 10000, 8000],
                                    "LuminanceDistributions": {
                                        "DistributionIndex": [1, 5, 10, 25, 50, 75, 90, 95, 99],
                                        "DistributionValues": [32, 75, 150, 325, 850, 1400, 3000, 4700, 7500]}},
            "NumberOfWindows": 1, "TargetedSystemDisplayMaximumLuminance": 0,
            "SceneFrameIndex": i, "SceneId": 0, "SequenceFrameIndex": i})
    write_json(work / "hdr.json", {
        "JSONInfo": {"HDR10plusProfile": "A", "Version": "1.0"}, "SceneInfo": frames,
        "SceneInfoSummary": {"SceneFirstFrameIndex": [0], "SceneFrameNumbers": [FRAMES]},
        "ToolInfo": {"Tool": "LumaCut fixture", "Version": "1.0"}})
    encode(output / "hdr10plus.mp4", 16, ["dhdr10-info=hdr.json"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    output = parser.parse_args().output.resolve()
    output.mkdir(parents=True, exist_ok=False)
    with tempfile.TemporaryDirectory() as work:
        generate(Path(work), output)

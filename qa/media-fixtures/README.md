# 媒体验收素材

这些短片由 FFmpeg 的纯色、测试图案和合成音调生成，供 `qa/test-media.ps1` 使用，不含录屏或第三方片段。

| 文件 | 用途 |
| --- | --- |
| `three-scenes.mp4` | 三段颜色和音调各不相同；用画面像素和音频过零点检查拼接次序。 |
| `pq-full.mp4` | 全范围 BT.2020/PQ，含静态母版信息和 MaxCLL/MaxFALL；比较 SDR 预览与导出像素，并检查保留 HDR 时的色彩标记。 |
| `hlg-noaudio.mp4` | 无音轨的 BT.2020/HLG；用来检查 SDR 导出不会凭空添加音轨。 |
| `dv84-hlg.mp4` | Dolby Vision 8.4，HLG 基础层，含逐帧 RPU。 |
| `dv81-pq.mp4` | Dolby Vision 8.1，PQ 基础层，含逐帧 RPU、母版显示和内容亮度信息。 |
| `hdr10plus.mp4` | PQ 基础层，含逐帧变化的 HDR10+ 亮度数据及静态 HDR10 信息。 |

后三段都是两秒的 10 位测试图。`test-media.ps1` 从每段中剪出两处，逐帧检查输出已去掉动态元数据，并把两个剪点的画面与原始基础层对照。

样片已包含在仓库里。要重新生成这三段，把带 libx265 的 FFmpeg、[dovi_tool](https://github.com/quietvoid/dovi_tool) 和 [MP4Box](https://gpac.io/downloads/) 加入 PATH，在本目录运行 `python generate-dynamic.py 新目录`。当前样片使用 FFmpeg 9.0、dovi_tool 2.3.4 和 GPAC 26.07。

# 媒体验收素材

这些短片由 FFmpeg 的纯色、测试图案和合成音调生成，供 `qa/test-media.ps1` 使用，不含录屏或第三方片段。

| 文件 | 用途 |
| --- | --- |
| `three-scenes.mp4` | 三段颜色和音调各不相同；用画面像素和音频过零点检查拼接次序。 |
| `pq-full.mp4` | 全范围 BT.2020/PQ，含静态母版信息和 MaxCLL/MaxFALL；比较 SDR 预览与导出像素，并检查保留 HDR 时的色彩标记。 |
| `hlg-noaudio.mp4` | 无音轨的 BT.2020/HLG；用来检查 SDR 导出不会凭空添加音轨。 |

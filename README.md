# LumaCut

LumaCut 是一款轻量的 Windows 视频剪辑工具，可以从原片里截取一段视频，也可以把几段拼成一个 MP4。剪 HDR 素材时，可以保留 HDR，也可以转成 SDR。

**[下载便携版](https://github.com/HoqMaIiqaath/LumaCut/releases/latest/download/LumaCut-Portable.exe)** · [下载安装版](https://github.com/HoqMaIiqaath/LumaCut/releases/latest/download/LumaCut-Setup.exe) · Windows x64

便携版双击就能运行，首次使用需联网下载约 107 MiB 的媒体组件。安装版在安装时下载，之后两种版本都可以离线剪辑。

![LumaCut 的剪辑窗口：上方预览原片，下方的胶片时间线标出要保留的片段](docs/images/editor.png)

*图中保留了两段，共 24.5 秒。画面出自 Blender Foundation 的 [《Spring》](docs/images/CREDITS.md)。*

## 剪一段，也可以留好几段

在时间线上点到要保留的第一帧，按 <kbd>I</kbd> 标入点；移到片段结尾，按 <kbd>O</kbd> 标出点。几段素材不必从头往后选，导出时会按它们在原片里的顺序拼接。

按 <kbd>P</kbd> 把选好的片段连着看一遍，听听上一段的尾音有没有被切掉。按 <kbd>Esc</kbd> 回到原片，拖动选区两端就能改剪点。想精确到帧，可以用 <kbd>←</kbd>、<kbd>→</kbd> 定位，再按 <kbd>Shift</kbd> + <kbd>I</kbd> 或 <kbd>Shift</kbd> + <kbd>O</kbd> 调整入点或出点。

点 **导出** 另存成片。导出会重新编码，剪点不必落在关键帧上；普通 SDR 录像导出为 H.264，有音轨时使用 AAC。没剪完也可以关窗口，下次打开最近编辑的原片，选区还在。

## HDR 录像

带有 BT.2020 色彩标记的 PQ 或 HLG 录像，通常可以保留 HDR，也可以在导出窗口选 **转为 SDR（Rec.709）**。窗口会显示播放头所在那一帧的转换效果。预览和导出使用同一套 [libplacebo 映射](https://ffmpeg.org/ffmpeg-filters.html#libplacebo)，按 BT.2390 处理高光；转 SDR 需要支持 Vulkan 的显卡驱动。

剪 iPhone 的杜比视界 8.4 录像时，选 **导出为 HLG** 就能继续用 HDR 观看。对于兼容 HDR10 的杜比视界 8.1 或 HDR10+ 素材，对应的选项是 **导出为 HDR10**。这两种导出使用原片的兼容画面，不保留动态元数据；没有识别到兼容基础层时，不会提供这个选项。

颜色标记缺失的录像和相机 Log 素材没有自动转换预设。

[从源码构建](docs/BUILD.md) · [界面与快捷键的设计](docs/design.md) · [第三方软件说明](THIRD-PARTY-NOTICES.md)

# LumaCut

把一整场游戏录像拖进 LumaCut，挑出想留的几次交手，连起来存成一个 MP4。原片不动。

**[下载 Windows x64 自组包（v0.1.0，ZIP）](https://github.com/HoqMaIiqaath/LumaCut/releases/download/v0.1.0/LumaCut-0.1.0-win-x64-Kit.zip)** · [从源码构建](docs/BUILD.md)

![LumaCut 的剪辑窗口：上方预览原片，下方的胶片时间线标出要保留的片段](docs/images/editor.png)

*图中保留了两段，共 24.5 秒。画面出自 Blender Foundation 的 [《Spring》](docs/images/CREDITS.md)。*

解压 ZIP，双击 `Make-LumaCut.cmd`。这一步需要联网，完成后 `dist` 里会有两个能离线使用的 EXE：常用电脑选安装版（`…-Setup.exe`），放在 U 盘里选便携版（`…-Portable.exe`）。不用另装开发工具。

## 剪一段，也可以留好几段

在时间线上点到要保留的第一帧，按 <kbd>I</kbd> 标入点；移到片段结尾，按 <kbd>O</kbd> 标出点。几段素材不必从头往后选，导出时会按它们在原片里的顺序拼接。

按 <kbd>P</kbd> 把选好的片段连着看一遍，听听上一段的尾音有没有被切掉。按 <kbd>Esc</kbd> 回到原片，拖动选区两端就能改剪点。想精确到帧，可以用 <kbd>←</kbd>、<kbd>→</kbd> 定位，再按 <kbd>Shift</kbd> + <kbd>I</kbd> 或 <kbd>Shift</kbd> + <kbd>O</kbd> 调整入点或出点。

点 **导出** 另存成片。导出会重新编码，剪点不必落在关键帧上；普通 SDR 录像导出为 H.264，有音轨时使用 AAC。没剪完也可以关窗口，下次打开最近编辑的原片，选区还在。

## HDR 录像

带有 BT.2020 色彩标记的 PQ 或 HLG 录像，通常可以保留 HDR，也可以在导出窗口选 **转为 SDR（Rec.709）**。窗口会显示播放头所在那一帧的转换效果。预览和导出使用同一套 [libplacebo 映射](https://ffmpeg.org/ffmpeg-filters.html#libplacebo)，按 BT.2390 处理高光；转 SDR 需要支持 Vulkan 的显卡驱动。

HDR10+ 和 Dolby Vision 素材只在识别出兼容基础层时才能转 SDR，导出不保留动态元数据。颜色标记缺失的录像和相机 Log 素材没有自动转换预设。

[界面与快捷键的设计](docs/design.md) · [第三方软件说明](THIRD-PARTY-NOTICES.md)

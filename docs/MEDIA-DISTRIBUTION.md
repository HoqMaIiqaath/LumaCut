# Windows 发行包里的媒体工具

LumaCut 调用 `runtime/mpv/mpv.exe` 播放视频，调用 `runtime/ffmpeg/ffprobe.exe` 读取媒体信息、`ffmpeg.exe` 生成预览帧和导出视频。从 v0.1.1 起，GitHub 上的便携版和安装版直接提供编译好的编辑器。媒体工具由用户的电脑从下列原作者的发布站点下载，按固定摘要校验后解压，不需要在本机编译。

**FFmpeg 9.0。** [Gyan 的完整共享构建](https://github.com/GyanD/codexffmpeg/releases/tag/9.0)对应 [FFmpeg 源码 d32b387f2b](https://github.com/FFmpeg/FFmpeg/tree/d32b387f2b0a484599d4587d651891f0c63c4238)。两个命令共用一套 DLL，包含 libx264、libx265 和 libplacebo。构建者随包提供的 `ffmpeg/README.txt` 列出了编译配置和外部库版本，`ffmpeg/LICENSE` 是该构建的 GPLv3 许可证。

**mpv v0.42.0-38-gbcde6b93c。** [shinchiro 的 20261111 构建](https://github.com/shinchiro/mpv-winbuild-cmake/releases/tag/20261111)使用 [mpv 源码 bcde6b93cc](https://github.com/mpv-player/mpv/tree/bcde6b93cca4d128d84e1a60d1a6db2cd81c889e)。[当次构建配方](https://github.com/shinchiro/mpv-winbuild-cmake/tree/bda10a2816ce9908d419b3f4b564227330457e76)和 [CI 运行记录](https://github.com/shinchiro/mpv-winbuild-cmake/actions/runs/42927840447)可用于核对编译过程。mpv 的版权说明和许可证保存在 `mpv/Copyright`、`mpv/LICENSE.GPL`、`mpv/LICENSE.LGPL`。LumaCut 没有使用播放器包中的文件关联工具或更新程序。

**Vulkan Loader 1.4.363.0。** mpv 启动时就需要 `vulkan-1.dll`，即使通过 Direct3D 11 播放 SDR。播放器目录带有 [LunarG 的 x64 loader](https://vulkan.lunarg.com/sdk/home)，不需要安装 Vulkan SDK。显卡驱动仍由系统提供；HDR 转 SDR 需要支持 Vulkan 的驱动。[对应源码](https://github.com/KhronosGroup/Vulkan-Loader/tree/vulkan-sdk-1.4.363.0)和随包的 `mpv/VulkanRT-License.txt`、`mpv/Apache-2.0.txt` 说明了版权归属及许可条款。

## 重建媒体目录

从源码项目根目录运行以下命令，需要 PowerShell 和 7-Zip：

```powershell
.\scripts\stage-media.ps1 -Output .\qa\release-inputs\media
```

脚本下载三个固定版本的原始发行包，核对发布者的 SHA-256，然后把运行所需文件写到新的输出目录。将三份原始文件放入 `-Cache` 指定的目录，可以离线重建。

## 自行分发内含媒体工具的离线包

在二进制的下载位置一同提供这些构建的完整对应源码或符合适用许可证的等效下载途径。保留适用的版权声明、许可证、实际使用的依赖版本、补丁及构建脚本。可参阅 [FFmpeg 的许可证说明](https://ffmpeg.org/legal.html)和 [GPLv3 第 6 节](https://www.gnu.org/licenses/gpl-3.0.html#section6)。

这里的两个主项目源码链接只覆盖 FFmpeg 和 mpv 本身。目前的媒体目录没有收齐两个构建中链接的第三方库源码。公开发布这组二进制前，发布者还需补齐对应源码和再分发声明；如果拿不到确切修订，应改用能提供这些材料的构建，并重新验证播放和导出。

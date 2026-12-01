# 在 Windows 上构建 LumaCut

## 从源码运行

需要 Windows x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 和 [7-Zip](https://www.7-zip.org/)。在项目根目录打开 PowerShell，运行：

```powershell
.\scripts\stage-media.ps1 -Output .\bin\media
.\scripts\stage-app.ps1 -MediaPayload .\bin\media -Output .\bin\app
.\bin\app\LumaCut.exe
```

`stage-media.ps1` 下载并校验指定版本的 mpv、FFmpeg 和 Vulkan Loader。已有这份媒体目录时，跳过第一行。生成的 `bin/app` 自带 .NET 桌面运行时和媒体工具，播放、导出都不用改 PATH。重新运行 `stage-app.ps1` 时，将程序输出到一个新的或空的目录。

## 制作 GitHub Releases 上的两个 EXE

装好 [NSIS 3.13](https://nsis.sourceforge.io/Download)，使用上一步生成的程序目录打包：

```powershell
.\scripts\make-direct.ps1 -Payload .\bin\app -OutputDirectory .\dist
```

如果 PowerShell 找不到 `makensis.exe`，在命令末尾加上 `-MakeNsis` 和它的完整路径。把 `dist` 里的这两个文件作为附件上传到同一个 Release；README 的下载链接按文件名指向最新版本。

- **`LumaCut-Portable.exe`**：首次启动时在 `%LOCALAPPDATA%\LumaCut\PortableCache` 展开编辑器、联网下载媒体组件。同一版本再次启动时复用缓存。外观设置和剪点保存在 EXE 旁的 `LumaCut-data`。
- **`LumaCut-Setup.exe`**：为当前用户安装，在安装过程中下载媒体组件。安装页会显示最终路径：选择 `D:\软件` 会装到 `D:\软件\LumaCut`；选择已叫 `LumaCut` 的文件夹则直接使用。可从开始菜单打开，在 Windows 的「已安装的应用」里卸载；设置和剪点会保留。

带着便携版换电脑时，将 `LumaCut-data` 一起复制。原片和 EXE 放在同一目录或其子目录时，只要两者的相对位置没变，换盘符也能恢复剪点；放在其他地方的素材按完整路径匹配。

## 为离线电脑打包

要把程序带到一台完全不能联网的电脑，可以在打包时把媒体组件也装进 EXE：

```powershell
.\scripts\build-release.ps1 -Payload .\bin\app -OutputDirectory .\dist -Version 0.1.2
```

这会生成带版本号的 `…-Portable.exe` 和 `…-Setup.exe`。它们在新电脑上首次运行也不需要联网。若要公开分发这两个离线包，见[媒体工具的再分发条件](MEDIA-DISTRIBUTION.md)。

### 可选的自组包

已有上面的 `bin/app` 目录时，运行：

```powershell
.\scripts\make-kit.ps1 -Payload .\bin\app -OutputDirectory .\dist
```

生成的 `…-Kit.zip` 带有编译好的编辑器和 .NET 运行时。在有网络的电脑上解压，双击 `Make-LumaCut.cmd`，即可下载媒体工具和打包工具，生成上述两个离线 EXE。

## 使用已有的 .NET 和 FFmpeg

日常改代码时，可以只编译编辑器，用本机已有的 .NET 10 桌面运行时。下面的命令把 mpv 放到项目的 `runtime/mpv` 目录；FFmpeg 则从 PATH 中查找，需要能运行 `ffmpeg.exe` 和 `ffprobe.exe`。请选择带 `libx264`、`libx265`、`libplacebo` 的 [FFmpeg 完整构建](https://ffmpeg.org/download.html#build-windows)。

```powershell
.\scripts\get-mpv.ps1
.\build-modern.ps1 -Output .\LumaCut.exe
.\LumaCut.exe
```

如果已准备好播放器，跳过 `get-mpv.ps1`。兼容版可用 `.\build.ps1 -Output .\LumaCut-Classic.exe` 编译，在 .NET Framework 4.8.1 上运行，两版共用同一套剪辑引擎。在 Visual Studio 中，现代版打开 [LumaCut.Modern.csproj](../modern/LumaCut.Modern.csproj)，兼容版打开 [LumaCut.csproj](../LumaCut.csproj)。

## 剪点、播放和导出测试

在项目根目录运行：

```powershell
.\qa\test-cuts.ps1
.\qa\test-media.ps1
.\qa\test-player.ps1
```

测试脚本使用 Windows 自带的 .NET Framework 4.x 编译器。媒体测试可使用发行版同款 FFmpeg 9.0，确保 `ffmpeg.exe` 和 `ffprobe.exe` 在 PATH 中。播放测试还需要交互式 Windows 桌面和 `runtime/mpv`。[合成样片](../qa/media-fixtures/README.md)用于核对剪点、HDR 转 SDR，以及从杜比视界和 HDR10+ 导出的普通 HDR 画面与元数据。

剪点和撤销逻辑在 [Session.cs](../Session.cs)，界面与键盘命令在 [App.cs](../App.cs)，时间线绘制在 [Timeline.cs](../Timeline.cs)。[Player.cs](../Player.cs) 通过命名管道控制 mpv；素材识别和编码分别在 [VideoProbe.cs](../VideoProbe.cs) 与 [Media.cs](../Media.cs)。需要改控件或调色时，见[界面设计](design.md)和[强调色](color.md)。

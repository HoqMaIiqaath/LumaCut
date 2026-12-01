# 在 Windows 上构建 LumaCut

## 从源码运行

需要 Windows x64、[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) 和 [7-Zip](https://www.7-zip.org/)。在项目根目录打开 PowerShell，运行：

```powershell
.\scripts\stage-media.ps1 -Output .\bin\media
.\scripts\stage-app.ps1 -MediaPayload .\bin\media -Output .\bin\app -Version 0.1.0
.\bin\app\LumaCut.exe
```

`stage-media.ps1` 下载并校验指定版本的 mpv、FFmpeg 和 Vulkan Loader。已有这份媒体目录时，跳过第一行。生成的 `bin/app` 自带 .NET 桌面运行时和媒体工具，播放、导出都不用改 PATH。重新运行 `stage-app.ps1` 时，将程序输出到一个新的或空的目录。

## 制作安装版和便携版

装好 [NSIS 3.13](https://nsis.sourceforge.io/Download)，使用上一步生成的程序目录打包：

```powershell
.\scripts\build-release.ps1 -Payload .\bin\app -OutputDirectory .\dist -Version 0.1.0
```

如果 PowerShell 找不到 `makensis.exe`，在命令末尾加上 `-MakeNsis` 和它的完整路径。脚本在 `dist` 里生成两个可离线使用的 Windows x64 程序：

- `LumaCut-0.1.0-win-x64-Setup.exe` 只为当前用户安装。从开始菜单打开，在 Windows 的「已安装的应用」里卸载。卸载后，设置和剪点记录会保留。
- `LumaCut-0.1.0-win-x64-Portable.exe` 可直接复制到 U 盘。首次启动会在 `%LOCALAPPDATA%\LumaCut\PortableCache` 展开程序，以后启动同一版时复用缓存。外观和上次剪点保存在 EXE 旁的 `LumaCut-data`。

带着便携版换电脑时，将 `LumaCut-data` 一起复制。原片和 EXE 放在同一目录或其子目录时，只要两者的相对位置没变，换盘符也能恢复剪点；放在其他地方的素材按完整路径匹配。

## 制作 GitHub 下载页上的自组包

已有上面的 `bin/app` 目录时，运行：

```powershell
.\scripts\make-kit.ps1 -Payload .\bin\app -OutputDirectory .\dist
```

生成的 `…-Kit.zip` 带有编译好的编辑器和 .NET 运行时。用户双击 ZIP 解压目录里的 `Make-LumaCut.cmd` 后，程序下载并校验媒体工具和打包工具，生成离线安装版与便携版。自组包本身不分发 FFmpeg 或 mpv；直接对外分发带媒体工具的 EXE 时，还需满足[媒体工具的再分发条件](MEDIA-DISTRIBUTION.md)。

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

测试脚本使用 Windows 自带的 .NET Framework 4.x 编译器。媒体和播放测试需要在 PATH 中能找到完整的 FFmpeg，播放测试还需要交互式 Windows 桌面和 `runtime/mpv`。测试使用[合成素材](../qa/media-fixtures/README.md)，其中 PQ 和 HLG 样片用于核对保留 HDR 和转 SDR 的结果。

剪点和撤销逻辑在 [Session.cs](../Session.cs)，界面与键盘命令在 [App.cs](../App.cs)，时间线绘制在 [Timeline.cs](../Timeline.cs)。[Player.cs](../Player.cs) 通过命名管道控制 mpv；素材识别和编码分别在 [VideoProbe.cs](../VideoProbe.cs) 与 [Media.cs](../Media.cs)。需要改控件或调色时，见[界面设计](design.md)和[强调色](color.md)。

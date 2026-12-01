# 控件与剪辑交互

现代版的按钮、单选框、菜单和工具提示使用 [.NET 桌面运行时的 WPF Fluent 主题](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90#fluent-theme)。`FluentEditor.xaml` 调整工具栏所需的间距与字号；控件的结构由微软的模板提供。兼容版在 .NET Framework 4.8.1 上使用从 [ModernWpf v0.9.4](https://github.com/Kinnara/ModernWpf/tree/v0.9.4/ModernWpf/Styles) 移植的模板。两版共用[同一套 Monet 色表](color.md)，切换外观不改变视频颜色。

Shotcut 21.12.24 的缩放工具有一个 [Zoom Fit 图标，快捷键是 0](https://github.com/mltframework/shotcut/blob/v21.12.24/src/qml/views/timeline/TimelineToolbar.qml#L199-L222)。LumaCut 沿用这个操作，把整段原片缩放到可见范围。Shotcut 用 [Source / Project](https://github.com/mltframework/shotcut/blob/v21.12.24/src/player.cpp#L58-L69) 区分播放对象；在 LumaCut 里，原片与成片共用一个播放器，时间码随播放对象切换。

[LosslessCut 3.39.0](https://github.com/mifi/lossless-cut/blob/v3.39.0/src/HelpSheet.jsx#L12-L45) 把键鼠操作放在可单独打开的帮助页。LumaCut 的操作指南收在问号按钮里；悬停在具体按钮上只提示该命令，移动到胶片上不会弹出说明遮住剪点。

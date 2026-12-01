# Third-party notices

## Windows release packages

Setup and Portable include Microsoft's .NET and WPF runtimes. Their license and
third-party notices are in `licenses/dotnet/` alongside the editor; Microsoft
also documents the [licenses for individual Windows binaries](https://github.com/dotnet/core/blob/main/license-information-windows.md).
The packages use [NSIS](https://nsis.sourceforge.io/License) to unpack the editor.
The media tools, their notices and their build sources are listed in
`runtime/MEDIA-DISTRIBUTION.md` (in the source tree: `docs/MEDIA-DISTRIBUTION.md`).

## ModernWpf

The .NET Framework build adapts parts of the button, radio button, tooltip, context menu and menu item templates from [ModernWpf v0.9.4](https://github.com/Kinnara/ModernWpf/tree/df074fd8cf800b51c5920416f08986452ddc0792/ModernWpf/Styles). The adapted templates are in `EditorStyles.xaml` and `ThemeMenu.xaml`.

The .NET 10 build uses the [Fluent theme supplied by Microsoft’s WPF runtime](https://learn.microsoft.com/dotnet/desktop/wpf/whats-new/net90#fluent-theme). `FluentEditor.xaml` sets editor spacing and typography on top of the runtime styles.

From the original XAML files:

Copyright (c) Microsoft Corporation. All rights reserved.

MIT License

Copyright (c) 2019 Yimeng Wu

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

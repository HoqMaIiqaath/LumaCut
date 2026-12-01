# 修改强调色

「石蓝」的种子色是 `#54759B`。在深色模式下，[Material Color Utilities 0.4.0](https://www.npmjs.com/package/@material/material-color-utilities/v/0.4.0) 据此算出按钮底色 `#AEC9EB`、按钮文字色 `#28425E`。控件分别取 `primary` 和 `onPrimary`，可以随主题一起切换。

LumaCut 使用 Tonal Spot、标准对比度（`0`）和 `specVersion: '2025'`。库里只有 `phone` 和 `watch` 两套平台规则，桌面界面取 `phone`。0.4.0 默认使用 2021；即使指定 2025，[不支持的配色风格也会退回 2021](https://github.com/material-foundation/material-color-utilities/blob/eeaf82b8e11bf20f6d8da7c76336575b69e79e01/typescript/dynamiccolor/dynamic_scheme.ts#L175-L185)。生成器会核对实际采用的版本。

## 增加一种颜色

在 [`generate.mjs`](../scripts/monet/generate.mjs) 的 `presets` 中加一行 ID、显示名称和种子色。在项目根目录用 Node.js 24 或以上版本运行：

```powershell
npm.cmd ci --prefix scripts/monet --ignore-scripts
node scripts/monet/generate.mjs
```

把更新的 [`Colors.cs`](../Colors.cs) 一起提交。检查色值时运行 `node scripts/monet/generate.mjs --check`，只对照库的输出，不改文件。普通构建和日常使用直接读取色表，无需安装 Node.js。

色彩算法来自 Google 的 [Material Color Utilities](https://github.com/material-foundation/material-color-utilities)，采用 [Apache 2.0 许可证](https://github.com/material-foundation/material-color-utilities/blob/main/LICENSE)。算法包供生成脚本使用，不随编辑器分发。

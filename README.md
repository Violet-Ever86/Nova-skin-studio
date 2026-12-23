# 星语皮肤工坊

在 Windows x64 上为 [Nova 输入法](https://github.com/nova-ime/nova-windows)设计、预览和导出主题。本页介绍正式版工坊，适配 Nova 1.0.6.2。

**[下载工坊](https://github.com/Violet-Ever86/Nova-skin-studio/releases)** · [使用指南](#制作基础主题) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

## 下载与运行

在 Releases 中找到与输入法版本对应的发布项，展开 Assets，下载独立版 EXE，双击运行。独立版自带运行环境，无需下载源码、安装开发工具或自行编译。轻量版名称含 `Lite`，首次运行可能需要联网下载 .NET 桌面运行时。

| 版本 | 适用场景 | 本地启动程序 |
| --- | --- | --- |
| [正式版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/main) | Nova Windows 正式版，制作基础配色和字体主题 | `NovaSkinStudio.exe` |
| [实验版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/beta) | Nova Windows Beta，制作静态图片皮肤、编辑 README | `NovaSkinStudio-beta.exe` |

发布附件名可能带版本号。请以 Releases 中实际提供的版本为准，源码仓库不含 EXE。

## 制作基础主题

1. 点击左侧作品名，填写名称、作者、素材来源和许可，选择配色。
2. 在「字体与正文」设置主字体、等宽字体和字号。切换横排和竖排，确认候选词清晰易读。
3. 点「导出插件」，选择新文件名。双击导出的 `.novaplugin` 导入 Nova，再到「设置 → 外观」选择主题并应用。

## 保存还是导出

- **继续编辑**。按 `Ctrl+S` 保存草稿。打开已有作品后，按 `Ctrl+Shift+S` 另存到新路径可生成独立 ID。
- **分享主题**。使用「导出插件」生成的基础主题，核对作者、许可和来源。插件会自动附带说明与预览图。
- **使用图片皮肤**。Nova Windows 1.0.6.2 只显示基础主题。草稿中的框体、装饰和自定义拼音排版不会随正式版导出。制作龙娘等图片皮肤请使用配套的 Nova 测试版和实验版工坊。

## 作品库

选择作品目录即可在草稿间切换。模拟仅在工坊内生效，「移出当前作品」保留磁盘文件。退出前请保存修改。

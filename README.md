# 星语皮肤工坊

在 Windows x64 上为 [Nova 输入法](https://github.com/nova-ime/nova-windows)设计、预览和导出主题。本页介绍实验版工坊，适配 Nova 1.0.6.3-beta.10。

**[下载工坊](https://github.com/Violet-Ever86/Nova-skin-studio/releases)** · [使用指南](#制作图片皮肤) · [更新说明](docs/release-notes.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

## 下载与运行

在 Releases 中找到与输入法版本对应的发布项，展开 Assets，下载独立版 EXE，双击运行。独立版自带运行环境，无需下载源码、安装开发工具或自行编译。轻量版名称含 `Lite`，首次运行可能需要联网下载 .NET 桌面运行时。

| 版本 | 适用场景 | 本地启动程序 |
| --- | --- | --- |
| [正式版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/main) | Nova Windows 正式版，制作基础配色和字体主题 | `NovaSkinStudio.exe` |
| [实验版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/beta) | Nova Windows Beta，制作静态图片皮肤、编辑 README | `NovaSkinStudio-beta.exe` |

发布附件名可能带版本号。请以 Releases 中实际提供的版本为准，源码仓库不含 EXE。

## 试用龙娘皮肤

下载 [dragon-maiden.novaplugin](tests/fixtures/dragon-maiden.novaplugin)，在支持静态皮肤的 Nova Windows 测试版中双击导入。按提示补装静态皮肤组件，再到「设置 → 外观」选择「龙娘」并应用。用实验版工坊打开同一个文件即可编辑。

皮肤设计由 Violet 完成，插画素材来自 ZipZipPipe（[Pixiv](https://www.pixiv.net/users/18604994)）。许可为 CC BY-NC-SA 4.0，请保留署名，禁止商用。

## 制作图片皮肤

1. 点击「新建」，或用「打开」载入上面的龙娘示例。想保留原作，先按 `Ctrl+Shift+S` 另存到新文件。
2. 点击左侧作品名，填写名称、作者、素材来源和许可，选择配色。在「字体与正文」里调整字体和间距。
3. 用「取样建框」在静态 PNG 上框选一个角或一段边。角会镜像成框，边可选择镜像或拉伸。用「包围范围」决定边框是否包含备选词。
4. 点击「添加装饰」，拖动图片定位，拖动圆箭头旋转、斜箭头缩放。切换长候选、竖排和向上展开，检查装饰是否遮字。
5. 点击「导出插件」，选择「静态图片皮肤」。双击导出的 `.novaplugin`，按提示导入，再到 Nova「设置 → 外观」选择皮肤并应用。

## 保存还是导出

| 我想做什么 | 操作 |
| --- | --- |
| 更新已有作品 | `Ctrl+S` 保存，保留插件 ID。修改后保存会增加修订号。 |
| 从别人的作品开始二创 | `Ctrl+Shift+S` 另存到新路径，生成独立 ID。 |
| 分享给别人 | 「导出插件」生成副本。选「仅基础主题」会去掉图片框体和装饰。 |

请另存原始 PNG。导出可能缩小大图，旋转和透明度也会写入图片，重新打开成品无法还原全部编辑步骤。

## 编辑 README

点击作品名 →「编辑 README」，输入 Markdown。`Ctrl+B` 加粗，`Ctrl+K` 插入链接，`Ctrl+Enter` 应用。保存或导出后正文才写入插件，UTF-8 上限为 256 KiB。

自动说明随作品信息更新。自定义说明按原文分享，改名或取消分享来源时，请检查正文中的署名和链接。Windows Beta.10 插件中心按纯文本显示说明，单独展示预览图。

## 常见问题

- **只有配色，没有图片**。先确认导出的是静态图片皮肤。在「插件中心 → 已安装 → 主题详情」点击「补装皮肤组件」，再检查是否使用 x64 Direct2D 候选窗。
- **装饰遮住文字**。设置「自动避让」或增加对应边的留白。框体过高时，把最小高度改回 0，再检查上下留白。
- **预览变了，输入法没变**。作品库的模拟只在工坊生效。要更新实际效果，请重新导入并应用皮肤。

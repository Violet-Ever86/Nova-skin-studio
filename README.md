# 星语皮肤工坊

[工坊主题库](skins/README.md) · [创作与投稿规范](docs/creation.md) · 主题工程、素材范围、自动二创与分阶段交付

在 Windows x64 上为 [Nova 输入法](https://github.com/nova-ime/nova-windows)设计、预览和导出主题。本页介绍实验版工坊，适配 Nova 1.0.6.3-beta.10。

**[下载正式版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.2/NovaSkinStudio-1.0.6.2.exe)** · **[下载实验版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.10/NovaSkinStudio-1.0.6.3-beta.10.exe)** · [使用指南](#制作图片皮肤) · [更新说明](docs/release-notes.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

## 下载与运行

按已安装的 Nova Windows 版本选择上方的独立版 EXE，下载后双击即可运行。独立版自带运行环境，无需下载源码或自行编译。

| 工坊 | 对应的 Nova 版本 | 可制作的内容 |
| --- | --- | --- |
| [正式版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/main) | 1.0.6.2 | 基础配色和字体主题 |
| [实验版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/beta) | 1.0.6.3-beta.10 | 静态图片皮肤，支持编辑 README |

[全部发布版本](https://github.com/Violet-Ever86/Nova-skin-studio/releases)也提供便携 ZIP 和轻量版 EXE。轻量版文件名含 `Lite`，首次运行可能需要联网下载 .NET 桌面运行时。

## 试用龙娘皮肤

下载 [dragon-maiden.novaplugin](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.10/dragon-maiden.novaplugin)，在支持静态皮肤的 Nova Windows 测试版中双击导入。按提示补装静态皮肤组件，再到「设置 → 外观」选择「龙娘」并应用。用实验版工坊打开同一个文件即可编辑。

皮肤设计由 Violet 完成，插画素材来自 ZipZipPipe（[Pixiv](https://www.pixiv.net/users/18604994)）。许可为 CC BY-NC-SA 4.0，请保留署名，禁止商用。

## 制作图片皮肤

1. 点击「新建」，或用「打开」载入上面的龙娘示例。想保留原作，按 `Ctrl+Shift+S`，勾选「创建独立副本并打开」。
2. 点击左侧作品名，填写名称、作者、素材来源和许可，选择配色。在「字体与正文」里调整字体和间距。
3. 用「取样建框」在静态 PNG 上框选一个角或一段边。角会镜像成框，边可选择镜像或拉伸。用「包围范围」决定边框是否包含备选词。
4. 点击「添加装饰」，拖动图片定位，拖动圆箭头旋转、斜箭头缩放。切换长候选、竖排和向上展开，检查装饰是否遮字。
5. 点击「导出」，选择「静态图片皮肤」，填写插件版本并选择新文件。双击导出的 `.novaplugin`，按提示导入，再到 Nova「设置 → 外观」选择皮肤并应用。

## 保存还是导出

| 我想做什么 | 操作 |
| --- | --- |
| 更新已有作品 | `Ctrl+S` 保存，保留插件 ID。修改后保存会增加修订号。 |
| 从别人的作品开始二创 | `Ctrl+Shift+S` 打开导出窗口，勾选「创建独立副本并打开」，生成新 ID。 |
| 分享给别人 | 「导出」生成分享包，当前草稿保持不变。选「仅基础主题」会去掉图片框体和装饰。 |

请另存原始 PNG。导出可能缩小大图，旋转和透明度也会写入图片，重新打开成品无法还原全部编辑步骤。

## 投稿至官方插件市场

本节适用于包含新版导出窗口的实验版源码构建。普通导出可离线完成。

1. 点击「导出」，选择格式和位置，填写作品自己的版本和简介。更新已上架作品时，保持同一格式与 ID，填写比市场更高的版本号。版本与简介只写入本次导出的文件。
2. 勾选「导出后投稿至官方插件市场」。工坊回读成品，核对清单、README、图片和文件哈希，再读取官方公开索引，比对同 ID 版本。可以返回修改后导出到新文件。
3. 核对作者、素材来源和许可。使用第三方素材时，在 README 注明原作者和再分发授权范围。自行把成品上传至 GitHub Release 等公开位置，粘贴可匿名下载的 HTTPS 文件直链。工坊只检查直链格式。
4. 编辑或复制投稿说明，打开[官方表单](https://github.com/nova-ime/nova-plugins/issues/new?template=submit-plugin.yml)。核对标题、链接和说明，亲自勾选授权并提交。请在原 Issue 跟进校验和维护者审核。

## 编辑 README

点击作品名 →「编辑 README」，输入 Markdown。`Ctrl+B` 加粗，`Ctrl+K` 插入链接，`Ctrl+Enter` 应用。保存或导出后正文才写入插件，UTF-8 上限为 256 KiB。

自动说明随作品信息更新。自定义说明按原文分享，改名或取消分享来源时，请检查正文中的署名和链接。Windows Beta.10 插件中心按纯文本显示说明，单独展示预览图。

## 常见问题

- **只有配色，没有图片**。先确认导出的是静态图片皮肤。在「插件中心 → 已安装 → 主题详情」点击「补装皮肤组件」，再检查是否使用 x64 Direct2D 候选窗。
- **装饰遮住文字**。设置「自动避让」或增加对应边的留白。框体过高时，把最小高度改回 0，再检查上下留白。
- **预览变了，输入法没变**。作品库的模拟只在工坊生效。要更新实际效果，请重新导入并应用皮肤。

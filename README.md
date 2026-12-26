# 星语皮肤工坊

[工坊主题库](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery) · [插件下载与投稿直链](https://github.com/Violet-Ever86/Nova-skin-studio/blob/gallery/DOWNLOADS.md) · [创作与投稿规范](docs/creation.md) · 主题工程、素材范围、自动二创与分阶段交付

在 Windows x64 上为 [Nova 输入法](https://github.com/nova-ime/nova-windows)设计、预览和保存主题。本页介绍实验版工坊，适配 Nova 1.0.6.3-beta.10。

**[下载正式版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.2/NovaSkinStudio-1.0.6.2.exe)** · **[下载实验版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.10/NovaSkinStudio-1.0.6.3-beta.10.exe)** · [使用指南](#制作图片皮肤) · [更新说明](docs/release-notes.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

> **beta 分支开发进度**　下文的新建主题、保存菜单、双栏取色和离线投稿包已在源码中实现。下载链接仍指向上次发布的版本。本次更新还没发布 Release。社区上传、审核、进度查询及官方代投尚未接通。

## 下载与运行

按已安装的 Nova Windows 版本选择上方的独立版 EXE，下载后双击即可运行。独立版自带运行环境，无需下载源码或自行编译。

| 工坊 | 对应的 Nova 版本 | 可制作的内容 |
| --- | --- | --- |
| [正式版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/main) | 1.0.6.2 | 基础配色和字体主题 |
| [实验版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/beta) | 1.0.6.3-beta.10 | 静态图片皮肤，支持编辑 README |

[全部发布版本](https://github.com/Violet-Ever86/Nova-skin-studio/releases)也提供便携 ZIP 和轻量版 EXE。轻量版文件名含 `Lite`，首次运行可能需要联网下载 .NET 桌面运行时。

## 试用龙娘皮肤

下载 [dragon-maiden.novaplugin](https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/gallery/skins/dragon/examples/dragon-maiden.novaplugin)，在支持静态皮肤的 Nova Windows 测试版中双击导入。按提示补装静态皮肤组件，再到「设置 → 外观」选择「龙娘」并应用。用实验版工坊打开同一个文件即可编辑。

皮肤设计由 Violet 完成，插画素材来自 ZipZipPipe（[Pixiv](https://www.pixiv.net/users/18604994)）。许可为 CC BY-NC-SA 4.0，请保留署名，禁止商用。

## 制作图片皮肤

1. 点「新建主题」选择保存位置。工程下自动创建 `examples`、`materials` 和 `references`。也可直接打开已有的 `.novaplugin`，或在「作品库」选择工程目录。
2. 点击左侧作品名，在右侧双栏配色面板中输入色码或点击色样。吸管左键取色，Esc 退出取色。透明度写在色码末尾。清空色码恢复自动配色。
3. 做纯配色时可直接保存。制作图片皮肤时，用「取样建框」在静态 PNG 上选取一个角或一段边，再点「添加装饰」。选中装饰后点击上沿正中的镜像柄，拖动右上旋转、右下缩放。在画布或图层列表中按 Backspace 或 Delete 删除，Ctrl+Z 撤销。
4. 按 `Ctrl+S` 保存。无框的纯配色自动生成基础主题。有图片框时生成含基础配色的静态皮肤。只有装饰时先存草稿，建框并保存后再生成成品。
5. 双击生成的插件，在 Nova「设置 → 外观」选择并应用。工坊的模拟只作用于当前窗口。

## 保存与重开

- **保存**　首次保存写入工程的 `examples` 或当前作品库。没有选择目录时默认使用「文档 / 星语皮肤工坊」。保存菜单可以打开所在位置。插件旁的同名 PNG 是预览，自制预览会保留。
- **另存为**　按 `Ctrl+Shift+S` 保存到新文件。已有作品会获得独立 ID。普通插件保存到原路径时会校验磁盘上的版本。
- **继续编辑**　工程的 `.nova/drafts` 保留原图、取样框、旋转、透明度、镜像、隐藏层和排版。独立插件在同目录的 `.nova` 下保留记录。通过工坊重开插件或从作品库打开草稿即可恢复。搬家请连同 `.nova` 一起复制。仅发送插件时，接收方得到的是已渲染成品。
- **自动二创**　工坊根据社区索引中的插件 ID 与文件摘要识别原作。实际改动并保存时，在文档目录建立独立工程，保留原作者及来源。没有匹配的文件需要保留原件时请使用另存为。发布前请确认原作的许可。

## 社区作品

打开「作品库 → 社区作品」，选择主题和案例，点击「获取皮肤」保存插件，或「获取完整素材」打包案例、素材、公开署名和授权说明。纯素材作品只提供后一个操作。也可以打开本地主题目录。

程序启动时异步读取 [gallery 公开索引](https://github.com/Violet-Ever86/Nova-skin-studio/blob/gallery/catalog.json)，不会上传本地作品。预览和文件按需获取，通过 SHA-256 校验后缓存到 `%LOCALAPPDATA%\NovaSkinStudio\gallery`。离线时可浏览已缓存的目录、查看看过的预览，重新获取下载过的文件。首次使用或离线打开来源不确定的插件时，请先刷新目录或使用另存为保留原件。

每套作品的公开作者、来源和许可写在自己的 `theme.json` 中，参考原作者和授权范围见 `references/README.md`。本地 `.nova` 仅用于创作，既不作为公开作者名册，也不进入下载包。

## 快速投稿与完整素材包

「快速投稿」会收集工程内所有案例。单独打开插件时只处理该文件和它的同名预览，不扫描相邻作品。要分享纯素材，请在新主题的 `materials` 放入图片，保持空白作品未编辑，直接点击「快速投稿」。

| 目录 | 范围 |
| --- | --- |
| `examples` | 成品与同名 PNG。缺预览时可从插件补齐。未完成草稿会阻止旧成品进入投稿包。 |
| `materials` | 子目录自由组织。仅收录能实际解码的 PNG、JPEG、GIF 和 WebP。WebP 需要本机解码支持。 |
| `references` | 可留空。使用参考时只放参考原图与 `README.md`，声明原作者、出处和授权。投稿包只附来源说明。求证请联系提供者。 |
| `.nova` | 编辑记录仅在本地保存。 |

在投稿页填写作者、来源、许可、简介和发布版本，确认有权公开。单成品可编辑插件 README。核对文件清单后选择「保存投稿包」生成本地 ZIP。社区接收整套主题。选中官方时将同时选择并锁定社区，逐个预检成品插件。纯素材仅可投稿至社区。

**当前仅离线预检**　保存投稿包不会联网，也不会产生真实的投稿回执。上架版本检查和自动代投将在服务接通后开放。详见[创作与投稿规范](docs/creation.md)。

## 常见问题

- **只有配色，没有图片**。先确认保存的是静态图片皮肤。在「插件中心 → 已安装 → 主题详情」点击「补装皮肤组件」，再检查是否使用 x64 Direct2D 候选窗。
- **装饰遮住文字**。设置「自动避让」或增加对应边的留白。框体过高时，把最小高度改回 0，再检查上下留白。
- **预览变了，输入法没变**。作品库的模拟只在工坊生效。要更新实际效果，请重新导入并应用皮肤。

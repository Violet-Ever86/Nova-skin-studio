# 星语皮肤工坊

为 [Nova 输入法](https://github.com/nova-ime/nova-windows)制作配色主题和图片皮肤。Windows x64，下载独立版即可运行。

| 工坊 | 对应 Nova | 功能 |
| --- | --- | --- |
| [正式版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.2/NovaSkinStudio-1.0.6.2.exe) | 1.0.6.2 | 基础配色、字体和排版 |
| [实验版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.14/NovaSkinStudio-1.0.6.3-beta.14.exe) | 1.0.6.3-beta.14 | 静态图片、屏幕取色、社区作品库 |

[![社区作品统计](https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/gallery/summary.svg)](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery)

[浏览社区作品](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery) · [轻量版与便携版](https://github.com/Violet-Ever86/Nova-skin-studio/releases) · [更新说明](https://github.com/Violet-Ever86/Nova-skin-studio/blob/beta/docs/release-notes.md)

## 制作图片皮肤

1. 在实验版点「新建主题」，选好位置，点击左侧作品名调整配色。
2. 用「取样建框」选取 PNG 的角或边，再「添加装饰」。上沿手柄可镜像，右上旋转，右下缩放。
3. 按 `Ctrl+S` 保存。工坊按内容自动生成基础主题或静态皮肤。只有装饰时先存草稿，建框后再保存。
4. 双击 `examples` 里的 `.novaplugin`，按提示补装静态皮肤组件，在 Nova「设置 → 外观」应用。

`Ctrl+Shift+S` 可另存。迁移工程时请带上 `.nova`，以便还原原始编辑参数。

## 社区作品

> 在工坊创造，在社区分享，在星语相遇。

当前开发版在「作品库 → 社区作品」获取创作素材，已上架的案例可前往 [Nova 官方插件市场](https://github.com/nova-ime/nova-plugins)。解压后打开 `theme.json` 或单个案例的 `design.json`，修改后保存会生成独立副本并保留来源。使用素材前请核对署名和许可。

「快速投稿」可生成社区 ZIP 和独立的官方候选插件。在线投稿尚未开放。

[创作与投稿规范](docs/creation.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

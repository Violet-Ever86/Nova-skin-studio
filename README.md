# 星语皮肤工坊

为 [Nova 输入法](https://github.com/nova-ime/nova-windows)制作配色主题和图片皮肤。Windows x64，下载独立版即可运行。

| 工坊 | 对应 Nova | 功能 |
| --- | --- | --- |
| [正式版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.2/NovaSkinStudio-1.0.6.2.exe) | 1.0.6.2 | 基础配色、字体和排版 |
| [实验版 EXE · Beta.14.1](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.14.1/NovaSkinStudio-1.0.6.3-beta.14.1.exe) | 1.0.6.3-beta.14 | 静态图片、屏幕取色、GitHub 社区投稿 |

[![社区作品统计](https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/gallery/summary.svg)](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery)

[浏览社区作品](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery) · [轻量版与便携版](https://github.com/Violet-Ever86/Nova-skin-studio/releases) · [更新说明](https://github.com/Violet-Ever86/Nova-skin-studio/blob/beta/docs/release-notes.md)

## 本地 beta.15 FX 试验版

**FX.2** 在「示例」新增「观星号 · 极光主行」和「观星号 · 潮汐备选」。[观看 15 秒对照](docs/assets/regions.mp4)。在「字体与正文 → 词块与备选」调整七项样式。右键点画布部件定位贴图，在主框修改切片。顶部[预览检查](docs/assets/region-review.png)可对照六种场景、检查配色和前景遮字。

[候选窗部位图与术语](docs/candidate-window.md) · [星海夜航 · 观星号组合示例](examples/showcase/README.md) · [本地对照页](docs/observatory.html) · [15 秒演示](docs/assets/observatory.mp4)

工坊采用 beta.15 的共享排版和 v2 静态部件。在「示例」打开[四种可编辑皮肤](examples/panels/README.md)，在「面板布局」设置排列，在「部件贴图」替换局部 PNG 或拖动九宫格。普通布局和静态部件可在支持它们的原版 beta.15 使用。面板动效和候选框装饰还需本地修改的 Windows 宿主及选装组件。

新版外观或动效暂时不能通过旧社区工程完整往返，请用本地 `.novaplugin` 保存。页首链接对应先前发布的版本，不包含此分支的改动。

### 动效试验分支

本分支的工坊可分别[导入皮肤动效和候选框装饰](examples/effects/README.md)。支持 GIF、透明 PNG 和 NOVAFX。请使用与本分支配套的 Windows 试验版，给输入法选装「动效组件」。上表中的已发布版本仍按原有功能提供。

请 AI 制作动效时，可直接提供[动效制作指南 AGENTS.md](examples/effects/AGENTS.md)。文档中的 Python 示例可以生成一组可导入的背景微光和跟随选框的星星。

## 制作图片皮肤

1. 在实验版点「新建主题」，选好位置，点击左侧作品名调整配色。
2. 用「取样建框」选取 PNG 的角或边，再「添加装饰」。上沿手柄可镜像，右上旋转，右下缩放。
3. 按 `Ctrl+S` 保存。工坊按内容自动生成基础主题或静态皮肤。只有装饰时先存草稿，建框或添加部件贴图后再保存。
4. 双击 `examples` 里的 `.novaplugin`，按提示补装静态皮肤组件，在 Nova「设置 → 外观」应用。

`Ctrl+Shift+S` 可另存。迁移工程时请带上 `.nova`，以便还原原始编辑参数。

## 社区作品

> 在工坊创造，在社区分享，在星语相遇。

在「作品库 → 社区作品」获取创作素材，已上架的案例可前往 [Nova 官方插件市场](https://github.com/nova-ime/nova-plugins)。解压后打开 `theme.json` 或单个案例的 `design.json`，修改后保存会生成独立副本并保留来源。使用素材前请核对署名和许可。

「快速投稿」可离线保存工程包。实验版已内置 GitHub 授权入口，可在工坊内发起社区 PR。工程在审核前就会公开。首次使用时在浏览器确认授权，公开前核对账号、工程和投稿范围。社区只接收可编辑工程与素材。勾选官方代投后由维护者复建插件，经统一 Fork 送审。详见[授权配置与本地验证](docs/relay.md)。

[创作与投稿规范](docs/creation.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md)

# 星语皮肤工坊

为 [Nova 输入法](https://github.com/nova-ime/nova-windows)制作配色主题、图片皮肤和动效皮肤。选一份内置示例，换上自己的图案和字体，预览后导出 `.novaplugin`。

**[下载正式版 1.0.6.3 · Windows x64](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3/NovaSkinStudio-1.0.6.3.exe)**　[所有下载与校验值](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3)　[更新说明](docs/release-notes.md)　[动效试验版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/motion-dev)

[<img src="docs/assets/observatory-fx.png" width="500" alt="星海夜航 · 观星号。海面上的帆船与高亮词块旁的蝴蝶">](examples/showcase/README.md)

[星海夜航 · 观星号](examples/showcase/README.md)　[15 秒分区动效演示](docs/assets/regions.mp4)　[浏览社区作品](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery)

## 选哪个版本

| Windows x64 | 使用方式 |
| --- | --- |
| [独立版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3/NovaSkinStudio-1.0.6.3.exe) | 推荐。下载后双击运行，已包含所需运行时。 |
| [轻量版 Lite](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3/NovaSkinStudio-Lite-1.0.6.3.exe) | 下载体积小。缺少 .NET 10 桌面运行时时，首次启动需要联网。 |
| [便携版 ZIP](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3/NovaSkinStudio-1.0.6.3-win-x64.zip) | 完整解压后运行 `NovaSkinStudio.exe`，保留同目录的文件。 |

工坊可独立运行。**安装工坊不会升级输入法，也不会安装渲染组件。** 1.0.6.3 是工坊版本号。面板与贴图基于 Nova Windows 1.0.6.3-beta.15 的接口，实际显示取决于输入法和已安装的组件。

## 制作图片皮肤

1. 点「示例」打开一份独立副本。可从[四套面板](examples/panels/README.md)中挑选分词树、经典整句、横排候选或输入框布局，也可以点「新建主题」。
2. 在「面板布局」调整排列。在画布上右键点部件，替换 PNG 或调整九宫格切片。在「字体与正文」分别设置正文和编码行字体。
3. 点「预览检查」，对照短句、长句折行、向上展开等六种场景，检查文字是否清晰、装饰是否挡字。[查看检查界面](docs/assets/region-review.png)
4. 按 `Ctrl+S` 保存，或按 `Ctrl+Shift+S` 另存。双击导出的 `.novaplugin` 导入 Nova，在「设置 → 外观」中应用。图片框和部件贴图需要静态皮肤组件。

迁移工程时请保留 `.nova` 目录。打开社区的 `theme.json` 或单个案例的 `design.json` 后，修改并保存会在原工程旁生成二创副本，保留来源。

## 打开社区动效作品

**[下载支持 Gallery V2 的试验版](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-dev.2)**，在「作品库 → 社区作品」选择「月读安可 · 三人合影（水镜）」，点击「打开案例」。正式版 1.0.6.3 可编辑本地动效包，尚不能读取社区 V2 设计稿。

## 导入动效

在「示例」中打开「观星号 · 极光主行」和「观星号 · 潮汐备选」，试着切换词块和备选项，观察光带与金框的位置变化。

- 「导入动效」支持 GIF、NOVAFX。「候选框装饰」可单独添加透明 PNG 或动效附件。
- 工坊可预览普通动效和分区装饰。键入联动的上沿画面在工坊里显示静态预览，实时播放需要支持 v2-pre 的 Windows 输入法和动效组件。
- 使用正式版时，请保存本地 `.novaplugin` 和工程。通过社区分享贴图和动效，请使用支持 Gallery V2 的试验版。

[动效示例与导入步骤](examples/effects/README.md) · [给 AI 创作助手的制作指南](examples/effects/AGENTS.md) · [候选窗部位与术语](docs/candidate-window.md)

## 社区作品

[![社区作品统计](https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/gallery/summary.svg)](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery)

在「作品库 → 社区作品」浏览素材，使用前核对署名和许可。已上架的作品可前往 [Nova 官方插件市场](https://github.com/nova-ime/nova-plugins)获取。

「快速投稿」可离线保存工程包，也可通过 GitHub 授权发起社区 PR。**在线投稿的工程在审核前就会公开。** 请先核对账号、工程内容和素材授权。社区收录可编辑工程与素材。勾选官方代投后，维护者可复建插件并单独送审。

[创作与投稿规范](docs/creation.md) · [授权与投稿流程](docs/relay.md) · [开发指南](docs/development.md) · [插件格式](docs/project.md) · [配套内核源码](https://github.com/Violet-Ever86/nova-macos/tree/41bd46c36aa05b36e0c7c22a20aaacda90799dc0/nova-ui)

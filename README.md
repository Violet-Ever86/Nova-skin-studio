# 星语皮肤工坊 · 动效试验版

**[下载 1.0.6.3-dev.1 · Windows x64](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/NovaSkinStudio-1.0.6.3-dev.1.exe)**　[轻量版 Lite](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/NovaSkinStudio-Lite-1.0.6.3-dev.1.exe)　[便携版 ZIP](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/NovaSkinStudio-1.0.6.3-dev.1-win-x64.zip)　[校验值](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/SHA256SUMS.txt)　[返回正式版](https://github.com/Violet-Ever86/Nova-skin-studio/tree/main)

`motion-dev` 是工坊的动效试验分支。首版与正式版 1.0.6.3 功能相同，后续动效改动会先在这里验证。独立版可直接运行，窗口标题带「实验版」。

## 八千代 · 月读安可「三人合影（水镜）」

[![八千代撑伞站在湖边。输入时音符沿月亮与伞之间的曲线凝聚，彩叶、八千代和辉夜的合影在夜空显现。点击下载高清演示。](https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/b4aa29139f1da441b85ddbaa4539ce92cc3701dc/skins/kaguya/materials/typing.gif)](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/Yachiyo-Water-Mirror.mp4)

**[下载高清演示 MP4](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-dev.1/Yachiyo-Water-Mirror.mp4)**　7.2 秒 · 1280 × 856 · 30 fps · 无声　[查看作品与素材说明](https://github.com/Violet-Ever86/Nova-skin-studio/tree/b4aa29139f1da441b85ddbaa4539ce92cc3701dc/skins/kaguya)

键入时，月光渐亮，灯火从湖面升起。每两个字母积攒一份音符进度，第 16 个字母让星光聚成三人合影。停下时，月光慢慢回落。

《超时空辉夜姬！》同人皮肤，由 **Violet** 基于 Codex 6.3 Astra 开发。演示使用 Windows v2-pre 渲染器和模拟输入离屏录制。

## 哪些效果可以直接看到

| 想看什么 | 如何体验 |
| --- | --- |
| 背景动效和选中装饰 | 在工坊点「示例」，分别打开「观星号 · 极光主行」和「观星号 · 潮汐备选」。点击词块或切换备选项，观察蝴蝶与金框。 |
| 水镜的配色和画面 | 打开[社区作品](https://github.com/Violet-Ever86/Nova-skin-studio/tree/b4aa29139f1da441b85ddbaa4539ce92cc3701dc/skins/kaguya)中的 `theme.json`，可查看静态设计。导入完整动效包后，可在「上沿参数」调整设置，工坊画布显示上沿静态预览。 |
| 音符计数、光晕与粒子合影 | 按[复建说明](https://github.com/Violet-Ever86/Nova-skin-studio/tree/b4aa29139f1da441b85ddbaa4539ce92cc3701dc/skins/kaguya/references)准备完整动效包，用支持 v2-pre 的 Windows 输入法、静态和动效渲染组件播放，并开启系统动画。 |

本页下载的是工坊。皮肤素材和演示单独提供，工坊不会改动已安装的输入法。使用素材前请查看作品的授权与署名要求。

## 制作图片皮肤

新建主题，或从[四套内置面板](examples/panels/README.md)开始。修改布局和贴图后，点「预览检查」对照六种输入场景。完整的制作与保存步骤见[正式版使用指南](https://github.com/Violet-Ever86/Nova-skin-studio/blob/v1.0.6.3/README.md#制作图片皮肤)。

## 试做一份动效

1. 下载[动效示例](examples/effects/README.md)，或把[制作指南 AGENTS.md](examples/effects/AGENTS.md)交给你的 AI 助手，在工坊外制作素材。
2. 用「导入动效」载入 GIF 或 NOVAFX。需要让装饰跟随选中项时，用「候选框装饰」载入透明 PNG 或 NOVAFX。
3. 按 `Ctrl+Shift+S` 另存副本。要保留完整动效，请同时保留本地 `.novaplugin` 和工程目录。社区设计稿只还原静态部分。

## 开发与反馈

开发者可从 [stage.novafx](examples/effects/stage.novafx) 开始，查看[动效生命周期](examples/effects/AGENTS.md#效果生命周期)。测试键入联动时，在输入法中检查隐藏后重开、计数清零和背景续播。

[开发与构建](docs/development.md) · [配套内核源码](https://github.com/Violet-Ever86/nova-macos/tree/41bd46c36aa05b36e0c7c22a20aaacda90799dc0/nova-ui) · [Windows 渲染器](https://github.com/Violet-Ever86/nova-windows/tree/f5ae763de8fcfad08512f8daefbb504f41963c60/NovaMotionRenderer) · [反馈问题](https://github.com/Violet-Ever86/Nova-skin-studio/issues)

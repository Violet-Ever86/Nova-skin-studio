# 星渡 · 素材与动效

[作品页](../README.md) · [V2 设计稿](../examples/starferry/design.json) · [公开素材](../materials/)

<a id="credits"></a>
## 来源与署名

《月读安可 · 星渡》由 Violet 署名，基于 Codex 6.3 Astra 开发。作品沿用同系列[《月读安可 · 三人合影（水镜）》1.0.7](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery/skins/kaguya) 的角色、湖畔夜景与合影。八千代、彩叶和辉夜出自《超时空辉夜姬！》。角色参考图由创作者提供，夜景、合影与界面含生成式工具辅助制作的内容。

本作在星语皮肤工坊社区发布，用于同人展示与输入法动效演示。授权标记沿用 `NOASSERTION`，未开放社区二创，未申请代投插件市场。

## 工程结构

设计稿引用主框、8 个部件贴图和 16 层装饰。上沿动效按编号引用图层，编辑时请保留顺序和 111 像素的顶部留白。

| 附件 | 播放效果 |
| --- | --- |
| [stage.novafx](../examples/starferry/effects/stage.novafx) | 星象连线淡入淡出，四道流星错时划过。天灯升起，音符随键入点亮，第 8 和第 16 个有效字母分别触发纸船和合影。 |
| [motion.novafx](../examples/starferry/effects/motion.novafx) | 主输入区的浮光、水纹和落花。88 帧，约 5.6 秒一轮。 |
| [focus.novafx](../examples/starferry/effects/focus.novafx) | 粉蓝应援棒和绕过选框背面的樱花。80 帧，3.2 秒一轮，随当前备选项移动。 |

流星采用分段点亮的 `blink`，四条轨迹的配色、落点和周期各自固定。天灯使用 `emit`。按 Esc 收起候选窗后，再次输入时夜景和水面续播，音符、纸船与合影重新计数。

[12 秒键入演示](../materials/typing.gif) · [应援棒与樱花特写](../materials/sakura.gif) · [水面图集](../materials/motion.png) · [选框图集](../materials/focus.png)

# 水镜版 · 动效源文件

[回到作品页](../README.md) · [V2 设计稿](../examples/album/design.json) · [动效演示](../materials/typing.gif)

<a id="credits"></a>
## 素材来源与使用说明

八千代、彩叶和辉夜的角色形象出自《超时空辉夜姬！》。本作品由 Violet 署名，基于 Codex 6.3 Astra 开发。作品使用创作时提供的角色参考图，夜景、湖面、合影和界面含生成式工具辅助制作的内容。本次仅发布同人展示与星语输入法接口联调样例。授权标记为 NOASSERTION，未开放二创，未申请代投插件市场。

## 工程结构

设计稿直接引用八个部件贴图、七层装饰和下列三份附件。打开工程时，工坊会核对文件路径和 SHA-256 摘要。

| 动效附件 | 用途 |
| --- | --- |
| [motion.novafx](../examples/album/effects/motion.novafx) | 面板背景的循环动效 |
| [focus.novafx](../examples/album/effects/focus.novafx) | 跟随备选项的装饰 |
| [stage.novafx](../examples/album/effects/stage.novafx) | 湖面、灯火、月光、键入进度和三人合影 |

上沿声明按编号引用装饰图层，请保留图层顺序。此工程所需的文件均随社区作品提供。

[Windows 渲染器](https://github.com/Violet-Ever86/nova-windows/tree/f5ae763de8fcfad08512f8daefbb504f41963c60/NovaMotionRenderer) · [共享层声明规范](https://github.com/Violet-Ever86/nova-macos/blob/41bd46c36aa05b36e0c7c22a20aaacda90799dc0/nova-ui/schema/stage.md)

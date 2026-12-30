# 为外部着色器准备待审清单

这是可选的本地开发工具。普通皮肤作者仍按[动效制作指南](../examples/effects/AGENTS.md)导入已烘焙的 `.novafx`。工坊、Nova 和皮肤包都不读取此清单。当前演示只播放图集，尚未接入第三方实时着色器。

## 生成一份清单

用 Python 3.10 或更新版本，在工坊仓库根目录运行[清单工具](../tools/prepare_shader_review.py)。下面假定作者已经在独立的制作目录准备了两份源码和对应图集。请替换示例中的文件、版本和许可。输出目录须已存在。

```powershell
python -I -B tools/prepare_shader_review.py --id night-sea --version 1.0.0 --license MIT --fallback ../art/sea.novafx --output ../art/request.json ../art/sea.hlsl ../art/common.hlsli
```

- 明确列出一份或多份源码，包括依赖的公共文件。工具只按字节读取这些文件和指定的回退图集，不解析引用、不扫描目录、不编译、不运行、不上传。
- 效果 ID 使用小写字母、数字、短横线或下划线，首位是字母或数字，最长 64 字符。版本可用 `1.0.0` 或 `1.0.0-beta.1`。许可填写标识，如 `MIT`，权属和授权范围仍需人工核对。
- 输出为新建的 UTF-8 JSON。只记录文件名、字节数和完整原始文件的 SHA-256，省略目录、源码和本机路径。文件名忽略大小写后须唯一。遇到同名文件时先在独立副本中整理名称，确保引用和烘焙结果仍然匹配。
- 已有输出会被拒绝。源码、图集或许可发生变化时，更新版本并另存一份清单。不要把源码或待审清单放进 `.novaplugin`、已安装主题目录或工坊草稿。

## 核对与预览

清单的 `status` 始终为 `pending`。审核者拿到指定文件后，应独立复算摘要，并核对源码依赖、许可、回退图集与预期画面。摘要能用于比较文件内容，无法证明图集确由这些源码生成，也不代表已通过审查。首次上架和每次更新均需独立审查。此清单不能授权宿主加载代码。

1. 根据 `fallback.attachment` 选择导入入口。`motion.novafx` 对应「导入动效」，`focus.novafx` 对应「候选框装饰」。工具只做初步格式检查，最终由共享内核和工坊解码验证。可用[观星号](../examples/showcase/README.md)对照静态外观与图集播放。
2. 若 `fallback.requiresTargetApi` 为 `true`，说明附件含 `target`。旧 FX 解析器可能拒绝新字段，缺少目标接口的宿主可能跳过该效果。还应检查 `viewport` 等字段的版本支持。即使该值为 `false`，也不能保证所有历史版本都能播放。
3. 在配套工坊离线查看长句、折行、上下展开与焦点切换。再检查关闭动效后的静态皮肤是否清晰。原版 beta.15 的静态组件只负责静态图片。

## 本地自测

```powershell
python -I -B tests/test_shader_review.py
```

[测试](../tests/test_shader_review.py)覆盖文件摘要、无目录信息、拒绝覆盖、无效图集、目标兼容提示与源码不执行。

# 给 Nova 1.0.6.3-beta.8 另存旧版静态皮肤

这是可选的命令行工具，不改变编辑器的保存、预览或默认导出。仅用于早期工坊导出的静态主题：最低版本是 1.0.6，且在 skin.yaml 顶层写有 pinyin 或 divider 颜色。不是新版主题降级器，不支持动态素材。

## 使用

准备 Python 3.9+ 和官方 nova-macos 仓库的 v1.0.6.3-beta.8 标签。脚本会加载执行指定的 Python 校验器，请只使用自己信任的官方源码，不使用主题包提供的脚本。以下假定两个仓库同级，在工坊根目录运行：

    python3 -B tools/export_beta8.py --validator ../nova-macos/scripts/novaplugin.py old.novaplugin copy-beta8.novaplugin

Windows 可以把 python3 换成 py -3。输出必须是新文件。兼容副本保留主题 ID 和作品版本，导入输入法可能替换原主题，请先保留原包。最低版本写为 1.0.6.3，因为 Beta.8 宿主校验的是纯数字版本，不代表此前每个测试版都支持该主题。

## 处理规则

- 先校验原包的文件清单和 SHA-256。只处理两个已知旧字段引发的错误，遇到其他错误就停止。清单校验不能替代来源验证。
- 与 ThemePackage.cs 一致，拼音色迁到 theme.yaml 的 colors/preedit，分割线色迁到 colors/divider。原来未指定线型时加上 style/divider: line。保留明确指定的线型，遇到颜色冲突不猜测。
- 不重编码图片，不改署名、许可、预览图和装饰层。重新生成文件哈希，用官方 Beta.8 校验器验证完整输出。转换不改变原作授权。
- 预览图仍是旧包内的图片。请在 Windows 设置的外观页复核实际配色、留白、长候选和向上展开效果。图片效果需要安装静态皮肤组件并使用 x64 DirectWrite。

## 回归

    python3 -B tests/test_export_beta8.py ../nova-macos/scripts/novaplugin.py -v

测试用合成的单像素图片和最小主题，不需要作者的示例素材。

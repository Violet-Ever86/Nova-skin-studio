# 开发与测试

[使用指南](../README.md#制作基础主题) · [插件格式](project.md) · [原生接口](../src/include/nova_studio.h)

## 本地构建

在 Windows x64 上准备 Visual Studio C++ 工具、CMake 3.25+、Ninja、vcpkg、.NET 10 SDK 和 PowerShell 7。将 `VCPKG_ROOT` 指向 vcpkg 根目录。在 x64 Native Tools 命令提示符中进入仓库根目录，运行以下命令。

```bat
chcp 65001
cmake --preset windows-x64
pwsh -NoProfile -File windows/update-local.ps1
```

脚本构建原生库、运行 CTest 和 Windows 编辑器测试，并将通过校验的单文件程序放在 Git 主工作目录根目录。使用自定义构建目录时传入 `-BuildDir 路径`。切换分支后需重新配置和构建，避免混用核心库。

| 分支 | 目标 | 更新的程序 |
| --- | --- | --- |
| `main` | Nova 正式版 | `NovaSkinStudio.exe` |
| `beta` | Nova 预发布版 | `NovaSkinStudio-beta.exe` |

## 样例验证

在仓库根目录使用 Python 3.10+ 运行以下检查。样例位于 [tests/fixtures](../tests/fixtures/)，测试不会切换系统输入法。

- **方格灯** · `python tests/fixtures/grid-lamp/generate.py` 核对 5 张 PNG、清单摘要和 [6 个布局场景](../tests/fixtures/grid-lamp/cases.json)。`--write` 会重建图片。检查点击区域时，先从窗口坐标扣除裁剪后的左、上边距，装饰区不增加候选动作。
- **龙娘** · 编辑器测试确认正式版拒绝需要更高版本的 [dragon-maiden](../tests/fixtures/dragon-maiden.novaplugin)，防止误存。另检查基础主题保留字体和配色，且不含图片和自定义排版。

## 发布

先在 `beta` 适配，Nova 正式发布后将验证过的改动合入 `main`。更新 [NOVA_VERSION](../NOVA_VERSION)，复测导入与显示。正式版修复同步回 `beta`，保留各自的版本目标。

完成构建后，用 `pwsh -NoProfile -File windows/publish.ps1 -SingleFile -OutputRoot out/release` 生成独立版、轻量版和目录版。按 Nova 的 `v` 标签命名发布，`-beta.N` 标为预发布。发布附件放在 Releases，旧版本通过 Git 标签追溯。

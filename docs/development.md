# 开发与测试

[使用指南](../README.md#制作图片皮肤) · [插件格式](project.md) · [原生接口](../src/include/nova_studio.h)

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
- **龙娘** · 编辑器测试打开 [dragon-maiden](../tests/fixtures/dragon-maiden.novaplugin)，核对七层装饰，再导出并检查 ID、署名、许可与自定义 README。
- **青边** · `python tests/fixtures/appearance-v1/check.py` 校验基础、九宫格、六层装饰三个包及 [15 个场景](../tests/fixtures/appearance-v1/cases.json)。每个场景分别检查 `panel` 和 `main_row`。样例清单固定为 1.0.7，用于几何对照。

### 主题库与本地编辑

`dotnet run --project tests/windows -c Release` 会验证草稿与成品的往返、独立 ID、打包边界和去向联动。从仓库中的默认输出目录运行时，还会遍历本地主题库，在临时目录中验证原作二创与素材包。测试不上传文件。可传入两个 PNG 路径留存常规和紧凑布局截图。

`skins/catalog.json` 作为资源编入程序。更新已公开成品时同步维护条目的插件 ID、作者、许可、版本、相对路径及文件 SHA-256，重新构建后生效。不要将用户的 `.nova`、原始归档或未取得分发许可的素材加入目录。社区服务上线前，`ISubmissionService` 不绑定实现。

### 对照官方排版

在配置命令后加 `-DNOVA_UI_DIR=../nova-macos/nova-ui`，选择与 Nova 对应的源码。目录应包含 `include/nova_skin.h` 和 `src/skin_plan.cc`。运行更新脚本前执行 `set STUDIO_REQUIRE_NOVA_UI=1`，要求测试使用官方排版引擎。

[对照测试](../tests/nova_ui_test.cpp)核对切片、绘制顺序、命中范围、上下边重复与拉伸。未指定引擎时使用模拟排版。实际输入、混合 DPI 和跨应用点击仍需桌面实测。

## 发布

先在 `beta` 适配，Nova 正式发布后将验证过的改动合入 `main`。更新 [NOVA_VERSION](../NOVA_VERSION)，复测导入与显示。正式版修复同步回 `beta`，保留各自的版本目标。

完成构建后，用 `pwsh -NoProfile -File windows/publish.ps1 -SingleFile -OutputRoot out/release` 生成独立版、轻量版和目录版。按 Nova 的 `v` 标签命名发布，`-beta.N` 标为预发布。发布附件放在 Releases，旧版本通过 Git 标签追溯。

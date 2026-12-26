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
- **七层装饰** · 编辑器测试用方格灯素材在临时目录生成多层案例，核对 ID、署名、许可与自定义 README。正式社区作品由可选的主题库测试覆盖。
- **青边** · `python tests/fixtures/appearance-v1/check.py` 校验基础、九宫格、六层装饰三个包及 [15 个场景](../tests/fixtures/appearance-v1/cases.json)。每个场景分别检查 `panel` 和 `main_row`。样例清单固定为 1.0.7，用于几何对照。

### 主题库与本地编辑

默认构建和 `dotnet run --project tests/windows -c Release` 使用合成样例，离线验证目录、校验值、署名、缓存和二创，不依赖社区文件。设置 `STUDIO_GALLERY_PATH` 为 gallery 工作树根目录可测试所有已收录作品。再设 `STUDIO_TEST_GALLERY_ONLINE=1` 会从公开索引下载全部作品，校验并进行离线重放，不会投稿。

### 维护社区目录

`gallery` 是独立历史的分支。工坊程序在 `main` 和 `beta` 维护，程序 Release 和作品收录独立进行。维护者和社区作者使用相同的主题目录、署名和许可要求。以下命令从 beta 工作树运行，维护脚本依赖 Python 3.10+ 与 PyYAML。可通过 `git worktree add ../Nova-skin-studio-gallery gallery` 建立本地工作树。

1. 在工坊预检，再检查公开权限。将获准公开的内容整理到 `skins/<id>/`，主题 ID 稳定不变。`theme.json` 必填字段为 `title`、`version`、`author`、`description`、`license` 和 `source`，按实际许可声明 `allowRemix`。`references/README.md` 按图写明原作者、出处和授权。公开分支中的任何原图都能被直接访问，只能加入已经获准公开的文件。`.nova` 永远留在本地。
2. 运行 `python tools/gallery.py prepare ../Nova-skin-studio-gallery` 生成清单的 `id`、`examples` 和 `files`。检查变更，先在 gallery 提交主题目录。主题版本与每个插件的版本独立。首次收录须保留原插件版本及字节内容。
3. 运行 `python tools/gallery.py index ../Nova-skin-studio-gallery` 同步生成根目录 `catalog.json`、`DOWNLOADS.md` 和各成品的 `downloadUrl`。索引引用最近修改 skins 的完整提交 SHA。运行 `python tools/gallery.py check ../Nova-skin-studio-gallery` 后检查索引与下载页，单独提交这两个文件，再将两个提交一起推送到 gallery。保留历史提交，以保证已公布的链接可用。
4. 客户端按 `https://raw.githubusercontent.com/Violet-Ever86/Nova-skin-studio/<提交 SHA>/skins/<id>/<文件>` 请求已核对文件。目录索引从 `gallery/catalog.json` 获取，插件及图片按需缓存。`theme.json` 和下载内容分别校验摘要。归档中只包含公开案例、素材与说明。参考图不自动打入 ZIP。官方投稿每次填写一个成品的固定直链，复制下载页代码框中的地址。不要提交 GitHub 文件浏览页、整个主题 ZIP 或仓库 ZIP。`ISubmissionService` 暂未绑定线上服务。

### 对照官方排版

在配置命令后加 `-DNOVA_UI_DIR=../nova-macos/nova-ui`，选择与 Nova 对应的源码。目录应包含 `include/nova_skin.h` 和 `src/skin_plan.cc`。运行更新脚本前执行 `set STUDIO_REQUIRE_NOVA_UI=1`，要求测试使用官方排版引擎。

[对照测试](../tests/nova_ui_test.cpp)核对切片、绘制顺序、命中范围、上下边重复与拉伸。未指定引擎时使用模拟排版。实际输入、混合 DPI 和跨应用点击仍需桌面实测。

## 发布

先在 `beta` 适配，Nova 正式发布后将验证过的改动合入 `main`。更新 [NOVA_VERSION](../NOVA_VERSION)，复测导入与显示。正式版修复同步回 `beta`，保留各自的版本目标。

完成构建后，用 `pwsh -NoProfile -File windows/publish.ps1 -SingleFile -OutputRoot out/release` 生成独立版、轻量版和目录版。按 Nova 的 `v` 标签命名发布，`-beta.N` 标为预发布。发布附件放在 Releases，旧版本通过 Git 标签追溯。

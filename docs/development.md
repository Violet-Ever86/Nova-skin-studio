# 开发与测试

## 打开社区主题

Windows 全量测试会分别读取带字体的旧版案例和含 `preeditFace` 的新版案例，并检查另存的插件和草稿。使用 `StudioTests.exe --test-theme-open "主题目录\theme.json"` 还可检查真实主题。测试会比对清单、打开每份设计稿并渲染预览。纯素材主题应保留当前文档。

发布单文件版后，从「打开」选择带有字体设置的主题清单，再用同一文件路径作为启动参数各测一次。核对窗口标题与案例内容。社区案例、插件和草稿的读取路径不同，三者都要验证。

## v2-pre · 导入后编辑

作者或代理用[动效制作指南](../examples/effects/AGENTS.md)编写附件。可从[无需图片的上沿示例](../examples/effects/stage.novafx)开始。工坊通过文件头选择解析器，导入后可调节各项的常用参数、撤销、替换和移除。上沿动效的实时播放由 Windows 动效组件完成，工坊画布显示静态回退图。草稿和成品保留动效声明。

Windows 的 `StudioTests` 支持 `--test-effects` 和 `--test-stage-package 输入包.novaplugin 另存副本.novaplugin`。后一项用于检查含有三种附件和粒子聚合指令的测试样本，同时生成两张离屏截图。

[使用指南](../README.md#制作图片皮肤) · [插件格式](project.md) · [原生接口](../src/include/nova_studio.h)

## 候选窗部位与皮肤示例

讨论“选中”时，先区分主词块行里正在改选的词和展开列表里当前指向的备选项。下图还展示了输入框模式的暂存前文，以及主框与备选栏分开绘制时的尺寸变化。

[原图](assets/candidate-window.png) · [单页 PDF](assets/candidate-window.pdf) · [术语、字段与适配状态](candidate-window.md) · [山海车票分层样例](../examples/showcase/studio-rail-split.novaplugin)

![候选窗完整标注图。分词树、输入框模式与主框分层](assets/candidate-window.png)

要看同一套皮肤如何组合八个部件槽、四层装饰和两份动效附件，请打开[星海夜航 · 观星号](../examples/showcase/README.md)或用浏览器查看[本地对照页](observatory.html)。[组合标注图](assets/observatory.png)中，蓝色标注对应原版 beta.15 外观，橙色标注对应本地 FX。[15 秒演示](assets/observatory.mp4)使用模拟输入和实际 Windows 渲染器。

### beta.15 FX.2 的预览检查

在「示例」打开[极光主行或潮汐备选](../examples/showcase/README.md)，点顶部「预览检查」。下图六格分别独立缩放，比较实际高度时请看右上角的逻辑尺寸。当前工坊支持主输入区、备选栏和当前备选项三个可选动效目标，见[并排演示](assets/regions.mp4)和[分区动效格式](../examples/effects/AGENTS.md#分区动效)。

![预览检查窗口](assets/region-review.png)

## 本地构建

在 Windows x64 上准备 Visual Studio C++ 工具、CMake 3.25+、Ninja、vcpkg、.NET 10 SDK 和 PowerShell 7。将 `VCPKG_ROOT` 指向 vcpkg 根目录。

`main` 使用 [NOVA_UI_REVISION](../NOVA_UI_REVISION) 指定的 [nova-macos 提交](https://github.com/Violet-Ever86/nova-macos/commit/41bd46c36aa05b36e0c7c22a20aaacda90799dc0)。将该提交的 `nova-ui` 和同级 `LICENSE.txt` 解包到独立目录，按实际位置调整下方的路径。`motion-dev` 可直接使用开发中的共享内核。

在 x64 Native Tools 命令提示符中进入仓库根目录，运行以下命令。

```bat
chcp 65001
cmake --preset windows-x64 -DNOVA_UI_DIR=../nova-macos/nova-ui
pwsh -NoProfile -File windows/update-local.ps1
```

脚本构建原生库，运行 CTest 和 Windows 编辑器测试，检查共享排版、动效、分区定位及版本号，再替换 Git 主工作目录内对应的单文件程序。自定义构建目录时传入 `-BuildDir 路径`。每个分支使用自己的工作树和构建目录。

| 分支 | 工坊版本 | 更新的程序 |
| --- | --- | --- |
| `main` | 1.0.6.3 | `NovaSkinStudio.exe` |
| `motion-dev` | 1.0.6.3-dev.2 | `NovaSkinStudio-beta.exe` |

新实验从正式版相同的提交起步。`windows/update-local.ps1` 按分支设置 `StudioChannel`，独立运行 `dotnet` 构建实验版时传入 `-p:StudioChannel=motion-dev`。旧 `beta` 分支保留社区流程的历史引用，停止用它更新本机程序。

## 样例验证

在仓库根目录使用 Python 3.10+ 运行以下检查。样例位于 [tests/fixtures](../tests/fixtures/)，测试不会切换系统输入法。

- **方格灯** · `python tests/fixtures/grid-lamp/generate.py` 核对 5 张 PNG、清单摘要和 [6 个布局场景](../tests/fixtures/grid-lamp/cases.json)。`--write` 会重建图片。检查点击区域时，先从窗口坐标扣除裁剪后的左、上边距，装饰区不增加候选动作。
- **七层装饰** · 编辑器测试用方格灯素材在临时目录生成多层案例，核对 ID、署名、许可与自定义 README。正式社区作品由可选的主题库测试覆盖。
- **青边** · `python tests/fixtures/appearance-v1/check.py` 校验基础、九宫格、六层装饰三个包及 [15 个场景](../tests/fixtures/appearance-v1/cases.json)。每个场景分别检查 `panel` 和 `main_row`。样例清单固定为 1.0.7，用于几何对照。

### 主题库与本地编辑

默认构建和 `dotnet run --project tests/windows -c Release` 使用合成样例，离线验证目录、校验值、署名、缓存和二创，不依赖社区文件。设置 `STUDIO_GALLERY_PATH` 为 gallery 工作树根目录可测试所有已收录作品。再设 `STUDIO_TEST_GALLERY_ONLINE=1` 会从公开索引下载全部作品，校验并进行离线重放，不会投稿。

### 维护社区目录

`gallery` 独立存放社区作品。维护者与社区作者遵循同一套目录和署名规则。程序 Release 只分发工坊。

1. 本地预检后核对授权。将可公开的内容放入 `skins/<id>/`，保持主题 ID 稳定。`theme.json` 记录 `title`、`author`、`version`、`description`、`source`、`license` 和 `allowRemix`。每个案例有独立的 ID 和版本。可选的 `reviews` 记录已送审的官方 PR 编号，`legacyHashes` 仅供识别旧成品。
2. 参考出处和授权写入 `references/README.md`。仓库内的图片可被公开访问，禁止提交私有原图、证明材料、`.nova`、`.official` 和插件包。
3. 推送 `gallery` 的主题变更后，GitHub Actions 从 `main` 加载 `tools/gallery.py`，自动更新清单、索引、作品库首页和两个程序分支引用的统计图。索引固定到内容提交，已发布提交需保留。统计按主题、案例和素材三个维度计算，不代表下载量。

本地索引只需 Python 3.10+ 和 Git。运行 `python -B tests/test_gallery.py` 可测试索引规则。在 `main` 工作树执行 `python tools/gallery.py prepare ../Nova-skin-studio-gallery`，提交审核后的主题目录，再执行 `index` 生成 `catalog.json`、`README.md` 和 `summary.svg`。`check` 检查三者与目录是否一致。

索引版本 2 以 `examples/<案例>/design.json` 和 `preview.png` 配对。图像引用限定在本主题的 `materials/` 或本案例的 `assets/<sha256>.png`。检查 Git 对象与磁盘文件字节一致后再生成索引。迁移旧目录可用 `dotnet run --project tests/windows -c Release -- --convert-gallery <旧 skins> <新空目录>`，输出独立 ZIP 和解压的案例，原件保留。迁移时单独核对署名、说明、旧文件摘要和 PR 编号。

### Gallery V2 设计稿

工坊 `motion-dev` 从 1.0.6.3-dev.2 开始支持 V2。`main` 维护社区索引与审核工具。`catalog.json` 保持 `schema: 2`，每个 `design.json` 自行标明格式。普通设计继续写入 `schema: 1`，新版面板、贴图或动效使用 `schema: 2`。`doc.schemaVersion` 仍为 1。

- `doc.style.panel`、`doc.skinVersion`、`doc.frameless` 和 `doc.components` 由现有工程结构提供。部件的 `asset`、框和所有可见装饰的图片摘要必须与 `images` 完全匹配。
- `effects` 只在有附件时出现。支持 `motion`、`focus`、`stage` 三个键，值为 `{"path":"examples/demo/effects/stage.novafx","sha256":"…"}` 这样的文件记录。路径固定在本案例目录，文件名必须与键一致，摘要是原始字节的 64 位小写十六进制 SHA-256。前两项各最多 4 MiB，上沿声明最多 16 KiB。
- 索引从内容推断 V2 案例的 `kind`。存在任意动效为 `motion`，只有框或部件贴图为 `static`，其余为 `basic`。不根据主题名、文件名中的 ID 后缀或作者判断。
- 使用干净的 `gallery` 工作树生成索引。`.nova`、本地草稿及插件成品均不应在公开材料中。V2 直接校验并读取附带的文件，不查找私有变体。改动索引脚本时，同步更新 `.github/relay/action.yml` 固定的已审核工具提交。
- 在 Windows 上运行 `StudioTests.exe --test-gallery-v2 <含 catalog.json 的公开工作树> <对应动效包路径>`，从索引直接打开和下载 ZIP，再分别比较素材、部件参数、动效摘要与另存结果。

### GitHub 社区投稿与统一代投

[配置与维护](relay.md) 介绍 GitHub 设备授权、社区 PR 审核、工程复建、冲突检查和统一 Fork 送审。默认验证在本地完成。

### 离线准备官方 PR

在「快速投稿」同时选择官方市场并保存。桌面端验证格式，有网络时也核对已上架版本。社区 ZIP 与同名的 `.official/` 分开保存。后者只有候选插件和关联两份输出的摘要清单。多案例可分别调整版本。

维护端使用[官方仓库](https://github.com/nova-ime/nova-plugins)的本地克隆。工具固定到审核过的提交 `3b355f06283836aaa0b0e2696178487ee5fa2561`。官方更新后先复核新脚本并更新 `tools/prepare_official.py` 中的 `BASE`。仅使用受信仓库，逐份核对作者、许可和代投授权。

```powershell
python -I tools/prepare_official.py <官方仓库路径> <社区包.zip> <新输出目录>
```

每个插件在独立副本运行官方 `ingest_submission.py --file` 预检、收录和 `build_registry.py --check`。工具核对索引、成品及差异，只暂存目标 ID 的源码、打包产物和索引，没有远端和推送步骤。每份 PR 合并前需用最新官方基线重建索引并再跑 CI。校验通过不代表自动获得上架许可。

设置 `STUDIO_PR_FIXTURE` 为新目录后运行 Windows 测试，可得到包含两个测试插件的 `test.zip` 和 `test.official/`。设置 `STUDIO_GALLERY_EXPORT` 可在本地主题库测试时保留各主题的公开 ZIP。测试产物仅供本地使用。

### 对照官方排版

在配置命令后加 `-DNOVA_UI_DIR=../nova-macos/nova-ui`，选择与 Nova 对应的源码。目录应包含 `include/nova_skin.h` 和 `src/skin_plan.cc`。运行更新脚本前执行 `set STUDIO_REQUIRE_NOVA_UI=1`，要求测试使用官方排版引擎。

[对照测试](../tests/nova_ui_test.cpp)核对切片、绘制顺序、命中范围、上下边重复与拉伸。未指定引擎时使用模拟排版。实际输入、混合 DPI 和跨应用点击仍需桌面实测。

## 发布

完成实验后，将验证通过的改动合入 `main`，核对 [版本目标](../NOVA_VERSION) 和共享内核提交，再从同一基线开始下一轮实验。工坊 1.0.6.3 使用基于 Nova Windows 1.0.6.3-beta.15 的扩展接口。适配其他输入法版本时须单独验证组件兼容性。

`pwsh -NoProfile -File windows/publish.ps1 -SingleFile -OutputRoot out/release` 会在本地生成独立版、轻量版和目录版。用 `dotnet msbuild windows/NovaSkinStudio.csproj -getProperty:Version` 核对正式版本号。打包不会上传附件。

## 动效组件

工坊和输入法配套开发时，三个仓库分别使用各自的 `motion-dev` 分支。配置时显式传入 `-DNOVA_UI_DIR=../nova-macos/nova-ui`，检查目录中有 `include/nova_fx.h` 和 `src/fx.cc`。未提供该模块的构建仍可编辑原有皮肤，导入入口隐藏，带动效的文件会明确提示版本不兼容。新接口采用独立的 ns_fx_version，不改变现有静态接口。

在原生库安装到 out/stage 后运行以下命令。第一条会验证 GIF 局部帧、透明、还原、时长、预览、撤销和成品回读。第二条将仓库内的示例导出到一个新目录。

~~~powershell
dotnet run --project tests/windows -c Release -p:StudioOffline=true
dotnet run --project tests/windows -c Release -p:StudioOffline=true -- --effect-examples examples/effects out/motion-examples
~~~

普通 GIF 的二进制结构和帧边界在交给 WIC 前检查，图集布局和循环次数由工坊已有的 motion::compose 处理。NOVAFX 文件按字节保留。动效不进入静态项目的 JSON 或 PNG 图层，草稿保存独立副本及摘要，成品重新计算清单摘要并重新打开校验。打包的 preview.png 来自脱离交互窗口的预览画布。

候选框装饰使用独立的 ns_focus_version 接口。需要共享内核的 NOVA_FX_FOCUS_VERSION 和 nova_ui_layout_focus_box。ns_focus_preview 把模拟选中项交给原有布局，返回选框和选字标记。ns_focus_png 把透明 PNG 规范化为单帧 stamp。预览视图各自持有过渡状态，分别调用 ns_fx_sample 和 ns_focus_sample，合用一个计时器。

使用仓库内完整素材运行上面的示例导出命令可得到五套基础动效、一套独立选框、「月汐 · 视窗」和初版「星海夜航」。本页的[观星号](../examples/showcase/studio-observatory.novaplugin)是另存的组合示例。工坊只开放素材导入、替换、移除和预览。motion.novafx 和 focus.novafx 作为两个附件随本地草稿和成品保存。支持 Gallery V2 的工坊可将三类附件随公开案例一起投稿。

### 分区动效与升级检查

共享内核通过 `nova_fx_target` 和 `nova_ui_layout_current_rect` 提供目标。原生桥提供 `ns_fx_target_version` 与 `ns_fx_target`，保持已有的五项图集元数据。Windows 宿主和可选动效组件分别协商目标接口。仅传递矩形、时间和绘制参数。工坊和输入法使用相同的主输入区、备选栏及当前项坐标。没有当前项时清空装饰过渡。实际绘制顺序见[预览器](../windows/OfficialPreview.cs)。

先按前文构建工坊。下面第一条在全新输出目录重建两份示例。若要更新工坊内置示例，先核对内容再替换 `examples/showcase/` 中的对应文件并重新构建。第二条运行[字段对比工具](../tools/check_theme.py)，只检查字段声明。控件、保存和绘制由编辑器测试单独验证。最后两项为字段检查与[待审材料工具](shader-review.md)的离线测试。

~~~powershell
dotnet run --project tests/windows -c Release -p:StudioOffline=true -- --region-examples examples/effects examples/showcase/studio-observatory.novaplugin out/regions
python -X utf8 -B tools/check_theme.py ../nova-macos/nova-ui
python -X utf8 -B tests/test_theme_spec.py
python -X utf8 -B tests/test_shader_review.py
~~~

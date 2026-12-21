# 星语皮肤工坊（Nova Skin Studio）

星语皮肤工坊是面向 [Nova 输入法](https://github.com/nova-ime/nova-windows)的独立离线皮肤编辑器。Windows x64 版可直接创建、预览、保存并重开静态皮肤插件。启动后可编辑内置的「方格灯」，也可以选择「新建」从基础配色开始。

## 外观 v1 开发预览

本分支默认面向 Nova 1.0.7。另可构建 [Nova Windows 1.0.6.3-beta.8](https://github.com/nova-ime/nova-windows/releases/tag/v1.0.6.3-beta.8) 兼容版。两者共用编辑器，导出时都保留原包更高的最低版本要求。核对跨平台几何可使用[青边示例和 15 个场景](tests/fixtures/appearance-v1/README.md)。

打开旧皮肤后，工坊会在内存中转换排版设置，首次保存时请另存副本。原图层默认关闭自动避让。设置了固定起点的旧包按四边留白定位，两行左对齐，独立候选横移无法保留。最小高度会先保证上下留白，若感觉框体过高可在「框体与留白」里减小上下两项。

## 下载 Windows x64 版

**使用 Nova Windows 1.0.6.3-beta.8 或编辑龙娘高清皮肤，请下载 [Beta.8 独立版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v1.0.6.3-beta.8/NovaSkinStudio-1.0.6.3-beta.8.exe)。** [预发布页](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-beta.8)还提供轻量版、便携 ZIP 和 SHA-256 校验清单。

以下三个下载均为 v0.1.0，供旧版实验环境使用。

| 版本 | 怎么选 |
| --- | --- |
| [轻量版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/latest/download/NovaSkinStudio-Lite.exe) | 自动检测 .NET 10 桌面运行时（x64）。已有运行库时可离线启动，缺少时首次启动会自动下载。 |
| [独立版 EXE](https://github.com/Violet-Ever86/Nova-skin-studio/releases/latest/download/NovaSkinStudio.exe) | 自带 .NET 运行库。第一次用工坊，或不确定本机环境时，下载后直接运行。 |
| [便携 ZIP](https://github.com/Violet-Ever86/Nova-skin-studio/releases/latest/download/NovaSkinStudio-win-x64.zip) | 自带运行库。完整解压后，运行目录里的 `NovaSkinStudio.exe`。 |

轻量版优先使用本机的 .NET 10 桌面运行时。如果未检测到，启动器会从微软下载基础运行库和桌面组件（共约 73 MiB），核对 SHA-512 后解压到 `%LOCALAPPDATA%\\NovaSkinStudio`，仅供当前用户的工坊使用。下载时可取消，完成后可离线复用。若网络受限，直接选择独立版。

三个版本的编辑功能相同。EXE 初次启动时会在本机解包。当前版本未签名，下载后可核对[发布页上的 SHA-256](https://github.com/Violet-Ever86/Nova-skin-studio/releases/latest)。

## 极繁主义测试样例 龙娘皮肤

[下载龙娘高清皮肤](https://github.com/Violet-Ever86/Nova-skin-studio/releases/download/v0.1.0/DragonGirl-v2.novaplugin) · 适配 Nova Windows 1.0.6.3-beta.8

在输入法的插件中心导入 `DragonGirl-v2.novaplugin`，按提示安装静态皮肤组件，再到「设置 → 外观」选择「龙娘 · 高清全部内容」并应用。图片效果需要 x64 DirectWrite 候选窗。

七层高清装饰默认包围全部内容，展开的备选词也在框内。想让边框只围住主词块，可用[支持 Beta.8 的工坊](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-beta.8)打开皮肤，将「包围范围」改为「仅主词块」，按 Ctrl+Shift+S 另存，再导出静态图片皮肤。请保留素材署名。

皮肤由 Violet 设计，龙娘插画素材来自 B站 @ZipZipPipe（[Pixiv 主页](https://www.pixiv.net/users/18604994)）。本皮肤仅供个人非商业测试。**未经素材作者许可，禁止商用。**

新版沿用原下载文件名，插件 ID 独立，安装后需手动切换。使用 v0.1.0 工坊或旧实验版输入法时，可从[仓库历史](https://github.com/Violet-Ever86/Nova-skin-studio/blob/237b4bd645afc9cb557f0d8c4292f2f784fbc293/samples/dragon-girl-v2/龙娘v2.novaplugin)取回原来的六层样例。

![龙娘高清皮肤的七层装饰与候选窗预览](samples/dragon-girl-v2/preview.png)

皮肤引用「华文行楷」，包内未附字体。上图来自插件内的 `preview.png`，实际显示取决于本机字体和客户端排版。

## 编辑静态皮肤

1. 点击左栏的作品名，设置名称、署名、来源、许可和配色。回车或移开焦点提交，Esc 放弃当前输入。
2. 点击「取样建框」，在静态 PNG 上拖选任一角或一段边，在右侧选对应位置。四角按内侧两条边镜像。四边可选镜像或拉伸，设置 0 至 256 像素的圆角半径。松开鼠标查看框图，切换位置会保留选区。确认后可调最小宽度、四周留白和包围范围。拖动上下手柄调整最小高度，双击手柄或填 0 恢复自动。内容放不下时，框体会自动撑高。画布下方会显示实际尺寸。
3. 点击「添加装饰」。在画布上拖动装饰，拖动紫色圆箭头绕中心旋转，虚线框随图转动。拖动斜箭头等比缩放，按 Esc 取消拖动。左栏靠上的同类图层后绘制。可在右栏调序、复制和调整锚点。靠左边或右边时，起点在上，终点在下。靠上边或下边时，起点在左，终点在右。切换锚点会补偿偏移，保留当前画面的位置。「就近贴角」按装饰中心选择最近的角，框体伸缩时装饰会跟着这个角移动。
4. 在「字体与正文」里分别选择主字体、英文字体和等宽字体。候选字号为 10 至 40 磅，编码行为 8 至 40 磅，填 0 或留空恢复自动。行距范围为 0 至 64。编码行可跟随光标，也可固定在上。可编辑底板范围、分词连线、树分支、分割线和音节间隔，在作品信息中设置对应颜色。
5. 调整水平和垂直偏移时，编码行与正文一起移动。选中装饰后可以在「自动避让」选择固定锚边。工坊在图层和正文间预留 2 个逻辑像素，并保留更大的手动留白。包内只保存避让方向及最终留白，重开无法恢复被自动值覆盖的较小手动值。
6. 切换「长候选」「设置竖排」（拼音和三项候选）和「竖排候选」（五项候选），检查框体变高后装饰是否仍在预期的角上。如果装饰遮住序号或文字，请增加对应一侧的留白，再切回横排核对。两种布局共用留白。也可以预览短输入、多行、向上展开，勾选「右侧仅留 5 px」检查裁剪。预览使用模拟文字，不采集输入历史。内容与词块边距在预览中最多按 256 计算。最终排版、字体和命中由客户端决定。
7. 用 Ctrl+S 保存为 `.novaplugin`。同一文件双击可安装，也能直接回到工坊继续编辑。Ctrl+Shift+S 另存，Ctrl+O 打开，Ctrl+N 新建。画布支持 Ctrl+Z 撤销和 Ctrl+Y 重做，拖动松手后记为一步。也可把插件路径作为程序的第一个参数。

可用「长句折行」「预测列」「状态提示」核对框体范围。工坊使用模拟文字，实际效果以支持外观 v1 的客户端为准。

工坊在 Windows 上只打开与保存主题插件。支持基础配色和工坊静态 v1 的单次定位装饰（起点、居中、终点）。同路径保存保留插件编号，修改后增加修订号。另存为新作品会创建新的编号。保存会重新生成说明、预览与校验清单。包内仅保留运行所需的图层、配置及展示文件。保存主题时会带上来源字段，导出副本时可以选择是否分享。

「保存」和「另存为」优先保留新添加和从插件读回的原始 PNG。移动或缩放装饰后，工坊会单独记录显示宽度。旋转、调整透明度或超出插件规格时会生成新的图片。请单独留存原素材。

「导出主题插件」适合分享。工坊会对大幅装饰做抗锯齿缩放，最多保留显示宽度的两倍像素，供 200% 缩放使用。如果图片合计超出[插件限制](docs/project.md#导出成品)，保存和导出都会尝试降低图片分辨率，保持显示宽度不变。旧插件里已经丢失的细节需要重新添加原图才能恢复。

重开插件时，框图按现有九宫格切片继续编辑，装饰沿用成品像素和锚点。已经合成的旋转和透明度以当前 PNG 为起点，不能恢复取样前的原图或上次会话的撤销记录。完全不可见的图层无法随静态成品保留，保存时会提示。

## 本地作品库

点击左栏的「作品库」，选择一个目录即可列出其中的插件。只读当前目录，点开作品时才加载素材。切换作品会同时更新画布和属性。新建、打开和切换目录都保留其他草稿及其撤销记录。重复打开同一路径会返回原草稿。退出时逐份询问是否保存，未保存的草稿不会跨启动保留。

- 对已存插件另存到新路径会创建独立作品，原草稿仍在库中。原文件的作品 ID 或修订在外部发生变化时，常规保存会停止。请将草稿另存到新位置。
- 「模拟已存版」只选择上次保存的快照。「保存并模拟」先保存再模拟切换。保存新修订不会自动替换正在模拟的版本。模拟切换失败时保留已写入的插件和上一次模拟选择。
- 「恢复默认」清除模拟选择。「移出当前作品」须确认，移出模拟中的作品会恢复默认。磁盘文件始终保留，再次刷新目录可重新找到它。

模拟只在本次工坊进程中生效。画布始终展示正在编辑的草稿，底栏标明模拟选择。真实 Nova 的主题选择和系统浅深色设置保持原样。

## 开发与测试

共享核心用 C++17 实现，通过[内部 C 接口](include/nova_studio.h)连接前端。用[方格灯样例](tests/fixtures/grid-lamp/README.md)可离线测试插件写入、图片处理和接口调用，无需安装 Nova 或 .NET。

准备 CMake 3.25 或更高版本、Ninja 和 vcpkg，将 `VCPKG_ROOT` 指向含 `scripts/buildsystems/vcpkg.cmake` 的目录。首次配置时 vcpkg 可能需要联网还原依赖。Windows 下在 Visual Studio 的 x64 Native Tools Command Prompt 进入仓库根目录，运行以下命令。

```bat
chcp 65001
cmake --preset windows-x64
cmake --build --preset windows-x64
ctest --preset windows-x64
cmake --install out/windows-x64 --prefix out/stage
```

构建 Beta.8 兼容版时，第一行 CMake 命令改为 `cmake --preset windows-x64 -DSTUDIO_BETA8=ON`，运行 Windows 编辑器测试前执行 `set STUDIO_TEST_BETA8=1`。切回默认版时显式指定 `-DSTUDIO_BETA8=OFF`，重新编译、归集并执行 `set STUDIO_TEST_BETA8=`。两个构建共用导出界面。

请在配置和编译时保持终端编码一致。如果 Ninja 打印大量中文头文件路径，且 `ninja -C out/windows-x64 -t deps` 显示依赖数为零，在 UTF-8 终端中用 `cmake --fresh --preset windows-x64` 重新配置，再用 `cmake --build --preset windows-x64 --clean-first` 重建。

安装步骤只将动态库和依赖许可文本归集到 `out/stage/`。Windows 预设使用动态 MSVC 运行库。macOS 和 Linux 可试用 `native` 预设，尚待实机验证。编辑模型、图片限制和依赖版本见[插件与编辑模型说明](docs/project.md)。

### Windows 编辑器

完成上述原生构建和归集后，使用 .NET 10 SDK。在相同的 x64 开发终端中运行以下命令。测试会创建不可见窗口和临时插件，不切换输入法。最后两行分别生成包含 .NET、MSVC 运行库及依赖许可的本地目录版并启动。请保留整个目录。

```bat
dotnet run --project tests/windows -c Release
pwsh -NoProfile -File windows/publish.ps1
out\Studio\NovaSkinStudio.exe
```

如需同时生成单文件版，在相同的终端中运行 `pwsh -NoProfile -File windows/publish.ps1 -SingleFile`。生成的 `out/SingleFile/NovaSkinStudio.exe` 内含原生核心、运行库和依赖许可。`out/Lite/NovaSkinStudio-Lite.exe` 由 Windows 自带的 .NET Framework 4.x 编译器生成，负责检测和按需下载运行库。

开发时也可使用 `dotnet run --project windows -c Release`。编辑器启动会核对随附原生库版本。升级原生代码后请重新构建和归集。桌面应用仅使用工坊的共享核心，无需旧版预览桥、注册表设置或插件中心。

## 皮肤的使用方式

点击「导出插件」，为当前草稿选择一个新的 `.novaplugin` 文件名。导出不修改当前文件，也不安装或切换输入法。包中包含作品名、作者和许可，新建作品的来源默认不分享，已导入插件默认保留来源。请核对素材授权及署名后再分发。

两种插件都附有 `README.md` 和 `preview.png`。在支持预览的插件中心，安装前即可查看说明和候选窗效果。也可以解压后直接打开图片。工坊用固定拼音和候选词绘制示例，不读取输入记录或截取桌面。字体和排版以实际客户端为准。

- **仅基础主题**保留配色、字体、排版和元素样式，无需静态皮肤组件。
- **静态图片皮肤**需要先建框。包内包含基础主题、九宫格框体和处理后的 PNG 装饰。使用者无需安装工坊。当前按外观 v1 输出，插件中心通过清单中的 `skin.yaml` 识别静态图片皮肤。详细限制见[导出说明](docs/project.md#导出成品)。

Nova Windows x64 实验版按需加载静态皮肤组件。未安装组件时，输入框仍保留基础样式，只是不显示图片框体和装饰。如果导入时跳过了补装，可在「插件中心 → 已安装」中打开该皮肤的详情，点击「补装皮肤组件」离线安装。

Beta.8 兼容版已在 Windows 隔离测试中验证龙娘皮肤的导入、横竖排预览、应用与基础样式回退。系统安装、真实输入和混合 DPI 跨屏仍需另行验证。

动效开发已开始。[共享核心](src/core/motion.hpp)支持局部帧合成、按原时长采样、首帧与图集生成和播放时间计算。[无界面测试](tests/motion_test.cpp)覆盖透明处置、循环、隐藏停刷和资源上限。编辑器目前仍接受静态 PNG，GIF 文件导入和动效预览尚未接入。

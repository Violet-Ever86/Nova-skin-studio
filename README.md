# 星语皮肤工坊（Nova Skin Studio）

星语皮肤工坊是面向 Nova 输入法的独立离线皮肤编辑器。Windows x64 版可直接创建、预览、保存并重开静态工程，无需安装 Nova。启动后可编辑内置的「方格灯」，也可以选择「新建」从基础配色开始。

## 编辑静态皮肤

1. 点击左栏的作品名，设置名称、署名、来源、许可和配色。回车或移开焦点提交，Esc 放弃当前输入。
2. 点击「取样建框」，在静态 PNG 上拖选左上角。选区最后一行和一列作为镜像轴和九宫格伸缩区。调整最小宽度、四周留白和包围范围。拖动上下手柄只改变显示高度，双击手柄恢复自动。
3. 点击「添加装饰」。在画布上拖动装饰，用紫色角标旋转和缩放，按 Esc 取消拖动。左栏靠上的同类图层后绘制。可在右栏调序、复制和调整锚点。
4. 切换短输入、长候选、多行和向上展开。勾选「右侧仅留 5 px」检查裁剪。预览使用模拟文字，不采集输入历史。内容与词块边距在预览中最多按 256 计算。最终排版、字体和命中由客户端决定。
5. 用 Ctrl+S 保存为 `.novaskinproj`。Ctrl+Shift+S 另存，Ctrl+O 打开，Ctrl+N 新建。画布支持 Ctrl+Z 撤销和 Ctrl+Y 重做，拖动松手后记为一步。也可把工程路径作为程序的第一个参数。

## 开发与测试

共享核心用 C++17 实现，通过[内部 C 接口](include/nova_studio.h)连接前端。用[方格灯样例](tests/fixtures/grid-lamp/README.md)可离线测试工程读写、图片处理和接口调用，无需安装 Nova 或 .NET。

准备 CMake 3.25 或更高版本、Ninja 和 vcpkg，将 `VCPKG_ROOT` 指向含 `scripts/buildsystems/vcpkg.cmake` 的目录。首次配置时 vcpkg 可能需要联网还原依赖。Windows 下在 Visual Studio 的 x64 Native Tools Command Prompt 进入仓库根目录，运行以下命令。

```bat
chcp 65001
cmake --preset windows-x64
cmake --build --preset windows-x64
ctest --preset windows-x64
cmake --install out/windows-x64 --prefix out/stage
```

请在配置和编译时保持终端编码一致。如果 Ninja 打印大量中文头文件路径，且 `ninja -C out/windows-x64 -t deps` 显示依赖数为零，在 UTF-8 终端中用 `cmake --fresh --preset windows-x64` 重新配置，再用 `cmake --build --preset windows-x64 --clean-first` 重建。

安装步骤只将动态库和依赖许可文本归集到 `out/stage/`。Windows 预设使用动态 MSVC 运行库。macOS 和 Linux 可试用 `native` 预设，尚待实机验证。工程字段、图片限制和依赖版本见[工程格式说明](docs/project.md)。

### Windows 编辑器

完成上述原生构建和归集后，使用 .NET 10 SDK。在相同的 x64 开发终端中运行以下命令。测试会创建不可见窗口和临时工程，不切换输入法。最后两行分别生成包含 .NET、MSVC 运行库及依赖许可的本地目录版并启动。请保留整个目录。

```bat
dotnet run --project tests/windows -c Release
pwsh -NoProfile -File windows/publish.ps1
out\Studio\NovaSkinStudio.exe
```

开发时也可使用 `dotnet run --project windows -c Release`。编辑器启动会核对随附原生库版本。升级原生代码后请重新构建和归集。桌面应用仅使用工坊的共享核心，无需旧版预览桥、注册表设置或插件中心。

## 皮肤的使用方式

点击「导出插件」，为当前草稿选择一个新的 `.novaplugin` 文件名。导出不保存工程，也不安装或切换输入法。包中包含作品名、作者和许可，来源默认不分享。请核对素材授权及署名后再分发。

- **仅基础主题**保留配色和基础间距，无需图片组件。
- **静态图片皮肤**需要先建框。包内包含基础主题、九宫格框体和处理后的 PNG 装饰。使用者无需安装工坊。当前按 Windows 参考格式 v1 输出，用清单中列出的 `skin.yaml` 表示需要静态组件。详细限制见[导出说明](docs/project.md#导出成品)。

目标是由 Nova 按需加载渲染组件，用户可在安装 Nova 时选装，也可在安装皮肤时补装。正式依赖声明和接口仍待与 Nova 维护者确认。现阶段只验证本地包结构和实验版 Windows 渲染，不保证正式客户端、真实安装或市场收录兼容。

静态皮肤的制作、安装和显示流程稳定后，再加入动效支持。

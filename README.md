# 星语皮肤工坊（Nova Skin Studio）

星语皮肤工坊是面向 Nova 输入法的独立离线皮肤编辑器。共享核心已支持保存和重开静态工程，桌面编辑器仍在开发中。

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

## 首版计划

- 在 Windows 上离线创建、预览和保存静态皮肤，无需安装 Nova。
- 通过素材取样、九宫格拉伸和多图层装饰设计候选框，用模拟候选内容预览不同宽度和展开方向。
- 将原始素材、图层和编辑参数保存在可重新打开的工程中，分享时单独导出主题插件。

## 皮肤的使用方式

成品计划采用独立的 `.novaplugin` 主题插件格式。插件只包含配置、素材和渲染需求声明。使用者无需安装工坊。

计划由 Nova 按当前皮肤的需要加载渲染组件。用户可在安装 Nova 时选装组件，也可在安装皮肤时按提示补装。具体支持范围和接口仍待与 Nova 维护者确认。

静态皮肤的制作、安装和显示流程稳定后，再加入动效支持。

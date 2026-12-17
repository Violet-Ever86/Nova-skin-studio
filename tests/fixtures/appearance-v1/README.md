# 外观 v1 · 青边示例

这组用例用于工坊与 Nova 三端共用相同的布局输入。按 2026 年 12 月 17 日 [Issue #5 的约定](https://github.com/nova-ime/nova-plugins/issues/5#issuecomment-7806136811)编写，最低版本暂定 1.0.7。全部使用合成几何图。清单中的 NOASSERTION 表示未声明许可。

| 插件 | 校验内容 |
| --- | --- |
| [基础主题](base.novaplugin) | 仅绘制基础配色、字体和矢量样式。没有静态图片任务。 |
| [九宫格](frame.novaplugin) | 17×17 框图，左右上下各切 8，中心 1×1。 |
| [六层装饰](layered.novaplugin) | 同一框图加三对灯光。首层声明左侧避让。渲染器只看四边留白。 |

三个包的主题配置逐字节相同。用 Python 3.10 或更新版本运行 `python check.py`，无需下载依赖。脚本只读，逐一核对清单、素材、框体、切片、装饰和命中预期。工坊原生 layout 测试也会用实际几何函数核对 [cases.json](cases.json)。包内预览只展示一个固定场景。

## 接入方法

1. 取每个用例的 panel、preedit 和 blocks。矩形是相对于内容原点的逻辑坐标，依次表示左、上、右、下，右下不含。panel 已含基础内边距。preedit 和 blocks 取并集后四边各扩 8，得到 mainRow。excluded 中的备选、预测列或分页符不参与计算。无主词块时 mainRow 为空，改用整窗。
2. 以插件为基础，在内存里应用 overrides，并各跑一次 panel 和 main_row。基础主题及图片组件缺失时没有框体、外扩和装饰。独立 Logo 跳过整套皮肤。文字状态卡片仍应用框体。
3. 对照 expect 下对应模式的 frame 和 cutsX、cutsY。layers 是按声明顺序排列的六个目标矩形，仅用于六层版。实际绘制按 drawOrder 执行，编号从 1 开始。min-height-weighted 等用例核对最小高度、比例取整和最小宽度向右扩展。
4. hits 为抽样候选区域，每行是编号和矩形。probes 为 x、y 和期望编号，-1 表示没有命中该批候选。切换皮肤前后以内容坐标检查，窗口坐标需先减去外扩量。真实跨应用点击穿透还需平台测试。

15 个用例使用固定输入，便于排除字体和系统缩放差异。last-row-focus 让末排备选位于主框下方。interleaved-prediction 在两排之间放入宽预测列，主框高度覆盖两排，宽度只取编码行和主词块。upward 检查主框原点不在面板顶部的情况。

## 用官方 nova-ui 复核

在工坊仓库根目录按[构建说明](../../../README.md#开发与测试)准备环境。将 `NOVA_UI_DIR` 指向包含 `include/nova_skin.h` 和 `src/skin_plan.cc` 的源码目录，例如 [nova-macos 的 nova-ui](https://github.com/nova-ime/nova-macos/tree/0f7d047466470515ada7b4e0cdc1cefe2122702d/nova-ui)。指定该路径后，工坊预览和对照测试共用这份源码。预览使用本机字体测宽，九个样例由官方排版引擎计算，画布标有「Nova 排版」。未指定路径或当前样式无法排版时使用「模拟排版」。以 Windows x64 开发终端为例，假设两个仓库位于同一目录。

```bat
chcp 65001
cmake --preset windows-x64 -B out/interop -DNOVA_UI_DIR=../nova-macos/nova-ui
cmake --build out/interop
ctest --test-dir out/interop -R "^(layout|bridge|nova_ui)$" -V
cmake --install out/interop --prefix out/stage
set STUDIO_REQUIRE_NOVA_UI=1
dotnet run --project tests/windows -c Release
```

[对照测试](../../nova_ui_test.cpp)读取三个包，调用官方解析器并解码 PNG。基础主题没有图片，独立 Logo 由宿主跳过。其余 14 个场景分别用两种包裹范围和两个带图插件生成 56 份绘制方案，核对框体、源和目标切片、装饰顺序、透明度与四边外扩。首层的 `avoid: left` 应可读，绘制只使用已经写入的留白。

另有 24 次测试用固定字宽和 Windows 字号换算比例调用 `nova_ui_layout_create_v2`，把返回的区域交给 `nova_skin_arrange`。覆盖文字状态、横竖列表、编码折行、多排词块和夹在两排之间的宽预测列，分别向上和向下展开。实际字体测量、窗口绘制和跨进程点击穿透由各平台单独验证。

另用 36 组上下边装饰测试逐张核对官方绘制位置和数量。固定间距重复使用起点间距，图案放不下时隐藏，最多 128 张。均匀分布按可容纳的张数缩减，单张居中。横向拉伸保留按图片原比例算出的高度。编辑器可拖动任意副本调整整层。选择左右边时恢复为单张起点对齐。

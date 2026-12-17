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

15 个用例使用固定输入，便于排除字体和系统缩放差异。last-row-focus 让末排备选位于主框下方。interleaved-prediction 在两排之间放入宽预测列，主框高度覆盖两排，宽度只取编码行和主词块。upward 检查主框原点不在面板顶部的情况。这里没有模拟实际输入引擎或调用尚待对接的官方布局接口。

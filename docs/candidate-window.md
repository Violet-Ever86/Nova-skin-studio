# 候选窗部位、贴图与动效

[开发与测试](development.md) · [完整标注图](assets/candidate-window.png) · [打印版](assets/candidate-window.pdf) · [观星号组合示例](../examples/showcase/README.md)

讨论“给选中的词加特效”时，最有用的问题是 **改选「一起」为「一齐」时，装饰应该留在横排的词上，还是移动到列表的第二行？** 前者跟随焦点主词块，后者跟随当前备选项。本文采用工坊约定的中文名称，字段按 Nova Windows 1.0.6.3-beta.15 和配套本地 FX 分支核对。

![分词树、输入框与分层主框的部位对照](assets/candidate-window.png)

## 从整窗到单个词

| 约定叫法 | 图中位置和行为 | 对应设置或数据 |
| --- | --- | --- |
| 候选窗 | 整个输入浮窗，外伸装饰可能超出排版区域 | 布局区域 `panel_rect`，九宫格主框 `frame`、`slice` 和 `frame_padding` |
| 主输入区 | 编码行和所有主词块，含折行 | `main_row_rect`，主框用 `wrap: main_row` 包围这一区域 |
| 编码行与输入光标 | 拼音、音节分隔、下划线和插入位置 | `preedit_skin` 提供底图，分隔符用 `style/syllable_separator`，光标由宿主绘制 |
| 主词块行 | 「周末 / 一起 / 去 / 大理 / 吧」组成的当前句子，仍可改选 | 通用底图 `chip_skin`，状态专图优先 |
| 焦点主词块 | 正在改选的「一起」，观星号中为金边 | `chip_focus_skin`。分词树中的本地 `focus.novafx` 也跟随这里 |
| 备选栏 | 从主词块展开的一整组词，可横排或竖排 | `candidate_list_rect`，整组共用 `candidates_skin`，排列用 `layout/candidate_direction` 和 `style/candidate_container` |
| 备选项、序号与高亮 | 「1 一起」「2 一齐」各是一项。青框表示当前备选项 | `style/label_format` 设置序号，`style/highlight` 可选实底、指示条、边框或仅字色。每项没有独立 PNG 槽 |
| 词块连接线、树分支线、分隔线 | 依次连接相邻词块、主词块与备选项、分隔编码区与词块区 | `style/connector`、`style/branch`、`style/divider` |
| 暂存前文 | 输入框模式里已经打好、仍在输入法内的「周六 15:30，」 | `layout/mode: input_box`，与当前分句和编码共用输入区域。上屏后交给应用显示 |

**五态专图** 分别是普通 `chip_blue_skin`、校正 `chip_purple_skin`、存疑 `chip_orange_skin`、手选 `chip_green_skin`、焦点 `chip_focus_skin`。字段名沿用颜色名，实际配色由作者设计。缺少专图时用通用词块底图，再缺则回到主题绘制。五态加通用、编码行和备选栏共八个部件槽。主框和前后景装饰另计。

## 展开备选时，什么跟着变

- **主框只包主输入区**。在[山海车票 · 分层](../examples/showcase/studio-rail-split.novaplugin)里，图片框体选择「仅主词块」即 `wrap: main_row`，备选栏单独贴图。相同缩放下，短句主框为 255 × 98，长句向上或向下展开均为 400 × 98。主词块本身折行仍会增高。没有主词块时，内核回退到整窗。
- **主框包整窗**。[观星号](../examples/showcase/studio-observatory.novaplugin)使用 `wrap: panel`。外框随备选展开，画面用 `viewport=1` 从大图取景，向上多看星空，向下多看海面。
- **动效只占固定高度**。省略 `viewport`，多出的备选仍画在原皮肤上。固定高度来自素材，不能保证正好等于每种字号和折行下的主输入区。细节见[动效制作指南](../examples/effects/AGENTS.md#当候选变成多行)。

图片主框的 `wrap`、纯色底板的 `layout/backdrop` 和动效素材的 `viewport` 各自控制一件事。图片框体会替代底板。需要对比四种布局时，用[分词树、经典整句、横排候选、输入框样例](../examples/panels/README.md)分别查看。

## beta.15 适配清单

以下是本地工坊的待办建议。原版能够渲染的字段和工坊能直接修改的字段有差异。

| 优先顺序 | 建议 | 验收办法 |
| --- | --- | --- |
| 1 · 补齐编辑项 | [读取](../windows/ThemePackage.cs)和[导出](../src/formats/export.cpp)已覆盖七项。在[文字与布局](../windows/Typography.cs)补上词块间距 `column_gap`、行高 `row_height`、词块高度 `chip_height`、底板圆角 `card_radius`、词块圆角 `chip_radius`、单字选中 `selected_char` 和预测列 `preview_alt` | 每项改动立即预览，保存重开与原版一致。单字可看反色和下划线，预测列可看实底和虚线 |
| 2 · 核对默认值与导入 | [模型](../windows/Document.cs)中两项初始值为反色和虚线，导入缺省与内核默认是下划线和实底。[底板范围](../windows/Typography.cs)的自动值显示为「仅列表」，经典整句、横排候选在自动时绘制整窗底板，输入框强制整窗 | 分别核对新建、缺字段和显式值。另测缺省项间距、0、3，以及手写主题里的小数间距和描边，记录[工程校验](../src/formats/project.cpp)与内核的差异 |
| 3 · 让预览更能发现问题 | 在[预览场景](../src/preview_layout.cpp)补悬停、单字选中，提供同句上下展开、窄窗折行与静态回退对照。为[导入的主框](../windows/Inspector.cs)复用[部件切片拖动](../windows/ComponentEditor.cs) | 图层开关能看出遮字、裁切和缺图回退，切片保存重开结果一致 |
| 4 · 跟踪后续版本 | 用共享内核的 `nova_ui_theme_fields` 对比字段、范围和选项，接入 `nova_ui_theme_check` 的配色提示。社区工程若要收录 v2 或动效，需要同步扩充设计格式、验证与回读 | 升级时报告新增或遗漏的编辑项。配色检查另外配合实际贴图检查。社区格式升级前仍用本地成品分享 |

**后续渲染扩展**。若要给展开项单独做动画，可先在本地 FX 尝试从共享布局取得当前备选项的矩形，验证横排、竖排、折行和无备选时的行为。整栏的 `candidate_list_rect` 不能直接用作单项位置。需要精确跟随主输入区的动效可试用 `main_row_rect`。两项均未作为独立动效入口交付。工坊继续负责导入和预览，第三方实时着色器及上架审查另行讨论。

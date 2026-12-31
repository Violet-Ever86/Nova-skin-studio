# 插件格式与限制

[使用指南](../README.md#制作图片皮肤) · [开发与测试](development.md)

工坊读写 `.novaplugin`。包内的 `manifest.yaml` 记录插件 ID、版本、署名、许可和每个文件的 SHA-256。基础主题写入 `theme.yaml`。编辑器的内存快照不随包分发。

本地 beta.15 分支写入 `theme.yaml` v1。图片皮肤使用部件贴图或保留 v2 格式时写入 `skin.yaml` v2，其余图片皮肤沿用 v1。可选的 `motion.novafx` 和 `focus.novafx` 是本地 FX 扩展，见[作用范围和示例](candidate-window.md)。清单的 `min_nova` 使用 [NOVA_VERSION](../NOVA_VERSION) 的数字部分，beta.15 写入 `1.0.6.3`。原包声明的最低版本更高时保留原值。[旧皮肤转换](release-notes.md#旧皮肤转换)需单独进行。

图片皮肤增加 `skin.yaml` 和 PNG。框体的包围范围 `classic` 对应 `wrap: panel`，`layered` 对应 `wrap: main_row`。此处的 `classic` 与主题的经典整句布局 `layout/mode: classic` 是两个独立选项。`frame_padding` 记录最终留白。自动避让计算会预留 2 个逻辑像素的间隔，再与手动下限取较大值。仅重开成品无法还原被覆盖的较小下限，保留本地编辑记录可恢复。

## 导出成品

Windows 实验版将本地工程修订号与投稿版本分开。工程内保存会递增修订，投稿页可以填写数字版本和 alpha、beta、rc 预发布版本。工程外沿用独立插件更新规则。另存为新文件时生成独立 ID。成品与本地编辑记录的关系见[创作与投稿规范](creation.md)。

[本地投稿预检](../windows/SubmissionPlan.cs)按主题校验，官方目标仅保留插件条目。工坊的 12 MiB 包上限比官方普通投稿的 32 MiB 更严格。选择官方目标时会[核对已上架版本](../windows/MarketSubmission.cs)。社区 ZIP 不包含插件。候选插件另存于同名的 `.official` 目录，供[官方脚本校验及 PR 准备](development.md#离线准备官方-pr)。

| 项目 | 限制 |
| --- | --- |
| 基础主题 | `edge` 为 2 至 30，`chipPadding` 为 2 至 24 |
| 插件说明 | `README.md` 为 UTF-8，最多 256 KiB |
| 预览图 | [原生预览](../src/formats/preview.cpp)最大 768 × 512，[Windows 的 v2 或动效预览](../windows/EffectPreview.cs)为 1080 × 384。读入 `preview.png` 时单边最多 2048，合计最多 2,097,152 像素、2 MiB |
| 框体 | 框图单边、最小宽度和高度参数均不超过 2048，四边留白各不超过 256 |
| 装饰 | 最多 16 层可见装饰，单层变换后不超过 512 × 512，偏移绝对值不超过 512 |
| 图片总量 | 框体、部件和装饰去重后最多 4,194,304 像素、8 MiB，预览图另计 |
| 插件包 | ZIP 最多 12 MiB |

[导出器](../src/formats/export.cpp)为基础主题和静态主题分别生成 ID。保存优先保留原 PNG。导出大图时最多保留显示宽度的两倍，超限时降至一倍，每次都从原图采样。九宫格不缩小，仍超限则停止写入。Windows 保存前会回读临时包，若原文件已被修改则要求另存。

## 编辑快照

下面是一份纯配色工程，可直接作为 [`ns_create`](../src/include/nova_studio.h) 的输入，素材数量为零。

```json
{
  "schemaVersion": 1,
  "id": "grid-lamp",
  "revision": 1,
  "title": "方格灯",
  "author": "",
  "source": "",
  "license": "NOASSERTION",
  "style": {
    "appearance": "dark",
    "colors": { "card": "#15263D", "text": "#F2FAFF" },
    "edge": 8,
    "chipPadding": 8
  },
  "frame": null,
  "layers": []
}
```

示例中的字段均必填。标题不能为空，文本每项最多 4096 字节。ID 和颜色名限 1 至 128 字节的英文字母、数字、下划线或连字符。修订号为正的 64 位无符号整数。`appearance` 取 `light` 或 `dark`，最多 64 个颜色值。`style.font` 可省略，提供时须包含 `face`、`mono` 和 `size`（10 至 40 磅）。可选字段 `latin` 决定正文中的英文字体。v2-pre 增加可选字段 `preeditFace`，只设置编码行字体，导出为 `font/preedit_face`。留空时不写入该字段，编码行沿用 `mono`。序号和比例始终使用 `mono`。字体文件不嵌入。

实验版还支持 `latin` 字体和 `#RRGGBBAA` 颜色。`style.options` 的编码行、几何参数及元素样式见 [StyleData](../windows/Document.cs)。

| 编辑资源 | 限制 |
| --- | --- |
| JSON | 1 MiB，深度 12，最多 16,384 个解析事件 |
| 原始素材 | 最多 128 份，每份 16 MiB，合计 64 MiB |
| 静态 PNG | 单边最多 8192 像素，去重后合计 16,777,216 像素 |

`ns_json` 和 `ns_asset` 返回的视图在 `ns_release` 后失效。修改时传入新的 JSON 和全部引用素材。原图按小写十六进制 SHA-256 引用，允许多层共用。摘要错误、缺图或未使用的原件均会被拒绝。

## 框体和装饰

下面用[方格灯左上角原图](../tests/fixtures/grid-lamp/source/corner.png)替换上例的 `frame`。创建快照时还需传入该图的原始字节。

```json
{
  "asset": "3696701f8228cd3dea240ba2dbe6dec1a836dca5954b6904e160d111f82347c7",
  "corner": [0, 0, 9, 9],
  "padding": [8, 8, 8, 8],
  "minWidth": 120,
  "height": 0,
  "layout": "classic"
}
```

- `corner` 依次为原图像素坐标 x、y、宽和高，四边和四角都用此字段。取样必须非空且完全在原图内。生成的框图也受图片尺寸限制。上例默认取左上角，沿最后一列与最后一行镜像，得到 17×17 框图。
- `frame` 内可选的 `sampling` 对象包含三个必填字段，例如 `{"side": 0, "radius": 6, "mirror": true}`。`side` 的整数 0 至 7 依次代表上边、下边、左边、右边、左上角、右上角、左下角、右下角。省略该对象等价于 `{"side": 4, "radius": 0, "mirror": true}`。序列化快照时省略默认取样参数。
- 四角要求 `radius` 为 0、`mirror` 为 true。选区最小 1×1，内侧一行和一列分别共用一次，输出宽高为 2w−1 和 2h−1。四边最小 2×2，`radius` 是 0 至 256 的整数像素，圆角外透明。`mirror` 为 true 时沿边镜像重复，为 false 时沿边拉伸。沿边取长度，垂直于边取深度，四边固定切片均为 `max(深度−1, 半径)`，正方形框图边长为两倍固定切片加上 `min(长度, 256)`。成品只携带生成的框图和切片参数，客户端无需实现取样。
- `padding` 按左、上、右、下排列。`minWidth` 和 `height` 为框体最小宽度和最小高度，零表示跟随内容。`layout` 可取 `classic` 或 `layered`。布局尺寸、留白、`edge`、`chipPadding` 均为 0 至 65536 的整数，使用 96 DPI 逻辑单位。
- `layers` 按编辑顺序保存，最多 256 层。每层有唯一的 `id`、原图 `asset`、`plane`（`background` 或 `foreground`）、`side`（`left`、`right`、`top`、`bottom`）、`align`（`start`、`center`、`end`）和下列五个数值。各字段均必填。顶部和底部另外支持固定间距重复 `repeat`、均匀分布 `space-between` 和横向拉伸 `stretch`。[观星号](../examples/showcase/README.md)的五颗底边星点采用均匀分布。
- `x` 和 `y` 向右、向下为正，绝对值不超过 65536。`angle` 为顺时针角度，`scale` 为大于零且不超过 8192 的倍率，`opacity` 取 0 至 1。内存快照保留小数。静态导出按图层中心旋转、缩放，透明度直接写进 PNG。

[快照测试](../tests/project_test.cpp)包含两层装饰、非零取样起点、共用素材和小数变换实例。

## 原生依赖

版本由 [vcpkg 清单](../vcpkg.json)的基线确定。Windows x64 使用 `x64-windows-static-md`。CMake 安装步骤将以下依赖的许可文本复制到 `share/licenses/`。

| 库 | 验证版本 | 用途 | 许可 |
| --- | --- | --- | --- |
| libpng | 1.6.50 | PNG 读写 | libpng-2.0 |
| libzip | 1.11.4 | ZIP 读写，关闭默认可选功能 | BSD-3-Clause |
| zlib | 1.3.1 | 压缩和 CRC 校验 | Zlib |
| nlohmann-json | 3.12.0#1 | JSON 解析和写出 | MIT |
| PicoSHA2 | 1.0.1 | 原件摘要 | MIT |

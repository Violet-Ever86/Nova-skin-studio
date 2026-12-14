# 可编辑工程 v1

工坊用单个 `.novaskinproj` 文件保存编辑状态。把文件复制到其他目录，原图和变换参数会一起带走。用于分享的 `.novaplugin` 另行导出，工程格式只供工坊内部使用。

## 最小工程

ZIP 根目录包含 UTF-8 编码的 `project.json`。下面是一份纯配色工程，可直接作为 [`ns_create`](../include/nova_studio.h) 的输入，素材数量为零。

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

上面的字段均必填。拒绝重复键、未知字段、缺少字段或类型错误。作品 ID、图层 ID 和颜色名可用英文字母、数字、下划线和连字符，长度 1 至 128 字节。作品 ID 独立于成品插件。修订号为正的 64 位无符号整数，保存时由调用方指定。标题不能为空，作者、来源和许可可留空，每项文本最多 4096 字节。外观取 `dark` 或 `light`，最多 64 个 `#RRGGBB` 颜色值。

## 框体和装饰

每份原件在 ZIP 内存为 `assets/<sha256>`，文件名为原始 PNG 字节的 64 位小写十六进制 SHA-256 摘要，无扩展名。框体和图层的 `asset` 只写摘要。同一份原图可多次引用，归档中只存一份。没有引用的原件、找不到的引用或摘要不符都会报错。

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

- `corner` 依次为原图像素坐标 x、y、宽和高。取样必须非空且在原图内，沿最后一列与最后一行镜像一次，得到 17×17 框图。镜像结果也受图片尺寸限制。
- `padding` 按左、上、右、下排列。`minWidth` 和 `height` 为框体最小宽度和目标高度，零表示跟随内容。`layout` 可取 `classic` 或 `layered`。布局尺寸、留白、`edge`、`chipPadding` 均为 0 至 65536 的整数，使用 96 DPI 逻辑单位。
- `layers` 按编辑顺序保存，最多 256 层。每层有唯一的 `id`、原图 `asset`、`plane`（`background` 或 `foreground`）、`side`（`left`、`right`、`top`、`bottom`）、`align`（`start`、`center`、`end`）和下列五个数值。各字段均必填。
- `x` 和 `y` 向右、向下为正，绝对值不超过 65536。`angle` 为顺时针角度，`scale` 为大于零且不超过 8192 的倍率，`opacity` 取 0 至 1。工程保留小数。当前像素运算支持整倍数的 90° 旋转和整数倍最近邻放大，完整变换留待编辑器实现。

[工程测试](../tests/project_test.cpp)包含两层装饰、非零取样起点、共用素材和小数变换实例。

## 打开和保存

- 归档最多 66 MiB，仅接受普通文件及 Store、Deflate 两种压缩方式。拒绝加密、重复条目、链接和额外路径。读取时按条目检查字节数和校验值，不解包到磁盘。
- JSON 最大 1 MiB，解析深度不超过 12，事件数不超过 16384。最多 128 份原件，单份最多 16 MiB，合计不超过 64 MiB。每张图片单边最多 8192 像素，所有不同原图合计不超过 16,777,216 像素。这些是暂定的工程限制，导出时另行检查目标限制。
- 只读静态 PNG，无颜色标记时按 sRGB 处理。解码后用非预乘 RGBA8，透明像素 RGB 归零，保留原始文件字节。APNG、嵌入 ICC 或特殊色彩参数会收到不支持的提示。
- 先在目标目录写临时文件，回读核对字段和原件后再替换。目标已存在时会检查能否读取，遇到更新版本或损坏文件会停止覆盖。当前没有多进程并发编辑协调，也不保证突然断电时的持久性。
- C 接口返回不可变快照。调用 `ns_json` 或 `ns_asset` 获得的视图在 `ns_release` 时失效。编辑后用新 JSON 和全部引用素材创建下一份快照。保存只写指定文件，不切换输入法主题。

## 原生依赖

版本由 [vcpkg 清单](../vcpkg.json)的基线确定。Windows x64 使用 `x64-windows-static-md`。CMake 安装步骤将以下依赖的许可文本复制到 `share/licenses/`。

| 库 | 验证版本 | 用途 | 许可 |
| --- | --- | --- | --- |
| libpng | 1.6.50 | PNG 读写 | libpng-2.0 |
| libzip | 1.11.4 | ZIP 读写，关闭默认可选功能 | BSD-3-Clause |
| zlib | 1.3.1 | 压缩和 CRC 校验 | Zlib |
| nlohmann-json | 3.12.0#1 | JSON 解析和写出 | MIT |
| PicoSHA2 | 1.0.1 | 原件摘要 | MIT |

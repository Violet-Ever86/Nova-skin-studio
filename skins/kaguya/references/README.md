# 水镜版 · 动效源文件

[回到作品页](../README.md) · [静态设计稿](../examples/album/design.json) · [动效演示](../materials/typing.gif)

<a id="credits"></a>
## 素材来源与使用说明

八千代、彩叶和辉夜的角色形象出自《超时空辉夜姬！》。本作品由 Violet 署名，基于 Codex 6.3 Astra 开发。作品使用创作时提供的角色参考图，夜景、湖面、合影和界面含生成式工具辅助制作的内容。本次仅发布同人展示与星语输入法接口联调样例。授权标记为 NOASSERTION，未开放二创，未申请代投插件市场。

## 在本机复建 1.0.6

社区设计稿只保存静态外观。下文保留完整渲染参数与三份动效声明。两张 PNG 图集以原始字节保存，复建时将相应的 NOVAFX 头及空行放在图集之前。上沿联动直接引用装饰图层的编号。

下载本分支并解压，进入 `skins/kaguya` 目录。将下方代码保存到临时目录，用 Python 3 从 `skins/kaguya` 运行。仅依赖标准库。脚本从本页读取声明，校验清单中的每个文件，再在当前目录创建 `album.zip`。若同名文件已存在会停止。将生成文件的扩展名从 `zip` 改为 `novaplugin`，即可在本地工坊打开，或导入配套输入法。

```python
from pathlib import Path
from hashlib import sha256
import re, zipfile

root = Path("references/README.md")
notes = root.read_text(encoding="utf-8")
def block(name):
    start = "### " + name + "\n\n" + "```"
    return notes.split(start, 1)[1].split("\n", 1)[1].split("```", 1)[0].encode()

files = {name: block(name) for name in
         ("manifest.yaml", "theme.yaml", "skin.yaml", "README.md", "stage.novafx")}
for name in ("motion", "focus"):
    atlas = Path("materials", name + ".png").read_bytes()
    files[name + ".novafx"] = block(name + ".novafx") + b"\n" + atlas
files["preview.png"] = Path("examples/album/preview.png").read_bytes()
checks = re.findall(r"^  ([\w.-]+): ([a-f0-9]{64})$", files["manifest.yaml"].decode(), re.M)
if len(checks) != 23:
    raise ValueError("清单不完整")
for name, expected in checks:
    if name not in files and re.fullmatch(r"[\w-]+\.png", name):
        files[name] = Path("materials", name).read_bytes()
    if sha256(files[name]).hexdigest() != expected:
        raise ValueError(name + " 与原版不一致")
with zipfile.ZipFile("album.zip", "x", zipfile.ZIP_DEFLATED) as z:
    for name, content in files.items():
        z.writestr(name, content)
print("24 个文件已核对，输出 album.zip")
```

## 动效声明

[湖面图集](../materials/motion.png) · [备选项装饰图集](../materials/focus.png)

### stage.novafx

```text
NOVASTAGE 1
height 87
image 1 3 0 0 148 107
image 2 0 0 0 116 107
image 3 2 0 0 177 107
blink 7 2 0 36 92 30 6800 690
wave 84 86 51 7 13 8 11 2
ripple 7 7 84 3 42
sparkle 43 85 4 36 36
emit 9 98 84 3 1 8 17
halo 61 45 25 1400 32 92
gather 4 1 0 0 150 52 16 1200 560
wake 0 2 158 11 920 34 6549503 16758732
```

### motion.novafx

```text
NOVAFX 1
anchor=background
target=main_row
band_height=64
columns=6
durations=60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60,60
```

### focus.novafx

```text
NOVAFX 1
anchor=flight
target=current
travel_ms=220
width=27
columns=6
durations=50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50,50
```

## 外观与打包元数据

### skin.yaml

```yaml
version: 2
wrap: main_row
frame: frame.png
slice: [86, 87, 78, 6]
frame_padding: [10, 87, 10, 4]
candidates_skin: {image: candidates_skin.png, slice: [12, 11, 10, 9], padding: [3, 1, 3, 3], opacity: 100}
chip_blue_skin: {image: chip_blue_skin.png, slice: [12, 11, 10, 9], padding: [1, 0, 1, 0], opacity: 26}
chip_focus_skin: {image: chip_focus_skin.png, slice: [12, 11, 10, 9], padding: [1, 6, 1, 0], opacity: 67}
chip_green_skin: {image: chip_green_skin.png, slice: [12, 11, 10, 9], padding: [1, 0, 1, 0], opacity: 26}
chip_orange_skin: {image: chip_orange_skin.png, slice: [12, 11, 10, 9], padding: [1, 0, 1, 0], opacity: 26}
chip_purple_skin: {image: chip_purple_skin.png, slice: [12, 11, 10, 9], padding: [1, 0, 1, 0], opacity: 26}
chip_skin: {image: chip_skin.png, slice: [12, 11, 10, 9], padding: [1, 0, 1, 0], opacity: 26}
preedit_skin: {image: preedit_skin.png, slice: [12, 11, 10, 9], padding: [5, 1, 5, 1], opacity: 0}
min_width: 296
decorations:
  - {image: layer-1.png, layer: background, side: top, mode: repeat, width: 148, x: 0, y: 0, spacing: 148}
  - {image: layer-2.png, layer: background, side: top, mode: start, width: 116, x: 0, y: 0}
  - {image: layer-3.png, layer: background, side: top, mode: end, width: 177, x: 0, y: 0}
  - {image: layer-4.png, layer: foreground, side: top, mode: center, width: 150, x: 0, y: 0}
  - {image: layer-5.png, layer: foreground, side: top, mode: stretch, width: 296, x: 0, y: 36}
  - {image: layer-6.png, layer: foreground, side: top, mode: start, width: 87, x: 0, y: 36}
  - {image: layer-7.png, layer: foreground, side: top, mode: end, width: 92, x: 0, y: 36}
```

### theme.yaml

```yaml
version: 1
name: "月读安可 · 三人合影（水镜）"
author: "Violet"
appearance: dark
font:
  face: "华文行楷"
  mono: ""
  size: 15
  latin: "华文行楷"
  preedit_face: "华文行楷"
  preedit_size: 14
layout:
  edge: 3
  column_gap: 9
  row_height: 1.34
  chip_height: 1.46
  backdrop: main_row
  preedit_position: top
  preedit_gap: 8
  mode: horizontal
  item_gap: 3
style:
  chip_padding: 9
  chip_radius: 6
  card_radius: 4
  connector: line
  branch: rounded
  divider: none
  syllable_separator: space
  selected_char: underline
  preview_alt: solid
  candidate_container: card
  highlight: border
  chip_fill: none
colors:
  alt_fill: "#101A39"
  alt_hover: "#284478"
  blue: "#72EBFA"
  branch: "#E3B486"
  card: "#101531"
  chip_text: "#0B1128"
  connector: "#EABA8A"
  dim: "#D3CFE2"
  focus: "#FFD060"
  focus_text: "#14112C"
  green: "#68FFD2"
  orange: "#FFC381"
  preedit: "#FFF9F3"
  purple: "#CE98FE"
  share: "#74F4ED"
  text: "#FFFBF1"
```

### manifest.yaml

```yaml
id: studio-a5829a0a9a4992ca52142c0716e2a1cf-static
type: theme
name: "月读安可 · 三人合影（水镜）"
version: 1.0.6
api_version: 1
author: "Violet"
license: "NOASSERTION"
source: "改编自《月读安可 · 三人合影》 · Violet · studio-562bb7cf60f010f60f3a2a7bfe8b82df-static · 《超时空辉夜姬！》角色素材由用户提供。夜景、三人合影及界面为本地同人设计。"
appearance: dark
min_nova: "1.0.6.3"
files:
  README.md: 07b381355d07675a6c8890d3fd3650771e2fd9720699d8fefe2aabec3206f36e
  candidates_skin.png: f574b6966552514930b98bc5c92e42bdfa19f1696cd4795450bd8c8cd48ee761
  chip_blue_skin.png: d1a15d79eba81892ea183edd7a5a04fe5f12fa3dc051aa7542773c3aaf41b5f2
  chip_focus_skin.png: ef1696d4671d8088a2d039f1d3727f3c1873e058fb56a5050fe6e1b1a2d2ab57
  chip_green_skin.png: bbab96ebb828d4cbf12587c457fd3995fc32b1fabe264dc16d0577ad05fa5d6b
  chip_orange_skin.png: bcd729d1a0b24352cfbc275b54d1385584ff9298c194c17104ef94fe5fecf10d
  chip_purple_skin.png: 9432c0eb8bc160334ae098fd7326319f27205eb5d91b0d6efbcda7f8e3a4ce11
  chip_skin.png: 335020d61bba57a49962a3a55f235aa4fac0fd2c60d1311a0d9c6552ca36dae7
  frame.png: c288dd040a983c495872529175ce934377eea3ca02ac1b6fbfec81c1c76752f7
  layer-1.png: 40662214f9af397ae10ffe9cc7dfecd80026b13c84865b8fbffa13611f840764
  layer-2.png: af2d16108cbaf0da6442d2ba71345c903d96fe9aa3c9c6b6f9de5f32cf8eb5ad
  layer-3.png: d3b4e6b186e28fbd41995a9baa7e2863aa9f4d45c92df773d45b5c6db46a2455
  layer-4.png: 0151a17a4fd896664a1829442ee6294c981583fa30c429a96f17f91d6601b1f4
  layer-5.png: 87ddc03ee740ea21c4140de171ff6fa3e61da41adbd2b551536b6e15864aeb8f
  layer-6.png: 3ef343ba30266db8bcd97fb390e1ccc456611d5f690e4bac6e0a0266a0bbe627
  layer-7.png: 12431d3780eabf5b186541fcf5b55df483b977d5843915d25144373553df7120
  preedit_skin.png: 09bdd42f041cb3aa5648dbb6d567e57ed1ad9cc12e4d8f4580424e614c83787d
  preview.png: 74ea69755365d1f65a88f3b0c59a1a5093cdd642217045d6e73ac8bec5fca4ca
  skin.yaml: 90447aaad089c5419fb26c1f29ee384b9130a282d1c11cdf6d63b2842a179892
  theme.yaml: b1dad412a2483ba0e974ba38dd54e40cbed087c8caa323b249119e3ade9a86e4
  motion.novafx: d85178beeff001c81e7f72decb98ccc1e7af26ccb7823b4de602bbb0a2f9475d
  focus.novafx: 46af5f8c8efc62f4f531cd14c439b5c6b44e2c5b55897a1dcb028d7eb5249a5c
  stage.novafx: e1f65f034a8c28dde4ae5039fc71ab5d78453ef31f15bcb301dd000ad9af8837
```

### README.md

```text
# 月读安可 · 三人合影（水镜）

署名 **Violet**　·　基于 Codex 6.3 Astra 开发

素材来源：改编自《月读安可 · 三人合影》 · Violet · studio-562bb7cf60f010f60f3a2a7bfe8b82df-static · 《超时空辉夜姬！》角色素材由用户提供。夜景、三人合影及界面为本地同人设计。

Nova 深色主题。显示部件、图片框体和装饰需要静态图片组件。缺少组件时可使用基础配色。完整外观需要 Nova beta.15 或更新版本。动效跟随主输入区。装饰跟随当前备选项。分区动效需要配套 beta.15 FX.2 或兼容版本。上沿联动需 v2-pre 宿主和动效渲染组件，未启用时显示静态图层。

![候选窗预览](preview.png)

示例文字仅供预览，实际字体和排版由输入法决定。
```

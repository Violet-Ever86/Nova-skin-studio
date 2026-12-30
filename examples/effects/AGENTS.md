# 给 AI 的星语皮肤动效制作指南

适用于支持 NOVAFX 1 的星语皮肤工坊与 Nova Windows 动效试验版。只在制作、导入或检查皮肤特效时使用这份指南。

**先看用户要改变哪个位置。** 默认交付能直接导入的素材文件，注明对应按钮。用户要整套皮肤时，再通过工坊另存为 `.novaplugin`。没有工坊时，交付素材和导入步骤，明确哪些环节没有实测。

## 1. 选择效果和导入入口

一个皮肤最多有 **一份面板动效和一份候选框装饰**。可以只用其中一种，也可以同时使用，不要求有静态图片框。导入前可自由命名 `.novafx`，实际用途取决于文件头里的 `anchor`。

| 想做的效果 | 工坊按钮 | `anchor` | 运行时行为 |
| --- | --- | --- | --- |
| 整个候选窗的夜海、流光、落花 | 导入动效 | `background` | 铺在基础面板和静态图片之上，候选块和文字之下。 |
| 正文左边或右边的小动物、挂件 | 导入动效 | `left` 或 `right` | 在面板外侧等比缩放、垂直居中，靠近屏幕边界时可能被裁掉。 |
| 选中词上的印章、边框、短促闪光 | 候选框装饰 | `stamp` | 拉伸至选框。目标矩形改变时从头播放，落印可用 `plays=1`。 |
| 在词块之间伸缩滑行的玻璃框 | 候选框装饰 | `glide` | 内核根据目标位置与宽度移动边缘，单帧也能滑动。 |
| 停在选框右上角、切词时飞过去的蝴蝶 | 候选框装饰 | `flight` | 内核计算弧线和途中转向。只画原地扇翅，不要把整条路径画进每帧。 |

**优先使用普通文件。** 普通右侧挂件可直接交付 GIF。固定跟随选中词的框可直接交付透明 PNG。其他位置、分段待机、落印动画或移动过渡，请生成 `.novafx`。

- GIF 经「导入动效」转为 `right`，逻辑宽度上限为原画布宽与 72 中的较小值。未声明循环时只播一次，循环扩展值 0 表示无限，正数表示首轮之后再重复的次数。输入文件最多 16 MiB，每边最多 2048 像素，最多 2048 帧，所有局部帧累计最多 50,331,648 像素，单轮最多一小时。工坊按至多 30 帧每秒合成。
- PNG 经「候选框装饰」转为单帧 `stamp`，输入最多 4 MiB。画框时尽量让中央透明，边缘随长短词拉伸。转换后的 GIF 和 PNG 都必须满足下文的 NOVAFX 预算。
- 背景、左侧挂件和右侧挂件三选一。若用户都想要，可把角色合成到背景帧内并说明它将留在面板内。不要虚构第三个附件或擅自替换已有动效。
- 选框装饰在选中底色之上、选字标记和文字之下，只出现在面板内。目标矩形变化时重播选框素材。不要按整窗尺寸画选框。
- 参考组合为 `fireflies.novafx` 配 `butterfly.novafx`。`little-fox.novafx` 演示输入与待机切换，`little-fox.gif` 只按 GIF 时间轴播放。示例在源码的 `examples/effects/` 或测试包的 `Examples/Motion/` 和 `Examples/Focus/`。

## 2. 制作时不能改变什么

- **只做用户指定的素材。** 保留现有皮肤的另一份附件、底色、字体、文字颜色、间距、图片框、切片、静态图层、署名和许可。只有用户明确要求时才改动这些内容。不要覆盖原文件，另存副本时让工坊管理标识和版本。
- **排版与输入由宿主负责。** 不能单独绑定上沿、下沿、任意静态图层、拼音、光标、单个字、非选中词、鼠标悬停或某个按键。若用户想在上沿加流光，可画在背景帧顶部，并说明光带会随面板缩放。不能改变候选顺序、选中状态、点击范围、文字位置或输入行为。素材只画装饰，不要把拼音、候选文字、序号、光标或整张候选窗截图烘进图集。
- **只交付本地数据。** 可以在外部用绘画工具、脚本或着色器离线生成帧。皮肤里不能嵌入可执行代码、着色器源码、DLL、外部路径或网络地址来加载特效。素材无法读取用户输入。不要为做素材修改工坊、共享内核、渲染器、系统设置或校验规则。
- **工坊负责封装。** 工坊只导入、替换、移除和预览特效。修改帧、轨迹参数或时长后，在外部重新生成素材再导入。不要手改 `.nova/` 草稿、已安装的插件、`manifest.yaml` 的摘要或 `theme.yaml`、`skin.yaml`，也不要在 YAML 里自创动效字段。

## 3. 写出 NOVAFX 1 文件

文件由 **ASCII 头 + 一个空行 + 一张完整 PNG 的原始字节** 组成。以二进制写入。第一行严格为 `NOVAFX 1`，此后每行写一个 `key=value`。行尾只用 LF，最后一个字段后写两个 LF，即 `\n\n`。紧跟 PNG 签名 `89 50 4E 47 0D 0A 1A 0A`。禁止 BOM、CR、注释和额外空行。键和值不能带空格。不要把 PNG 编成 Base64 或把文件包成 ZIP。文件内只允许下表字段，每个键最多出现一次，大小写固定，数值为无符号十进制整数。

| 字段 | 取值与限制 |
| --- | --- |
| `anchor` | 必填。仅允许第 1 节的六个值。 |
| `columns` | 必填。每行有多少格，范围为 1 到帧数 N。 |
| `durations` | 必填。用英文逗号分隔 N 个正整数，单位为毫秒。1 ≤ N ≤ 2048，合计 ≤ 3,600,000。不要写 `fps` 或 `rows`。 |
| `plays` | 省略或 0 表示无限循环。1 到 65536 表示播放总次数，结束后停在最后一帧。 |
| `width` | 仅 `left`、`right`、`flight` 必填，其他锚点禁止。逻辑宽度上限为 1 到 256，与图集像素宽度无关。 |
| `cover` | 仅 `background` 可选。省略时拉伸，写 0 到 100 时等比裁切，垂直居中，横向取左、中、右分别写 0、50、100。 |
| `idle_from`、`idle_ms` | 仅 `background`、`left`、`right` 可选。两者必须成对出现，`plays` 省略或为 0。待机首帧下标从 0 计，取 1 到 N−1。空闲阈值为 100 到 60000 毫秒。 |
| `travel_ms` | 仅 `glide`、`flight` 可选，范围 80 到 1200 毫秒，默认分别为 300、440。它控制切词移动耗时，`durations` 控制素材本身的播放节奏。 |

例如，下面的右侧挂件需要一张 2 列 × 2 行的图集。输入时循环第 0、1 帧，停止活动 2 秒后循环第 2、3 帧，再次活动时从第 0 帧开始。下面只展示头部。

~~~text
NOVAFX 1
anchor=right
width=64
columns=2
durations=90,90,300,300
idle_from=2
idle_ms=2000

~~~

**图集要求**

1. 所有帧尺寸相同，按从左到右、从上到下排列。每格是一张完整帧。行数为 `ceil(N / columns)`。最后一行的空位不要写入 `durations`。图集宽度必须能被列数整除，高度必须能被行数整除。
2. 使用非交错、每通道 8 位的 RGB 或 RGBA PNG，建议 sRGB、非预乘 Alpha，只保留 `IHDR`、`IDAT`、`IEND`。仅额外允许长度不超过 32 字节且内容合法的 `sRGB`、`gAMA`、`cHRM`、`pHYs` 块。不要用调色板、APNG、ICC 配置、文本块或尾随数据。
3. 每个 NOVAFX 文件含头最多 **4 MiB**，头含结尾空行最多 **16 KiB**。图集宽、高各不超过 **4096**，整张图集含空位最多 **4,194,304 像素**。例如 320 × 80 的帧排成 8 列 9 行，总共 2560 × 720 = 1,843,200 像素。压缩 PNG 可以减小文件，不能减少像素。

有一张满足上述条件的透明框图时，做滑动选框只需加头。把 `glass-still.png` 复制到空目录，运行以下 Python 代码，然后通过「候选框装饰」导入 `glass-slide.novafx`。

~~~python
from pathlib import Path

header = b"NOVAFX 1\nanchor=glide\ncolumns=1\ndurations=100\ntravel_ms=300\n\n"
png = Path("glass-still.png").read_bytes()
with open("glass-slide.novafx", "xb") as out:
    out.write(header + png)
~~~

这个单帧选框不依靠换帧移动。`durations=100` 描述图集帧时长，`travel_ms=300` 才决定切词时滑动多久。做多帧动画时先做好静止帧，再加局部变化。循环衔接要平滑，避免大面积高亮闪烁。Windows 的动画计时器至少间隔 34 毫秒才请求下一次重绘，过短的帧可能被跳过。

## 4. 从零生成一套背景与选框

在空目录用 Python 3.8 或更高版本运行下面的代码，只用标准库。它生成一条贴近背景上沿的微光和一颗跟随选框的星。每个文件共 24 帧，每帧 60 毫秒，一轮 1.44 秒。把两个文件分别导入即可组合使用。替换 `pixel` 中的绘制逻辑就能换图案。脚本留在制作目录，别装进皮肤。

~~~python
from math import cos, exp, sin, tau
from struct import pack
from zlib import compress, crc32

def chunk(tag, data):
    return pack(">I", len(data)) + tag + data + pack(">I", crc32(tag + data))

def pixel(star, x, y, t):
    if star:
        u, v = abs(x - 0.5), abs(y - 0.5)
        pulse = 0.8 + 0.2 * cos(t)
        glow = exp(-24 * (u*u + v*v))
        rays = max(0, 1 - (u + v + 16*u*v) / (0.42 * pulse))
        return (255, 205 + int(50*rays), 110 + int(145*rays),
                min(255, int(95*pulse*glow + 450*rays)))
    ridge = 0.10 + 0.045 * sin(tau*x + t)
    return (72, 220, 244, int(92 * exp(-85 * (y-ridge)**2) * (0.7 + 0.3*cos(tau*x-t))))

def write_fx(name, options, w, h, star):
    cols, rows = 6, 4
    n = cols * rows
    assert 1 <= n <= 2048 and 0 < w * cols <= 4096 and 0 < h * rows <= 4096
    assert w * h * n <= 4194304
    delays = ",".join(["60"] * n)
    header = f"NOVAFX 1\n{options}\ncolumns={cols}\ndurations={delays}\n\n".encode("ascii")
    raw = bytearray()
    for y in range(h * rows):
        raw.append(0)  # 每条扫描线使用 PNG 滤波器 0
        for x in range(w * cols):
            frame = (y // h) * cols + x // w
            raw.extend(pixel(star, (x % w + 0.5) / w, (y % h + 0.5) / h, tau * frame / n))
    info = pack(">IIBBBBB", w*cols, h*rows, 8, 6, 0, 0, 0)
    png = (b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", info)
           + chunk(b"IDAT", compress(raw)) + chunk(b"IEND", b""))
    assert len(header) <= 16384 and len(header + png) <= 4194304
    with open(name, "xb") as out:  # 同名文件已存在时停止，避免覆盖
        out.write(header + png)

write_fx("mist.novafx", "anchor=background", 192, 48, False)
write_fx("star.novafx", "anchor=flight\nwidth=32\ntravel_ms=420", 64, 64, True)
~~~

## 5. 装进皮肤并验收

1. 用配套工坊打开目标皮肤或新建主题。点左下「导入动效」选 `mist.novafx`，点「候选框装饰」选 `star.novafx`。只需要一种就只操作对应入口。按钮已有素材名时，点它可以选择替换素材。没有对应入口时先检查是否使用了支持该功能的工坊版本。
2. 点「播放」，在有多个候选词的场景点「切词」或直接点击不同词块。测试短词、长词、竖排、向上展开和快速反向切换。没有选中项时选框应消失。检查底色、文字、反色选字和下划线始终可辨认。带待机段的素材还要等过阈值，再模拟输入唤醒。
3. 用 `Ctrl+Shift+S` 将皮肤另存为新文件。仅复制 `.novaplugin` 到没有 `.nova` 草稿的独立目录再打开，检查新附件、未修改的另一项和原有静态图层。需要保留工程时，另行保留原 `.nova` 目录。
4. 检查成品时只读查看 ZIP 根目录。工坊将两项分别写成 `motion.novafx` 和 `focus.novafx`，保留 API 1 主题，并在 `manifest.yaml` 的 `files` 下记录除清单自身之外每个文件完整字节的小写 SHA-256。直接导入的 NOVAFX 应逐字节保留。不要把原始 GIF、制作脚本、额外图集或草稿放进成品。工坊要求扁平包，最多 128 项，压缩包和解压后文件总量各不超过 12 MiB。
5. 在配套 Nova 的插件中心导入成品，在「设置 → 外观」选择并应用。Windows x64 Direct2D 需选装动效组件，静态图片组件独立。组件缺失、32 位应用或 GDI 回退时，基本主题仍应可读。关闭系统动画时，面板动效显示首帧，候选框有限播放显示末帧、循环显示首帧。当前用本地 `.novaplugin` 分享，社区设计稿暂不支持这些附件。

## 6. 排错与交付

- 导入失败时，先看按钮与 `anchor` 是否匹配，再检查 `\n\n`、PNG 块、网格整除和容量。图集超限时缩小每帧、减少帧数或调整列数。
- 只看到静止图时，检查播放状态、选中项、`plays`、Windows 动画设置及动效组件。静态预览图不能证明动画能播放。
- 交付时，逐个列出文件名、导入按钮、预期效果、触发方式和已做的检查。若需求超出六个锚点的能力，说明限制并提出可行的替代画法。

需要核对实现时，参考共享内核 `nova-ui/schema/effects.md`、`nova-ui/src/fx.cc` 及工坊 `windows/Effects.cs`、`windows/ThemePackage.cs`。测试包中的 `Examples/NOVAFX.md` 是同版格式说明。

"""Nova beta.15 工坊的 theme.yaml 升级辅助检查，Python 3.10+，无需编译或联网。

在工坊根目录运行 python -X utf8 -B tools/check_theme.py ../nova-macos/nova-ui
核对字段增删、类型、数值范围、建议步长、枚举和数值/枚举的导入缺省值。
返回 0 表示相符，1 表示存在差异，2 表示文件或源码结构无法读取。
出现差异时，同时复核导入、导出和界面预览，再运行 python -X utf8 -B tests/test_theme_spec.py。

检查依据是内核的 schema/theme_spec.json 和工坊导入器、校验器及颜色表的声明。
源码重构时请同步复核提取规则。枚举顺序、说明文字和建议版本号不影响结果。
步长仅作版本对照，项间距缺省仍保留“自动”。名称、署名和配色可由作者自定。
本工具不验证控件行为、渲染结果、运行时 ABI、skin.yaml 或市场版本要求。
"""

import argparse
import json
from pathlib import Path
import re
import sys


ROOT = Path(__file__).resolve().parents[1]


def studio_fields(root=ROOT):
    """Extract the import contract without duplicating the upstream field table."""
    def source(path):
        return (root / path).read_text(encoding="utf-8-sig")

    package = source("windows/ThemePackage.cs")
    model = source("windows/Document.cs")
    checks = source("src/formats/project.cpp")
    exports = source("src/formats/export.cpp")

    # Theme metadata comes from the plugin manifest on import.
    fields = {"name": {"kind": "text"}, "author": {"kind": "text"}}
    defaults = dict(re.findall(r'\bstring\s+(\w+)\s*=\s*"(\w*)"', model))
    for key, value in re.findall(r'\b(?:int|double)\s+(\w+)\s*\{[^{}]*\}\s*=\s*([\d.]+)\s*;', model):
        defaults[key] = float(value)

    def fallback(token):
        if token.startswith("defaults."):
            return defaults[token.split(".")[-1]]
        return json.loads(token)

    # Schema steps are recommendations. Preserve fractional values in imported files.
    steps = {"layout/row_height": .05, "layout/chip_height": .05, "style/chip_border": .5, "style/card_border": .5}
    for key, low, high, token in re.findall(
            r'theme\.(?:Number|Int)\s*\(\s*"([\w/]+)"\s*,\s*([\d.]+)\s*,\s*([\d.]+)\s*,\s*([\w.]+)\s*\)', package):
        fields[key] = dict(kind="number", min=float(low), max=float(high), default=fallback(token), step=steps.get(key, 1))
    # Zero follows the body font. The native validator checks the non-zero interval separately.
    nonzero = re.search(r'\.preedit_size\s*>=\s*([\d.]+)', checks)
    if not nonzero:
        raise ValueError("未找到编码字号的非零下限")
    fields["font/preedit_size"]["nonzero_min"] = float(nonzero[1])

    enums = {}
    for member, option in re.findall(r'\b\w+\.(\w+)\s*==\s*"(\w+)"', checks):
        enums.setdefault(member, set()).add(option)
    for key, token in re.findall(
            r'theme\.Get\s*\(\s*"([\w/]+)"\s*,\s*(?:meta\.Get\s*\(\s*"appearance"\s*,\s*)?("[^"]*"|defaults\.[\w.]+)', package):
        if key == "version":
            continue
        member = "separator" if key == "style/syllable_separator" else key.split("/")[-1]
        if member in enums:
            fields[key] = dict(kind="choice", choices=sorted(enums[member]), default=fallback(token))
        else:
            fields[key] = dict(kind="text")

    colors = re.search(r'\bcolors\s*\[\s*\]\s*=\s*\{([^}]*)\}', exports)
    if not colors:
        raise ValueError("未找到导出器的颜色列表")
    exported = set(re.findall(r'"(\w+)"', colors[1]))
    palette = source("windows/Palette.cs")
    ui = set(re.findall(r'\(\s*"(\w+)"\s*,\s*"[^"]*"\s*,\s*\d+\s*\)', palette))
    if not exported or ui != exported:
        raise ValueError(f"调色面板和导出器颜色表不一致 {sorted(ui ^ exported)}")
    for key in sorted(exported):
        fields["colors/" + key] = dict(kind="color")
    if not enums or "appearance" not in fields or "layout/mode" not in fields:
        raise ValueError("请检查工坊的主题导入或枚举校验代码是否已重构")
    return fields


def differences(spec, expected):
    if not isinstance(spec, dict) or not isinstance(spec.get("fields"), list):
        raise ValueError("theme_spec.json 缺少 fields 数组")
    actual = {}
    for field in spec["fields"]:
        if not isinstance(field, dict) or not isinstance(field.get("key"), str) or not field["key"]:
            raise ValueError("字段缺少有效的 key")
        key = field["key"]
        if key in actual:
            raise ValueError(f"字段重复 {key}")
        actual[key] = field

    for name, version in (("spec_version", 2), ("yaml_version", 1)):
        if spec.get(name) != version:
            yield f"~ {name}   工坊 {version}   Nova {spec.get(name)!r}"
    for key in sorted(actual.keys() - expected.keys()):
        yield f"+ {key}   Nova 已列出，请核对工坊支持"
    for key in sorted(expected.keys() - actual.keys()):
        yield f"- {key}   Nova 未列出，请核对旧版兼容"
    for key in sorted(expected.keys() & actual.keys()):
        field = actual[key]
        if field.get("status", "active") != "active":
            yield f"~ {key}   Nova 状态 {field['status']}"
        for name in ("kind", "min", "max", "nonzero_min", "step", "choices", "default"):
            if name == "default" and expected[key]["kind"] in ("color", "text"):
                continue
            old, new = expected[key].get(name), field.get(name)
            if name == "choices" and isinstance(new, list):
                new = sorted(new)
            if old != new or isinstance(old, bool) != isinstance(new, bool):
                yield f"~ {key} {name}   工坊 {old!r}   Nova {new!r}"


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("nova_ui", type=Path, help="已检出的 nova-ui 目录")
    args = parser.parse_args(argv)
    path = args.nova_ui / "schema" / "theme_spec.json"
    try:
        spec = json.loads(path.read_text(encoding="utf-8-sig"))
        fields = studio_fields()
        changes = list(differences(spec, fields))
    except (OSError, ValueError, KeyError, TypeError) as exc:
        print(f"无法核对 {path}，请检查字段声明和文件格式。{exc}", file=sys.stderr)
        return 2
    if changes:
        print(*changes, sep="\n")
        return 1
    print(f"theme.yaml 升级辅助检查通过，已核对 {len(fields)} 个字段。")
    return 0


if __name__ == "__main__":
    sys.exit(main())

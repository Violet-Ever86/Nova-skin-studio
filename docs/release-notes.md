# 工坊更新说明

[使用指南](../README.md#制作图片皮肤) · [开发与测试](development.md)

## 1.0.6.3-dev.2 试验版

[下载试验版](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-dev.2) · [水镜示例](https://github.com/Violet-Ever86/Nova-skin-studio/tree/gallery/skins/kaguya)

- 社区作品支持 V2 布局、部件贴图、面板动效、候选框装饰和上沿联动声明。
- 「打开案例」会核对清单与附件，加载独立副本。首次保存时选择位置。原有 ZIP 下载与旧版设计稿仍可使用。
- 「快速投稿」会检查实际导出的公开文件。混合主题只有符合官方要求的旧版案例可以单独申请代投。
- 输入时的上沿联动仍由配套的 Windows 输入法和动效组件播放。

## 1.0.6.3 正式版

[下载正式版](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3) · [试验版 1.0.6.3-dev.2](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-dev.2)

正式版 1.0.6.3 支持本地动效工程。社区 V2 设计稿请在试验版打开。

- 合入静态面板布局、部件贴图、九宫格、动效导入与预览、分区装饰和预览检查。
- 编码行可单独指定字体。修复打开 `theme.json` 时的崩溃，二创工程默认保存在原工程旁边。
- 保留社区投稿、授权确认及离线打包流程。完整保存联动动效时使用本地 `.novaplugin`。
- 打字时播放联动动效仍需要支持 v2-pre 的宿主和动效组件。工坊升级不会改动系统输入法。

## 1.0.6.3-beta.14.1

本次更新适配 Nova Windows 1.0.6.3-beta.14。末尾的 .1 表示工坊独立更新。

- 「快速投稿」增加 GitHub 设备授权。确认账号和公开范围后，工坊向社区发起 PR。在「我的投稿」查看审核进度。
- 提交后工程会在审核前公开。社区只收录工程与素材。勾选官方代投后，维护者可从审核通过的工程复建插件，核对预检摘要后单独送审。
- 二创记录父本 ID 和原设计摘要。编辑、保存和离线导出无需登录。
- 已验证真实 GitHub 设备码请求。远端授权后写入、社区合并与官方代投仍待实测。详见[投稿说明](relay.md)。

## 1.0.6.3-beta.14

- 保存时自动识别基础主题和静态皮肤。保留 `.nova` 可恢复原图、镜像、旋转和透明度。
- 双栏配色支持屏幕取色。上沿手柄可镜像装饰，Delete 和 Backspace 删除选中对象。
- 作品库支持在线浏览、按需下载和缓存。编辑已识别的社区原作后保存会自动建立二创副本。
- 快速投稿可离线预检和生成素材包。在线投稿及官方代投尚未开放。

## 1.0.6.3-beta.10

- 在「作品信息」中编辑 Markdown，预览插件中心的纯文本效果。保存、另存和重开保留自定义说明，导出时可改用自动说明。
- 窗口标题和文件属性显示对应的 Nova 版本。构建时校验编辑器和原生库是否匹配。
- 工坊直接读写外观 v1，保留 `shape`、`layout` 和 `padding` 别名。移除旧颜色自动迁移、固定坐标换算及强制另存流程。

## 旧皮肤转换

**含 `typography.yaml` 的作品**请先用 [Beta.8 工坊](https://github.com/Violet-Ever86/Nova-skin-studio/releases/tag/v1.0.6.3-beta.8)另存为外观 v1，再在新版核对拼音和候选词位置。

**仅旧颜色字段导致导入失败**时，可使用 yibie 在 [PR #1](https://github.com/Violet-Ever86/Nova-skin-studio/pull/1) 中贡献的[独立转换脚本](../tools/export_beta8.py)。它适用于最低版本为 1.0.6、`skin.yaml` 顶层含 `pinyin` 或 `divider` 的静态主题。

准备 Python 3.9+ 和官方 nova-macos 仓库的 `v1.0.6.3-beta.8` 源码。脚本会执行指定校验器，只使用可信的官方文件。两个仓库同级时，在工坊根目录运行以下命令。

```sh
python -B tools/export_beta8.py --validator ../nova-macos/scripts/novaplugin.py old.novaplugin copy-beta8.novaplugin
```

输出路径必须是新文件。脚本核对清单和摘要，将颜色移入 `theme.yaml` 的 `colors/preedit` 或 `colors/divider`，保留已有线型，遇到冲突或其他错误会停止。副本保留图片、署名、许可、ID 和版本号。导入可能覆盖同 ID 的主题，请先备份并复核实际配色。

开发者可运行 `python -B tests/test_export_beta8.py ../nova-macos/scripts/novaplugin.py -v` 验证转换结果。

# GitHub 授权与社区投稿

> 在工坊创造，在社区分享，在星语相遇。

Beta 用 GitHub 账号提交公开的社区 PR。工坊不要求注册独立账号，不需要自建收件服务器、投稿码或数据库。离线保存和导出随时可用。社区收录、工坊 Fork 待审和官方 PR 是三个独立阶段。

## 配置一次，创作者无需自行注册应用

当前 Beta 已内置 [Nova Skin Studio · 星语皮肤工坊](https://github.com/settings/applications/4150481) 的公开 Client ID，普通创作者无需配置。工坊使用 GitHub [设备授权](https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/authorizing-oauth-apps#device-flow)。不要在程序、工程、脚本或环境变量里配置 Client Secret、个人令牌或开发者 Git 凭证。

维护者在开发者终端运行[常规构建](development.md)即可。独立发行的衍生项目请注册并使用自己的 OAuth App，在构建前设置 MSBuild 属性 `StudioGitHubClientId` 覆盖默认值，并为应用启用 Device Flow。需要不带内置 ID 的测试构建时，清除该属性并设置 `StudioOffline=true`。仅在没有内置 ID 时才读取运行时环境变量 `STUDIO_GITHUB_CLIENT_ID`。

未配置时显示「GitHub 未配置」。授权范围为 [public_repo](https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/scopes-for-oauth-apps)，可读写该账号有权限操作的公开仓库，范围超出单个工坊仓库。客户端限定写入目标为工坊社区投稿分支和社区 PR。创作者端不会向官方市场仓库推送。

## 创作者操作

Gallery V2 设计稿可以投稿至社区。当前官方代投仍限定于兼容的 V1 案例。一个主题同时包含两种格式时，V2 案例仅在社区公开。

1. 打开「快速投稿」，确认公开文件、署名、许可和投稿范围。社区默认收录整个主题，只有素材的主题也可以参加。勾选官方代投后，多案例主题默认选中所有兼容的案例。可先清空选择，再勾选要送审的案例并确认各自版本。更改范围后需重新确认授权。
2. 点击「授权并投稿」。首次授权时点击「使用 GitHub 授权」，仅在 GitHub 官方设备授权页输入工坊本次显示的设备码。设备码只用于 GitHub 登录。拒绝、取消或超时后可重新发起。
3. 登录成功后确认 GitHub 账号、公开范围和投稿去向。至此还未创建仓库或上传作品。点击确认后，工坊会创建或复用该账号下的公开工坊 Fork，提交新的独立分支，向工坊的 `gallery` 分支发起 PR。仓库所有者直接在工坊仓库创建投稿分支。
4. 使用「查看 PR」或「我的投稿」在浏览器核对审核进度。浏览器需登录对应 GitHub 账号。相同内容重试会查询原 PR。关闭的 PR 请按审核意见修订后重新提交。

**确认公开前请仔细检查。** 工程在审核前即可从公开 Fork 或分支获取。仅上传社区工程、公开素材和投稿声明。申请官方代投时还会公开所选案例的插件 ID、版本、复建摘要、最低版本及自定义 README。插件文件、参考原图、编辑草稿和凭据不进入 Gallery。删除分支无法撤回已经公开的内容。

授权保存在当前 Windows 用户的本地应用数据目录，使用 Windows DPAPI 加密。点击「清除此电脑的授权」清除本机缓存。要彻底撤销，请在 [GitHub 应用授权设置](https://github.com/settings/applications) 中撤销授权。授权失效后工坊会重新发起登录。

## 维护者审核

在 [Actions](https://github.com/Violet-Ever86/Nova-skin-studio/actions) 中查看流程和日志。手动运行时选 `main` 分支。社区 PR 的 `studio:*` 标签显示当前处理结果。

1. [Review Gallery submission](https://github.com/Violet-Ever86/Nova-skin-studio/actions/workflows/review.yml) 检查目标为 `gallery` 的投稿。只读任务核对账号、变更范围、版本、素材、图像和引用，不执行投稿中的代码。手动输入 PR 编号只能复查，不会合并或改标签。
2. 预检失败标记 `studio:changes`，在日志中查看原因。待人工复核标记 `studio:manual`。仓库变量 `STUDIO_TRUSTED_IDS` 接受逗号或空格分隔的 GitHub 数字用户 ID，留空时关闭自动合并。仅当作者可信、PR 不是草稿、预检通过且无人工复核项、提交未变且 GitHub 确认可合并时，工作流才会自动合并。
3. 未列入可信名单的作者、历史未绑定主题、二创和来源或许可变更需要人工核对。合并前逐项检查以下内容。

- 仅合并目标为 `gallery`、差异限定在一个 `skins/<主题 ID>/` 的社区 PR。核对 GitHub 实际 PR 发起人数字 ID 与 `theme.json` 中的 `submission.githubUserId`，更新时再和原主题比对。前端检查可被绕过，禁止根据署名或提交者自填字段自动批准。
- 核对素材、来源、作者及授权。二创的 `doc.parent` 记录直接父本 ID 和原始设计的 SHA-256。确认父本许可允许改编。父本不授予覆盖权限。
- 在线上传限 500 个公开文件、128 MiB 压缩包、256 MiB 解压内容及 512 KiB 投稿清单。GitHub 请求限额或同名仓库冲突可能导致中断。修复后可重试，工坊不会强制覆盖分支。

## 官方市场统一代投

**入队**　自动合并后直接启动 [Stage reviewed Gallery cases](https://github.com/Violet-Ever86/Nova-skin-studio/actions/workflows/stage.yml)。手工合并后由 [图库索引更新](development.md#维护社区目录) 成功触发。可输入已合并的社区 PR 编号重试。仅投稿社区的作品标记 `studio:accepted`。申请代投的案例逐款复建，核对作者、授权、原始文件和包摘要，运行官方收录及索引检查后写入 [工坊 Fork](https://github.com/Violet-Ever86/nova-plugins/branches)，标记 `studio:staged`。直接推送图库不会创建代投申请。

**逐款放行**　查看入队运行摘要，核对 Fork 分支差异。仅将获准正式送审的案例记录按顺序加入 `main` 的 [approved.json](https://github.com/Violet-Ever86/Nova-skin-studio/blob/main/.github/relay/approved.json) 中的 `approved` 数组。保留 `schema: 1`。每条记录绑定社区 PR 编号、主题、插件 ID、版本、复建包 SHA-256、原投稿提交 `prHead`、官方基线 `upstream` 和待审提交 `forkHead`。同一 ID 和版本只登记一次。仅作入队验证的案例不要加入。暂停待发案例时，从列表撤下对应记录。

**送审**　[Submit approved themes](https://github.com/Violet-Ever86/Nova-skin-studio/actions/workflows/publish.yml) 每天北京时间 20:17 按放行顺序选取一款。手动运行默认 `check`，只复核可送审的下一款并预览 PR。选择 `publish` 会正式向 `nova-ime/nova-plugins` 开 PR。两种送审入口共用北京时间每天一款的限额，Fork 有在审 PR 时等待。同 ID 同版本即使更换分支或原 PR 已关闭，也不会自动重投。官方基线变化后先重新入队、复核，再替换旧放行记录。

**跟踪**　正式运行时同步状态。社区 PR 的 `studio:review` 表示官方审核中，`studio:returned` 表示官方 PR 已关闭但未查到对应上架版本，`studio:listed` 表示官方索引已收录该版本。多款共用一个社区 PR 时，在送审运行摘要逐款查看官方 PR 链接。

**运行环境**　[复建与交付工作流](https://github.com/Violet-Ever86/Nova-skin-studio/blob/main/.github/workflows/relay.yml) 使用固定提交的工具和校验过摘要的 Windows 构建。Windows 只复建授权包。Linux 在 `studio-delivery` 环境重新校验后交付。将该环境限制为受信的 `main`，只允许维护者管理放行清单和跨仓库授权。交付账号需能写入工坊 Fork、更新社区 PR 标签并向官方公开仓库发起 PR。客户端与投稿预检任务不得使用交付凭据。

**续期**　维护者通过工坊 OAuth 应用单独授权 `public_repo`，将设备流程返回的刷新令牌保存为上述环境的机密 `STUDIO_RELAY_REFRESH`。每次交付先轮换并写回刷新令牌，再核对账号和权限。空闲时由 [Renew Studio delivery access](https://github.com/Violet-Ever86/Nova-skin-studio/actions/workflows/renew.yml) 在单数月首日轮换，也可以手动运行验证。交付与续期串行执行。若授权被撤销、刷新过期或轮换后写回失败，请在环境内更换为新的设备授权，再运行续期验证。不要把令牌放进工单、代码、运行参数或日志。

### 本地复核

在 `beta` 工作树使用受信的 Windows 工坊构建、已同步的 Gallery 和与官方 `main` 一致的克隆。以下命令以「哥特 · 玫瑰窗」为例，只做本地复建、收录和索引校验，完成后清理临时目录。

```powershell
$gallery = (Resolve-Path ../Nova-skin-studio-gallery).Path
$upstream = (Resolve-Path out/official-pr-base).Path
$builder = (Resolve-Path windows/bin/Release/net10.0-windows/win-x64/NovaSkinStudio.exe).Path
$plugin = 'studio-db7d20ac75b767df1696a6eb745bff50-static'
python -B tools/relay.py $gallery ornament $plugin $upstream $builder
```

上游脚本树变更须复核后更新 `tools/prepare_official.py` 的 `SCRIPTS` 和离线基线 `BASE`。已有官方 ID 默认拒绝覆盖。维护者确认作者更新权后可追加 `--update-from <现有官方插件SHA256>`。

**维护已收录的主题**　需要补充授权时，原作者可用单独的社区 PR 更新该主题的 `submission`，保留已校验的文件清单。只列出明确授权的案例。核对投稿前的公开工程 ZIP 摘要、原作者账号、原作与复建包内容。已发表的单款可在配方中提供独立的 `description` 和 `preserveResolution: true`，用保存模式保留原始图层分辨率。旧配方继续使用主题简介和普通导出模式。必须用支持对应配方的工坊构建复验摘要。

需要联机核对时，使用维护者的 Git 与 GitHub CLI，在上述命令后追加以下一组选项。送审前同步 `main` 的放行清单，避免与工作流同时写入。

| 选项 | 操作 |
| --- | --- |
| `--stage <社区PR编号>` | 仅推送至 Fork 的 `studio/<社区PR编号>/<插件ID>/<官方基线前12位>`。重复执行会核对原分支内容。 |
| `--check-publish <社区PR编号> --approval <approved.json路径>` | 复验已放行的单款并预览官方 PR，无远端写入。 |
| `--publish <社区PR编号> --approval <approved.json路径>` | 完成同样的复核后公开提交官方 PR。 |

## 无需 GitHub 账号的本地验证

在已归集原生库的 Windows 工作树运行以下命令。准备本地测试主题和固定官方仓库克隆。测试使用独立临时目录与模拟 HTTP 响应，不会发起真实登录、推送或 PR。

```powershell
dotnet build tests/windows -c Release
$env:STUDIO_TEST_THEME = '本地测试工程已保存的插件绝对路径'
# 默认使用同一构建目录下的工坊。检验打包成品时可将 STUDIO_TEST_BUILDER 设为 EXE 绝对路径。
$env:STUDIO_NOVAPLUGIN = (Resolve-Path out/official-pr-base/scripts/novaplugin.py).Path
python -B -X utf8 -m unittest discover -s tests -p 'test_*.py'
```

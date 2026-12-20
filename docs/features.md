# 功能与使用说明

本文档介绍 PiWizard 的完整功能与日常使用方式。项目简介、下载与快速开始见 [README](../README.md)。

## 编辑与写回

### 可视化编辑

- Provider、模型列表、内置模型覆盖（`modelOverrides`）都使用表单 + 表格编辑，双击即可修改。
- 模型列表排序：点击 `ID` 列头在升序 / 降序间切换，临时排序只影响视图、不改文件；排序提示条中可「固定顺序」把结果写回 `models` 数组，或「恢复自定义」退出预览。
- 模型列表拖动：拖动行首的 `⋮⋮` 手柄可移动单行；按住 Shift / Ctrl 连续选中多行后拖动可整组移动（仅支持连续行，组内顺序不变）；拖动时显示跟随鼠标的浮动卡片、源行变淡并实时重排预览，松手后写回 `models` 顺序并标记未保存；按 Esc 或拖出列表会取消并还原顺序。ID 排序预览开启时请先固定或恢复自定义顺序再拖动。
- 同一 Provider 内编辑、刷新会保留 ID 排序预览；切换 Provider 会自动恢复自定义顺序。
- 内置模型覆盖：选中内置 Provider 后，点击模型工具栏右侧的「内置模型覆盖」按钮，进入独立弹窗管理。
- 新建 Provider 时：自定义 ID 默认将 API 填为 `openai-completions`；内置 Provider ID 的 API 默认留空，跟随 pi 内置协议，不覆盖内置配置。手动改过 API 后不会再被自动覆盖。
- 未选择 Provider 时，右侧显示干净的空状态。

### 自动定位与手动选择

- 默认读取 `%USERPROFILE%\.pi\agent\models.json`。
- 点击左上角「配置目录」可以手动选择 pi 的 agent 目录；目录下没有 `models.json` 时可以新建空白文档。

### 保真写回

- 使用 `JsonNode` 做 DOM 级局部编辑，只回写你动过的字段。
- 未知字段（包括 pi 未来新增的字段）和原有键顺序原样保留。

### 推理档位与高级 JSON

- 模型弹窗的推理档位优先按 `models.json` 已有 `thinkingLevelMap` 显示；未写时显示「跟随 pi 默认」（`reasoning: true` 时可用 `off / minimal / low / medium / high` 共 5 档，`xhigh`、`max` 默认不提供），不预先把默认值写入文件。
- 打开弹窗时默认折叠，只显示摘要与「手动配置」；点「手动配置」后才展开 7 个可点击档位标签：`off ～ high` 选中时不写键（隐藏才写 `null`），`xhigh` / `max` 选中时写入同名值或高级自定义值、取消选中时移除键。折叠状态下不显示「恢复默认」；展开后已配置或改动过档位时才显示，「恢复默认」会删除整个 `thinkingLevelMap` 并收起，至少保留一个可用档位。
- 「推理 reasoning」三态复选框按当前状态显示文案：勾选「支持思考」、半选「未设置（不写入）」、未勾选「不支持思考」；半选表示不写入该键。有效档位只剩 `off` + `high` 时摘要显示「仅开关，无档位（off / high）」。
- 上游或 `models.dev` 明确 `reasoning: true` 且只提供推理开关、档位列表为空（或支持参数不含 `reasoning_effort` 等等级参数）时判定为「仅开关，无档位」：从上游添加 / 更新元数据 / 智能填充会写入 `thinkingLevelMap` 只保留 `off / high` 的映射（`{ "minimal": null, "low": null, "medium": null }`），界面相应提示「仅开关（无档位）」或「仅开关（off / high）」。解析同时覆盖顶层与 `capabilities` / `capability` / `reasoning` 嵌套结构中的 `reasoning_options` / `options` 及显式空档位数组；上游为 `reasoning: false` 或未明确给出仅开关选项 / 空档位数组时不会触发，现有 `thinkingLevelMap` 不受影响。
- 输入模态按 pi schema 提供 `text` / `image` 两项；其余嵌套对象 `compat`、`inputLimits`、`promptCache`、`samplingParams`、`samplingParamsByThinkingLevel`、`headers` 使用原始 JSON 编辑兜底，留空表示不写入。

## 从上游添加模型

支持三类上游接口：

| API 类型 | 请求 | 鉴权与说明 |
|---|---|---|
| OpenAI 兼容 | `GET {baseUrl}/models` | `Authorization: Bearer` |
| Anthropic | `GET {baseUrl}/v1/models` | `x-api-key` + `anthropic-version`，自动翻页 |
| Gemini | `GET {baseUrl}/v1beta/models` | `x-goog-api-key`，自动翻页，过滤非对话模型 |

- 工具栏「从上游添加」只用于把尚未配置的模型批量加入 `models`，同时标出「已配置但上游列表里没有」的模型；已有模型请用「更新元数据」。
- 内置 Provider 未写 `api` / `baseUrl` 时，会按 pi 内置默认接口自动解析（如 OpenAI 默认使用 Responses、Anthropic、Google、DeepSeek、Groq、OpenRouter、Moonshot 等）；需要账号动态地址或特殊协议的内置 Provider（如 Bedrock、Vertex、Azure、GitHub Copilot），请显式填写 `api` / `baseUrl`。
- 上游响应带有上下文、最大输出、价格、输入模态、推理能力与推理档位（`reasoning_options` / `thinkingLevelMap` 等常见结构）时，会尽量解析并自动填入。
- 列表逐行标出元数据状态：`✓ 元数据完整`（支持推理但未给档位时附「推理档位未提供」提示；明确仅开关、无档位时附「仅开关（无档位）」提示；显式给出完整默认四档 `minimal / low / medium / high` 时按「含推理档位」展示，不写空映射）、`△ 元数据不全：缺 …`（列出缺失的核心字段：上下文窗口、最大输出、推理能力、输入模态、成本）、`○ 无元数据（仅 ID / 名称）`；顶部汇总完整 / 不全 / 无元数据数量，搜索框也支持按状态关键词过滤。
- 添加完成后自动选中本次新增的模型并滚动到第一条新增行，状态栏同时汇总新增数量与元数据完整度分布，方便立即定位并继续用「智能填充」或手动编辑补全。

## 更新元数据（多选）

- 在模型列表里选中 1 个或多个模型后点击工具栏「更新元数据」；只探测上游 API，不读取 `models.dev`。
- 按模型分组展示上游实际提供的字段（显示名称、上下文、最大输出、推理能力、推理档位、输入模态、成本），逐字段勾选要写入的内容；上游未返回的字段不会出现在列表里。
- 默认只勾选空白字段，已有值默认跳过（`显示名称` 例外：即使当前为空也不默认勾选）；勾选「覆盖已有值（全选可覆盖字段）」可一键选中全部候选字段，也可以单行勾选覆盖。
- 上游提供推理档位且当前模型没有 `thinkingLevelMap` 时默认勾选该行；当前已有 `thinkingLevelMap` 时默认不勾选。上游明确仅开关、无档位时该行新值显示「仅开关（off / high）」，应用后写入只保留 `off / high` 的 `thinkingLevelMap`。上游没有提供推理档位信息时不会出现该行，现有 `thinkingLevelMap` 完全不动。
- 预览表「应用」列的复选框在列内居中显示，完整可见。

## 智能填充（单选）

1. 打开后先探测上游 API 元数据，在「上游 API」标签内以指标卡片展示（显示名称、上下文窗口、最大输出、推理能力、推理档位、输入模态、成本），拿不到时给出明确提示；上游明确仅开关、无档位时推理能力显示「支持（仅开关，无档位）」，不再单独显示推理档位指标卡。
2. 来源区顶部用两个标签切换：`上游 API` 与 `models.dev`，同一时间只展示一个面板。`models.dev` 默认不读取；切到该标签后手动点击右上角「查找 models.dev」才加载目录。加载状态与结果收进来源区右上角总览卡片（匹配 / 筛选候选数 + 本地缓存来源与时间），说明与状态行不再占用纵向空间，顶部右侧仅在未加载 / 失败重试时显示查找按钮；切回「上游 API」时卡片保留 `models.dev · N 个候选` 总览。匹配顺序：精确 ID → 去掉 `xxx/` 前缀 → 小写 / 分隔符归一化 → 模糊候选；归一化后少于 4 个字符的极短 ID（如 `o1`、`r1`）只做精确 / 归一化匹配，不做模糊或包含匹配。
3. `models.dev` 候选区支持按 Provider / 模型 ID / 模型名称实时搜索过滤，候选列表高约 6 行并可滚动；候选只显示 `Provider / 模型 ID — 名称`，不带匹配原因前缀。搜索无结果时提示并清空候选，预览只保留已固定的字段。
4. 弹窗默认高度加大并移除预览标题行与说明文字，默认高度下预览表可直接完整显示全部 7 个字段行（显示名称、上下文窗口、最大输出、推理能力、推理档位、输入模态、成本）无需滚动；预览表始终跟随当前页签的来源：`上游 API` 页展示上游字段，`models.dev` 页展示当前选中候选的字段，来源列只显示只读文字（上游 / models.dev）。
5. 在某页签勾选字段会把该行的值、元数据与来源固定下来：切换页签或更换 `models.dev` 候选时，已勾选行保持不变，未勾选行跟随当前页签 / 当前候选刷新；在另一页取消勾选则释放固定，回到当前页对应字段的值与来源（若当前来源没有该字段则移除该行）。
6. 默认只勾选空白字段（`显示名称` 例外：即使当前为空也不默认勾选，需要时单行勾选或使用「覆盖已有值」全选）；「覆盖已有值（全选当前页字段）」把当前页签的字段全部勾选并固定到当前来源，不会改动之前在另一页签固定好的行；若勾选时上游仍在加载，结果返回后自动全选并固定，切换页签、筛选候选、取消勾选或加载失败会取消待执行；应用时按每行固定 / 当前页的来源写入对应字段。
7. 上游或 `models.dev` 的 `reasoning_options`（如 `effort` 档位列表）会转换为 `thinkingLevelMap` 候选，随其它字段一并选择；明确仅开关、无档位时该行更新后显示「仅开关（off / high）」，应用时写入只保留 `off / high` 的 `thinkingLevelMap`；没有推理档位信息时不会出现该行，也不会改动现有 `thinkingLevelMap`。

- 目录缓存到程序目录 `cache/models.dev.json`（7 天有效；拉取失败自动退回旧缓存，离线可用）。

## 认证与 API Key

Provider 弹窗用三选一区分认证方式：

- **API Key**：可勾选 `authHeader`，作为 `Authorization: Bearer` 发送。
- **OAuth 登录**：`oauth: "radius"`，凭证由 pi 的 `/login radius` 存到 `auth.json`。
- **不写入**：跟随 pi 登录或环境变量。

API Key 支持 pi 的三种写法：

| 写法 | 说明 |
|---|---|
| 明文 | 直接保存在 `models.json` 中，界面会明确标注为「明文」 |
| `$ENV_NAME` | 环境变量引用，原样保存 |
| `!command` | 命令引用，原样保存；**永不自动执行**（探测上游时遇到会跳过并提示） |

界面默认打码显示，可点击 👁 查看。

## 写前校验与快照

- 模型 `id` 必填；非内置 Provider 缺少 `api` / `baseUrl` 报错；重复模型 ID 报错；未知 `api`、`name` / `baseUrl` / `apiKey` / `api` 不是非空字符串、`reasoning` / `contextWindow` / `maxTokens` 类型或取值错误（数值字段必须是 JSON 数字，不接受数字字符串）、`thinkingLevelMap` 值不是字符串或 `null`、`headers` / `compat` 类型错误、`oauth` 与 `baseUrl` 不匹配、`cost` 缺项 / 非数字 / 负数 / `imageOutput` / `tiers` 格式错误、`input` 不是数组或含非法值、`promptCache` / `inputLimits`（含 `jpegQuality` 必须为 1–100 整数）/ `samplingParamsByThinkingLevel` 格式错误等给出提醒；`modelOverrides` 的 `cost` 允许只写部分费率。
- 加载 `models.json` 时若存在重复字段名或非法 JSON 会直接报错并停止加载，不会用空白文档覆盖原文件。
- 保存前自动把旧文件备份到程序目录 `.piwizard-backups/<目录名>-<路径哈希前8位>/`，保留份数可设置；每个配置目录独立隔离，切换目录后不会混入其他目录的快照。
- 旧版散落在 `.piwizard-backups/` 根目录的快照会原样保留，但不自动迁移、不删除、不混入列表。
- 「快照」窗口只显示当前配置目录的历史并支持一键回滚；快照保留份数大于 0 时，回滚前会把当前文件也快照一份 `pre-restore`（保留份数为 0 时不自动备份）。

## 外观与交互

- Fluent 风格界面：左侧 Provider 导航 + 右侧卡片与表格 + 自绘标题栏 + 多尺寸应用图标，主色跟随 Windows 系统强调色。
- 浅色采用暖白纸感配色，深色采用柔和暖炭灰配色，支持跟随系统 / 浅色 / 深色切换。
- 设置入口位于左上角品牌行右侧。
- 信息 / 警告 / 错误 / 确认提示统一使用自绘 Fluent 弹窗（彩色圆形图标、长文本可滚动、右键复制全部、Enter / Esc 快捷键、默认焦点防误删），浅色 / 深色自适应；只有选择配置目录仍使用系统文件夹选择器。

## 网络与代理

使用应用内的代理设置（留空跟随系统），仅用于上游探测和 `models.dev` 拉取，与 pi 自身设置互不影响。

## 数据与目录

所有运行时数据都在**程序所在目录**（exe 同级）：

| 文件 / 目录 | 用途 |
|---|---|
| `settings.json` | 便携设置：配置目录、快照保留份数、代理、主题 |
| `.piwizard-backups/<目录名>-<路径哈希>/` | 当前配置目录的 `models.json` 历史快照（`models-yyyyMMdd-HHmmss.json`）；旧版根目录快照保留但不显示 |
| `cache/models.dev.json` | `models.dev` 目录缓存（原始 JSON，7 天有效） |

源码与构建产物分离：`src/PiWizard` 只放源码，`artifacts/` 放构建输出，`publish/` 放发布结果（均已 gitignore）。
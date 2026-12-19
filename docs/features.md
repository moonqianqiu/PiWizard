# 功能与使用说明

本文档介绍 PiWizard 的完整功能与日常使用方式。项目简介、下载与快速开始见 [README](../README.md)。

## 编辑与写回

### 可视化编辑

- Provider、模型列表、内置模型覆盖（`modelOverrides`）都使用表单 + 表格编辑，双击即可修改。
- 内置模型覆盖：选中内置 Provider 后，点击模型工具栏右侧的「内置模型覆盖」按钮，进入独立弹窗管理。
- 新建 Provider 时：自定义 ID 默认将 API 填为 `openai-completions`；内置 Provider ID 的 API 默认留空，跟随 pi 内置协议，不覆盖内置配置。手动改过 API 后不会再被自动覆盖。
- 未选择 Provider 时，右侧显示干净的空状态。

### 自动定位与手动选择

- 默认读取 `%USERPROFILE%\.pi\agent\models.json`。
- 点击左上角「配置目录」可以手动选择 pi 的 agent 目录；目录下没有 `models.json` 时可以新建空白文档。

### 保真写回

- 使用 `JsonNode` 做 DOM 级局部编辑，只回写你动过的字段。
- 未知字段（包括 pi 未来新增的字段）和原有键顺序原样保留。

### 高级 JSON 抽屉

`compat`、`thinkingLevelMap`、`inputLimits`、`promptCache`、`samplingParams`、`samplingParamsByThinkingLevel`、`headers` 等嵌套对象使用原始 JSON 编辑兜底；留空表示不写入。

## 从上游获取模型

支持三类上游接口：

| API 类型 | 请求 | 鉴权与说明 |
|---|---|---|
| OpenAI 兼容 | `GET {baseUrl}/models` | `Authorization: Bearer` |
| Anthropic | `GET {baseUrl}/v1/models` | `x-api-key` + `anthropic-version`，自动翻页 |
| Gemini | `GET {baseUrl}/v1beta/models` | `x-goog-api-key`，自动翻页，过滤非对话模型 |

- 可勾选批量加入 `models`，同时标出「已配置但上游列表里没有」的模型。
- 上游响应带有上下文、价格、模态等元数据时（如 OpenRouter 风格），会尽量解析并自动填入。

## 智能填充（双路线）

1. 先探测上游 API 元数据（拿不到元数据时给出明确提示）。
2. 缺失字段再从 `models.dev` 目录补全：精确 ID → 去掉 `xxx/` 前缀 → 小写 / 分隔符归一化 → 模糊候选，由你手动选择。归一化后少于 4 个字符的极短 ID（如 `o1`、`r1`）只做精确 / 归一化匹配，不做模糊或包含匹配。

- 默认**只补空白字段**；勾选「强制覆盖已有值」才会覆盖，并在应用前预览字段级 diff。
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

- 模型 `id` 必填；非内置 Provider 缺少 `api` / `baseUrl` 报错；重复模型 ID 报错；未知 `api`、`cost` 缺项或为负数、`input` 不是数组或含非法值等给出提醒。
- 加载 `models.json` 时若存在重复字段名或非法 JSON 会直接报错并停止加载，不会用空白文档覆盖原文件。
- 保存前自动把旧文件备份到程序目录 `.piwizard-backups/<目录名>-<路径哈希前8位>/`，保留份数可设置；每个配置目录独立隔离，切换目录后不会混入其他目录的快照。
- 旧版散落在 `.piwizard-backups/` 根目录的快照会原样保留，但不自动迁移、不删除、不混入列表。
- 「快照」窗口只显示当前配置目录的历史并支持一键回滚；回滚前会把当前文件也快照一份 `pre-restore`。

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
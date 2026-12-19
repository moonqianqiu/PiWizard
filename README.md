# PiWizard

[![CI](https://github.com/moonqianqiu/PiWizard/actions/workflows/ci.yml/badge.svg)](https://github.com/moonqianqiu/PiWizard/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/moonqianqiu/PiWizard?style=flat-square)](https://github.com/moonqianqiu/PiWizard/releases)
[![License: MPL-2.0](https://img.shields.io/badge/License-MPL--2.0-blue.svg?style=flat-square)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?style=flat-square)](#-下载)

> PI 模型配置管家 —— 用 GUI 改配置，别再手搓 `models.json` 了。

PiWizard 是一个基于 **WPF + .NET 10**（内置 Fluent 主题）的 Windows 桌面小工具，专门用来可视化编辑 [Pi Coding Agent](https://pi.dev) 的模型配置文件 `models.json`。绿色便携，不写注册表、不碰 AppData，删掉程序目录即干净。

## 📥 下载

前往 [GitHub Releases](https://github.com/moonqianqiu/PiWizard/releases) 下载最新版本，每个版本提供两种包：

| 压缩包 | 说明 |
|---|---|
| `PiWizard-vX.Y.Z-win-x64-framework-dependent.zip` | 框架依赖版，需要已安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)，体积更小 |
| `PiWizard-vX.Y.Z-win-x64-self-contained.zip` | 自包含单文件版，无需安装 .NET 运行时，开箱即用 |

解压后直接运行 `PiWizard.exe`。设置、缓存与快照都保存在 exe 同目录，删除整个目录即可清理干净。所有版本变更见 [CHANGELOG.md](CHANGELOG.md)。

## ✨ 功能

- **可视化编辑**：Provider、模型列表、内置模型覆盖（`modelOverrides`）都是表单 + 表格，双击即可编辑；内置模型覆盖从模型工具栏按钮进入独立弹窗；未选择 Provider 时右侧显示干净空状态。
- **自动定位 + 手动选择**：默认读取 `%USERPROFILE%\.pi\agent\models.json`，也可以点「配置目录」选择 pi 的 agent 目录；目录下没有 `models.json` 时可以新建空白文档。
- **保真写回**：用 `JsonNode` 做 DOM 级局部编辑，只回写你动过的字段；未知字段（pi 未来新增的）和原有键顺序原样保留。
- **⬇ 从上游获取**：支持三类上游接口拉取模型列表，可勾选批量加入 `models`，并标出「已配置但上游列表里没有」的模型。
  - OpenAI 兼容：`GET {baseUrl}/models`（`Authorization: Bearer`）
  - Anthropic：`GET {baseUrl}/v1/models`（`x-api-key` + `anthropic-version`，自动翻页）
  - Gemini：`GET {baseUrl}/v1beta/models`（`x-goog-api-key`，自动翻页、过滤非对话模型）
  - 上游响应里带有上下文/价格/模态等元数据时（如 OpenRouter 风格）会尽量解析并自动填入。
- **⚡ 智能填充（双路线）**：
  1. 先探测上游 API 元数据（拿不到元数据时给出明确提示）；
  2. 缺的字段再从 `models.dev` 目录补：精确 ID → 去掉 `xxx/` 前缀 → 小写/分隔符归一化 → 模糊候选，由你手选。
  - 默认**只补空白字段**；勾选「强制覆盖已有值」才会覆盖，并在应用前预览字段级 diff。
  - 目录缓存到程序目录 `cache/models.dev.json`（7 天有效，拉取失败自动退回旧缓存，离线可用）。
- **写前校验**：模型 `id` 必填、非内置 Provider 缺 `api`/`baseUrl` 报错、重复模型 ID 报错；未知 `api`、`cost` 缺项等给出提醒。
- **自动快照 + 回滚**：保存前自动把旧文件备份到程序目录 `.piwizard-backups/`，保留份数可设置；「快照」窗口可查看历史并一键回滚（回滚前会把当前文件也快照一份 `pre-restore`）。
- **高级 JSON 抽屉**：`compat`、`thinkingLevelMap`、`inputLimits`、`promptCache`、`samplingParams`、`samplingParamsByThinkingLevel`、`headers` 等嵌套对象用原始 JSON 编辑兜底，留空 = 不写入。
- **认证方式分开配置**：Provider 弹窗里用三选一区分——API Key（可勾选 `authHeader` 作为 `Authorization: Bearer` 发送）/ OAuth 登录（`oauth: "radius"`，凭证由 pi 的 `/login radius` 存到 `auth.json`）/ 不写入（跟随 pi 登录或环境变量）。
- **API Key**：支持 pi 的三种写法——明文 / `$ENV_NAME` 环境变量引用 / `!command`。界面默认打码（可点 👁 显示），`$ENV` 与 `!command` 原样保存；**`!command` 永不自动执行**（探测上游时遇到会跳过并提示）。明文 key 会直接保存在 `models.json` 中，界面会给出提醒。
- **外观**：Fluent 2 风格界面（左侧导航 + 卡片式布局 + 自绘标题栏 + 多尺寸应用图标），主色跟随 Windows 系统强调色；跟随系统 / 浅色 / 深色可切换。浅色采用暖白纸感（侧栏 `#EFEEEA` / 画布 `#F5F4F1` / 卡片 `#FDFCFA`），深色采用柔和暖炭灰（侧栏 `#232221` / 画布 `#272625` / 卡片 `#31302E` / 控件 `#393735`）；卡片描边、选中/悬停/按压态、成功/警告/错误状态色与内置徽章均有独立语义色，内置徽章使用半透明强调色打底以保证浅/深色下的对比度。设置入口位于左上角品牌行右侧。
- **统一 Fluent 提示弹窗**：所有信息 / 警告 / 错误 / 确认提示都使用自绘 Fluent 弹窗（彩色圆形图标、长文本可滚动、右键复制全部、Enter/Esc 快捷键，默认焦点防误删），浅色/深色自适应；只有选择配置目录仍用系统文件夹选择器。
- **网络**：自带代理设置（留空 = 跟随系统），仅用于上游探测和 models.dev 拉取；**不读取 pi 的 `settings.json`**。

## 🚀 运行 / 构建

要求：Windows 10/11，.NET 10 SDK。

```powershell
# 构建
dotnet build src/PiWizard/PiWizard.csproj

# 运行测试
dotnet test tests/PiWizard.Tests/PiWizard.Tests.csproj

# 发布（产物在 publish/，exe 同级即绿色数据目录）
dotnet publish src/PiWizard/PiWizard.csproj -c Release -o publish
```

也可以自包含发布（目标机器无需安装 .NET）：

```powershell
dotnet publish src/PiWizard/PiWizard.csproj -c Release -r win-x64 --self-contained true -o publish
```

## 📦 发版（维护者）

1. 更新 [CHANGELOG.md](CHANGELOG.md) 与 `src/PiWizard/PiWizard.csproj` 的 `<Version>`（两者版本号需一致）。
2. 提交并推送 `main`。
3. 打标签并推送：`git tag vX.Y.Z && git push origin vX.Y.Z`。
4. GitHub Actions 的 [Release 工作流](.github/workflows/release.yml) 会自动运行测试、构建两个发布包、生成 `SHA256SUMS.txt`，并从 `CHANGELOG.md` 提取对应版本内容创建 GitHub Release；CI 工作流负责 `main` 与 PR 的构建测试。

## 📁 数据与目录

所有运行时数据都在**程序所在目录**（exe 同级）：

| 文件 / 目录 | 用途 |
|---|---|
| `settings.json` | 便携设置：配置目录、快照保留份数、代理、主题 |
| `.piwizard-backups/` | `models.json` 历史快照（`models-yyyyMMdd-HHmmss.json`） |
| `cache/models.dev.json` | models.dev 目录缓存（原始 JSON，7 天有效） |

源码与构建产物分离：`src/PiWizard` 只放源码，`artifacts/` 放构建输出，`publish/` 放发布结果（均已 gitignore）。

## 📂 项目结构

```
PiWizard/
├─ .github/
│  ├─ workflows/
│  │  ├─ ci.yml                   # main / PR 构建与测试
│  │  └─ release.yml              # tag 触发：打包并发布 Release
│  ├─ ISSUE_TEMPLATE/             # Issue 模板
│  └─ pull_request_template.md    # PR 模板
├─ CHANGELOG.md                   # 版本变更记录（Release 说明来源）
├─ CONTRIBUTING.md                # 贡献与发版流程
├─ SECURITY.md                    # 安全说明
├─ Directory.Build.props          # UseArtifactsOutput → artifacts/
├─ LICENSE                        # MPL-2.0
├─ src/PiWizard/
│  ├─ App.xaml(.cs)               # 应用入口、Fluent 主题切换
│  ├─ MainWindow.xaml(.cs)        # 主窗口：左 Provider 列表 + 右模型表格
│  ├─ UiRows.cs                   # 表格行展示模型
│  ├─ Dialogs/                    # Provider / 模型 / 内置覆盖 / 统一提示弹窗、上游列表、智能填充、快照、设置
│  ├─ Themes/Styles.xaml          # 统一 Fluent 风格样式（按钮 / 标签页 / 表格 / 列表 / 标题栏）
│  ├─ Assets/piwizard.ico         # 多尺寸应用图标（exe + 窗口）
│  ├─ Ui/TitleBar.xaml(.cs)       # 自绘窗口标题栏（最小化 / 最大化 / 关闭）
│  ├─ Ui/WindowMaximizeFix.cs     # 无边框窗口最大化时限制在工作区内
│  └─ Core/                       # 文档、校验、上游探测、models.dev 匹配、快照、便携设置
└─ tests/PiWizard.Tests/          # xUnit 单元测试
```

## 🤝 参与贡献

- 反馈 Bug 或建议新功能请先查看 [Issues](https://github.com/moonqianqiu/PiWizard/issues)，并注意不要粘贴真实 API Key。
- 提交代码前请阅读 [CONTRIBUTING.md](CONTRIBUTING.md)；安全问题请按 [SECURITY.md](SECURITY.md) 私下报告。
- 详细版本记录见 [CHANGELOG.md](CHANGELOG.md)。

## 📄 License

[Mozilla Public License 2.0](LICENSE)（MPL-2.0）
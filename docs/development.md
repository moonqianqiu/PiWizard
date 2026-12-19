# 构建与发版

## 环境要求

- Windows 10 / 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

## 常用命令

```powershell
# 构建
dotnet build src/PiWizard/PiWizard.csproj

# 运行测试
dotnet test tests/PiWizard.Tests/PiWizard.Tests.csproj

# 如果本机提示 VSTEST_ARTIFACTS_DIRECTORY 未设置，可先指定测试 artifacts 基线目录
$env:VSTEST_ARTIFACTS_BASE_DIRECTORY = $env:TEMP
dotnet test tests/PiWizard.Tests/PiWizard.Tests.csproj

# 框架依赖单文件发布（产物在 publish/，exe 同级即绿色数据目录）
dotnet publish src/PiWizard/PiWizard.csproj -c Release -r win-x64 `
  -p:SelfContained=false -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

自包含单文件发布（目标机器无需安装 .NET）：

```powershell
dotnet publish src/PiWizard/PiWizard.csproj -c Release -r win-x64 `
  -p:SelfContained=true -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -p:DebugType=None -p:DebugSymbols=false -o publish
```

两种发布方式最终都只生成一个 `PiWizard.exe`：

| 发布方式 | 是否需要 .NET 10 Desktop Runtime | 压缩包命名 |
|---|---|---|
| 框架依赖单文件 | 需要 | `PiWizard-vX.Y.Z-win-x64-framework-dependent.zip` |
| 自包含单文件 | 不需要 | `PiWizard-vX.Y.Z-win-x64-self-contained.zip` |

## 项目结构

```text
PiWizard/
├─ .github/
│  ├─ workflows/
│  │  ├─ ci.yml                   # main / PR 构建与测试
│  │  └─ release.yml              # tag 触发：打包并发布 Release
│  ├─ ISSUE_TEMPLATE/             # Issue 模板
│  └─ pull_request_template.md    # PR 模板
├─ docs/
│  ├─ features.md                 # 功能与使用说明
│  ├─ development.md              # 构建与发版
│  └─ images/                     # README 界面截图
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
├─ tests/PiWizard.Tests/          # xUnit 单元测试
├─ CHANGELOG.md                   # 版本变更记录（Release 说明来源）
├─ CONTRIBUTING.md                # 贡献流程与项目约定
├─ SECURITY.md                    # 安全说明
├─ Directory.Build.props          # UseArtifactsOutput → artifacts/
├─ LICENSE                        # MPL-2.0
└─ README.md
```

源码与构建产物分离：`src/PiWizard` 只放源码，`artifacts/` 放构建输出，`publish/` 放发布结果（均已 gitignore）。

## 发版流程（维护者）

1. 更新 [CHANGELOG.md](../CHANGELOG.md) 中对应版本的内容（标题格式 `## [X.Y.Z] - YYYY-MM-DD`）。
2. 将 `src/PiWizard/PiWizard.csproj` 的 `<Version>` 改为目标版本号（例如 `0.3.2`）。
3. 提交并推送 `main`。
4. 创建并推送标签：`git tag vX.Y.Z && git push origin vX.Y.Z`。
5. GitHub Actions 的 [Release 工作流](../.github/workflows/release.yml) 会自动运行测试、构建两个单文件发布包、生成 `SHA256SUMS.txt`，并从 `CHANGELOG.md` 提取对应版本内容创建 GitHub Release；[CI 工作流](../.github/workflows/ci.yml) 负责 `main` 与 PR 的构建测试。

> 标签格式必须为 `vX.Y.Z`，且与 `PiWizard.csproj` 的 `<Version>` 完全一致，否则 Release 工作流会直接失败。

手动补发或刷新历史版本的 Release：

```powershell
gh workflow run release.yml -f tag=v0.3.2
```
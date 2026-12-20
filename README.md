# PiWizard

[![CI](https://github.com/moonqianqiu/PiWizard/actions/workflows/ci.yml/badge.svg)](https://github.com/moonqianqiu/PiWizard/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/moonqianqiu/PiWizard?style=flat-square)](https://github.com/moonqianqiu/PiWizard/releases)
[![License: MPL-2.0](https://img.shields.io/badge/License-MPL--2.0-blue.svg?style=flat-square)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?style=flat-square)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![Windows](https://img.shields.io/badge/Windows-10%2F11-0078D6?style=flat-square)](#-下载)

> Pi 的模型配置管家 —— 用 GUI 改配置，别再手搓 `models.json` 了。

PiWizard 是一个基于 **WPF + .NET 10**（内置 Fluent 主题）的 Windows 桌面工具，用于可视化编辑 [Pi Coding Agent](https://pi.dev) 的模型配置文件 `models.json`。绿色便携，不写注册表、不碰 AppData，删除程序目录即干净。

## 🖼️ 界面预览

| 浅色 | 深色 |
|---|---|
| ![浅色主界面](docs/images/main-light.png) | ![深色主界面](docs/images/main-dark.png) |

## ✨ 核心功能

| 功能 | 说明 |
|---|---|
| **可视化编辑** | Provider、模型列表与内置模型覆盖（`modelOverrides`）均可用表单编辑；支持从上游批量获取模型，以及 ID 列临时排序 / 固定排序与拖动调整模型顺序 |
| **保真写回** | 使用 `JsonNode` 局部编辑，只回写修改过的字段，未知字段与键顺序原样保留 |
| **智能填充** | 优先解析上游元数据，缺失字段可手动从 `models.dev` 目录模糊匹配补全；默认只补空白字段，也可强制覆盖并预览 diff |
| **写前校验 + 快照** | 保存前校验必填项与重复 ID，并自动备份到 `.piwizard-backups/`，可随时一键回滚 |
| **原生 Fluent 体验** | Fluent 风格界面，支持跟随系统浅色 / 深色主题与统一自绘提示弹窗 |
| **绿色便携** | 设置、缓存与快照都保存在程序目录，不写注册表、不碰 AppData |

更完整的功能与使用说明见 [docs/features.md](docs/features.md)。

## 📥 下载

前往 [GitHub Releases](https://github.com/moonqianqiu/PiWizard/releases) 下载最新版本，每个版本提供两种包：

| 压缩包 | 说明 |
|---|---|
| `PiWizard-vX.Y.Z-win-x64-framework-dependent.zip` | 框架依赖**单文件版**，压缩包内仅 `PiWizard.exe`，需要已安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) |
| `PiWizard-vX.Y.Z-win-x64-self-contained.zip` | 自包含**单文件版**，无需安装 .NET 运行时，开箱即用 |

解压后直接运行 `PiWizard.exe`。所有运行时数据都保存在 exe 同目录，删除整个目录即可清理干净。完整版本变更见 [CHANGELOG.md](CHANGELOG.md)。

## 🚀 快速开始

1. 运行 `PiWizard.exe`。默认读取 `%USERPROFILE%\.pi\agent\models.json`，也可点击左上角「配置目录」选择 pi 的 agent 目录。
2. 新建或选中 Provider；可以手动添加模型，也可以用「从上游添加」拉取模型列表后勾选批量加入。
3. 已有模型可多选后用「更新元数据」从上游按字段刷新；单个模型可用「智能填充」结合上游与手动触发的 `models.dev` 补全。确认无误后保存；保存前会自动校验并生成快照。

## 📚 文档

- [功能与使用说明](docs/features.md) — 编辑、从上游添加、更新元数据、智能填充、校验、快照、认证、外观与数据目录
- [构建与发版](docs/development.md) — 环境要求、构建 / 测试 / 发布命令、项目结构、发版流程
- [变更记录](CHANGELOG.md)
- [参与贡献](CONTRIBUTING.md)
- [安全说明](SECURITY.md)

## 📄 License

[Mozilla Public License 2.0](LICENSE)（MPL-2.0）
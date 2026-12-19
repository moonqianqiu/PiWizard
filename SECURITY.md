# 安全说明

## 报告安全问题

如果你发现可能被利用的安全问题，请**不要**公开提交 Issue。请通过 GitHub 仓库的 **Security → Report a vulnerability** 私下提交 Security Advisory，并尽量包含：

- 影响的版本与运行环境
- 复现步骤或概念验证
- 可能的影响范围

## 关于凭据存储

PiWizard 只是一个本地 `models.json` 编辑器：

- 明文 `apiKey` 会直接写入你的 `models.json`，这是 pi 支持的存储方式之一；也可以改用 `$ENV_NAME` 或 `!command`。
- PiWizard 不会主动上传 `models.json` 或凭据；只有你在界面中触发「从上游添加」「更新元数据」或「智能填充」时，才会按对应 Provider 的配置访问上游 API；`models.dev` 仅在「智能填充」中手动点击「查找 models.dev」时访问。
- 界面中展示的 API Key 默认打码，但仍建议不要在 Issue、PR 或截图中粘贴真实密钥或未脱敏的 `models.json`。
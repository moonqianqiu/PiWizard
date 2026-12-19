## 变更内容

<!-- 简要说明这个 PR 做了什么、为什么需要它 -->

## 验证方式

- [ ] `dotnet test tests/PiWizard.Tests/PiWizard.Tests.csproj` 通过
- [ ] `dotnet build src/PiWizard/PiWizard.csproj -c Release` 通过
- [ ] 已在本地运行程序验证界面 / 交互改动（如适用）

## 检查清单

- [ ] 保持绿色便携：配置、缓存与快照仍在程序同目录，不写入注册表或 AppData
- [ ] 保持 `models.json` 保真写回：不丢弃未知字段、不随意改变键顺序
- [ ] 涉及用户可见变更时已更新 `CHANGELOG.md`
- [ ] 涉及版本发布时已同步 `src/PiWizard/PiWizard.csproj` 的 `<Version>`
- [ ] 提交内容不包含 API Key 或未脱敏的 `models.json`
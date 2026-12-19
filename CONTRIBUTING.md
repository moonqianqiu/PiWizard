# 参与贡献

感谢你愿意改进 PiWizard！无论是反馈问题、提出建议还是提交代码都很欢迎。

## 开发环境

- Windows 10 / 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- 任意熟悉的编辑器（项目使用 WPF + C#，无需额外工作负载）

## 常用命令

```powershell
# 构建应用
dotnet build src/PiWizard/PiWizard.csproj

# 运行单元测试
dotnet test tests/PiWizard.Tests/PiWizard.Tests.csproj

# 本地发布（框架依赖，产物在 publish/）
dotnet publish src/PiWizard/PiWizard.csproj -c Release -o publish
```

## 项目约定

- **绿色便携**：配置、缓存、快照等所有运行时数据都放在程序所在目录，不写入注册表或 AppData。
- **保真写回**：`models.json` 使用 `JsonNode` 做 DOM 级局部编辑，未修改字段、未知字段与键顺序必须保留。
- **不读 pi 的 settings.json**：网络代理使用 PiWizard 自己的设置。
- **`!command` 不自动执行**：涉及 `apiKey` / `headers` 的解析逻辑必须保持这一点。
- **测试不访问外网**：单元测试只使用本地伪造请求与临时文件，不发送真实上游或 models.dev 请求。
- **源码与产物分离**：`src/PiWizard` 只放源码，`artifacts/` 与 `publish/` 均已忽略。

## 提交 PR

1. 先搜索或创建 Issue，确认改动方向。
2. 从 `main` 拉出分支进行修改，保持改动聚焦。
3. 运行单元测试与 Release 构建。
4. 涉及用户可见变更时同步更新 [CHANGELOG.md](CHANGELOG.md)。
5. 填写 PR 模板中的验证方式与检查清单。

## 发版流程（维护者）

1. 更新 `CHANGELOG.md` 中对应版本的内容。
2. 将 `src/PiWizard/PiWizard.csproj` 的 `<Version>` 改为目标版本号（例如 `0.3.2`）。
3. 提交并推送 `main`。
4. 创建并推送标签：`git tag v0.3.2 && git push origin v0.3.2`。
5. `.github/workflows/release.yml` 会自动构建两类压缩包、生成 `SHA256SUMS.txt`，并从 `CHANGELOG.md` 提取发布说明创建 GitHub Release。

> 标签格式必须为 `vX.Y.Z`，且与 `PiWizard.csproj` 的 `<Version>` 完全一致，否则 Release 工作流会直接失败。
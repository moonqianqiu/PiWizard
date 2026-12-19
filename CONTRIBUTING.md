# 参与贡献

感谢你愿意改进 PiWizard！无论是反馈问题、提出建议还是提交代码都很欢迎。

## 开发环境与命令

需要 Windows 10 / 11 与 [.NET 10 SDK](https://dotnet.microsoft.com/download)。构建、测试、发布命令与项目结构见 [docs/development.md](docs/development.md)。

## 项目约定

- **绿色便携**：配置、缓存、快照等所有运行时数据都放在程序所在目录，不写入注册表或 AppData。
- **保真写回**：`models.json` 使用 `JsonNode` 做 DOM 级局部编辑，未修改字段、未知字段与键顺序必须保留。
- **`!command` 不自动执行**：涉及 `apiKey` / `headers` 的解析逻辑必须保持这一点。
- **测试不访问外网**：单元测试只使用本地伪造请求与临时文件，不发送真实上游或 `models.dev` 请求。
- **源码与产物分离**：`src/PiWizard` 只放源码，`artifacts/` 与 `publish/` 均已忽略。

## 提交 PR

1. 先搜索或创建 Issue，确认改动方向。
2. 从 `main` 拉出分支进行修改，保持改动聚焦。
3. 运行单元测试与 Release 构建。
4. 涉及用户可见变更时同步更新 [CHANGELOG.md](CHANGELOG.md)。
5. 填写 PR 模板中的验证方式与检查清单。

维护者发版步骤见 [docs/development.md](docs/development.md)。
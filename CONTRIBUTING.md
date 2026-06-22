# Contributing

## 中文说明

感谢你改进 Feishu Minutes Hotkey。

### 开发环境

请在 Windows 上开发，并确保已安装 Microsoft Edge WebView2 Runtime。

构建：

```powershell
.\scripts\build.ps1
```

运行本地自检：

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

### 提交要求

- 保持改动聚焦。
- 不要提交企业专属飞书域名、真实会议数据、个人姓名或生成的测试报告。
- 行为或配置变化时同步更新 `README.md`。
- UI 自动化规则要保守，避免用过宽的文本匹配误点历史记录。
- 提交前至少运行 `--self-test`。

### 真实飞书测试

`--live-test` 会创建一条很短的真实录音。只应在允许产生测试录音的账号上运行，并且不要提交生成的报告。

---

## English

Thanks for improving Feishu Minutes Hotkey.

### Development Setup

Develop on Windows with Microsoft Edge WebView2 Runtime installed.

Build:

```powershell
.\scripts\build.ps1
```

Run the local self-test:

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

### Contribution Guidelines

- Keep changes focused.
- Do not commit tenant-specific Feishu domains, real meeting data, personal names, or generated test reports.
- Update `README.md` when behavior or configuration changes.
- Keep UI automation rules conservative. Avoid broad text matching that could click meeting history items.
- Run `--self-test` before submitting.

### Real Feishu Tests

`--live-test` creates a short real recording. Run it only with an account where that is acceptable, and do not commit the generated report.

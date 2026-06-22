# Contributing

Thanks for improving Feishu Minutes Hotkey.

## Development Setup

Use Windows with Microsoft Edge WebView2 Runtime installed.

Build locally:

```powershell
.\scripts\build.ps1
```

Run the local self-test:

```powershell
.\dist\FeishuMinutesHotkey.exe --self-test .\dist\self-test-report.json
```

## Pull Request Guidelines

- Keep changes focused.
- Do not commit tenant-specific URLs, real meeting data, personal names, or generated test reports.
- Update `README.md` when behavior or configuration changes.
- Prefer conservative UI automation rules. Avoid broad text matching that could click meeting history items.
- Run `--self-test` before submitting.

## Real Feishu Tests

`--live-test` creates a short real recording. Run it only with an account where that is acceptable, and do not commit the generated report.

# Security Policy

## Supported Versions

Only the latest source version is maintained.

## Reporting a Vulnerability

Please open a private report or contact the repository maintainer. Do not publish exploit details before maintainers have had time to investigate.

## Security Notes

- The app runs local WebView2 automation against the configured Feishu Minutes page.
- It does not ask for Feishu passwords directly; sign-in happens inside WebView2.
- Login state is stored locally in the WebView2 user data directory.
- Do not run builds or binaries from untrusted sources.
- Review `appsettings.json` before sharing a release package.

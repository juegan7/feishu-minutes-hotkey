# Security Policy

## 中文说明

### 支持版本

只维护最新源码版本。

### 漏洞报告

请通过私密渠道联系仓库维护者，或使用 GitHub 私密安全报告功能。请不要在维护者完成调查前公开漏洞细节。

### 安全说明

- 程序通过本地 WebView2 操作用户已登录的飞书妙记页面。
- 程序不会直接索取飞书密码；登录发生在 WebView2 页面中。
- 登录态保存在本机 WebView2 用户数据目录。
- 不要运行来自不可信来源的构建产物或二进制文件。
- 分享发布包前请检查 `appsettings.json`，避免包含私有飞书域名。

---

## English

### Supported Versions

Only the latest source version is maintained.

### Reporting a Vulnerability

Please contact the repository maintainer privately or use GitHub private vulnerability reporting. Do not publish exploit details before maintainers have had time to investigate.

### Security Notes

- The app runs local WebView2 automation against the user's signed-in Feishu Minutes page.
- It does not ask for Feishu passwords directly; sign-in happens inside WebView2.
- Login state is stored locally in the WebView2 user data directory.
- Do not run builds or binaries from untrusted sources.
- Review `appsettings.json` before sharing a release package to avoid including private Feishu domains.

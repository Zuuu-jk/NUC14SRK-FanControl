# Security and hardware safety

## If the fans behave unexpectedly

Stop the workload. Select **Restore auto** on the panel or tray menu and observe both fan speeds and temperatures. If control does not return to normal, restart Windows. Do not retry fan control until you understand the failure. An idle fan can read zero under firmware control.

## Report a vulnerability

Use **Security → Report a vulnerability** if available. If that option is missing, open a public issue asking for a private reporting channel. Leave technical details out of that public request.

In private, include the affected version or commit, Windows version, model, BIOS, driver version, expected behavior and observed impact. Share only a minimal, redacted example. Never attach credentials, device serial numbers, complete system reports, driver packages or proprietary libraries.

## Trust boundaries

- The desktop panel normally runs as your user. Installing, updating or removing the on-demand Windows service requires administrator approval.
- The service runs with elevated privileges. It accepts specific requests, validates the curve and checks the system, board, BIOS and installed ASUS library before fan control.
- Keep the panel and service from the same build. The embedded service hash checks that pairing. It cannot establish the origin of an untrusted download.
- The service attempts to release control after a missed heartbeat. A blocked driver or an unresponsive system can delay recovery.

For ordinary compatibility reports, see [Contributing](CONTRIBUTING.md).

## 安全与异常反馈

风扇异常时请停止高负载任务，从面板或托盘选择「恢复自动」，观察温度与两路转速。如未恢复正常，请重启 Windows。在原因明确前不要再次接管。固件自动控制下，空闲时可能出现零转速。

安全问题请优先通过仓库 **Security → Report a vulnerability** 私下报告。若入口不可用，请在公开 Issue 中只申请私下联系方式。私下说明版本、系统与驱动配置、复现条件和影响。请先脱敏，勿提交凭据、设备序列号、完整系统报告、驱动包或专有库。

面板通常以当前用户权限运行，按需服务使用更高权限。安装、更新和卸载服务需要管理员确认。请使用同一次构建生成的面板与服务，配对哈希无法证明下载来源可信。心跳中断后服务会尝试释放控制权，驱动阻塞或系统无响应可能造成延迟。

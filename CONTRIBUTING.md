# Contributing

Reports from another 2024 ROG NUC are especially useful. A failed compatibility check is a useful result on its own. You can report it without taking control of the fans.

## Compatibility and bug reports

Please include the following in an issue.

- Release tag or commit, Windows version, system model, board ID, BIOS version and ASUS System Control Interface version.
- The action you took, what you expected and what the panel reported. For a fan session, include its mode, duration, temperatures and both RPM readings before and after **Restore auto**, if already available.
- Whether observations came from physical hardware or a simulation. Keep any performance comparison under the same load and power preset.

Remove serial numbers, user names, full paths and other personal information. Do not upload vendor binaries, complete hardware reports or backup archives. Use [private reporting](SECURITY.md) for vulnerabilities.

## Code changes

1. Follow the [build instructions](README.md#build-and-run) in a clean checkout. The simulated tests run without a NUC.
2. Keep changes focused. Update [the native tests](native/Tests.cpp) for control changes. Include startup, brief temperature spikes, sustained heat and recovery where relevant. Avoid real hardware calls in automated tests.
3. Keep the command set narrow and validate all inputs in the service. For new hardware support, document the exact configuration and how it was checked. Preserve the existing compatibility and recovery checks.
4. Update both languages for user-facing changes. In the pull request, list tests run, known limits and anything still unverified. Leave generated packages and local settings out of the commit.

## 参与贡献

欢迎反馈其他 2024 款 ROG NUC 的兼容性。即使没有通过兼容检查，也可以直接反馈，无需接管风扇。

- 请提供版本或提交号、Windows 版本、整机与主板型号、BIOS 版本和 ASUS System Control Interface 版本。说明操作步骤、预期结果与实际提示。
- 如已有调速记录，可附上模式、时长、温度和「恢复自动」前后的两路转速。请标明实测或模拟。性能对比应使用相同负载和性能档位。
- 请移除用户名、序列号、本机路径等个人信息。不要上传厂商二进制文件、完整硬件报告或备份。漏洞请按[安全说明](SECURITY.md)私下报告。
- 修改控制逻辑时补充模拟测试，自动测试中避免操作真实硬件。新增机型需记录具体配置和验证过程，保留设备、输入及恢复检查。同步更新中英文文案，并在合并请求中说明已测内容、已知限制和待验证事项。

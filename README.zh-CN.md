# <img src="docs/icon.png" width="40" align="center" alt=""> NUC14SRK Fan Control

[English](README.md) · 简体中文 · **v0.1.0-beta.1** · Windows x64

**[直接下载 Windows x64 版（ZIP）](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/NUC14SRK-FanControl-v0.1.0-beta.1-win-x64.zip)** · [SHA-256 校验值](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/SHA256SUMS.txt) · [更新说明](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/tag/v0.1.0-beta.1)

解压后运行 `NUC14SRK-FanControl.exe`，将 `NucFan.exe` 保留在同一文件夹。需要 [.NET 10 桌面运行时 x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) 和[兼容的华硕驱动](#先核对兼容性)。

**2024 款华硕 ROG NUC 与 NUC 14 Performance 的非官方 Windows 双风扇控制工具。** 在一个面板里查看 CPU、GPU 温度和两路转速，切换性能模式，或手动开启限时满转和持续曲线调速。

<img src="docs/panel-zh.png" width="338" alt="双风扇主面板"> <img src="docs/curve-zh.png" width="420" alt="六点温度曲线编辑器">

## 同一台 NUC，为什么能从 2200 转跑到 4000 转？

在我的 ROG NUC 970 上，奥创中心可以切换性能模式，却没有手动曲线。增强模式下，我看到 CPU 风扇最高约 **2200 RPM**。一开 MyASUS 的风扇诊断，转速却能接近 **4000 RPM**。我想知道，既然诊断能让风扇加速，能不能让它停在中间某个速度？

我们在这台机器的华硕诊断库里找到了风扇测试模式和 PWM 输出接口。一次短测中，指令从 **80% → 75% → 70%** 逐级降低，两路转速也跟着下降。于是我们把温度曲线放在 Windows 服务里计算，给两把风扇发送同一档输出，分别检查实际转速。结束时退出测试模式，把调速权交还固件。

**[阅读工作原理、实测过程和源码导读](docs/how-it-works.zh-CN.md)** · [查看缓启动与恢复记录](docs/measurements.md)

以上是单台机器的观察。2200 RPM 是当时的读数，不能据此推断所有机器的转速上限。程序不改写 BIOS 或 CPU 功耗限制。

## 这一代有哪些机型

| 产品型号 | 处理器 | 独立显卡 | 销售形式 | 验证状态 |
| --- | --- | --- | --- | --- |
| ROG NUC 760 | Core Ultra 7 155H | RTX 4060 | 整机 | 待实测 |
| ROG NUC 970 | Core Ultra 9 185H | RTX 4070 | 整机 | 一台机器已短测 |
| NUC 14 Performance 760 | Core Ultra 7 155H | RTX 4060 | 准系统 | 待实测 |
| NUC 14 Performance 970 | Core Ultra 9 185H | RTX 4070 | 准系统 | 待实测 |

华硕的 [ROG NUC 资料](https://rog.asus.com.cn/support/faq/1053270/) 和 [NUC 14 Performance 技术规格](https://dlcdnets.asus.com.cn/pub/ASUS/NUC/NUC_14_Performance/E25457_NUC_14_Performance_NUC14SRK_Kit_TPS_EM_V4_WEB.pdf?model=NUC14SRK) 均列有 `NUC14SRK`。表中列出的是同代机型。不同机型可能使用不同固件，须逐一验证调速与恢复行为。

> **实验性硬件控制。** 服务借用华硕诊断模式控制风扇，长期持续运行的可靠性仍需验证。首次使用时请留意温度和转速，避免同时运行 MyASUS 风扇诊断或其他调速软件。点击「恢复自动」可交还控制权。关闭面板只会收起到托盘。

## 先核对兼容性

当前服务只适配以下配置。即使商品型号相同，固件或驱动不同也可能无法使用。

| 项目 | 参考机器配置 |
| --- | --- |
| 整机 / 主板 | `NUC14SRK` / `NUC14SRB` |
| BIOS | `SRMTL357.0049.2026.0727.2101` |
| ASUS System Control Interface v3 | `3.1.75.0`，驱动路径和库文件哈希均须匹配 |
| GPU 温度 | 带 NVML 的 NVIDIA 显卡驱动 |

### 缺少 AsusWinIO64.dll 怎么办？

**源码和 Windows 下载包均不含华硕的 `AsusWinIO64.dll`、`AsusSAIO.sys` 或 NVIDIA 驱动。** 风扇服务只从 Windows 驱动存储区（DriverStore）加载经过校验的华硕诊断库。使用时无需打开 MyASUS。

1. 在「设备管理器 → 系统设备」中找到 **ASUS System Control Interface v3**，打开「属性 → 驱动程序」查看版本。
2. 如果缺少驱动，按[华硕官方安装指南](https://www.asus.com.cn/support/faq/1039718/)从对应机型的支持页安装驱动并重启。如需使用原厂诊断，可在 Microsoft Store 搜索并安装 **MyASUS（华硕管家）**。只安装应用无法保证驱动和诊断库匹配。
3. 重新打开面板。若显示「驱动不兼容」，请[反馈机型、BIOS 和驱动版本](CONTRIBUTING.md)。本版会核对 `AsusSAIO.sys` 的注册路径以及 DLL 的大小、SHA-256 和所需接口。请勿替换系统文件或上传 DLL。

[AsusFanControl](https://github.com/Karmel0x/AsusFanControl#compatibility) 和 [FanControl++](https://github.com/Legend0fHell/FanControlPP#disclaimer) 在各自的 README 中注明附带了同名 DLL，供了解不同项目的打包方式。**本程序不会加载复制到 EXE 旁的 DLL。**

## 构建与运行

**从旧版升级时，请按发布日期选择最新版本。** NUC14SRK Fan Control 从 `v0.1.0-beta.1` 开始独立编号。若正在接管风扇，请先点「恢复自动」。更新前请关闭旧版「开机自启」，从托盘菜单选择「退出」。新版会读取原有曲线、语言和时长。如需自启，请在新面板中重新开启。

直接使用请[下载 Windows x64 压缩包](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/NUC14SRK-FanControl-v0.1.0-beta.1-win-x64.zip)，解压后从第 2 步开始。程序未签名，请核对 [SHA-256 校验值](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/SHA256SUMS.txt)。

1. 准备支持 C++17 的 MSVC、Windows SDK 和 [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。在 **Visual Studio x64 开发者 PowerShell** 中进入仓库根目录，运行 `./build-local.ps1`。脚本会编译服务、执行模拟测试，再把服务的哈希值写入配套面板。构建无需管理员权限，也不会操作风扇。
2. 将同一版本的 `NUC14SRK-FanControl.exe` 和 `NucFan.exe` 放在同一目录。本地构建会将两者放入 `package/`。面板需要 [Windows x64 版 .NET Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)。
3. 用普通用户权限启动 **NUC14SRK-FanControl.exe**。可在右下角切换语言。在面板内安装或更新按需风扇服务时，Windows 会请求管理员确认。
4. 接管前请核对读数，破折号代表传感器数据不可用。首次使用时请先确认「恢复自动」有效，再考虑收起到托盘运行。

## 调速与性能模式

| 面板选项 | 操作与效果 |
| --- | --- |
| **双风扇满转** | 可选 **15 秒、1 分钟或 5 分钟**。倒计时包含加速阶段。 |
| **曲线接管** | 拖动节点后点击「开始接管」。持续运行到手动结束或发生中断，收起到托盘后仍会调速。 |
| **恢复自动** | 接管期间可在面板或托盘菜单提前结束。 |
| **静音 / 平衡 / 增强** | 点击时请求切换华硕性能档位与 Windows 电源模式。能读取奥创中心选择时，高亮跟随其变化。高亮无法证明固件实际执行了该档位。 |
| **开机自启** | 登录后在托盘启动。每次启动程序都需要手动开启风扇接管。 |

### 曲线如何调节两把风扇

| CPU 温度 | 40°C | 55°C | 65°C | 75°C | 85°C | 100°C |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 默认风扇输出 | 60% | 65% | 75% | 90% | 95% | 100% |

GPU 在 75°C 及以下沿用同一条曲线，之后单独升到 85°C 满转。程序取 CPU、GPU 中较高的散热需求，同时调节两把风扇。百分比表示 PWM 占空比，两把风扇各自的实际转速可以不同。

两种模式在普通温度下的设计目标都是约 2～3 秒逐渐提速。温度较低时，启动后的前 2.5 秒内可以短暂使用最低 35% 的占空比。CPU 达到 90°C 或 GPU 达到 80°C 时跳过缓启动。限时满转在温度不可用时也会直接请求满转。稳定调速的曲线设置仍在 60%～100% 范围内。实际加速过程取决于接管前的转速、温度和驱动响应。

曲线模式会平滑短时温度尖峰，保护逻辑仍使用原始温度。**CPU 达到 100°C 或 GPU 达到 85°C** 时直接请求满转。**CPU 达到 102°C 或 GPU 达到 88°C** 时退出曲线接管并尝试交还固件控制。这些是程序本身的阈值，程序不会改写 BIOS 或 CPU 功耗限制。

## 恢复自动与卸载

锁屏、休眠、注销、关机、面板心跳中断或控制所需读数异常时，服务会尝试释放风扇。结束后请观察两路转速。如果怀疑未能恢复自动，请停止高负载任务，重试「恢复自动」。若问题持续，请重启电脑。

卸载前先关闭「开机自启」，恢复自动控制，然后在托盘菜单选择「退出」。等待服务停止后，在程序目录以管理员权限打开 PowerShell，运行以下命令。

```powershell
Start-Process -FilePath .\NucFan.exe -ArgumentList '--remove' -Wait
```

## 验证范围

[一台 ROG NUC 970 的短测](docs/measurements.md)记录了渐进提速、短时温升抑制、手动停止和到时恢复。[原生测试](native/Tests.cpp)使用模拟时钟和传感器，模拟运行时长不能证明硬件长期运行的可靠性。本次测试版的加速表现、故障恢复和其他机器兼容性仍需独立验证。

[参与贡献](CONTRIBUTING.md) · [安全问题反馈](SECURITY.md) · [控制算法](native/Curve.h) · [Windows 服务](native/NucFan.cpp)

## 来源与许可

修改日期为 2026 年 12 月 31 日。华硕 ATKACPI 接口及性能档位映射沿用 [seerge/G-Helper v0.295](https://github.com/seerge/g-helper/tree/a3c3ccae51f005d92d8d4ee161e6661ab511274d)。本项目新增 NUC 专用面板、本机风扇服务和双风扇调速策略，独立于华硕及 G-Helper 上游项目。

项目按 [GNU GPL v3](LICENSE) 分发。本项目新增代码采用 GPL-3.0-or-later 许可。

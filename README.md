# <img src="docs/icon.png" width="40" align="center" alt=""> NUC14SRK Fan Control

English · [简体中文](README.zh-CN.md) · **v0.1.0-beta.1** · Windows x64

**[Download for Windows x64 (ZIP)](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/NUC14SRK-FanControl-v0.1.0-beta.1-win-x64.zip)** · [SHA-256](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/SHA256SUMS.txt) · [Release notes](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/tag/v0.1.0-beta.1)

Extract the ZIP and run `NUC14SRK-FanControl.exe`. Keep `NucFan.exe` in the same folder. Requires [.NET 10 Desktop Runtime x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and a [compatible ASUS driver](#check-compatibility-first).

**Unofficial Windows dual-fan control for the 2024 ASUS ROG NUC and NUC 14 Performance.** Monitor CPU and GPU temperatures and both fan speeds, switch performance presets, or start a timed boost or continuous fan curve.

<img src="docs/panel-en.png" width="338" alt="Dual fan panel"> <img src="docs/curve-en.png" width="420" alt="Six-point fan curve editor">

## How did the same NUC go from 2,200 to 4,000 RPM?

On my ROG NUC 970, Armoury Crate offered performance presets but no manual fan curve. The highest CPU fan speed I saw in Turbo was about **2,200 RPM**. Then I ran the MyASUS fan diagnostic and saw nearly **4,000 RPM**. That raised a question. If diagnostics could speed the fans up, could we also make them run somewhere in between?

We found controls for fan test mode and PWM duty in the ASUS diagnostics library on this machine. During one short test, both fan speeds fell as we stepped the command down from **80% → 75% → 70%**. That gave us a way to run a temperature curve in a Windows service. It sends both fans the same duty command, checks each RPM separately and exits test mode to hand control back to firmware.

**[How it works, with measurements and source links](docs/how-it-works.md)** · [Startup and handoff data](docs/measurements.md)

These observations come from one machine. The 2,200 RPM reading does not establish a model-wide limit. The app leaves BIOS settings and CPU power limits untouched.

## The NUC14SRK family

| Model | Processor | Laptop GPU | Configuration | Hardware evidence |
| --- | --- | --- | --- | --- |
| ROG NUC 760 | Core Ultra 7 155H | RTX 4060 | Mini PC | Unverified |
| ROG NUC 970 | Core Ultra 9 185H | RTX 4070 | Mini PC | Short tests on one unit |
| NUC 14 Performance 760 | Core Ultra 7 155H | RTX 4060 | Barebones kit | Unverified |
| NUC 14 Performance 970 | Core Ultra 9 185H | RTX 4070 | Barebones kit | Unverified |

ASUS identifies the [ROG NUC](https://rog.asus.com.cn/support/faq/1053270/) and the [NUC 14 Performance kit](https://dlcdnets.asus.com/pub/ASUS/NUC/NUC_14_Performance/E23494_NUC_14_Performance_NUC14SRK_Kit_EM_WEB.pdf?model=NUC14SRK) as `NUC14SRK`. Shared platform identifiers do not guarantee identical firmware behavior. Only the listed 970 configuration has hardware results.

> **Experimental hardware control.** The service uses an ASUS diagnostic mode for fan control. Continuous use of that mode is unverified. Keep the first run supervised and avoid concurrent MyASUS fan diagnostics or other fan controllers. **Restore auto** returns control to the firmware. Closing the panel only hides it.

## Check compatibility first

The service targets one specific configuration. A matching retail model alone is insufficient.

| Component | Reference system |
| --- | --- |
| System / board | `NUC14SRK` / `NUC14SRB` |
| BIOS | `SRMTL357.0049.2026.0727.2101` |
| ASUS System Control Interface v3 | `3.1.75.0` with the expected driver path and library hash |
| GPU temperature | NVIDIA driver with NVML |

### Where do I get AsusWinIO64.dll?

**The source repository and Windows ZIP omit ASUS `AsusWinIO64.dll`, `AsusSAIO.sys` and NVIDIA drivers.** The fan service loads the ASUS diagnostics library only from the Windows DriverStore after verification. You can leave MyASUS closed.

1. In **Device Manager → System devices**, open **ASUS System Control Interface v3 → Properties → Driver** to check the version.
2. If the driver is missing, follow the [ASUS installation guide](https://www.asus.com/support/faq/1039718/) to install the driver for your exact model and restart. For ASUS diagnostics, you can also install **MyASUS** from Microsoft Store. Installing the app alone does not guarantee a matching driver and library.
3. Reopen the panel. If it displays **Check ASUS driver**, [report your model, BIOS and driver version](CONTRIBUTING.md). This release checks the registered `AsusSAIO.sys` path, DLL size, SHA-256 and required exports. Please keep system files intact and leave DLLs out of reports.

For comparison, [AsusFanControl](https://github.com/Karmel0x/AsusFanControl#compatibility) and [FanControl++](https://github.com/Legend0fHell/FanControlPP#disclaimer) both document bundling a DLL with the same name. **This app ignores DLLs copied next to the EXE.**

## Build and run

**Upgrading?** NUC14SRK Fan Control starts its own version sequence at `v0.1.0-beta.1`. Choose the newest release by publication date. Select **Restore auto** if fan control is active. Disable **Auto-start** in the previous build and choose **Exit** from the tray. The new panel reads your saved curve, language and duration. Re-enable auto-start in the new panel if desired.

For the prebuilt beta, [download the Windows x64 ZIP](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/NUC14SRK-FanControl-v0.1.0-beta.1-win-x64.zip), extract it and continue with step 2. The binaries are unsigned. Compare the ZIP with the [published SHA-256 checksum](https://github.com/Zuuu-jk/NUC14SRK-FanControl/releases/download/v0.1.0-beta.1/SHA256SUMS.txt).

1. Install MSVC with C++17 support, the Windows SDK and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). In an **x64 Developer PowerShell for Visual Studio**, run `./build-local.ps1` from the repository root. The script builds the service, runs simulated tests and packages the panel with the matching service hash. It requires no administrator privileges or fan access.
2. Keep `NUC14SRK-FanControl.exe` and `NucFan.exe` from the same release together in one folder. Local builds place both files in `package/`. The panel uses the [Windows x64 .NET Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
3. Launch **NUC14SRK-FanControl.exe** as your regular user. Click **English** at the bottom right if the panel opens in Chinese. Install or update the on-demand fan service from the panel. Windows requests administrator approval for that step.
4. Check the readings before starting. A dash means a sensor is unavailable. Confirm that **Restore auto** works before leaving the panel in the tray.

## Choose how to cool the system

| Control | Behavior |
| --- | --- |
| **Full speed** | Runs both fans for **15 seconds, 1 minute or 5 minutes**. The timer includes the ramp. |
| **Fan curve** | Drag the points, then choose **Start control**. Runs until stopped or interrupted, including in the tray. |
| **Restore auto** | Available on the panel and the tray menu during control. Cancels the session early. |
| **Silent / Balanced / Turbo** | Requests an ASUS preset and Windows power mode on click. The highlight follows Armoury Crate selections where available. It cannot confirm the firmware's active mode. |
| **Auto-start** | Opens the tray app at sign-in. Fan control always requires a manual start. |

### How the curve works

| CPU temperature | 40°C | 55°C | 65°C | 75°C | 85°C | 100°C |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Default fan duty | 60% | 65% | 75% | 90% | 95% | 100% |

The GPU follows the same curve through 75°C and reaches full output at 85°C. The higher cooling demand drives both fans. A duty percentage is a PWM command. Each fan's measured RPM can differ.

Both modes aim for a 2–3 second startup ramp. At low temperatures the controller can briefly request as little as 35% duty during the first 2.5 seconds. At CPU ≥90°C or GPU ≥80°C the controller bypasses the startup ramp. Timed boost also goes directly to full output when a temperature is unavailable. Steady curve settings stay within 60–100%. Initial speed, temperature and driver latency affect the actual ramp.

Curve control smooths brief temperature spikes. Raw readings still trigger full output at **CPU 100°C or GPU 85°C**. At **CPU 102°C or GPU 88°C** the curve stops and the service attempts to return control to firmware. These are application thresholds. The app leaves BIOS settings and CPU power limits untouched.

## Recovery and removal

On lock, sleep, sign-out, shutdown, lost panel heartbeat or an invalid control reading, the service attempts to release the fans. Watch both RPM readings after stopping. If automatic control appears stuck, stop the workload, retry **Restore auto** and restart the computer if the problem persists.

To uninstall, disable **Auto-start**, restore automatic control, then choose **Exit** from the tray. Once the service has stopped, run the following in an elevated PowerShell from the package directory.

```powershell
Start-Process -FilePath .\NucFan.exe -ArgumentList '--remove' -Wait
```

## Evidence and scope

[Short tests on one ROG NUC 970](docs/measurements.md) recorded gradual startup, suppression of a brief CPU temperature spike and successful manual and timed handoffs. The [native tests](native/Tests.cpp) use a simulated clock and sensors. Simulated hours do not establish long-term hardware reliability. This beta needs independent verification of ramp behavior, fault recovery and compatibility.

[Contributing](CONTRIBUTING.md) · [Security and reporting](SECURITY.md) · [Control algorithm](native/Curve.h) · [Windows service](native/NucFan.cpp)

## Credits and license

Modified on 2026-12-31. The ASUS ATKACPI interface and performance-mode mappings derive from [seerge/G-Helper v0.295](https://github.com/seerge/g-helper/tree/a3c3ccae51f005d92d8d4ee161e6661ab511274d). This variant adds a dedicated NUC panel, local fan service and dual-fan control policy. It is independent of ASUS and the upstream G-Helper project.

Distributed under [GNU GPL v3](LICENSE). New code in this project is licensed under GPL-3.0-or-later.

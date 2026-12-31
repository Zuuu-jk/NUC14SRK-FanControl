# From a MyASUS fan test to a custom temperature curve

[Back to the README](../README.md) · [简体中文](how-it-works.zh-CN.md) · [Startup and handoff measurements](measurements.md)

## The clue

On this 2024 ROG NUC 970, Armoury Crate offered Silent, Balanced and Turbo without a manual fan curve. The highest CPU fan speed I saw in Turbo was about 2,200 RPM. When I opened MyASUS and ran the fan test under System Diagnosis, the same fan briefly approached 4,000 RPM.

[Question 3 in the ASUS cooling FAQ](https://www.asus.com/support/faq/1015064/) describes how a short MyASUS test on a gaming laptop can reach a higher fan speed than its everyday cooling policy allows. That gave us a lead to investigate on the NUC. ASUS does not specify this NUC's RPM limit or the internal MyASUS call sequence in that answer.

We wanted to answer two questions. Could a Windows app take control temporarily and then give it back to firmware? Would the fans respond to commands somewhere between automatic operation and full speed?

## Two experiments

**First, take control and give it back.** An early prototype ran a 10-second boost. The ASUS library reported a peak of **3,878 RPM** on the CPU fan and **4,195 RPM** on the GPU fan. The peaks occurred at different sample times. Both fans slowed down after the test. The shortest boost in the current release is 15 seconds.

**Next, try intermediate settings.** These samples come from one early curve run, in time order. The panel read the tachometers through ATKACPI in steps of 100 RPM.

| Elapsed time | Duty command to both fans | CPU fan | GPU fan |
| ---: | ---: | ---: | ---: |
| 6.392 s | 80% | 3200 RPM | 3400 RPM |
| 8.481 s | 75% | 3000 RPM | 3200 RPM |
| 11.021 s | 70% | 2900 RPM | 3100 RPM |
| 12.749 s | Control released | 1600 RPM | 1700 RPM |

Both fans slowed as we stepped the command down. They also spun at different speeds on the same command. That response made a custom curve possible. The percentages are software requests for pulse-width modulation (PWM) duty. We did not measure the electrical waveform, and these samples cannot predict the duty needed for an arbitrary RPM.

## Who controls the fans?

**Firmware handles normal cooling.** The panel requests an ASUS performance preset via ATKACPI and a Windows power mode. It can read the Armoury Crate selection to highlight the matching preset. When you open the panel just to see readings, the service monitors temperature and leaves fan test mode alone.

**Full speed and Start control request an override.** The panel runs as a regular user. An on-demand Windows service talks to the ASUS diagnostics library installed on the machine. You can leave MyASUS closed. Avoid running its fan diagnostic or a second fan controller during an override.

```mermaid
flowchart TD
    UI["Windows panel"] -->|"Mode, curve and heartbeat"| S["On-demand fan service"]
    CPU["CPU temperature via ASUS"] --> S
    GPU["GPU temperature via NVIDIA NVML"] --> S
    S -->|"Same duty, two writes"| D["ASUS diagnostics library and driver"]
    D --> F["CPU and GPU fans"]
    F -->|"Separate RPM feedback"| S
    S -->|"Exit fan test mode"| BIOS["Firmware resumes control"]
```

| Stage | What the service does | Source |
| --- | --- | --- |
| Check compatibility | Checks the system, board, BIOS, driver path and diagnostics library. It loads only the matching `AsusWinIO64.dll` from the Windows DriverStore. | [Compatibility checks](../native/NucFan.cpp#L45-L110) |
| Prepare | Checks for two fans, an idle test mode and a live panel heartbeat, then samples initial RPM. Curve mode also requires both temperatures. | [Request handling](../native/NucFan.cpp#L409-L464) |
| Adjust duty | Enters test mode with `HealthyTable_SetFanTestMode`. When duty changes, it calls `Set_FanPwmDuty` for channels 0 and 1. Both writes must succeed. | [Paired writes](../native/NucFan.cpp#L203-L211) · [Curve loop](../native/NucFan.cpp#L345-L395) |
| Check response | Reads each fan via `ProArt_Read_Fan`. The panel separately reads RPM via ATKACPI. Sample timing and resolution can differ. | [Service readings](../native/NucFan.cpp#L146-L174) · [Panel readings](../nuc/Hardware.cs#L32-L99) |
| Hand back | Requests an exit from test mode and checks `HealthyTable_GetFanTestMode`. The service clears its ownership flag only after a successful call and a mode reading of 0. | [Recovery and confirmation](../native/NucFan.cpp#L185-L200) |

The library takes a one-byte duty value. The service rounds the requested percentage times 255 divided by 100 to the nearest integer. For example, 60% maps to 153 and 100% to 255. **Restore auto exits test mode. It never sends a 0% fan command.**

## How two temperatures become one command

The controller interpolates between six points, calculates the cooling demand for each chip and chooses the higher percentage. The GPU follows the same curve through 75°C, then follows its own line to full duty at 85°C.

Take the default curve with an **85°C CPU** and an **83°C GPU**. The CPU requests **95%**. The slightly cooler GPU requests **98%** because it is closer to its full-duty point. Both fans get a target of **98%**. RPM helps estimate a starting duty and check the response. This version does not hold either fan at a precise RPM.

[Curve interpolation and duty conversion](../native/Curve.h#L4-L48) · [Startup and regulation](../native/Curve.h#L52-L137)

### Why a brief temperature spike may leave fan duty unchanged

The controller estimates a starting point from the faster fan just before takeover. Under normal conditions it ramps the command over about 2.5 seconds after entering test mode. Service startup and mechanical acceleration take time too. In a [later 15-second boost](measurements.md), the panel recorded 4000 and 4100 RPM at 6.462 seconds after the click.

During curve control the service smooths the target, waits for a rise to persist and limits how fast duty changes. It waits longer before easing off. The difference between the curve target and the command that reached the library is visible in this run.

| Elapsed time | CPU | Curve target | Duty sent | CPU / GPU fan speeds |
| ---: | ---: | ---: | ---: | ---: |
| 5.794 s | 59°C | 69% | 69% | 2900 / 2900 RPM |
| 6.679 s | 72°C | 86% | **69%** | 2900 / 3000 RPM |
| 7.757 s | 72°C | 86% | **69%** | 3000 / 3000 RPM |
| 8.442 s | 62°C | 72% | 72% | 3000 / 3000 RPM |

The brief rise to 72°C produced an 86% target. The command held at 69% through the spike and moved to just 72% once the temperature fell. The trace captured the temperature change without recording which application caused it.

## Heat and fault handling

Curve mode checks the **raw temperatures** for the following conditions. The handoff rule takes priority when several conditions apply.

| Either condition | Curve mode response |
| --- | --- |
| CPU reaches 90°C or GPU reaches 80°C | Skip the startup ramp and respond promptly to rising demand |
| CPU reaches 100°C or GPU reaches 85°C | Request full duty on both fans |
| CPU reaches 102°C, GPU reaches 88°C or a required temperature becomes invalid | Decline to start or end curve control and attempt a handoff if active |

[Timed boost](../native/NucFan.cpp#L219-L270) has separate rules. The 15, 60 or 300 seconds include the ramp. If a temperature is unavailable, the service skips the ramp and requests full duty immediately. It checks that both fans spin up and exits at the deadline. Curve control has no countdown.

During curve control the service watches the slower of the two fans. If its speed stays too low for the current duty, the controller can request full duty or end the override, depending on the severity. This keeps one healthy fan from masking a problem with the other.

Hiding the panel keeps an active session running. Manual stop, app exit, screen lock, suspend or about 5.5 seconds without a panel heartbeat trigger an attempt to restore automatic control. The service tries up to five times. If the panel cannot confirm recovery, check both speeds and follow the [recovery instructions](../README.md#recovery-and-removal).

These software thresholds tell us nothing about the exact BIOS throttling point. The app leaves CPU power limits untouched. Short tests on one unit cannot establish long-term reliability, performance gains or noise reduction. To share results from another unit, see the [reporting guide](../CONTRIBUTING.md). Include the relevant model and version details and omit serial numbers, user names and personal paths.

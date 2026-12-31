# ROG NUC 970 · Startup and handoff

Short observations from one 2024 ROG NUC 970 with BIOS `SRMTL357.0049.2026.0727.2101` and ASUS System Control Interface v3 `3.1.75.0`. The instrumented panel used the same service binary as v0.296.0-beta.1. No workload benchmark or sound meter was used.

The timestamps below are seconds after each request, including service startup. Samples from the control loop and the ATK tachometers arrive at different times. RPM is shown to the nearest reported 100 RPM. The timer starts inside the service when control begins.

## Recommended curve

| Time (s) | CPU (°C) | Raw target | Command | CPU fan (RPM) | GPU fan (RPM) |
| ---: | ---: | ---: | ---: | ---: | ---: |
| 2.439 | 64 | 74% | 35% | 0 | 0 |
| 3.092 | 61 | 71% | 41% | 1300 | 1300 |
| 4.453 | 59 | 69% | 65% | 2100 | 2100 |
| 5.794 | 59 | 69% | 69% | 2900 | 2900 |
| 6.679 | 72 | 86% | 69% | 2900 | 3000 |
| 7.757 | 72 | 86% | 69% | 3000 | 3000 |
| 8.442 | 62 | 72% | 72% | 3000 | 3000 |

A brief increase from 59 to 72°C raised the target from 69 to 86%. The command stayed at 69% until the following cooler sample. Manual stop returned control to firmware. The next observed speeds were falling, reaching 2700 and 2800 RPM at 10.453 s.

## Timed full speed · 15 seconds

| Time (s) | CPU fan (RPM) | GPU fan (RPM) |
| ---: | ---: | ---: |
| 1.988 | 300 | 400 |
| 2.441 | 900 | 1000 |
| 3.105 | 1600 | 1600 |
| 3.993 | 2500 | 2600 |
| 4.442 | 3000 | 3000 |
| 5.562 | 3700 | 3700 |
| 6.462 | 4000 | 4100 |
| 17.777 | 3900 | 4000 |
| 19.804 | 2500 | 2500 |

The service requested full duty after a nominal 2.5 s ramp. Physical speed can take longer to settle. Both the manual and timed handoff reported a successful reset, mode 0, no outstanding ownership and error code 0.

## Limitations

This sample does not establish lifetime, a reliable minimum starting duty for every fan, performance gains, noise reduction, or compatibility with other units. High temperatures and fault scenarios are covered by [simulations](../native/Tests.cpp), not induced on the test machine. The 35% transient floor is not a selectable sustained setting.

## 中文摘要

一台 ROG NUC 970 的短测中，持续曲线接管时两把风扇由停转逐步升至约 2900 RPM。当 CPU 从 59°C 短暂升至 72°C 时，目标从 69% 升至 86%，实际指令保持在 69%。15 秒满转测试中两把风扇逐步升至约 4000 和 4100 RPM。两次结束后均收到恢复确认，接管标志清零，转速下降。时间从发出请求起算，包含服务初始化。未测量噪声或跑分，未在其他机器上验证。

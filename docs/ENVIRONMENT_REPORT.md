# Alking Duo: Environment report

Date: 2026-12-11. Machine: the development PC of the owner. Every value below was read from the machine during this session. Items marked **not found** were checked and are absent.

## Windows

| Item | Value | Evidence |
|---|---|---|
| Edition / build | Windows 11 Pro, 10.0.26300 | `systeminfo` |
| Windows SDK | Only `Windows Kits\10\UnionMetadata\Facade\Windows.WinMD` (174 KB). **Not found:** `Windows Kits\10\Include`, `References`, and the SDK registry root `Installed Roots` that CsWinRT's generator checks. | filesystem |
| WDK (driver kit) | **Not installed.** No `Include\` folder, so `iddcx.h` is absent. | filesystem |
| GPU | Intel(R) UHD Graphics 605, driver 31.0.101.2121 | `Win32_VideoController` |
| CPU | Intel(R) Pentium(R) Silver N5030 @ 1.10 GHz, 4 cores | `Win32_Processor` |
| Memory | 7.8 GB | `Win32_ComputerSystem` |
| Display | `\\.\DISPLAY1`, primary, 1536x864 as reported by a process that is not DPI-aware (physical resolution not checked) | Probe A output |

## .NET and Node

| Item | Value |
|---|---|
| .NET SDK | 10.0.404 |
| Runtimes | Microsoft.NETCore.App 10.0.15, Microsoft.AspNetCore.App 10.0.15, Microsoft.WindowsDesktop.App 10.0.15 |
| Target framework used | `net10.0-windows10.0.19041.0` (builds: yes) |
| Node.js / npm | v24.19.0 / 11.17.0 (AGENTS.md asks for Node 20–24: OK) |
| Network to package feeds | nuget.org and npm registry reachable (HTTP 200) |

## Build results in this environment

| Project | Build | Run |
|---|---|---|
| `prototypes/probe` (Release) | PASS, 0 warnings | PASS, see Probe A results in `PHASE0_AUDIT.md` |
| `prototypes/wgc-probe` (Release) | PASS, 0 warnings | **FAIL at runtime**: `CreateForMonitor` returns `S_OK` with a null pointer. No capture was produced. |

## Consequences

- Windows SDK headers are absent, so any native C++ or driver work needs the SDK and WDK installed first. Managed C# projection works through NuGet packages and the SDK metadata file alone.
- Hardware H.264 encoding: the Intel Quick Sync MFT is **enumerated**. It has **not** been activated or fed frames, so its usability is unproven.

# IddCx driver ↔ Windows Agent: IPC design record

Status: **OPEN — proposal only, not decided.** Deferred to Phase 3 (Extend). Nothing here is implemented.

## Context

- The IddCx driver (UMDF, separate signed package) receives the virtual monitor's frames through its swap chain.
- The Windows Agent (user-mode app) must encode and stream those frames. Mirror (Phase 2) must work even when the driver is missing or broken (see `docs/PHASE0_AUDIT.md` §3 and §5).
- The driver cannot be built or installed on the current machine: the WDK is not installed (`docs/ENVIRONMENT_REPORT.md`).

## Options

| Option | Frame path | Pros | Cons |
|---|---|---|---|
| A. Shared D3D11 texture via NT handle (`IDXGIResource1::CreateSharedHandle`) | Driver → handle → Agent opens texture on the same adapter | Zero CPU copy (audit R7) | Needs both sides on the same GPU/adapter; handle lifetime and security to design |
| B. Named pipe carrying raw frames | Driver → pipe → Agent | Simple to debug | Copies every frame through CPU; too costly on the N5030 |
| C. Control channel only (named pipe, JSON/binary commands), frames via A | Pipe = control, texture = data | Clear split | Two channels to keep in sync |

## Recommendation (not yet accepted)

Option C: a named pipe for control (mode, resolution, start/stop, health) and a shared D3D11 texture for frames. Frames never go through the CPU.

## Open questions (must be answered before Phase 3)

1. Driver runs in UMDF (user-mode, possibly in a driver host process). Confirm that a shared NT handle can be opened across that boundary on Windows 11.
2. Session 0 isolation: the Agent runs in the user session; the driver runs in the driver host. Confirm which session each runs in and whether the named pipe ACL allows only the Agent's user.
3. Lifetime: what happens on driver unload, monitor disconnect, and iPad disconnect? No ghost monitor after disconnect (audit acceptance criterion, Extend row).
4. Security: pipe ACL, no unauthenticated local writer.

## Verification plan

Build the IddCx sample unsigned on a machine with the WDK, install it in a test VM, and confirm the monitor appears (audit Prototype C). Only then choose between A and C. Until that runs, this record stays OPEN.

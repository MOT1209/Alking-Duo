# Decision log

Each entry: status, date, and what it changes. Open items are listed as they stand in `docs/PHASE0_AUDIT.md`.

| ID | Decision | Status | Notes |
|---|---|---|---|
| D1 | Repository: Alking Duo is its own Git repository (`MOT1209/Alking-Duo`), not part of `mein-wep` | **Resolved** (2026-12-11) | `main` pushed at `f793485`. |
| D2 | Driver signing: is there a Partner Center / Hardware Dev Center account? | **Open** | Without it Extend is development-only. |
| D3 | Test hardware: which iPad model and iPadOS version? Is a Windows machine with a discrete GPU available? | **Open** | Current machine: Pentium Silver N5030, Intel UHD 605, no iPad. |
| D4 | WebRTC approach: native libwebrtc wrapper or a lighter custom RTP path | **Open** | Phase 2 concern. |
| D5 | Frame path and IPC for Extend (`docs/Architecture/IDDCX_IPC_DESIGN.md`) | **Open** | Needs WDK and a test VM first. |
| D6 | WGC probe: capture via `IGraphicsCaptureItemInterop.CreateForMonitor` | **Open — blocked** | Returns `S_OK` with a null item on this machine (`prototypes/wgc-probe`). Cause not found. Not committed. |

## Rules for entries

- Record what was decided and why, not only the outcome.
- A decision made by the owner is marked with the date. An assumption is marked as an assumption.

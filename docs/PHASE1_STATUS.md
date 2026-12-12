# Phase 1 status

Branch: `feature/phase0-corrections-phase1-foundation`. Last pushed commit: `caf819c`.
Verified on this machine: Windows 11 Pro 10.0.26300, .NET SDK 10.0.404, Node 24.19.0.

## Done

| Item | Evidence |
|---|---|
| Pairing logic (single-use 6-digit code, 2-minute expiry, per-client and global rate limits, 15-minute lockout, hashed device tokens, immediate revocation) | `src/AlkingDuo.Pairing/PairingService.cs`; `dotnet test`: 15 of 15 passed |

## Not done

| Item | Why it is not done |
|---|---|
| Persistence of devices and tokens (SQLite, DPAPI) | Needs a decision on DPAPI scope (per user or per machine). Currently in memory only. |
| Windows Agent (WPF, Generic Host, Kestrel HTTPS) | Not started. Large; builds take about 5 minutes on this machine. |
| iPad web app (React, TypeScript, Vite) | Not started. |
| mDNS discovery and QR pairing code | Not started. License of the candidate mDNS library not checked. |
| WSS / WebSocket protocol | Not started. |
| Real device tests | Not possible here: no iPad in this environment. |

## Phase 0 items still open

- Decision D2: driver signing account.
- Decision D3: test iPad model and iPadOS version.
- Decision D4: WebRTC approach.
- Decision D5: frame path and IPC (`docs/Architecture/IDDCX_IPC_DESIGN.md`).
- WGC capture (`prototypes/wgc-probe`) returns a null item from `CreateForMonitor` with `S_OK`. Cause not found. Changes are not committed.

## Not touched

- `main` (still `f793485`).
- `research/webrtc-media-engine` (not mine).
- Untracked: `research/`, `Alkng-Duo-Audit-Report.html`.

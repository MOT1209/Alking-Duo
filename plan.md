# Repair plan — remaining work

Status on 2026-12-13, branch `fix/gate-b-c-repair` (merged into `main` with this file).
Source of the findings: `docs/REPAIR_AUDIT.md` (R-01 … R-35).

## Done (committed, tested)

| Gate | Work | Evidence |
|---|---|---|
| A | Baseline verified: spike does not compile (8 errors, R-01 confirmed); pairing tests 19/19 pass | `dotnet build` / `dotnet test` on this machine |
| C | Pairing + SQLite hardening: code consumed only after the device is persisted (R-17), bounded and pruned rate-limit state, clients keyed by socket `IPAddress` with IPv6 /64 grouping (R-15, R-18), device-token expiry (R-16), name/code validation (R-19), `PRAGMA user_version` migrations + busy timeout + UTC times (R-20), HMAC for the in-memory code (R-32) | `dotnet test tests/AlkingDuo.Pairing.Tests`: **42/42 pass** (23 new tests, R-21) |
| B2 (partial) | R-03 root cause found and fixed in `prototypes/wgc-probe`: `IGraphicsCaptureItemInterop` derives from `IUnknown`, the old declaration added the 3 `IInspectable` methods, so `CreateForMonitor` used the wrong vtable slot | Real run on this Windows 11 machine: 15 frames at 1920x1080 in 4.2 s |

Breaking change to note: `PairingService.TryPair` now takes `IPAddress` (the socket's remote address), and `DeviceInfo` / `DeviceRecord` carry `ExpiresAt`. Databases from before versioning are migrated; their devices are expired and must pair again (deliberate: they never had a lifetime).

## In progress (on disk only, NOT committed, does not build yet)

In `research/webrtc-media-spike/WebRtcMediaSpike/`:

- `WebRtcMediaSpike.csproj` — now `net10.0-windows10.0.19041.0`, packages SIPSorcery 10.0.22, Vortice.Direct3D11 3.6.2, Vortice.MediaFoundation 3.6.2. Still needs `<AllowUnsafeBlocks>true</AllowUnsafeBlocks>`.
- `Frames.cs` — `VideoFrame` (pooled buffer, owner disposes), `IFrameSource` (async, cancellable, `FrameSourceLostException`), `LatestFrameSlot` (bounded channel of 1, drop-oldest disposes the dropped frame).
- `TestPatternSource.cs` — pull source paced by `PeriodicTimer` (fixes R-06, R-24).
- `WgcFrameSource.cs` — monitor enumeration, capture item via documented interop, frame pool, staging copy, resize, device-loss recovery, item-closed handling, disposal.
- `Nv12.cs` — BGRA → NV12 (BT.601 limited).

Old `Program.cs` and `WgcIntegration.cs` are still there and must be deleted (R-02, R-04, R-29, R-30).

## Next steps, in order

1. **B1/B2 build**: add `AllowUnsafeBlocks`, delete old `Program.cs` / `WgcIntegration.cs`, write a small `Program.cs` (`monitors`, `capture <seconds> [monitor]`), fix compile errors.
2. **Spike tests** (`WebRtcMediaSpike.Tests`): switch to the Windows TFM and add a `ProjectReference` (R-13, R-34); delete `UnitTest1.cs` (R-31) and the obsolete RTP packetizer tests; add tests for `LatestFrameSlot` (drop disposes, completion, cancellation), `TestPatternSource` (sequence, timestamps, cancellation, dispose), `Nv12` (white → Y 235, black → Y 16, U/V 128).
3. **Real WGC run** on this machine with `capture`: frame count while content changes, dimensions = physical monitor size, timestamps increasing, distinct content. Device loss and display disconnect: implemented, mark **UNVERIFIED** unless reproduced.
4. **Commit** `fix: repair frame source lifecycle` and `fix: implement Windows graphics capture`.
5. **Owner decision before B3**: SIPSorcery's license is BSD-3 **plus an additional use restriction (BDS clause)**, so it is not a plain OSI license. Decide: accept it for the product, use it for research only, or look for an alternative. No other maintained pure-.NET WebRTC stack with ICE + DTLS-SRTP is known.
6. **B3 (after the decision)**: Media Foundation H.264 encoder (Vortice, enumerate with `MFTEnumEx`, constrained baseline, NV12 input, keyframe on request), report hardware encoders; SIPSorcery `RTCPeerConnection` with an H.264 track; local signaling over `HttpListener` WebSocket (127.0.0.1 only, random session key, 64 KiB message limit, JSON validation); new `Receiver.html`; in-process loopback test (SDP, ICE, DTLS-SRTP, frames received, close, reconnect). AdaptiveQuality: inject `TimeProvider` (R-25); wiring stays PARTIAL (R-14).
7. **Docs** (after the tests, with real results): `docs/REPAIR_AUDIT.md` statuses, `docs/REPAIR_CHANGELOG.md`, `docs/PHASE1_STATUS.md` (R-26), `docs/TESTING/TEST_REPORT.md`, `docs/Architecture/SYSTEM_ARCHITECTURE.md`, `WEBRTC_DESIGN.md` (with the signaling message schemas for Gate E), `SECURITY_DESIGN.md`; fix `research/.../Final_Report.md` (R-05, R-27, R-35); final `docs/REPAIR_EXECUTION_REPORT.md`.
8. **R-33**: move `prototypes/probe` to `net10.0`.

## Will stay BLOCKED in this environment

- Real iPad Safari playback (no iPad here). Phase 1 is not complete until it is done on real hardware.

## Not touched

- Untracked `build_log.txt` and `prototypes/dup-probe/` belong to the owner and were left as they are.

# Repair audit (Gate A)

Status: **audit only. No source code was changed.** Every item below is open unless marked otherwise.

- Date of audit: 2026-12-12
- Machine: Windows 11 Pro 10.0.26300, .NET SDK 10.0.404
- Base: branch `docs/audit-and-research` at `911e2c1`. The branch `main` (`f793485`) contains only the initial import and lacks the pairing code, so the repair work starts from this HEAD.
- Working branch for the audit: `docs/repair-audit`

## Evidence gathered

| Check | Command | Result |
|---|---|---|
| Pairing unit tests | `dotnet test tests/AlkingDuo.Pairing.Tests` | **Passed 19/19** (2 s) |
| Spike main project | `dotnet build research/webrtc-media-spike/WebRtcMediaSpike` | **Fails: 8 errors** (syntax, Program.cs lines 607 and 678) |
| Spike test project | `dotnet build research/webrtc-media-spike/WebRtcMediaSpike.Tests` | **Fails** (EncoderTests.cs line 10: stray `</summary>`) |
| WGC probe build | `dotnet build prototypes/wgc-probe` | Builds |
| WGC probe run (5 s, real desktop) | `dotnet run --project prototypes/wgc-probe -- 5` | **Fails**: `CreateForMonitor` returns `S_OK` with a null item pointer. Reproduced. Monitor `\\.\DISPLAY1` 1536x864. |
| Secret pattern scan of tracked files | `git grep` for key, secret, password, private-key and token patterns | No matches |
| Branches | `git branch -a` | `main`, `docs/audit-and-research`, `feature/phase0-corrections-phase1-foundation`, `research/webrtc-media-engine`, `docs/readme-license` |

Not verified in this pass: `prototypes/probe` (targets net8.0, not built), the remaining docs in full, `Receiver.html`, and the Phase 0 audit report.

## Summary

| ID | Severity | File | Title | Status |
|---|---|---|---|---|
| R-01 | CRITICAL | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Project does not compile (syntax errors) | Open |
| R-02 | CRITICAL | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs, WgcIntegration.cs | Undefined types used; two conflicting copies of WGC code | Open |
| R-03 | CRITICAL | prototypes/wgc-probe/Program.cs | WGC returns no capture item on a real Windows 11 desktop | Open (reproduced) |
| R-04 | CRITICAL | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Invalid COM GUIDs and invalid interface declarations | Open |
| R-05 | CRITICAL | research/webrtc-media-spike/docs/Final_Report.md | Report claims results that the repository does not contain | Open |
| R-06 | CRITICAL | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Test pattern never signals a frame; main loop never encodes it | Open |
| R-07 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/WgcIntegration.cs | Placeholder D3D11/WinRT wrapping; `MarshalInspectable` returns null | Open |
| R-08 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/WgcIntegration.cs | Wrong Direct3D11 capture-frame API (`SoftwareBitmap`, `RelativeTime`) | Open |
| R-09 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Frame hand-off between WGC callback and main loop is unsynchronised | Open |
| R-10 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | `GetNextFrameAsync` throws `NotImplementedException` | Open |
| R-11 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/*.csproj | Project is plain net8.0 with no Windows TFM and no WinRT/Vortice packages | Open (expected, not yet verified) |
| R-12 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Encoder, RTP packetizer and signaling server are missing from the tree | Open |
| R-13 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike.Tests/* | Tests do not compile; RtpPacketizer and encoder tests target missing types | Open |
| R-14 | HIGH | research/webrtc-media-spike/WebRtcMediaSpike/AdaptiveQuality.cs | Adaptive controller is not connected to WebRTC stats or the encoder; one test expected to fail | Open |
| R-15 | HIGH | src/AlkingDuo.Pairing/PairingService.cs | Unbounded rate-limit bucket dictionary (memory growth) | Open |
| R-16 | HIGH | src/AlkingDuo.Pairing/PairingService.cs | No session or credential expiry | Open |
| R-17 | MEDIUM | src/AlkingDuo.Pairing/PairingService.cs | Pairing code is consumed before the database write; DB failure loses the code | Open |
| R-18 | MEDIUM | src/AlkingDuo.Pairing/PairingService.cs | Client key is trusted as given; global lockout enables denial of pairing | Open |
| R-19 | MEDIUM | src/AlkingDuo.Pairing/PairingService.cs | Device name is not validated (length, content) | Open |
| R-20 | MEDIUM | src/AlkingDuo.Pairing/SqliteDeviceStore.cs | No schema version or migration strategy; no busy timeout | Open |
| R-21 | MEDIUM | tests/AlkingDuo.Pairing.Tests/* | Missing tests: concurrency, DB failure, expiry boundary, rate-limit cleanup, expired credential | Open |
| R-22 | MEDIUM | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | `frameReset` is disposed inside a callback and then used by the loop | Open |
| R-23 | MEDIUM | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Main loop has no cancellation; runs until killed | Open |
| R-24 | MEDIUM | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Test pattern allocates a new 1.2 MB buffer per frame | Open |
| R-25 | MEDIUM | research/webrtc-media-spike/WebRtcMediaSpike/AdaptiveQuality.cs | Adaptive tests use `DateTime.UtcNow` directly, not an injected clock | Open |
| R-26 | MEDIUM | docs/PHASE1_STATUS.md | Stale: says persistence is not done (it is, commit 4d1f3c6), says 15/15 tests (now 19/19), says research is untracked (it is tracked) | Open |
| R-27 | MEDIUM | research/webrtc-media-spike/docs/Final_Report.md | Says "no third-party NuGet packages", but the probes and WgcIntegration use Vortice and CsWinRT | Open |
| R-28 | MEDIUM | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | Signaling port 5000 with no authentication or TLS (prototype; binding not verifiable because the class is missing) | Open |
| R-29 | LOW | research/webrtc-media-spike/WebRtcMediaSpike/Program.cs | `MfInterop` declares COM interfaces with no methods and a GUID that is not verified; dead code | Open |
| R-30 | LOW | research/webrtc-media-spike/WebRtcMediaSpike/WgcIntegration.cs | Duplicate implementation of `Program.cs` WGC code; dead code | Open |
| R-31 | LOW | research/webrtc-media-spike/WebRtcMediaSpike.Tests/UnitTest1.cs | Placeholder test with no assertion | Open |
| R-32 | LOW | src/AlkingDuo.Pairing/PairingService.cs | Tokens and codes use unsalted SHA-256. Acceptable for 256-bit tokens; document the reasoning | Open |
| R-33 | LOW | prototypes/probe/Probe.csproj | Targets net8.0; other projects target net10.0 | Open |
| R-34 | LOW | research/webrtc-media-spike/WebRtcMediaSpike.Tests/WebRtcMediaSpike.Tests.csproj | Test project targets net10.0 but references a net8.0 project | Open |
| R-35 | LOW | research/webrtc-media-spike/docs/Final_Report.md | Says the branch is `research/webrtc-media-engine`; the code is on `docs/audit-and-research` | Open |

## Details

### R-01 — spike project does not compile
- **File:** `research/webrtc-media-spike/WebRtcMediaSpike/Program.cs`, lines 607, 678
- **Severity:** CRITICAL
- **Root cause:** Unfinished edit. Line 607 is `wgcSource.CaptureFailed += (/) => {`, which is not valid C#. Line 678 has an interpolated string with a conditional that is not parenthesised.
- **Correction:** Rewrite the Stage B entry point (see R-06, R-12). Do not patch the syntax alone.
- **Required test:** `dotnet build` succeeds with 0 errors.
- **Status:** Open. Reproduced by `dotnet build`.

### R-02 — undefined identifiers and duplicate types
- **File:** `Program.cs`, `WgcIntegration.cs`
- **Severity:** CRITICAL
- **Root cause:** `Program.cs` references `CaptureSession` (not a WinRT type; the real type is `GraphicsCaptureSession`), `IID_IGraphicsCaptureItem` (not defined in that class), and `FireAndForget` (defined nowhere). `WgcFrameSource`, `WgcFrameSourceFactory` and `POINT` are defined in **both** files, so they conflict once the syntax errors are fixed.
- **Correction:** Keep one WGC implementation (see the next step below). Delete the other.
- **Required test:** Build succeeds; a unit test confirms there is exactly one `WgcFrameSource` type.
- **Status:** Open.

### R-03 — WGC capture item is null on a real desktop
- **File:** `prototypes/wgc-probe/Program.cs`, lines 159–166
- **Severity:** CRITICAL
- **Evidence:** Run on this machine: `CreateForMonitor` returned `S_OK`, then `MarshalInspectable<GraphicsCaptureItem>.FromAbi` received pointer `0x0`. The probe then exits with an error, so no frames were measured.
- **Root cause:** Not confirmed. The probe declares `IGraphicsCaptureItemInterop` by hand, takes the interface from `RoGetActivationFactory`, and calls `CreateForMonitor` through a managed RCW. The IID values (`3628E81B-…` and `79C3F95B-…`) match the Microsoft interop documentation, so the defect is in the call path, not in the GUIDs. The next step is to replace the hand-written vtable with a supported projection path (CsWinRT interop) and compare.
- **Correction:** Use CsWinRT's supported interop for `IGraphicsCaptureItemInterop`. Verify the returned pointer is non-null before wrapping. Fail with the HRESULT and the monitor handle if it is null.
- **Required test:** A real-hardware test on this Windows 11 machine: capture `\\.\DISPLAY1`, receive at least N frames while the screen changes, and check frame dimensions match the monitor.
- **Status:** Open (reproduced). Cause not found.

### R-04 — invalid COM GUIDs and interface declarations
- **File:** `research/webrtc-media-spike/WebRtcMediaSpike/Program.cs`, lines 322–360 (from the `IGraphicsCaptureItem` declaration on)
- **Severity:** CRITICAL
- **Evidence:** `Guid("5c2ke611-63f5-46e6-8ad6-25oa7a0e9e0d")` and `Guid("9b26 PlugPlay-03e4-4ffb-aa29-9a5a6b2e5c0d")` contain non-hex characters and are not GUIDs. `static extern` appears inside interface bodies. `[ComImport]` is applied to an enum. `ISoftwareBitmapStatics` and `IBitmapBufferStatics` are invented.
- **Root cause:** Guesses were written as declarations. These contradict the engineering rule "do not invent COM GUIDs or interface layouts".
- **Correction:** Delete all of them. Use the Windows SDK / CsWinRT projection for `SoftwareBitmap`, `Direct3D11CaptureFrame` and `IDirect3DDevice`. Keep only the `IGraphicsCaptureItemInterop` declaration, with its documented GUID (see R-03).
- **Required test:** Build succeeds; a grep test confirms no non-hex GUID literals remain.
- **Status:** Open.

### R-05 — report claims that the repository does not support
- **File:** `research/webrtc-media-spike/docs/Final_Report.md`
- **Severity:** CRITICAL (engineering rules 3, 5, 6 and 7 forbid this)
- **Evidence:** The report says that Gate B passed ("ICE connection succeeds over LAN", "Stage A prototype successfully validates … real SDP/ICE/DTLS-SRTP infrastructure", "Safari compatibility assessed"). In the repository:
  - `MediaFoundationH264Encoder`, `H264RtpPacketizer`, `SignalingServer` and `StatisticsCollector` are not defined anywhere (checked on `main`, `research/webrtc-media-engine` and `feature/phase0-corrections-phase1-foundation`).
  - The report itself says "Stage A uses WebSocket for RTP" and "WebSocket mock", which means no DTLS-SRTP exists.
  - `Receiver.html` is listed as complete, but no test drives it.
  - The report's own table lists "Safari iPad validation: Not tested".
- **Correction:** Mark the report as a research plan with unverified claims, or remove the Gate-passed claims. Do not reuse its "passed" status.
- **Required test:** Each claim in the report links to a passing test or a recorded hardware run, or is removed.
- **Status:** Open.

### R-06 — test pattern never signals frames
- **File:** `research/webrtc-media-spike/WebRtcMediaSpike/Program.cs`, lines 600–660
- **Severity:** CRITICAL (named in the master prompt, Repair B)
- **Root cause:** The `FrameArrived` subscription is attached only `if (source is WgcFrameSource)`. `TestPatternSource` has no event. The loop calls `frameReset.Wait(...)`, times out, and `continue`s forever. The encoder is never called with test-pattern frames.
- **Correction:** Define one `IFrameSource` contract with an async frame channel (bounded, latest-frame policy, cancellation), and have both the WGC source and the test-pattern source feed it. The consumer must not depend on an event that one source never raises.
- **Required test:** Unit test: `TestPatternSource` produces N frames in T seconds; the consumer receives N frames; cancellation stops production within a bounded time; memory does not grow across 10,000 frames.
- **Status:** Open. Confirmed by reading the code; not run, because the project does not compile (R-01).

### R-07 — placeholder D3D11 and WinRT wrapping
- **File:** `WgcIntegration.cs` lines 98–106 and 263–274; `Program.cs` lines 359–380 and 382–387
- **Severity:** HIGH
- **Root cause:** `CreateDirect3D11DeviceFromDXGIDevice` in `WgcIntegration.cs` returns `S_OK` with `IntPtr.Zero`. In `Program.cs` it creates a second D3D11 device instead of wrapping the first one. `MarshalInspectable<T>.FromAbi` returns `null` in `WgcIntegration.cs`, so `d3dDevice` is null.
- **Correction:** Create one D3D11 device, query `IDXGIDevice`, and wrap it with `CreateDirect3D11DeviceFromDXGIDevice` (d3d11.dll). Wrap the returned IInspectable with the CsWinRT projection. Dispose the native pointers on every path.
- **Required test:** Hardware test: `Direct3D11CaptureFramePool.CreateFreeThreaded` succeeds with a non-null device; the device is released in `Dispose` (checked with a leak count).
- **Status:** Open.

### R-08 — wrong Direct3D11 capture-frame API
- **File:** `WgcIntegration.cs` lines 146–169
- **Severity:** HIGH
- **Root cause:** `Direct3D11CaptureFrame` has no `SoftwareBitmap` property (to be confirmed against the SDK documentation before coding). The code also uses `frame.RelativeTime`, which should be `SystemRelativeTime`. The bytes must come from the frame's `Surface` (an `IDirect3DSurface`), copied to a CPU-readable staging texture (or with `SoftwareBitmap.CreateCopyFromSurfaceAsync`).
- **Correction:** Use `frame.Surface`, a staging texture or `CreateCopyFromSurfaceAsync`, and `frame.SystemRelativeTime` for timestamps. Check `frame.ContentSize` for resize handling.
- **Required test:** Captured BGRA frame size equals the monitor size; the frame timestamp increases monotonically; a resize test (change display resolution) updates the size.
- **Status:** Open.

### R-09 — unsynchronised frame hand-off
- **File:** `Program.cs` lines 593–635
- **Severity:** HIGH
- **Root cause:** `frameAvailable` and `latestFrame` are written from the capture thread and read from the main loop with no lock, volatile or `Interlocked`. `frameReset.Reset()` races with `Set()`, so frames can be lost or read torn.
- **Correction:** Replace with a bounded `Channel<FrameData>` (capacity 1, drop-oldest) and `ReadAsync` with cancellation (see R-06).
- **Required test:** Stress test: 10,000 producer writes against a consumer; the consumer never sees a partial frame; the count of dropped frames is reported.
- **Status:** Open.

### R-10 — `GetNextFrameAsync` throws
- **File:** `Program.cs` lines 247–256; `WgcIntegration.cs` lines 186–192
- **Severity:** HIGH
- **Root cause:** The interface member is implemented as `throw new NotImplementedException(…)`. Any caller using the interface crashes.
- **Correction:** Implement it on top of the channel from R-09.
- **Required test:** Call `GetNextFrameAsync` on a live WGC source and on a test pattern source; both return a frame within one frame interval.
- **Status:** Open.

### R-11 — project file cannot build WinRT code
- **File:** `research/webrtc-media-spike/WebRtcMediaSpike/WebRtcMediaSpike.csproj`
- **Severity:** HIGH
- **Root cause:** The project targets plain `net8.0` with no Windows TFM and no packages. The code uses `Windows.Graphics.Capture` and Vortice, and `WgcIntegration.cs` also needs CsWinRT. `prototypes/wgc-probe/WgcProbe.csproj` shows the setup that works here (`net10.0-windows10.0.19041.0`, `CsWinRTEnabled`, Vortice 3.6.2, CsWinRT 2.2.0). The Final Report says no third-party packages are used, which is also false (R-27).
- **Correction:** Use the same TFM and package set as the probe, and move to net10.0 to match the rest of the repository.
- **Required test:** `dotnet build` succeeds on Windows 11.
- **Status:** Open. Expected to fail after R-01 is fixed. Not yet verified.

### R-12 — missing encoder, packetizer and signaling
- **File:** `Program.cs` (references), `EncoderTests.cs`, `RtpPacketizerTests.cs`
- **Severity:** HIGH
- **Root cause:** `MediaFoundationH264Encoder`, `H264RtpPacketizer`, `SignalingServer` and `StatisticsCollector` are referenced but do not exist on any branch. The Final Report describes them as working.
- **Correction:** Do not reconstruct a custom RTP packetizer; the master prompt rules this out. Use a maintained WebRTC stack. Candidate selection is part of Gate B, and the Final Report's comparison is unverified. The encoder must be a real Media Foundation H.264 MFT with a hardware-capability check.
- **Required test:** Encoder: encode 300 frames, decode with a second MFT, compare dimensions. Transport: real SDP offer/answer, ICE connected, DTLS-SRTP established, track received, in Chrome first, then Safari.
- **Status:** Open.

### R-13 — spike tests do not compile
- **File:** `WebRtcMediaSpike.Tests/EncoderTests.cs` (line 10), `RtpPacketizerTests.cs`, `UnitTest1.cs`
- **Severity:** HIGH
- **Root cause:** A stray `</summary>` in `EncoderTests.cs` breaks the file. `RtpPacketizerTests` tests a missing type. `UnitTest1` is a placeholder with no assertion.
- **Correction:** Delete `UnitTest1.cs`. Delete `RtpPacketizerTests.cs` with R-12. Fix or delete `EncoderTests.cs` as part of the encoder work.
- **Required test:** `dotnet test` on the spike test project runs with no compile errors.
- **Status:** Open.

### R-14 — adaptive quality is not wired and has a test that fails by reading
- **File:** `WebRtcMediaSpike/AdaptiveQuality.cs`; `WebRtcMediaSpike.Tests/AdaptiveQualityTests.cs`
- **Severity:** HIGH
- **Evidence (code reading, not run):** `EvaluateQualityAdaptation` returns early when there are fewer than `MinHistorySamples` (3) samples. `AdaptiveQualityController_AdaptsToWeakWithHighRtt` submits one sample and expects `Weak`, so it is expected to fail. No code calls `UpdateMetrics` with WebRTC `getStats` values, and `QualityConfig` values (FPS, bitrate) are never applied to the encoder.
- **Correction:** Feed real stats (RTT, jitter, loss, available bitrate) from the transport, inject the clock (R-25), apply the selected `QualityConfig` to the encoder, and log transitions.
- **Required test:** Unit: the controller with a fake clock steps down and up with hysteresis; integration: a bitrate change is observed in the encoder's output setting.
- **Status:** Open.

### R-15 — unbounded rate-limit buckets
- **File:** `src/AlkingDuo.Pairing/PairingService.cs` lines 28, 117–136
- **Severity:** HIGH
- **Root cause:** `_buckets` gets one entry per distinct `clientKey`. Entries are removed only on a successful pairing (line 85). Expired failure windows and lockouts are never swept. Anyone who can vary the key grows memory without bound.
- **Correction:** Add an expiry sweep on each call (or on a timer), cap the number of tracked keys with eviction of the oldest expired entry, and keep the global bucket separate.
- **Required test:** Feed 100,000 distinct keys with failures; the number of tracked entries stays at or below the cap; after the window passes, entries are removed.
- **Status:** Open.

### R-16 — no session or credential expiry
- **File:** `PairingService.cs` `Authenticate` (lines 96–101); `DeviceRecord`
- **Severity:** HIGH
- **Root cause:** A device token authenticates indefinitely. The master prompt requires session expiration and re-authorization.
- **Correction:** Store `ExpiresAt` (or a last-seen time with an idle timeout) in `DeviceRecord`; check it in `Authenticate` using the injected clock; add a schema change (R-20).
- **Required test:** Boundary test: a token is valid at `ExpiresAt - 1 tick` and invalid at `ExpiresAt`.
- **Status:** Open.

### R-17 — code consumed before the database write
- **File:** `PairingService.cs` lines 84–91
- **Severity:** MEDIUM
- **Root cause:** `_activeCodeHash = null` runs before `_store.Add(device)`. If `Add` throws (disk full, locked database), the code is gone, the exception escapes `TryPair`, and the user gets no token.
- **Correction:** Persist the device first, then consume the code; or catch the store exception, restore the code, and return a distinct `PairingFailure.StoreUnavailable`.
- **Required test:** Store that throws on `Add`: the code is still usable afterwards, and the result is `StoreUnavailable` (not an unhandled exception).
- **Status:** Open.

### R-18 — client key is trusted as given
- **File:** `PairingService.cs` line 53
- **Severity:** MEDIUM
- **Root cause:** `clientKey` is a caller-supplied string. No HTTP layer exists yet to derive it from the connection. The global bucket (20 failures in 10 minutes, 15-minute lockout) means anyone on the network can block pairing for everyone.
- **Correction:** Derive the key from the connection's remote address in the network layer, never from a request header. Document the global lockout as a deliberate availability trade-off, or make it configurable.
- **Required test:** Network-layer test (when it exists): a spoofed `X-Forwarded-For` header does not change the key.
- **Status:** Open. Design decision needed (lockout trade-off).

### R-19 — device name not validated
- **File:** `PairingService.cs` line 57
- **Severity:** MEDIUM
- **Root cause:** Only null or empty is rejected. Length and control characters are not checked; the name is stored and listed as-is.
- **Correction:** Limit length (for example 64 characters), reject control characters, trim whitespace.
- **Required test:** 65-character name is rejected; a name with a control character is rejected; a normal name is stored.
- **Status:** Open.

### R-20 — no schema version or migration
- **File:** `SqliteDeviceStore.cs` lines 16–31
- **Severity:** MEDIUM
- **Root cause:** `CREATE TABLE IF NOT EXISTS` only. No `user_version` pragma, no migration steps, no busy timeout, so concurrent access from a second process fails with `SQLITE_BUSY`.
- **Correction:** Set `PRAGMA user_version`, apply versioned migrations, set `busy_timeout`, and add the expiry column (R-16).
- **Required test:** Open a database created by version 1 and migrate it to version 2 without losing rows; a second connection that writes during a transaction gets a wait, not an error.
- **Status:** Open.

### R-21 — pairing test gaps
- **File:** `tests/AlkingDuo.Pairing.Tests/`
- **Severity:** MEDIUM
- **Missing tests (from master prompt §6):** concurrent redemption (two threads, same code, exactly one succeeds); database failure (R-17); exact expiry boundary (the current test checks only +3 minutes); rate-limit cleanup (R-15); expired device credential (R-16); invalid device name (R-19); a restart while a code is pending.
- **Status:** Open.

### R-22 — `frameReset` disposed in a callback
- **File:** `Program.cs` lines 607–611
- **Severity:** MEDIUM
- **Root cause:** The `CaptureFailed` handler disposes `frameReset`, which the loop still uses. This is a use-after-dispose.
- **Correction:** Removed with R-06 and R-09.
- **Required test:** Covered by the capture-failure test in R-03/R-09.
- **Status:** Open.

### R-23 — main loop has no cancellation
- **File:** `Program.cs` lines 617–659
- **Severity:** MEDIUM
- **Root cause:** `while (true)`. Ctrl+C has no handler, so the process cannot shut down cleanly and the `finally` block is reached only on a forced kill.
- **Correction:** Use a `CancellationTokenSource` with `Console.CancelKeyPress`, as the probe already does.
- **Required test:** Start the pipeline, send Ctrl+C, the process exits with code 0 within 2 seconds and releases the capture session (checked by a second capture succeeding).
- **Status:** Open.

### R-24 — allocation per frame in test pattern
- **File:** `Program.cs` lines 720–770
- **Severity:** MEDIUM
- **Root cause:** A new `byte[640*480*4]` (1.2 MB) is allocated on each call, and the whole buffer is filled per frame. At 15 fps this is about 18 MB/s of garbage.
- **Correction:** Reuse one buffer from a pool owned by the source; document the lifetime.
- **Required test:** Allocated bytes per 1,000 frames is bounded (measured with `GC.GetAllocatedBytesForCurrentThread`).
- **Status:** Open.

### R-25 — adaptive tests use the wall clock
- **File:** `AdaptiveQuality.cs` lines 97, 137, 170, 211; the tests
- **Severity:** MEDIUM
- **Root cause:** `DateTime.UtcNow` is called directly, so the timing tests cannot run deterministically.
- **Correction:** Inject `TimeProvider`, as the pairing service does.
- **Required test:** A fake `TimeProvider` advances time and triggers the downgrade interval exactly.
- **Status:** Open.

### R-26 — PHASE1_STATUS.md is stale
- **File:** `docs/PHASE1_STATUS.md`
- **Severity:** MEDIUM
- **Evidence:** It says persistence is "not done" (commit `4d1f3c6` on the feature branch added SQLite persistence, and the README says it is implemented and tested). It says "15 of 15 passed" (now 19/19). It says `research/` is untracked (it is tracked on this branch). It names the last pushed commit as `caf819c`.
- **Correction:** Rewrite from the current evidence in this audit.
- **Required test:** Each line in the status document references a command that reproduces it.
- **Status:** Open.

### R-27 — report says no third-party packages
- **File:** `research/webrtc-media-spike/docs/Final_Report.md`, section 7
- **Severity:** MEDIUM
- **Evidence:** "Third-party NuGet packages: None used." The WGC probe uses Vortice.Direct3D11 3.6.2, Vortice.DXGI 3.6.2 and Microsoft.Windows.CsWinRT 2.2.0; `WgcIntegration.cs` imports Vortice and WinRT.
- **Correction:** Correct the license section (the packages need license entries too).
- **Required test:** A license table generated from the package references matches the report.
- **Status:** Open.

### R-28 — prototype signaling is unauthenticated and unencrypted
- **File:** `Program.cs` line 532 (`SIGNIALING_PORT = 5000`), class `SignalingServer` (missing)
- **Severity:** MEDIUM (prototype; becomes HIGH if it binds to all interfaces)
- **Root cause:** The design is WebSocket signaling with no TLS, no pairing token, and no bind-address rule. The class is missing, so the bind address cannot be checked.
- **Correction:** Signaling must use the paired device token, bind to the LAN interface only, and use TLS (the master prompt's local-HTTPS strategy). Decide this in the network design.
- **Required test:** A connection without a valid token is refused; a connection from a non-LAN address is refused.
- **Status:** Open. Design decision needed (LAN-only binding and TLS certificate strategy).

### R-29 — dead interface declarations
- **File:** `Program.cs` lines 688–704 (`MfInterop`)
- **Severity:** LOW
- **Root cause:** `IMFActivate` and `IMFMediaEngine` are declared with GUIDs and no methods. Nothing uses them. The probe (`prototypes/probe`) already has correct `IMFAttributes` declarations.
- **Correction:** Delete `MfInterop`.
- **Required test:** Build succeeds after removal.
- **Status:** Open.

### R-30 — duplicate WGC implementation
- **File:** `WgcIntegration.cs` (whole file)
- **Severity:** LOW
- **Root cause:** A second, older version of `WgcFrameSource` and `WgcFrameSourceFactory`. Its header says it "replaces the TestPatternSource", but both classes still exist in `Program.cs`.
- **Correction:** Delete the file; keep one implementation (R-02).
- **Required test:** Covered by R-02.
- **Status:** Open.

### R-31 — placeholder test
- **File:** `WebRtcMediaSpike.Tests/UnitTest1.cs`
- **Severity:** LOW
- **Correction:** Delete the file.
- **Status:** Open.

### R-32 — unsalted hashes
- **File:** `PairingService.cs` line 141
- **Severity:** LOW
- **Analysis:** Tokens are 256 bits of randomness, so an unsalted SHA-256 is not practically reversible. Codes are never stored (only their hash in memory for 2 minutes). The approach is sound. The reasoning should be written down.
- **Correction:** Document the reasoning in `SECURITY_DESIGN.md`. No code change.
- **Status:** Open (documentation).

### R-33 — target framework mismatch in probe
- **File:** `prototypes/probe/Probe.csproj`
- **Severity:** LOW
- **Root cause:** Targets net8.0 while the others target net10.0. Not built in this pass.
- **Correction:** Align to net10.0 after confirming the probe still runs.
- **Status:** Open.

### R-34 — test and project framework mismatch
- **File:** `WebRtcMediaSpike.Tests/WebRtcMediaSpike.Tests.csproj`
- **Severity:** LOW
- **Root cause:** The test project targets net10.0 and references `WebRtcMediaSpike` (net8.0).
- **Correction:** Align the TFMs (R-11).
- **Status:** Open.

### R-35 — branch name in report is wrong
- **File:** `research/webrtc-media-spike/docs/Final_Report.md` line 7
- **Severity:** LOW
- **Evidence:** The report names `research/webrtc-media-engine`, which contains only `9d0d213` and `f793485`. The spike code is on `docs/audit-and-research`.
- **Correction:** Fix the reference when the report is rewritten (R-05).
- **Status:** Open.

## What is working

- **Pairing logic** (`src/AlkingDuo.Pairing`): code generation with `RandomNumberGenerator`; single-use codes; 2-minute expiry; per-client and global rate limits; token hashing; revocation; `TimeProvider` injection. Verified by 19 passing tests.
- **SQLite persistence** (`SqliteDeviceStore.cs`): parameterised queries; only token hashes are written; restart and revocation persistence are tested against a real file.
- **Probe A** (`prototypes/probe`): enumerates monitors and the three MFT categories separately (sync, async, hardware). Not rebuilt in this pass.
- **WGC probe** (`prototypes/wgc-probe`): builds; D3D11 device creation succeeds; the error is at the capture item (R-03). Its disposal order is correct.

## Next step

Gate A is complete when this audit is accepted. Proposed next gate (B, only after you approve):

1. Fix R-03 first. It is the only thing that blocks real capture. Start with the supported CsWinRT interop path and a hardware test on this machine.
2. Replace the spike's capture code with one `IFrameSource` implementation (R-02, R-06, R-08, R-09, R-10).
3. Decide the WebRTC stack (R-12). Candidates to be checked: SIPSorcery, Microsoft WinRTC, libdatachannel. Each needs a verified maintenance date, licence, H.264 support and Safari test before selection.

Pairing hardening (R-15 to R-21) is independent of the spike and can run in parallel after approval.

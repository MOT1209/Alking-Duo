# Alking Duo: Phase 0 Technical Audit

Status (corrected 2026-12-11):
- **Existing code:** two C# prototypes (`prototypes/probe`, `prototypes/wgc-probe`).
- **Builds:** both build in Release with 0 warnings.
- **Executed:** `probe` runs and enumerates monitors and encoders. `wgc-probe` runs and fails: it does not capture any frame yet.
- **Hardware validated:** no. Only the development PC was used. No iPad, no Safari, no Wi-Fi test has been run.
- **Production functionality:** none exists yet.

Date: 2026-12-11
Scope source: `prompt.txt` in the parent folder (the master engineering prompt).

Evidence labels used below:
- **[Verified here]**: checked on this machine during this audit.
- **[Docs]**: from Microsoft / Apple / WebKit documentation or search results. Not yet confirmed by a prototype.
- **[Unverified]**: a risk or assumption that needs a prototype or a real device.

---

## 0. Environment check (this machine)

| Item | Result | Source |
|---|---|---|
| OS | Windows 11 Pro, build 26300 | [Verified here] |
| .NET SDK | 10.0.404 (required: .NET 10) | [Verified here] |
| Node / npm | v24.19.0 / 11.17.0 | [Verified here] |
| Windows SDK | Only `UnionMetadata` under `Windows Kits\10`; no `Include\` folder | [Verified here] |
| WDK (Windows Driver Kit) | **Not installed.** `iddcx.h` is not present. | [Verified here] |
| GPU | Intel UHD Graphics 605 (Quick Sync H.264 encode is expected on this iGPU) | [Verified here] |
| CPU | Intel Pentium Silver N5030 @ 1.10 GHz (low-power, 4 cores) | [Verified here] |

**Implication:** this machine can build .NET and the web app, but it cannot build the IddCx driver yet. The WDK must be installed first. The CPU is weak for software encoding, so the Mirror pipeline must rely on hardware encoding (Quick Sync) to reach 1080p30 and above.

---

## 1. Proposed architecture

```
iPad (Safari web app, React + Vite)
   │  HTTPS / WSS (TLS, local CA)                 WebRTC media (DTLS-SRTP)
   ▼                                                ▲
Windows Agent (.NET 10, WPF or WinUI 3) ────────────┘
   ├─ Network: discovery on LAN, signaling (WebSocket), HTTP API
   ├─ Security: pairing (one-time code), device store, token issuance, revocation
   ├─ Capture: Windows Graphics Capture (monitor items) → D3D11 texture
   ├─ Encoding: Media Foundation H.264 MFT (hardware first, software fallback)
   ├─ Streaming: WebRTC (native library, see R3)
   ├─ Adaptive: stats loop → quality controller (bitrate/res/fps, hysteresis)
   ├─ Input: SendInput, gated by explicit enable + paired device
   ├─ DisplayManager: enumerate monitors; Extend mode via IddCx virtual monitor
   └─ Diagnostics: structured logs, error codes, performance counters

virtual-display-driver (UMDF IddCx driver, separate signed package)
   └─ Creates/removes one virtual monitor; reports modes; delivers frames to the agent
```

Provisional key decisions:

1. **Two separate deliverables:** the Windows Agent (user-mode app) and the IddCx driver (UMDF package). They have different signing, install and failure models. The agent must run without the driver, so Mirror works even if Extend is broken.
2. **Signaling and media are split.** WebSocket carries control messages; WebRTC carries video. The agent is one WebRTC peer, the iPad the other.
3. **Extend frame path:** the IddCx driver hands frames to the agent through its swap chain. The agent then encodes them like Mirror frames, so Extend and Mirror share one encoder and one streaming path.
4. **Local-only:** no cloud service and no TURN server; host ICE candidates on the same LAN. No telemetry.

Repository layout: keep the structure from `prompt.txt` §9. **Decision D1 is resolved:** Alking Duo is its own Git repository (`MOT1209/Alking-Duo`, pushed to `main` on 2026-12-11). It is not inside `mein-wep`.

### Probe A results (corrected)

- Encoder enumeration uses three separate `MFTEnumEx` queries. Hardware (flag `0x4`): 2 entries, both "Intel® Quick Sync Video H.264 Encoder MFT", CLSID `{4be8d3c0-0515-4a37-ad55-e4bae19af471}`. Software synchronous (`0x1`): 1 entry, "H264 Encoder MFT", CLSID `{6ca50344-051a-4ded-9779-a43305165e35}`. Software asynchronous (`0x2`): 0 entries.
- Friendly names are read with `MFTGetInfo` by CLSID. The activate object does not carry the name attribute (`MF_E_ATTRIBUTENOTFOUND`).
- **Not tested:** activating the hardware MFT and encoding a frame. Enumeration alone does not prove the encoder works.

### WGC probe status

- Builds without warnings. The machine-specific SDK path has been removed. The project now copies `Windows.winmd` from the installed SDK's `UnionMetadata\Facade` into the build folder, found via `Program Files`. Requirement: Windows 10/11 SDK installed.
- Runtime: **fails.** `GraphicsCaptureItem` cannot be created: `IGraphicsCaptureItemInterop.CreateForMonitor` returns `S_OK` with a null pointer. Two signature variants (`in Guid`, `ref Guid`) gave the same result. Cause not yet found.
- No frame rate, CPU, or capture result exists yet.

### Architecture items not yet done

- The IddCx-to-Agent communication decision record (`docs/Architecture/IDDCX_IPC_DESIGN.md`) has **not been written**. It stays open for Phase 3.

---

## 2. Technology compatibility assessment

| Technology | Fit | Notes |
|---|---|---|
| .NET 10 | OK | SDK present. |
| WinUI 3 vs WPF | WPF recommended for Phase 1 | Lower packaging friction for a tray app. [Unverified] |
| Windows Graphics Capture (WGC) | OK for Mirror | Works on Windows 11; see R2. [Docs] |
| Media Foundation H.264 | OK | Hardware MFT via a D3D11 device manager; software MFT as fallback. [Docs] |
| WebRTC in .NET | **Risk** | No official .NET WebRTC stack. Options: (a) a native libwebrtc wrapper; (b) a custom H.264 RTP sender with SRTP. Choose after a prototype (R3). |
| IddCx | OK but gated | Official samples exist; needs WDK, signing and admin install. [Docs] |
| React + Vite + TypeScript | OK | Build the iPad app as a static bundle served by the agent over HTTPS. |

---

## 3. Windows driver requirements (IddCx)

From the [IddCx overview](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/indirect-display-driver-model-overview) and the [IddCx version notes](https://learn.microsoft.com/en-us/windows-hardware/drivers/display/iddcx-versions):

- The IDD is a **UMDF** driver. It must not call GDI, windowing APIs, OpenGL or Vulkan.
- Build it as a **universal Windows driver** with the WDK. Target IddCx **1.9 or later**: 1.9 disallows UMDF process pooling and needs a unique `DeviceGroupId` in the INF.
- Microsoft's Windows Driver Samples contain the reference IddCx sample. Community projects exist (e.g. `gnif/IndirectDisplay`, `VirtualDrivers/Virtual-Display-Driver`); use them only for study, after a licence check.
- **Signing:** a production install on Windows 11 needs a driver package signed through the Microsoft Partner Center / Hardware Dev Center (attestation or WHQL). Test-signing is development-only and must not ship (prompt rule). [Docs]
- **Installation:** requires administrator rights; the installer must support clean uninstall with no ghost monitors. [Unverified]
- **Blocker today:** a signed production driver needs a Partner Center / Hardware Dev Center account. This is decision D2.

---

## 4. Safari limitations (iPadOS)

- H.264 is Safari's primary WebRTC video codec and is hardware-backed. Offer **H.264 only** for video, with the profile negotiated. [Docs]
- Historical reports (iOS 12–15) mention a limited number of hardware H.264 encoder sessions and renegotiation problems. Treat as **[Unverified]**; test renegotiation on a real iPad (R5).
- Some iPad models had VP9 decode gaps; do not depend on VP9 or AV1.
- Bitrate ceilings were reported on some iOS versions. Measure on the target iPad before fixing bitrate targets (R5).
- **Secure context:** the page must be served over HTTPS (or `localhost`) for WebSocket-over-TLS and other modern APIs. A local CA on Windows with its root installed on the iPad is the clean option. A self-signed certificate must be trusted manually on iPadOS (Settings › General › About › Certificate Trust Settings). [Docs / Unverified]
- **Backgrounding:** iPadOS suspends the page when the app is backgrounded. Treat a suspended session as disconnected and reconnect on resume, without re-pairing.
- **Fullscreen:** use the home-screen web app (`apple-mobile-web-app-capable`) to remove browser chrome. Do not rely on the Fullscreen API on iPhone; on iPad it works only after a user gesture.
- **Touch:** use Pointer Events. Two-finger gestures must be implemented in the page.

---

## 5. Security architecture

Implements `prompt.txt` §7. Concrete design:

- **Pairing:** the agent shows a one-time code (6 digits or QR), valid for 2 minutes. On a valid code the agent issues a 256-bit random device token; only its hash is stored. Five failed attempts trigger a 5-minute lockout.
- **Authorization:** every WebSocket connection carries the device token, checked against the device store. Unknown devices are rejected; nothing is auto-accepted.
- **Session expiry:** tokens expire after a configurable idle period (default 30 days); live sessions are re-validated every 15 minutes.
- **Revocation:** revoking a device in the agent UI closes its live session at once and blocks reconnection.
- **TLS:** the agent creates a local CA on first run; the CA key is protected with DPAPI. The server certificate is issued for the LAN address. The iPad trusts the local CA.
- **DTLS-SRTP:** provided by WebRTC; verify the DTLS fingerprint received over the signaling channel.
- **Network:** listen only on the private network profile; firewall rule limited to the agent executable and its ports; no UPnP; no public listeners.
- **Input:** disabled by default; an enable toggle in the agent UI; every input message is schema-validated and rate-limited, and rejected unless control is enabled and the device is paired.
- **Secrets:** no hardcoded credentials or API keys; `.gitignore` must exclude certificates and key stores.
- **Telemetry:** none. Logs stay local.

---

## 6. Performance risks

| ID | Risk | Severity | Mitigation |
|---|---|---|---|
| R1 | IddCx driver cannot be signed for production → Extend cannot ship | **High** | Decision D2; ship Mirror first (Phase 2) |
| R2 | WGC: `CreateForMonitor` regressions on some Windows 11 builds; capture border on older builds | Medium | Display-ID path as fallback; test on exact target builds |
| R3 | No mature .NET WebRTC stack | **High** | Prototype in Phase 1 before choosing (Prototype B) |
| R4 | Weak CPU (N5030) on the test machine; software H.264 at 1080p60 will not keep up | High | Quick Sync hardware MFT first; software fallback capped at 720p30 |
| R5 | iPad Safari H.264 limits and renegotiation (historical reports) | Medium | Real-device test matrix (Phase 2) |
| R6 | Wi-Fi jitter and loss; adaptive loop oscillation | Medium | Hysteresis, slow ramp-up, WebRTC `getStats` on the iPad side |
| R7 | Frame copies (GPU → CPU → encoder) cost CPU and memory | Medium | Keep frames as D3D11 textures through the MFT |
| R8 | Ghost virtual monitors after a crash | Medium | Startup cleanup of driver device nodes; clean uninstall path |
| R9 | iPadOS backgrounding | Low–Medium | Auto-reconnect; treat as disconnect |

---

## 7. Repository structure

Baseline: `prompt.txt` §9. Proposed additions:
- `docs/Architecture/DECISIONS.md` — decision log (prompt rule 13).
- `windows-agent/Streaming/Native/` — WebRTC native wrapper, if chosen.
- `tests/Hardware/` — manual real-device checklists and `RESULTS.md`, kept apart from automated tests.

---

## 8. Development phases

Gates from `prompt.txt` §10, unchanged:

| Phase | Goal | Gate |
|---|---|---|
| 0 | Audit (this document) and decisions | Owner reviews this document |
| 1 | Agent foundation, iPad UI shell, discovery, pairing, WebSocket, diagnostics | Secure pairing works between a real iPad and the agent |
| 2 | Mirror MVP (WGC, H.264, WebRTC, adaptive quality, reconnect) | Real Windows screen visible on the real iPad; test matrix recorded |
| 3 | IddCx Extend | Windows lists the iPad as a monitor; windows move to it; no ghost monitor after disconnect |
| 4 | Touch and input | Input works only when enabled and paired |
| 5 | Optimization and stability | Long-running session results recorded |
| 6 | Installer, uninstaller, driver workflow, docs | A new user installs and uses both modes |

---

## 9. Acceptance criteria (Phase 1 summary)

- Agent starts and shuts down cleanly; tray UI shows status.
- iPad discovers the agent on the LAN without a hardcoded address.
- Valid one-time code pairs the device; invalid codes are rejected and rate-limited.
- Unpaired clients cannot open signaling.
- Revocation closes the live session and blocks reconnection.
- All of the above tested on **real hardware** (Windows 11 + iPad Safari), results in `tests/Hardware/RESULTS.md`.

---

## 10. Estimated implementation complexity

| Area | Complexity | Notes |
|---|---|---|
| Agent foundation, pairing, TLS | Medium | Well understood |
| Mirror (WGC + MFT + WebRTC) | **High** | WebRTC integration is the main unknown |
| Adaptive quality engine | Medium | Needs real network tests |
| IddCx Extend, signing, installer | **Very high** | Depends on signing account and WDK |
| Touch and input | Medium | SendInput is simple; gesture mapping needs iteration |
| Installer and uninstaller | Medium–High | Driver install must be clean |
| Automated tests | Medium | Unit and protocol tests feasible; WebRTC and driver tests mostly manual |

---

## 11. Features that cannot yet be guaranteed

1. **Production Extend (IddCx)** — cannot ship without a Microsoft-signed package. Development test-signing is possible after installing the WDK, but it is not a release path.
2. **WebRTC in .NET** — possible, but no official stack; must be proven by prototype.
3. **Target frame rates on iPad Safari** — 1080p60 is a target, not a guarantee; the iPad model and Wi-Fi decide it.

---

## 12. Open decisions for the owner

- ~~**D1 — Repository**~~ resolved: own repository.
- **D2 — Driver signing:** is there a Partner Center / Hardware Dev Center account? Without it, Extend is development-only.
- **D3 — Hardware:** which iPad model and iPadOS version is the test device? Is a Windows machine with a discrete GPU available?
- **D4 — WebRTC approach:** accept a native libwebrtc wrapper (more build complexity) or a lighter custom RTP path (more own code)?

---

## 13. Next steps (not yet done)

1. Install the WDK matching the installed Windows 11 build (needed before any driver work).
2. Prototype A: WGC capture of one monitor → Quick Sync H.264 MFT → measure fps and CPU on this N5030 machine.
3. Prototype B: WebRTC H.264 stream from a .NET process to desktop Safari, then to the real iPad.
4. Prototype C: build the IddCx sample unsigned, install in a test VM, confirm the monitor appears.

No prototype has been run. Results will go into `docs/Architecture/PROTOTYPES.md` once they exist.

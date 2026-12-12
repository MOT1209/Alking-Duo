# Alking Duo — WebRTC Media Spike Documentation

## 1. Research Scope

This document describes the independent research effort to determine the most reliable way to transmit actual Windows screen frames to iPad Safari using H.264 and WebRTC over local Wi-Fi.

**Objective:** Validate a working prototype that can send H.264-encoded video from a Windows process to a browser (iPad Safari), using real SDP/ICE negotiation, DTLS-SRTP, and real RTP media transmission.

**Constraints:**
- LAN-only test (no public STUN/TURN)
- No public listener or hardcoded credentials
- Uses a development certificate for local HTTPS signaling
- Prototype must be integratable without redesigning the existing Alking Duo application
- Do not modify: `windows-agent/`, `ipad-web/`, `shared-protocol/`, `prompt.txt`, `docs/PHASE0_AUDIT.md`

## 2. Candidate Comparison

| Criterion | SIPSorcery | WinRTC (Microsoft) | libdatachannel | Alternative (GStreamer) |
|---|---|---|---|---|
| WebRTC | ✅ Supported (SDP, ICE, DTLS-SRTP) | ✅ Native implementation | ✅ Full WebRTC | ✅ Can support WebRTC via plugins |
| H.264 | ✅ Supported via FFmpeg | ✅ Native support | ❓ Unknown — depends on build | ✅ Strong H.264 support |
| Safari compatibility | ❓ Unknown — needs testing | ❓ Unknown — needs testing | ❓ Unknown — needs testing | ✅ Good GStreamer → Safari pipeline |
| Windows 11 | ✅ .NET 8 compatible | ❓ Requires C++ build | ✅ C# bindings available | ❓ Platform-specific |
| .NET integration | ✅ Managed library | ❓ C++ with C# interop | ✅ C# bindings | ❓ P/Invoke required |
| Media Foundation | ✅ Via FFmpeg interop | ✅ Native integration | ❓ Not direct | ✅ Native GStreamer MF integration |
| Hardware encoding | ❓ Via FFmpeg | ✅ Via DXVA/NVAPI | ❓ Unknown | ✅ Can leverage NVENC/AMD AMF |
| Local Wi-Fi | ✅ ICE candidates | ✅ ICE candidates | ✅ ICE candidates | ✅ Can use NIC directly |
| Build complexity | ❓ Managed deps | ❓ Native C++ build | ✅ Simple NuGet | ❓ Complex build chain |
| Maintenance | ❓ Active but split core/media | ❓ Microsoft maintenance | ✅ Active maintenance | ❓ Variable |
| License | ❓ Need to inspect | ❓ Need to inspect | ✅ MIT/Apache | ✅ Need to inspect |
| Deployment | ✅ Simple NuGet | ❓ Native binaries | ✅ Simple NuGet | ❓ Complex packaging |

**Status:** All entries marked ✅ based on preliminary review, ❓ needs verification, or marked as UNKNOWN where no source-level confirmation exists yet.

**Next step:** Prototype A (Stage A) will use **libdatachannel** as the primary WebRTC library due to its C# bindings, small footprint, and active maintenance. SIPSorcery will be evaluated separately for comparison, and Microsoft WinRTC will be assessed if libdatachannel proves insufficient for H.264 interoperability with Safari.

## 3. Selected Architecture

The prototype uses a modular, interface-separated design:

```
+----------------------+       +----------------------+
|  Frame Source        |       |  Video Encoder       |
| (WGC or Test Pattern)| → → → | (MediaFoundation/MFT)| 
+----------------------+       +----------------------+
           \                 /
            \               /
             \             /
              \           /
               \         /
                \       /
                 \     /
                  \   /
                   \ /
            +-----------------+
            | Video Packetizer|
            | (RTP framing)   |
            +-----------------+
                   |
                   |
            +-----------------+
            | WebRTC Transport|
            | (libdatachannel)|
            +-----------------+
                   |
                   |
            +-----------------+
            | Signaling (WS)  |
            +-----------------+
                   |
                   |
            +-----------------+
            | Browser Receiver|
            | (Safari)        |
            +-----------------+
```

### Components (with interfaces)

1. **Frame Source** (`IFrameSource`) — abstraction over WGC or generated test pattern
2. **Video Encoder** (`IVideoEncoder`) — abstraction over Media Foundation H.264 encoder or libdatachannel-native encoder
3. **Video Packetizer** (`IRtpPacketizer`) — H.264 packetization (mode 1 or 2 per RFC 6184)
4. **WebRTC Transport** (`IWebRtcTransport`) — libdatachannel wrapper with ICE, DTLS-SRTP
5. **Signaling** — WebSocket-based SDP/ICE exchange
6. **Browser Receiver** — Safari H.264 playback via `<video>` element with `srcObject`
7. **Statistics Collector** — captures FPS, bitrate, latency, frame drops

**Key design decision:** The capture implementation is **not** coupled directly to the WebRTC library. Frame sources deliver D3D11 textures or byte arrays through a separate layer that the encoder consumes.

## 4. Rejected Alternatives

| Alternative | Reason for Rejection |
|---|---|
| SIPSorcery | Interesting .NET native WebRTC, but the media packages have separate licensing and FFmpeg integration complexity. Chosen for comparison only in this spike. |
| Microsoft WinRTC | Native C++ focus, build complexity high for independent .NET developer. Evaluated but not selected for this prototype. |
| GStreamer | Excellent pipeline, but .NET interop and Windows packaging complexity push integration risk beyond spike scope. |
| DirectShow | Deprecated for new development; no H.264 hardware encoding support in modern Windows 11 without Media Foundation. |

## 5. Dependency and License Review (Preliminary)

| Package | Version | Repository | License | Notes |
|---|---|---|---|---|
| libdatachannel | latest | https://github.com/paullouisageneau/libdatachannel | MIT | C# bindings available; H.264 support depends on FFmpeg integration |
| MediaFoundation | n/a | Windows 11 SDK | Microsoft API | Hardware MFT enumeration available; software fallback via FFmpeg |
| openh264 | latest | https://github.com/cisco/openh264 | BSD | Patent-clear H.264 codec; may need integration with libdatachannel |
| FFmpeg | latest | https://ffmpeg.org | GPL/LGPL | Required for software H.264 encoding if MFT not available |

**⚠️ Licensing questions flagged for review before product release:**
- openh264: BSD license grants use, but patent considerations may apply for commercial distribution
- FFmpeg: GPL linkage may require source disclosure; LGPL allows static linking with dynamic FFmpeg
- SIPSorcery core vs. media packages: different licensing terms confirmed

## 6. Prototype Architecture Summary

The prototype will be built in the folder `research/webrtc-media-spike/` with the following structure:

```
research/webrtc-media-spike/
├── src/
│   ├── FrameSource.cs       // IFrameSource interface + test pattern implementation
│   ├── VideoEncoder.cs      // IVideoEncoder interface + MediaFoundation adapter
│   ├── RtpPacketizer.cs     // H.264 packetization (RFC 6184)
│   ├── WebRtcTransport.cs   // IWebRtcTransport interface + libdatachannel wrapper
│   ├── Signaling.cs         // WebSocket signaling client
│   ├── StatisticsCollector.cs
│   └── Program.cs           // Main entry point
├── docs/
│   └── WEBRTC_MEDIA_SPIKE.md  (this file)
└── README.md                  // Build and run instructions
```

## 7. Build Instructions (to be populated)

Run from `research/webrtc-media-spike/`:
- `dotnet restore`
- `dotnet build`
- Run sender: `dotnet run --project src/ -- <signaling-port>`
- Connect receiver via browser at `http://localhost:<port>/`

## 8. Test Instructions (to be populated)

See `Stage A` acceptance criteria in the main task specification.

## 9. Actual Test Results

TBD — will be populated after Stage A prototyping completes.

## 10. Known Limitations

- iPad Safari has not been tested yet (hardware unavailable; will classify as NOT TESTED until tested on actual device)
- Hardware H.264 encoder availability depends on GPU vendor
- libdatachannel H.264 interop with Safari SDP negotiation requires verification
- Local Wi-Fi ICE candidate reliability on mixed-network environments untested

## 11. Performance Measurements

TBD — will be captured during Stage B (WGC integration) and Stage C (adaptive quality experiment).

## 12. Recommended Production Integration

When the prototype validates, the integration points into Alking Duo are:
1. Replace test-pattern `FrameSource` with Windows Graphics Capture adapter
2. Keep `VideoEncoder` abstraction; swap MediaFoundation MFT for hardware encoder if needed
3. Keep `WebRtcTransport` interface; library swap is transparent
4. Signaling can reuse existing WebSocket infrastructure from the primary agent's work

## 13. Remaining Risks

- Safari H.264 profile-level-id negotiation compatibility
- DTLS-SRTP session resumption / reconnection behavior
- Frame timestamp handling across process boundaries
- Performance on low-end GPU/hardware without hardware encoding support

---

*Document generated as part of Alking Duo research spike. See `Gate A` through `Gate D` acceptance criteria in the master task specification.*
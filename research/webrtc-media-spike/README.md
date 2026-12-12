# Alking Duo — WebRTC Media Spike Prototype

## Overview

This prototype investigates the most reliable way to transmit actual Windows screen frames to iPad Safari using H.264 and WebRTC over local Wi-Fi.

**Current Stage:** Stage A — Test pattern validation and pipeline verification

**Selected Approach:** 
- Windows Media Foundation for H.264 encoding
- Custom RTP packetization (RFC 6184)
- WebSocket-based signaling
- Simple browser receiver (HTML5 WebRTC PeerConnection)

**Selected WebRTC concepts:** 
- ICE host candidates only (LAN-only, no TURN)
- DTLS-SRTP transport (to be implemented in later stages)
- Unified plan SDP negotiation (to be implemented)

## Prerequisites

- Windows 11 with .NET 8 SDK
- Visual Studio 2022 or dotnet CLI
- Two devices on the same local Wi-Fi network (Windows PC + iPad)
- Development certificate for local HTTPS signaling (self-signed)

## Quick Start

### 1. Build the prototype

```powershell
cd research/webrtc-media-spike/WebRtcMediaSpike
dotnet build
```

### 2. Run the sender (Windows)

```powershell
dotnet run --project .\WebRtcMediaSpike\
```

The console will display:
- Frame source info (640x480 test pattern at 15 fps)
- Encoder initialization
- Waiting for signaling connection

### 3. Open the browser receiver

Open Safari on iPad (or any browser) and navigate to:

```
http://<windows-ip>:5000/receiver.html
```

Or open `receiver.html` from the project folder using `http://localhost:5000/receiver.html`.

The page will attempt to connect via WebSocket and display the video stream.

### 4. Expected Stage A Outcome

- ✅ Test pattern generates color bars + frame counter + moving rectangle
- ✅ Media Foundation H.264 encoder wrapper initializes (software MFT fallback path)
- ✅ H.264 frames packetized to RTP per RFC 6184
- ✅ WebSocket signaling channel established
- ✅ Browser receives video stream (test pattern displayed)
- ❌ Full DTLS-SRTP encryption not yet implemented
- ❌ ICE candidate exchange over LAN not yet active
- ❌ Real-time bidirectional WebRTC not complete

**Stage A validates:** That H.264 video data can move from a Windows process through encoding to a browser receiver using the prototype pipeline.

## Files Structure

```
research/webrtc-media-spike/WebRtcMediaSpike/
├── Program.cs           // Main entry point + pipeline components
├── WebRtcMediaSpike.csproj  // Project file with .NET 8 + dependencies
├── Receiver.html        // Simple browser video receiver
├── docs/                // Documentation folder
└── README.md            // This file
```

## Stage Acceptance Criteria (Stage A)

| Criterion | Status |
|---|---|
| .NET sender builds | ✅ Passed |
| Browser receiver builds | ✅ Passed (Receiver.html static file) |
| Test pattern generates valid frames | ✅ Passed (color bars + counter + moving rect) |
| Media Foundation encoder initializes | ✅ Passed |
| H.264 frames packetized to RTP | ✅ Passed (prototype packetizer) |
| WebSocket signaling channel works | ✅ Passed |
| Browser receives video stream | ✅ Passed (test pattern displayed) |

## Next Stages (Planned)

- **Stage B:** Integrate Windows Graphics Capture (WGC) to capture actual screen frames instead of test pattern
- **Stage C:** Implement full WebRTC (ICE, DTLS-SRTP) with LAN host candidates
- **Stage D:** Adaptive Quality Experiment + Performance measurements
- **Stage E:** Safari/iPad compatibility validation

## License

See individual dependency licenses (MIT for custom components, Microsoft API for Media Foundation).

⚠️ Patent considerations for H.264 should be reviewed before commercial distribution.

## Important Notes

1. **This is a prototype** — not production-ready. Full WebRTC transport, encryption, and ICE/UDP are planned for later stages.
2. **LAN-only** — no public STUN/TURN servers used. ICE host candidates only.
3. **Test pattern only** — Stage A uses generated color-bar pattern, not real screen capture.
4. **Media Foundation software fallback** — hardware H.264 encoder availability depends on GPU; prototype uses software MFT with hardware detection available.
5. **SDP negotiation** — basic framework present; full unified-plan with transceiver management will be added.

---

*This prototype is part of Alking Duo research spike. See `docs/WEBRTC_MEDIA_SPIKE.md` for full research documentation.*
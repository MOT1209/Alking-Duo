# Alking Duo

Alking Duo turns an iPad into a second display for a Windows PC. This repository holds the early work: Phase 0 investigation and the first pieces of Phase 1.

> **Status: early development. Not a working product yet.**
> The Windows Agent, the iPad app, network discovery and streaming are not built. Nothing here has been tested on a real iPad.

## What exists today

| Part | Path | State |
|---|---|---|
| Pairing logic (single-use codes, rate limits, device tokens, revocation) | `src/AlkingDuo.Pairing` | Implemented, unit tests pass (19 of 19) |
| Device storage in SQLite (hashes only) | `src/AlkingDuo.Pairing/SqliteDeviceStore.cs` | Implemented, tested across restarts |
| Media Foundation encoder probe | `prototypes/probe` | Works on the test machine |
| Windows Graphics Capture probe | `prototypes/wgc-probe` | Does not capture yet (see below) |
| Architecture and decisions | `docs/Architecture`, `docs/PHASE0_AUDIT.md`, `docs/PHASE1_STATUS.md` | Current |

## Known problems

- **WGC capture:** `CreateForMonitor` returns `S_OK` with a null item on the test machine. The cause is not known.
- **Virtual display (IddCx):** the driver is not built. Its design is open (`docs/Architecture/IDDCX_IPC_DESIGN.md`).
- **Signing:** a production driver needs a Microsoft signing account. Not decided.

## Requirements

- Windows 10 (19041) or later, Windows 11 tested
- .NET SDK 10.0
- For the probes: a machine with a display and a hardware H.264 encoder is useful, but not required to run the tests

## Build and test

```powershell
dotnet test tests/AlkingDuo.Pairing.Tests
```

The pairing tests use a temporary SQLite file and a manually advanced clock. They need no network and no iPad.

## Repository layout

```
src/AlkingDuo.Pairing/        Pairing logic and SQLite storage
tests/AlkingDuo.Pairing.Tests xUnit tests for pairing and storage
prototypes/                   Throwaway probes (not product code)
docs/                         Audit, decisions, status and design records
```

## Security notes

- Pairing codes are single-use, expire after 2 minutes, and are rate-limited per client and globally.
- Device tokens are 256-bit random values. Only their SHA-256 hashes are stored.
- `SQLitePCLRaw.lib.e_sqlite3` is pinned to 2.1.14 because versions up to 2.1.11 have a known high-severity vulnerability (GHSA-2m69-gcr7-jv3q).

## License

All rights reserved. No license is granted to use, copy or distribute this code. See `LICENSE`.

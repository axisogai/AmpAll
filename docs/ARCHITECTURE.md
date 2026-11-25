# AmpAll architecture

## Goals

AmpAll provides local editing and preset management for Line 6 AMPLIFi hardware, with Windows and Android clients. Line 6 cloud access is explicitly out of scope.

## Platform clients

### Windows

The initial Windows baseline is the C# Windows Forms project `AMPLIFiRemoteTest-v1.5.7-net48-source.zip`, targeting .NET Framework 4.8. Its Bluetooth SPP transport, UI and preset tooling must be reviewed and migrated as a complete, buildable application before feature work is layered on top.

### Android

The initial Android baseline is the Kotlin / Jetpack Compose project in the private repository `axisogai/amplifree-grafico`, branch `graphic-ui`. Preserve the original branch and commit history as a reference while importing the source into this repository.

## Shared specifications

The `shared/` area is for platform-neutral protocol documentation, byte-level test vectors, preset-format specifications, symbol/catalog metadata and compatibility notes. Do not force a shared runtime library prematurely: the current Windows .NET Framework and Android Kotlin codebases have different runtimes. A shared library can be considered after protocol behavior and data contracts are stable.

## Bluetooth and protocol boundaries

Each platform owns its Bluetooth connection lifecycle and operating-system integration. Protocol framing, service identifiers, record formats, symbol-table rules and preset serialization should be documented independently of either UI.

## Safety and data integrity

- Prefer read-only discovery and preset reads during initial hardware validation.
- Never treat a timeout or lost connection during a write as proof that the write failed; reconcile device state by reading it back.
- Back up an existing preset and verify the backup before overwriting it.
- Verify every write by reading the stored bytes back and comparing them with the intended payload.
- Keep unknown or unsupported preset records intact when round-tripping binary data.
- Clearly distinguish confirmed AMPLIFi 75 behavior from behavior inferred from other AMPLIFi models or synthetic tests.

## Offline scope

Core functionality must work without internet access. No Line 6 cloud APIs, account login, remote tone catalog, or cloud-dependent workflow is part of the product scope.

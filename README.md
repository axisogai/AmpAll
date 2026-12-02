# AmpAll

AmpAll is a multiplatform desktop and mobile application for local control of Line 6 AMPLIFi amplifiers.

## Platforms

- **Windows** — desktop application, initially based on the existing AMPLIFiRemoteTest C# / Windows Forms codebase targeting .NET Framework 4.8.
- **Android** — mobile application, initially based on the existing Kotlin / Jetpack Compose project.

## Project principles

- Local Bluetooth communication for amplifier control; investigate USB as a separate transport/audio capability. No dependency on Line 6 cloud services.
- Preserve the existing Windows and Android implementations during migration.
- Treat protocol reverse-engineering notes and hardware observations as evidence, distinguishing confirmed behavior from hypotheses.
- Protect presets: reads and exports first; writes, renames, and destructive operations require verified backups and read-back confirmation.
- Keep platform-specific Bluetooth transports separate while documenting shared protocol and preset formats.

## Repository layout

```text
windows/       Windows desktop application
android/       Android application
shared/        Platform-neutral specifications and test vectors
docs/          Architecture, migration and hardware-validation notes
tests/         Cross-platform protocol fixtures and validation material
.github/       CI workflows
```

The Android project has been imported in full from the `graphic-ui` source baseline. The Windows v1.5.7 source archive has been inspected and documented, but its files are not yet imported. The original repositories and source archive remain unchanged reference copies until migration and builds are verified.

## USB status

The AMPLIFi 75 enumerates as USB Audio Class 2.0 stereo I/O and exposes two vendor-specific Bulk interfaces. Static analysis of the supplied Line 6 driver confirms a proprietary message IOCTL and distinct RAWUSB / USB-control-packet message paths. Independent reverse-engineering of the sibling AMPLIFi TT maps the matching interface/endpoint layout to CtrlPipe and MsgPipe and identifies EP0 requests used by the official firmware updater. That same TT investigation found that the stock Bluetooth Editor session does not open when simply sent over either USB Bulk pipe. This is strong family-level evidence, not a direct negative test on the AMPLIFi 75: USB preset/effect editing on its stock firmware remains unproven and is not implemented. AmpAll has not sent USB commands. A fixed, read-only version-query script is prepared but has not been run: `tools/windows/Query-AmplifiUsbVersion.ps1`. See [USB feasibility and safe test plan](docs/usb/amplifi75-usb-feasibility.md) for the evidence and limits. The read-only inventory script is at `tools/windows/Inspect-AmplifiUsb.ps1`.

## Current status

See [migration status](docs/MIGRATION.md) and [architecture](docs/ARCHITECTURE.md).

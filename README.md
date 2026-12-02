# AmpAll

AmpAll is a multiplatform desktop and mobile application for local control of Line 6 AMPLIFi amplifiers.

## Platforms

- **Windows** — desktop application based on the AMPLIFiRemoteTest C# / Windows Forms baseline, targeting .NET Framework 4.8.
- **Android** — mobile application based on the Kotlin / Jetpack Compose project.

## Project principles

- Local Bluetooth communication for amplifier control; investigate USB as a separate transport/audio capability. No dependency on Line 6 cloud services.
- Preserve source provenance for both platforms.
- Treat protocol reverse-engineering notes and hardware observations as evidence, distinguishing confirmed behavior from hypotheses.
- Protect presets: reads and exports first; writes to the amplifier and destructive operations require verified backups and read-back confirmation.
- Keep platform-specific Bluetooth transports separate while documenting shared protocol and preset formats.

## Repository layout

```text
windows/       Windows desktop baseline archive and source overlays
android/       Android application
shared/        Platform-neutral specifications and preset codec
docs/          Architecture, migration and hardware-validation notes
tests/         Cross-platform protocol fixtures and validation material
.github/       CI workflows
```

## Migration and build status

The Android source tree was imported in full from the `graphic-ui` baseline (127/127 files, including binary resources). The Windows v1.5.7 source archive is committed unchanged at `windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip`. The repository also contains the shared C# preset codec and Windows source overlays for the local binary preset editor and SPP state-machine updates.

The Windows workflow extracts the archived baseline, applies the overlays and shared codec, runs the offline codec self-tests, and builds the .NET Framework 4.8 application. Both Android and Windows CI builds passed on the merge commit `72320dfa9a0b03790029525b74083beb16dc47aa`. The original 70-file Windows baseline is retained as an archive rather than fully expanded into ordinary tracked source files; see [migration status](docs/MIGRATION.md).

The local binary editor has automated coverage for shorter/longer preset names, offset recalculation, later parameter edits and trailing-byte preservation. The Build 116 Windows application also passed the manual local rename/save/reopen check with both shorter and longer names. Manual local parameter persistence checks have now passed for:
- Integer: `Amp / Solo100Head / GainState` (`Key=3`, `Type=1`) changed from `1` to `2`, saved to a new file, and retained after closing and reopening.
- Float: `Amp / Solo100Head / BassState` changed from `0.423511` to `0.456789`, saved as `Lead the Way - Teste Float.bin`, and retained after closing and reopening.

These are local file round-trip tests only. They do not establish valid hardware parameter ranges or authorize sending edited files to the amplifier. No hardware write test has been performed or authorized.

## USB status

The AMPLIFi 75 enumerates as USB Audio Class 2.0 stereo I/O and exposes two vendor-specific Bulk interfaces. Static analysis of the supplied Line 6 driver confirms a proprietary message IOCTL and distinct RAWUSB / USB-control-packet message paths. Independent reverse-engineering of the sibling AMPLIFi TT maps the matching interface/endpoint layout to CtrlPipe and MsgPipe and identifies EP0 requests used by the official firmware updater. That same TT investigation found that the stock Bluetooth Editor session does not open when simply sent over either USB Bulk pipe. This is strong family-level evidence, not a direct negative test on the AMPLIFi 75: USB preset/effect editing on its stock firmware remains unproven and is not implemented. AmpAll has not sent USB commands. A fixed, read-only version-query script is prepared but has not been run: `tools/windows/Query-AmplifiUsbVersion.ps1`. See [USB feasibility and safe test plan](docs/usb/amplifi75-usb-feasibility.md) for the evidence and limits. The read-only inventory script is at `tools/windows/Inspect-AmplifiUsb.ps1`.

## Project documentation

See [migration status](docs/MIGRATION.md) and [architecture](docs/ARCHITECTURE.md).

# AmpAll

AmpAll is a multiplatform desktop and mobile application for local control of Line 6 AMPLIFi amplifiers.

## Platforms

- **Windows** — desktop application, initially based on the existing AMPLIFiRemoteTest C# / Windows Forms codebase targeting .NET Framework 4.8.
- **Android** — mobile application, initially based on the existing Kotlin / Jetpack Compose project.

## Project principles

- Local Bluetooth communication with the amplifier; no dependency on Line 6 cloud services.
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

## Current status

See [migration status](docs/MIGRATION.md) and [architecture](docs/ARCHITECTURE.md).

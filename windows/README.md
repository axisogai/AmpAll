# Windows desktop application

## Source baseline

The Windows application source is available in the Library archive:

`AMPLIFiRemoteTest-v1.5.7-net48-source.zip`

- Application: C# / Windows Forms
- Target framework: .NET Framework 4.8
- Archive inventory: 70 files, approximately 1.5 MB uncompressed
- Source date: 2026-11-21

## Migration status

The source archive has been inspected, but its files have **not yet been copied into this repository**. The original archive remains unchanged.

The project includes:
- Windows Forms application entry point and UI
- Bluetooth SPP session state machine and RobustSerial framing
- Preset and symbol-table readers
- Model/effect catalogs and symbol-table binary assets
- Protocol notes, validation vectors and a sample `.l6p` preset

The archive's `BUILD_STATUS.txt` explicitly says that a C# compilation has not yet been run. The next validation must restore NuGet packages and build on a Windows runner with .NET Framework 4.8 reference assemblies.

## Safety boundary

The v1.5.7 baseline is a protocol/transport diagnostic. Its documented explicit SPP start sends IAP startup messages and empty control frames; it does not send Editor/Librarian preset commands or change amplifier parameters. Preserve that boundary during initial migration and hardware validation.

Do not add Line 6 cloud dependencies.

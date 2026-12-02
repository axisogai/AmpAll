# Windows source archive

The unchanged source archive is committed at:

`windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip`

It contains the 70-file C# / Windows Forms baseline targeting .NET Framework 4.8. Its source date is 2026-11-21. The archive is retained as a provenance-preserving reference and is not expanded into the repository's tracked tree.

The `.github/workflows/build-windows.yml` workflow extracts this archive on a Windows runner, applies the AmpAll overlays from `windows/overlays/`, integrates the shared codec from `shared/preset-format/csharp/`, runs offline self-tests and builds the application.

Keep this archive unchanged. Do not upload firmware, proprietary Line 6 application binaries, credentials, or unrelated captures here. The archive SHA-256 should be recorded in the migration notes when independently verified.

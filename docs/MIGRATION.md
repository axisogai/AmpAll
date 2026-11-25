# Migration status

## Source repositories and artifacts

| Source | Purpose | Current reference |
|---|---|---|
| `axisogai/amplifree-grafico`, branch `graphic-ui` | Android Kotlin application | Commit `cd4fc3589f7a582300b9f2baca9447874c08bcce` |
| `AMPLIFiRemoteTest-v1.5.7-net48-source.zip` | Windows Forms / C# application | Library source archive dated 2026-11-21 |
| `AMPLIFi Remote 2.61.0.zip` | Official Android application reference package | Retain as analysis material; do not redistribute its proprietary binaries |

## Migration rules

1. Keep both original sources unchanged during migration.
2. Import complete source trees, including project files, resources, catalogs, tests, notices and technical reports.
3. Preserve provenance: record the source repository, branch/commit or archive version for each imported platform.
4. Do not silently merge similarly named files from the two platforms.
5. Establish reproducible builds for each platform before declaring migration complete.
6. Run static tests and compare imported file inventories against their source inventories.
7. Keep hardware-dependent tests clearly marked; a successful build is not proof of Bluetooth compatibility.

## Initial checklist

- [x] Create private AmpAll repository.
- [x] Confirm GitHub access to AmpAll and Android source repository.
- [x] Identify Android source branch and baseline commit.
- [x] Locate latest Windows .NET Framework 4.8 source archive.
- [ ] Import Windows source tree and verify inventory.
- [x] Import Android source tree and verify inventory (127/127 files, including binary resources).
- [x] Add Android CI workflow for integration branches.\n- [ ] Add Windows CI workflow after importing and validating the Windows project.
- [ ] Build both applications from AmpAll.
- [ ] Perform safe read-only AMPLIFi 75 hardware validation.

## Important

The Android source tree has been imported and its file inventory matches the source branch. Its first CI run is in progress. The Windows source archive is available for migration, but has not yet been imported. Do not treat this repository as a complete application until the Windows import and clean builds are verified.

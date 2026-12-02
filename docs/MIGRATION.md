# Migration status

## Source repositories and artifacts

| Source | Purpose | Current reference |
|---|---|---|
| `axisogai/amplifree-grafico`, branch `graphic-ui` | Android Kotlin application | Commit `cd4fc3589f7a58230029525baca9447874c08bcce` |
| `windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip` | Windows Forms / C# application baseline | Unchanged 70-file archive, source date 2026-11-21 |
| `windows/overlays/AMPLIFiRemoteTest/` | AmpAll Windows additions and corrections | Local binary preset editor and SPP state-machine overlay |
| `shared/preset-format/csharp/` | Shared C# preset record codec and self-tests | .NET Framework-compatible implementation |
| `AMPLIFi Remote 2.61.0.zip` | Official Android application reference package | Analysis material only; do not redistribute proprietary binaries |

## Migration rules

1. Keep both original sources unchanged during migration.
2. Preserve provenance: record the source repository, branch/commit or archive version for each imported platform.
3. Do not silently merge similarly named files from the two platforms.
4. Establish reproducible builds for each platform before declaring migration complete.
5. Run static tests and compare imported file inventories against their source inventories.
6. Keep hardware-dependent tests clearly marked; a successful build is not proof of Bluetooth compatibility.
7. Do not send preset writes or DSP parameter commands to the amplifier as part of local codec validation.

## Current checklist

- [x] Create private AmpAll repository and confirm GitHub access.
- [x] Identify Android source branch and baseline commit.
- [x] Import Android source tree and verify inventory (127/127 files, including binary resources).
- [x] Add Android CI workflow; Android build passed on merge commit `72320dfa9a0b03790029525b74083beb16dc47aa`.
- [x] Commit the unchanged Windows v1.5.7 source archive to `windows/source/`.
- [x] Add shared C# preset codec and automated byte-level self-tests.
- [x] Add Windows local binary preset editor and SPP state-machine source overlays.
- [x] Add Windows CI workflow; offline codec self-tests and .NET Framework 4.8 application build passed on Build 116, commit `478423c936dcfd5c47ef7f95a2de3278fc0a9b67`.
- [x] Complete manual Build 116 local rename/save/reopen check using shorter and longer preset names. No amplifier connection was used.
- [x] Complete manual local integer-parameter persistence check: `Amp / Solo100Head / GainState` (`Key=3`, `Type=1`) changed from `1` to `2`, saved as a new file, then reopened with value `2`. This is a file round-trip test only; no hardware write or parameter-range validation.
- [x] Complete manual local float-parameter persistence check: `Amp / Solo100Head / BassState` changed from `0.423511` to `0.456789`, saved as `Lead the Way - Teste Float.bin`, then reopened with value `0.456789`. This is a local file round-trip test only.
- [ ] Expand the full Windows baseline into ordinary tracked source files and verify a complete 70-file inventory in the repository. The current workflow extracts the archive into its temporary runner workspace.
- [ ] Perform safe read-only AMPLIFi 75 hardware validation.
- [ ] Establish a separately verified USB control path, if feasible.

## Build and validation notes

The Windows workflow extracts the archived baseline on a Windows runner, applies the tracked source overlays and shared preset codec, runs the offline preset codec self-tests, and compiles the .NET Framework 4.8 application. Build 116 completed successfully on the integration branch. The offline regression test exercises repeated variable-length renames followed by a fixed-width parameter edit, writes a separate local file, reopens it, verifies the edited values and confirms that the original source bytes are unchanged. The manual Build 116 Windows test also confirmed the editor's local rename/save/reopen workflow for shorter and longer names.

The local preset editor is intentionally transport-independent. It loads a captured `.bin` and matching symbol index, permits only supported local edits, and saves to a new file without overwriting the source. The codec preserves unknown records and unparsed trailing bytes. Preset-name edits are restricted to ASCII because the device's accepted non-ASCII encoding has not been established; kanji input is rejected rather than converted lossily.

A successful build or local file test does not prove that edited presets are accepted by the amplifier. Do not send edited presets or parameter writes to the hardware. The original source archive and original repositories remain unchanged reference copies.

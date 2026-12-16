# Windows desktop application

## Source baseline

The Windows application baseline is stored unchanged at:

`windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip`

- Application: C# / Windows Forms
- Target framework: .NET Framework 4.8
- Archive inventory: 70 files, approximately 1.5 MB uncompressed
- Source date: 2026-11-21

## AmpAll integration

The repository retains the original archive rather than expanding all 70 files into tracked source files. The Windows CI workflow extracts it into a temporary Windows runner workspace, then applies the tracked AmpAll overlays and shared codec before building.

Tracked additions include:
- `overlays/AMPLIFiRemoteTest/Core/PresetBinaryEditorForm.cs`: local binary preset editor.
- `overlays/AMPLIFiRemoteTest/Core/SppSessionStateMachine.cs`: SPP state-machine correction.
- `../shared/preset-format/csharp/PresetRecordCodec.cs` and `PresetFileStore.cs`: shared local preset parser, editor model and create-new file store.
- `../shared/preset-format/csharp/PresetCodecSelfTest.cs`: offline byte-level regression tests.

The Windows workflow runs the codec self-tests, applies the overlays, validates the binary-editor UI wiring, and compiles the .NET Framework 4.8 application. Build 116 passed on commit `478423c936dcfd5c47ef7f95a2de3278fc0a9b67`. CI success verifies local code and compilation; it does not establish hardware compatibility.

## Local preset editor

The **Editor preset binário** opens a captured active-preset `.bin` and its matching symbol-index `.txt`. It displays decoded DSP blocks and supported symbol parameters. Edits are local only and are saved as a new file; an existing file is never overwritten. Unknown records and unparsed trailing bytes are preserved. Variable-length preset-name edits recalculate subsequent record offsets.

The Build 116 application passed a manual local test: the preset was opened, renamed with different name lengths, saved to new files, and reopened successfully. A separate manual parameter test also passed: `Amp / Solo100Head / GainState` (`Key=3`, `Type=1`) was changed from `1` to `2`, saved to a new file, and reopened with the value still `2`. This is evidence of local integer-value persistence only, not a statement that `2` is a valid amp setting or range. Automated regression tests additionally verify a fixed-width parameter edit survives repeated renames and disk save/reopen, while the original source file remains unchanged.

Non-ASCII preset names are currently rejected because the amplifier's accepted character encoding has not been established. Do not treat kanji rejection as a UI defect or attempt lossy conversion.

## Safety boundary

The v1.5.7 baseline is a protocol/transport diagnostic. Its documented explicit SPP start sends IAP startup messages and empty control frames; it does not send Editor/Librarian preset commands or change amplifier parameters. The local binary editor has no transport dependency and does not send changes to the amplifier.

No preset write, load, save, rename, or DSP parameter command to the hardware is authorized by this migration or by a successful CI build. Do not add Line 6 cloud dependencies.

## IR Studio handoff

The local binary preset editor includes **Abrir IR Studio...**. It launches the separately published WPF IR Studio with the saved local preset path using `--preset-file "<absolute path>"`. The user selects the IR Studio executable. Launch is blocked while there are unsaved in-memory edits; save the edited preset as a new file, close the editor and reopen that saved copy before handing it to IR Studio. The handoff is local and one-way: it does not send commands to the amplifier, start audio, or modify the preset. IR Studio opens with audio stopped and computes a SHA-256 identity from the exact file bytes. Its current screen displays identity only; automatic preset-to-IR association editing and application remain future work.

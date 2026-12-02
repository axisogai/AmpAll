# C# preset record codec

This is the first shared-runtime implementation of the AMPLIFi active-preset record envelope, targeting the .NET Framework-compatible C# subset so it can be consumed by the Windows client and independently ported to Kotlin.

## Current capabilities

- Parses the confirmed 6-byte record header: signed 32-bit key + unsigned 16-bit type, little-endian.
- Supports observed payload encodings: no payload (type 0), 4-byte Boolean (type 1), integer (type 2), IEEE-754 Single (type 3), enum/symbol ID (type 7), and length-prefixed ASCII (type 4).
- Resolves non-negative keys against the exact ordered symbol-name list supplied by the caller.
- Identifies reserved structural keys: SECTION, MAGIC, SECTION_END, BLOCK, FLOW and PARAM_COUNT.
- Retains each record's original key, type, payload, offset and order.
- Retains an unparsed tail if an unknown type, malformed length or truncated record is encountered.
- Separately validates confirmed structural marker types and each present DSP `PARAM_COUNT` against the following parameter records. A byte-complete but structurally inconsistent document remains readable but is not editable or saveable.
- Supports local replacement of Boolean, integer/enum and Single values. The Windows editor exposes text editing only for the uniquely identified `SYM:Gain` record in the preset-info (PS) section; other type-4 records remain read-only. Text edits are restricted to ASCII; non-ASCII input is rejected rather than silently replaced.
- Exposes a read-only DSP block view with resolved BLOCK/FLOW names and named parameter lookup; `FindParameter` returns a record only when exactly one block and exactly one parameter match, otherwise it returns unresolved (`null`).
- Separates the preset-info section from the DSP section when grouping blocks.
- Supports local preset renaming without changing the source file.
- Re-encodes edited records while preserving unknown records and the unparsed tail. An unchanged parse returns the original byte array exactly.
- Imports the exported `NNNN;SymbolName` symbol index without normalizing spelling.
- The public `PresetDocument.Parse` API is inspection-only and returns a read-only document because raw parsing cannot establish file provenance. Application editing must use `PresetFileStore.Load`; its internal parser path is followed by manifest verification.
- `PresetFileStore.Load` requires a same-folder capture manifest that binds the active preset, text symbol index, and raw symbol table from one probe session. It verifies exact filenames, lengths, SHA-256 hashes, the raw symbol table CRC32, symbol count, active preset index (`-1`), and matching Editor/Librarian firmware versions. Missing, ambiguous, or invalid provenance leaves the document readable but not editable or saveable; model-level edit and save APIs enforce this gate.
- Resolves a symbol ID only when its name is non-empty and unique in the supplied index; duplicate names, empty entries, and out-of-range IDs remain unresolved and are exposed through `SymbolResolutionIssues` rather than guessed.

## Minimal use

```csharp
var preset = PresetFileStore.Load(presetPath, symbolIndexPath);

if (!preset.CanEdit)
    throw new InvalidDataException("Preset is incomplete, structurally inconsistent, or lacks verified capture provenance.");

var changed = preset.WithName("New local label");
PresetFileStore.SaveNewFile(changed, outputPath);
```

The snippet is illustrative: callers must determine the record index explicitly and must not assume that every symbol named `Gain` is a user-facing preset name.

## Current limitations

- The raw binary sample and a real hardware-generated capture manifest have not yet been added as repository fixtures. Tests currently use synthetic byte-level vectors and synthetic manifests.
- Type 1, 2 and 7 are exposed as raw 32-bit integers; type 3 as IEEE-754 Single; type 4 is currently interpreted as ASCII based on the inspected Android codec implementation. The actual character encoding accepted by the amplifier for preset-file names has not been independently established. Do not infer UTF-8, UTF-16, or kanji support from the available samples; non-ASCII edits are deliberately rejected to prevent lossy conversion.
- Unknown record types stop semantic parsing; their bytes remain in `TrailingBytes` and are appended unchanged on export.
- A changed length-prefixed text value changes subsequent offsets. The record order and all other raw payloads remain intact, but the resulting binary has not been validated against hardware.
- This codec does not send data to the amplifier and does not implement preset write/load/save commands.
- No complete serialization specification or write-back safety validation exists. Do not use this implementation to write to hardware.

## Self-test and build validation

`PresetCodecSelfTest.Run()` covers symbol mapping, marker identification, malformed and truncated records, malformed section markers, DSP parameter-count consistency, unknown-key preservation, tail retention, exact unchanged round-trip, local Boolean/float/text edits, create-new save behavior, optional, duplicate, malformed, empty, or non-contiguous symbol indexes, ambiguous, empty, or out-of-range symbol-name resolution, verified synthetic capture manifests, hash mismatch rejection, and read-only behavior when a manifest is missing.

The Windows workflow compiles and executes the self-test with the .NET SDK in a temporary nullable-enabled test project. It then injects `PresetRecordCodec.cs` and `PresetFileStore.cs` into the Windows application's .NET Framework 4.8 project and builds the application. The self-test and build are offline: they do not open a COM port, connect to Bluetooth, or send commands to an amplifier.

A successful Windows build validates local parsing and editing only. It does not validate preset serialization for hardware, and it does not authorize any preset write, load, save, rename, or DSP parameter command to the amplifier.


## Capture provenance and safe local editing

The read-only probe now writes an `AmpAll_CaptureManifest_*.txt` alongside the captured files. The manifest records the active preset index (`-1`), COM port, matching Editor and Librarian firmware versions, symbol count and table CRC32, and filenames, byte lengths, and SHA-256 hashes for the preset binary, raw symbol table, and exported text index.

The Windows editor loads through `PresetFileStore.Load`. It enables editing only when exactly one manifest matches the selected preset and index and all three files pass their hash/length checks, the raw table CRC32 matches, the index symbol count agrees, and both services report the same firmware. Files without a manifest, files from different captures, duplicate/ambiguous manifests, or any mismatch remain visible in read-only mode. A valid manifest proves that these local files match the same recorded probe capture; it does not prove that the preset can safely be written back to hardware.

A new hardware capture is not part of CI and has not been run as part of this change. Existing preset/index pairs without a manifest therefore remain read-only until recaptured by the read-only probe. No hardware write/load/save command is introduced.
## Windows local binary editor

The Windows build adds an **Editor preset binário** entry point for a captured active-preset .bin plus the symbol index .txt exported by the read-only probe. It displays decoded DSP blocks and symbol parameters, permits edits only for supported fixed-width record types and renames only the uniquely identified `SYM:Gain` text record in the PS section, and saves through PresetFileStore.SaveNewFile to a new local path. Unresolved symbol IDs are shown with their numeric `SYM #`, `BLOCK #`, or `FLOW #` fallback, and the diagnostics area reports the resolution warnings with the full list available as a tooltip; no name is guessed. The effect-registry comparison also refuses to label duplicate blocks or duplicate matching parameters as a confirmed match. Unknown records and trailing bytes remain untouched. This editor has no transport dependency and does not send changes to the amplifier.

Build integration note: UI launcher patch uses UTF-8 base64 expansion in the Windows workflow to avoid PowerShell here-string parsing differences.

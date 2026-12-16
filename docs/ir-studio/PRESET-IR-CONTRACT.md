# Local preset-to-IR association contract

Status: schema v1, strict JSON reader, fail-closed resolver, atomic local file store, content-addressed local preset identity, one-way Windows preset-editor launch handoff, and first IR Studio association UI are implemented. The IR Studio can load a local library index, validate WAV files and hashes, select an entry, save/replace the association, resolve it against the opened preset, and load a valid enabled IR into the DSP while keeping audio stopped/muted. Integration into the main preset-selection workflow and physical audio validation remain pending.

## Purpose

This contract links a **local AmpAll preset identity** to one entry in a validated local IR library. It is metadata for the Windows IR Studio workflow. It does not embed audio, rewrite a preset binary, communicate with an amplifier, or change any preset stored on hardware.

Schema: `schemas/preset-ir-association-v1.schema.json`.

Runtime implementation: `PresetIrAssociationReader` parses the document and resolves it against the selected preset, an `IrLibraryIndex`, and the exact validation results returned by `IrLibraryIndexReader.ValidateFiles`. It returns `Ready` only when all identities and hashes match and the exact library entry has a single `Valid` result. The resolver does not open files itself or communicate with hardware.

Persistence implementation: `PresetIrAssociationStore` stores one JSON document per association ID in a dedicated local directory. It validates the current catalog before saving, writes and flushes a temporary file in the destination directory, then atomically replaces the target. Reads reject malformed/oversized files, symbolic links, noncanonical filenames and case-insensitive duplicate IDs. A corrupt catalog is not partially or silently accepted.

## Reference model

An association stores identifiers, not filesystem paths:

- `presetId`: stable identity assigned by AmpAll to a local preset.
- `irLibraryId`: must match the `libraryId` in the selected IR library index.
- `irId`: must identify exactly one entry in that index.
- `irSha256`: must match the selected entry's SHA-256 value.
- `enabled`: explicit opt-in for using the association; false means bypass.

The IR library index remains the sole authority for resolving an IR file path. The IR Studio association panel accepts the local `ir-library.json`, validates every referenced WAV for path containment, reparse-point restrictions, file hash and WAV metadata, and offers only entries with `Valid` status. A matching ID alone is never sufficient to load a file.

## Local preset identity algorithm

The Windows integration uses a content-addressed identity generated from the exact bytes of a local preset file: `sha256-` followed by the lowercase hexadecimal SHA-256 digest. The implementation is `LocalPresetIdentity.FromBytes` in the DSP library. It rejects an empty byte sequence and does not read files, inspect preset slots, or communicate with hardware.

Consequences are intentional: byte-identical copies have the same identity regardless of filename or folder; changing any byte (including a rename encoded in the preset binary) creates a different identity. Therefore an edited preset is a new content identity and does not silently inherit the previous preset's IR association. If a later product requirement needs identity to survive edits, AmpAll must add an explicit app-managed preset ID stored in a separate local manifest; it must not infer identity from a filename or hardware slot.

This content hash identifies the complete file, not a semantic preset model. It is suitable for exact-file association and change detection; it does not prove that a file is structurally valid. The existing preset parser/provenance checks remain responsible for deciding whether a file can be edited. The identity is local metadata only.

## Windows launch integration

The legacy Windows preset editor exposes **Abrir IR Studio...**. The user selects the IR Studio executable; the editor launches it with `--preset-file "<absolute path>"`. The editor refuses to launch while the preset has unsaved in-memory changes, so the handoff always identifies the exact saved file rather than a stale or ambiguous editor buffer. The IR Studio accepts either `--preset-file <path>` or `--preset-file=<path>`, rejects unknown/duplicate/missing arguments, reads the local file (1 byte to 16 MiB), and displays its content-addressed identity. The launch context does not validate the preset's binary structure; it only identifies the exact bytes. No preset file is modified, no audio endpoint is opened automatically, and audio remains stopped/muted until the user explicitly starts it.

This is a one-way process launch contract, not a live synchronization channel. If the user edits and saves the preset after opening IR Studio, the existing IR Studio window continues to represent the original bytes; close and relaunch it from the editor to refresh the identity. A future live-edit workflow must define explicit version notifications and revalidation before applying an association.

## Fail-closed behavior

At runtime, an association must remain inactive and the audio path must stay in bypass if any of these conditions occur:

1. unsupported schema version or malformed JSON;
2. association is disabled;
3. preset identity does not match the currently selected local preset;
4. library ID or IR entry ID cannot be resolved uniquely;
5. the association hash differs from the library entry hash;
6. the IR library entry fails its existing file, hash, WAV or metadata validation;
7. an association references a file outside the configured library root (which is not permitted by this contract).

Do not silently select a different IR, rewrite identifiers, or repair metadata automatically. Present a clear diagnostic and require an explicit user action to correct the association.

## Windows association UI

When opened from the legacy preset editor, IR Studio retains the exact content-addressed preset identity. The user can select `ir-library.json`; the application validates the index and its WAV files, displays the count of valid and unavailable entries, and enables association editing only when a preset context and at least one fully validated IR are present. Saving writes one JSON association under `%LOCALAPPDATA%\\AmpAll\\Associations`, using the existing atomic store. On subsequent library selection, the association is resolved against the current preset identity and the exact validated library entry. An enabled, valid association loads its WAV into the DSP while audio remains stopped or muted. Disabled or invalid associations stay in bypass. This UI does not modify the source preset or contact hardware.

## Persistence and lifecycle

- Store association documents separately from the original preset files and from the amplifier's preset slots.
- Write updates atomically: serialize to a temporary file in the same directory, flush and close it, then replace the destination. Preserve the last valid file if the write fails.
- Keep one association per `associationId`; the application must reject duplicate IDs rather than choosing one.
- Deleting an IR library entry must not delete or rewrite preset data. It makes matching associations unresolved and therefore inactive.
- Moving or renaming a WAV within the library is an index-management operation. The association remains ID-based; the index must be revalidated before use.
- Version 1 intentionally contains no DSP controls such as mix, filters or gain. Those fields must not be guessed or applied until their DSP semantics and UI are implemented and tested.

## Safety boundary

This association is local metadata only. It must never trigger Bluetooth, USB control traffic, preset-slot reads, preset writes, preset loads, firmware operations, or any other hardware action. The IR audio route remains a separate, explicitly started workflow and continues to start muted.

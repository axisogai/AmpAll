# AmpAll effect registry addendum — UltraPlexi capture (2026-12-05)

## Purpose and relationship to v1

This is a capture-specific addendum using the field structure of `AmpAll_EffectRegistry_v1.json`. It does not replace or overwrite the existing v1 Library file. The existing v1 registry remains based on “American Clean” and “Lead the Way”; this addendum adds the independent “UltraPlexi” evidence set.

- Evidence preset: `UltraPlexi`
- Hardware: Line 6 AMPLIFi 75, firmware `0x02600000`
- Capture: COM4, active preset index `-1`, read-only `GET_PRESET_FILE`
- Preset SHA-256: `BA9F885CA6EAC1BC98AA79E13668170F8DC793A8E3068EB70C9A895D7A6760BA`
- Symbol index: 611 entries, IDs 0–610, CRC32 `B68B291E`
- Profiles in this addendum: **14**
- DSP parameter records in this addendum: **59**

The addendum records only block/effect identity, symbol key, exact symbol name, record type and evidence provenance. It deliberately does not add inferred UI labels, units, min/max ranges, enum labels or defaults. Observed numeric values are documented in `shared/preset-format/AMPLIFI_75_ACTIVE_PRESET_SAMPLE.md`.

## Legacy Build 188 catalog cross-audit

The Build 188 release ZIP contains the legacy `Catalog/*.models` and category JSON files. The new capture was checked against those files:

| Captured model | Legacy catalog finding | Classification |
|---|---|---|
| `AutoSwell` | Exact `symbolicID` in `stomps.models` | Direct match |
| `SeismicSynth` | Exact `symbolicID` in `stomps.models` | Direct match |
| `MediumHall` | Exact `symbolicID` in `reverbs.models` | Direct match |
| `Line6Sparkle` | Exact `symbolicID` in `amps.models` | Direct match |
| `Line6Vetta` | Exact `symbolicID` in `wahs.models` | Direct match |
| `NoCab4x12` | Appears as the `cablink` of `@NoCabinet` in `cabs.models`; it is not itself the `symbolicID` | Linked representation; do not rewrite the captured flow name |
| `4x12Green25sStudio57OnAxis` | Base cabinet `4x12Green25sStudio` exists, but the full captured flow string is not an exact `symbolicID` | Related base only; exact variant unresolved |
| `PODPurpleX` | No exact `symbolicID`; `PODPurpleX_2` exists in `mod.models` | Not an exact match; do not alias |

### Important parameter-model mismatch

The captured `PODPurpleX` profile contains `TimeState`, `DepthState`, `BassState`, `TrebleState`, and `SyncSelectState`. The legacy `PODPurpleX_2` model definition contains a different parameter set (including `Speed`, `Feedback`, `Mix`, and `Tempo Sync`). The suffix difference and parameter mismatch are sufficient reason not to treat these names as equivalent.

The legacy `Line6Sparkle` definition includes a `Volume` control, while this active preset's `Line6Sparkle` block contains five parameter records and no Volume record. Absence from one preset is not proof that the model never supports that control.

The legacy cabinet definition `4x12Green25sStudio` exposes `@mic` and `Level`; the captured flow name additionally contains `57OnAxis`. This may encode a composite cabinet/microphone choice, but this capture alone does not establish that mapping.

## Merge rules for a future consolidated registry

1. Preserve this addendum as independent evidence; do not overwrite v1.
2. When consolidating, match profiles by the exact pair `Block` + `Effect`, not by fuzzy names.
3. For a matching profile, union `ObservedIn` and merge parameters by numeric `Key` + exact `SymbolName` + `Type`.
4. Keep per-preset `SourceData` provenance. Do not collapse different symbol keys, record types, or spellings.
5. Keep `PODPurpleX` separate from `PODPurpleX_2`; keep captured cabinet flow names exact until independently resolved.
6. Do not infer parameter ranges or hardware-write behavior from a captured value or from a legacy model definition.

## Validation

- 14 profiles and 59 parameter records generated from the decoded Build 188 report.
- All parameter symbol names resolve to the same-session 611-entry symbol index.
- Every profile's `ParameterCount` equals its `Parameters.length`.
- All captured model names are preserved exactly, including `PODPurpleX`, `NoCab4x12`, and `4x12Green25sStudio57OnAxis`.
- This is an offline catalog-data operation. No hardware command was sent.

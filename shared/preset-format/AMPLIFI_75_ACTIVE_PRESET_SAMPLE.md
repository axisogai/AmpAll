# AMPLIFi preset record format — confirmed read-only sample

## Evidence and scope

This note records the first complete active-tone read from a Line 6 AMPLIFi 75 using Librarian `GET_PRESET_FILE` (command `0x0B`) with index `-1` (`FF FF FF FF`). The operation was read-only.

Sample:
- Capture: 2026-11-27 13:03:34
- Result code: `0` (success)
- Raw payload: 1,309 bytes
- SHA-256: `65B23FB2F06BD605F80BA602C969AA7F43B55CFAADB1D073A2D3D0DC049E48EA`
- Decoder: 136 records; basic structure valid

This is a confirmed sample for AMPLIFi 75, not a complete specification for every AMPLIFi model or firmware.

## Record stream

The payload is a sequence of typed records. The current decoder exposes:
- `SECTION`: begins a section; type 2 in this sample.
- `MAGIC`: section marker; type 2.
- `BLOCK`: block identifier; type 7, four-byte symbol-table index.
- `FLOW`: model/flow identifier; type 7, four-byte symbol-table index.
- `PARAM_COUNT`: number of parameter records in the following block; type 2.
- `SYM:<name>`: named parameter or state value; types 1, 2, or 3 in this sample.
- `KEY:0x80000004`: unknown/reserved marker, type 0, no decoded payload.
- `SECTION_END`: ends a section; type 0.

Do not discard unrecognized records. Retain each record's original bytes, key, type, order and offset so an import/export round-trip can preserve data not yet understood.

## Symbol table reference

A complete symbol-name dump supplied from the same AMPLIFi 75 session contains **611 entries**, indexed contiguously from `0000` through `0610`. The numeric index is the identity; the string is the exact symbol spelling. Preserve both.

Selected confirmed indices used by the sample decoder:

| Index | Exact symbol |
|---:|---|
| 0000 | Gain |
| 0001 | Delay |
| 0030 | Solo100Head |
| 0201 | TapeEcho |
| 0218 | JetFlanger |
| 0291 | Screamer |
| 0306 | DarkHall1 |
| 0318 | Gate |
| 0364 | 4x12BritT75Live2x12 |
| 0381 | SharcPodFixedComp |
| 0384 | ParaGraphic4_band |
| 0471 | 4x12BritT75Studio421 |
| 0499 | VolumePedal |
| 0508 | Colorful |
| 0523 | ToneMatchGuitarFlow |
| 0526 | Wah |
| 0527 | FX1 |
| 0529 | FX2 |
| 0531 | FX3 |
| 0533 | FX4 |
| 0535 | Amp |
| 0536 | Air |
| 0537 | LiveCab |
| 0538 | StudioCab |
| 0539 | PostComp |
| 0541 | PostEQ |
| 0596 | GuitarProc |

The full device-generated symbol-name index remains the authoritative lookup source for all other IDs. Do not substitute a guessed name or normalize case, spaces, punctuation, or spelling. The index is device/firmware evidence and should be versioned with the capture that produced it.

## Active tone sample: “Lead the Way”

Top-level section metadata includes `SYM:Gain = "Lead the Way"`. This is the observed display-name field in this sample; do not infer semantics from the symbol name alone.

The main section begins with:
- `BLOCK 596 = GuitarProc`
- `FLOW 523 = ToneMatchGuitarFlow`
- `PARAM_COUNT 25`

The following state symbols were observed:
- FX mix: `FX1MixState=1`, `FX2MixState=0.523101`, `FX3MixState=0.201232`, `FX4MixState=0.401437`
- Post routing flags: `FX1PostState=0`, `FX2PostState=0`, `FX3PostState=1`, `FX4PostState=1`
- Enable flags: `FX1EnableState=1`, `FX2EnableState=0`, `FX3EnableState=1`, `FX4EnableState=1`
- Other flags: `WahEnableState=0`, `VolumePedalEnableState=1`, `GateEnableState=1`, `CabEnableState=1`, `PostCompEnableState=1`, `PostEQEnableState=0`, `StudioModeState=1`, `headphoneState=0`
- `ChannelVolumeState=0.647331`

Keep enable and post-routing flags as separate properties.

## Blocks and parameters observed

The `BLOCK` and `FLOW` identifiers resolve through the symbol table. In this sample:

| Block ID / name | Flow ID / model | Parameters |
|---|---|---|
| 318 / Gate | 318 / Gate | ThreshState=-76.5832; DecayState=0.802361 |
| 499 / VolumePedal | 499 / VolumePedal | VolumeState=1; MinVolState=0; MaxVolState=1 |
| 526 / Wah | 508 / Colorful | PedalState=0.617043 |
| 527 / FX1 | 291 / Screamer | State=0.5; DriveState=0.998973; GainState=0.102156; ToneState=0.452259 |
| 529 / FX2 | 218 / JetFlanger | SpeedState=0.0533188; DepthState=0.2; FeedbackState=0.63; ManualState=0.76; SyncSelectState=0 |
| 531 / FX3 | 201 / TapeEcho | TimeState=0.244831; FeedbackState=0.458419; BassState=0.5; TrebleState=0.344643; SyncSelectState=8 |
| 533 / FX4 | 306 / DarkHall1 | DecayState=0.605749; PreDelayState=0.243326; ToneState=0.6631957 |
| 535 / Amp | 30 / Solo100Head | BassState=0.423511; MidState=0.528234; TrebleState=0.60883; GainState=1; PresenceState=0.7880304 |
| 536 / Air | 8 / TNGAIRReflections | LevelState=0.200719 |
| 537 / LiveCab | 364 / 4x12BritT75Live2x12 | no parameter records |
| 538 / StudioCab | 471 / 4x12BritT75Studio421 | no parameter records |
| 539 / PostComp | 381 / SharcPodFixedComp | Thresh/GState=0.845996; GainState=0 |
| 541 / PostEQ | 384 / ParaGraphic4_band | LowState=0.164995; gainState=0.50462; LMidState=0.0514258; gain.1State=0.503593; HMidState=0.373479; GainState=0.505133; HiState=0.575562; gain.2State=0.402464 |

The Air block's `LevelState=0.200719` is distinct from the top-level `TNGAIRReflections=1` flag/value.

## Parser and data-model requirements

1. Preserve raw preset bytes and the complete ordered record stream.
2. Resolve `BLOCK` and `FLOW` indices only through the symbol table for the same device/session. Keep numeric IDs even when a name is unavailable.
3. Treat `PARAM_COUNT` as structural metadata and validate it against the subsequent parameter records; do not silently truncate on mismatch.
4. Preserve parameter names with exact case and punctuation (for example `Thresh/GState`, `gain.1State`, `gain.2State`).
5. Preserve raw numeric representation and decoded numeric value. Do not assume every normalized-looking float is a 0–1 percentage; Gate threshold is negative and SyncSelect values are integers.
6. Preserve unknown/reserved records such as `KEY:0x80000004` verbatim.
7. Distinguish confirmed sample observations from inferred UI labels, units, ranges, and semantics.
8. No preset write, load, save, rename, or slot enumeration is authorized by this read-only evidence.

## Next validation

Use additional read-only captures of different active tones to determine which record types, block layouts, optional sections, and parameter encodings vary. Do not write presets to hardware until a separate, verified serialization and read-back test plan exists.


## Second active-tone sample: “Back in Black” (2026-12-03)

A second complete read-only capture was made from the same AMPLIFi 75 on firmware 2.60 over COM4. The probe again used Librarian `GET_PRESET_FILE` with index `-1`; no saved preset slot was queried.

Capture evidence:
- Capture local time: 2026-12-03 11:45:29 (COM4; manifest UTC 2026-12-03T14:45:29.1138467Z)
- Editor firmware: `0x02600000`
- Librarian firmware: `0x02600000`
- Result code: `0`
- Active preset index: `-1`
- Raw preset: 1,320 bytes
- SHA-256: `54E38C67A8BC3680E4C818A3C58450AA1ED05C5B7325051EAD360E3ADDE8EC78`
- Decoded stream: 137 records; 1,320 bytes consumed; no trailing bytes
- Symbol table: 15,764 bytes; 611 entries; CRC32 `B68B291E`
- Independent record reconstruction: all 137 offsets, keys and types agree with the generated decoded report
- All 14 DSP blocks have a `PARAM_COUNT` matching the observed following parameter records; 65 parameters are declared across those blocks

The same symbol table identity and CRC were observed in the 2026-12-02 and 2026-12-03 captures. The preset content differs; the symbol index is the same device/firmware evidence.

The preset-name record is key `0000`, type 4, with the NUL-terminated ASCII bytes `Back in Black\0`. This records the observed bytes and does not establish support for other character encodings.

### Blocks and parameters observed

The following names and IDs are resolved through the 611-entry symbol index bundled with this capture. Parameter values below are decoded from the original little-endian payloads; they are observations, not validated hardware ranges or UI percentages.

| Block ID / name | Flow ID / model | Parameters |
|---|---|---|
| 596 / GuitarProc | 523 / ToneMatchGuitarFlow | FX3MixState=0.61290324; FX4MixState=0.225627; FX1MixState=1; FX2MixState=0.015748; VolumePostState=1; FX1PostState=0; FX2PostState=1; FX3PostState=1; FX4PostState=1; WahEnableState=0; VolumePedalEnableState=1; PostCompEnableState=0; PostEQEnableState=0; FX1EnableState=1; FX2EnableState=0; FX3EnableState=1; FX4EnableState=1; headphoneState=0; ChannelVolumeState=0.527207; GateEnableState=1; CabEnableState=1; StudioModeState=1; FX1MixTypeState=0; FX2MixTypeState=1; FX3MixTypeState=0 |
| 318 / Gate | 318 / Gate | ThreshState=-70.462402; DecayState=0.454039 |
| 499 / VolumePedal | 499 / VolumePedal | VolumeState=1; MinVolState=0; MaxVolState=1 |
| 526 / Wah | 511 / Line6Vetta | PedalState=0.401575 |
| 527 / FX1 | 196 / AnalogDelay_Mod | TimeState=0.5; FeedbackState=0.5; SpeedState=0.5; DepthState=0.5; SyncSelectState=6 |
| 529 / FX2 | 169 / L6SineChorus | FreqState=0; DepthState=0.708661; BassState=0.503937; TrebleState=0.787402; SyncSelectState=0 |
| 531 / FX3 | 198 / L6DigitalDelay | TimeState=0.0338384; FeedbackState=0.270195; BassState=0.5; TrebleState=0.5; SyncSelectState=9 |
| 533 / FX4 | 311 / RichChamber2 | DecayState=0.235376; PreDelayState=0.0779944; ToneState=0.237465 |
| 535 / Amp | 105 / BritGainJ900Dist | BassState=0.412256; MidState=0.674095; TrebleState=1; DriveState=0.455432; PresenceState=0.37883 |
| 536 / Air | 8 / TNGAIRReflections | LevelState=0 |
| 537 / LiveCab | 368 / 4x12Green20sLive2x12 | no parameter records |
| 538 / StudioCab | 480 / 4x12Green20sStudio57OffAxis | no parameter records |
| 539 / PostComp | 381 / SharcPodFixedComp | Thresh/GState=0.669291; GainState=0.11811 |
| 541 / PostEQ | 384 / ParaGraphic4_band | LowState=0.171429; gainState=0.503937; LMidState=0.0453; gain.1State=0.503937; HMidState=0.344643; GainState=0.503937; HiState=0.223214; gain.2State=0.503937 |

### Cross-capture observations

- Both captures contain 14 DSP blocks and the same 611-entry symbol table, but the selected effects and values differ.
- The second capture adds observed flows not present in the first sample's block table: `Line6Vetta`, `AnalogDelay_Mod`, `L6SineChorus`, `L6DigitalDelay`, `RichChamber2`, `BritGainJ900Dist`, `4x12Green20sLive2x12`, and `4x12Green20sStudio57OffAxis`.
- `ThreshState` is negative in both captures, while `SyncSelectState` is stored as type 2 (integer) in the second capture. Do not apply one generic 0–1 range or float assumption to all parameters.
- The two raw captures are different presets and must remain separate evidence fixtures; do not combine their records or provenance manifests.

This second capture extends the observed sample set only. It does not prove that every effect, parameter range, unit, enum label, or firmware variation has been catalogued.

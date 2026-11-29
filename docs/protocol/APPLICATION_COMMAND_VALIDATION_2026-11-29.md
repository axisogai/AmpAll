# AmpAll application-layer protocol inventory and safety review — 2026-11-29

## Scope

This is a source-level review of the Android application command layer, compared with the read-only AMPLIFi 75 / ToneMatch 2.60 probe results already captured in this repository and supplied by the user.

It does not initiate a Bluetooth/SPP connection, send commands, read a preset slot, or alter amplifier state. All conclusions below distinguish observed hardware evidence from source-code behavior and unverified implementation.

## Layering and record format

The implemented path is:

`RFCOMM/SPP -> RSMC -> BSP service stream -> command records`.

Each service has its own stream and command namespace context:

- Editor: AUX `0x03ED`, peer source `0x2002`.
- Librarian: AUX `0x03EF`, peer source `0x2003`.

A command is encoded as two little-endian 32-bit words followed by arguments:

`commandId:u32, argumentLength:u32, arguments[argumentLength]`.

The inbound service record is:

`recordType:u32, dataLength:u32, data[dataLength]`.

For response records (type 1), the application interprets the first four data bytes as a little-endian result code and the remainder as the response body. This layout is implemented in `AmplifiProtocol.command()` and `RecordParser` / `Record` in the Android source.

Command IDs are service-scoped, not globally unique. For example, Librarian command `0x0B` is `GET_PRESET_FILE`, while Editor command `0x0B` is `REGISTER_DSP_EVENT`. A command ID without its service context is ambiguous.

## Hardware-confirmed read-only exchanges

The following exchanges have prior physical-probe evidence on the AMPLIFi 75 / ToneMatch 2.60 profile:

| Service | Command | ID | Evidence / result |
|---|---|---:|---|
| Librarian | GET_VERSION | `0x01` | Reply decoded as firmware word `0x02600000` (2.60) |
| Editor | GET_VERSION | `0x01` | Reply received during read-only probe |
| Librarian | GET_NUM_PRESETS | `0x05` | Reply decoded as 100 |
| Librarian | GET_SYMBOL_TABLE_SIZE | `0x02` | Reply decoded as 15,764 bytes |
| Librarian | GET_SYMBOL_TABLE | `0x03` | 15,764-byte table received; 611 symbols parsed; CRC32 `0xB68B291E` |
| Librarian | HANDSHAKE | `0x04` | Table CRC accepted; result 0 |
| Editor | HANDSHAKE | `0x04` | Same table CRC accepted; result 0 |
| Editor | GET_DIRTY_STATE | `0x0F` | Four-byte response observed (last captured value `00`) |
| Editor | GET_FBV_STATUS | `0x10` | Four-byte response observed (last captured value `00`) |
| Librarian | GET_PRESET_FILE, index `-1` only | `0x0B` | Active preset read; 1,309-byte body captured and decoded |

The symbol-table handshake confirms the host and amplifier accepted the same symbol dictionary for these services. It does not authorize preset writes or arbitrary Editor commands.

The only preset-file read established by the current safety baseline is Librarian `GET_PRESET_FILE` with index `-1` (`FFFFFFFF`), meaning the currently active tone. This is not evidence for reading saved slots.

## Commands present in source but not cleared for hardware use

The Android source defines or invokes additional operations. Their presence in code is not proof of a safe or validated wire exchange.

| Service | Command(s) | Status under current validation boundary |
|---|---|---|
| Librarian | GET_PRESET_FILE_SIZE (`0x0A`) | Explicitly prohibited for this investigation; do not call |
| Librarian | GET_PRESET_NAME (`0x0E`) | Not approved for slot enumeration; do not query slots |
| Librarian | SET_PRESET_FILE (`0x0C`) | Write operation; blocked |
| Librarian | LOAD_HARDWARE_PRESET (`0x0D`) | State-changing operation; blocked |
| Editor | QUERY_DSP_MODEL (`0x07`) | Not yet validated by the current physical probe |
| Editor | LOAD_DSP_MODEL (`0x08`) | State-changing operation; blocked |
| Editor | GET_DSP_MODEL_PARAM (`0x09`) | Not yet validated by the current physical probe |
| Editor | SET_DSP_MODEL_PARAM (`0x0A`) | State-changing operation; blocked |
| Editor | REGISTER_DSP_EVENT (`0x0B`) / UNREGISTER_DSP_EVENT (`0x0C`) | Not yet validated as a standalone application exchange |
| Editor | tuner enable/disable and parameter writes | State-changing; blocked |

Do not query saved preset slots 0–99. Do not load, save, rename, restore, or write back presets. Do not use `GET_PRESET_FILE_SIZE`. These restrictions remain in force even if the transport and service handshakes succeed.

## Important source-level safety finding: Android startup scans saved slots

The current Android `AmplifiBluetoothManager.startSession()` starts a background task after setting the session ready. That task calls:

1. `scanPresets(mac, count)`, which iterates `0 until total` and calls Librarian `GET_PRESET_NAME` for each saved slot.
2. If model/parameter caches are empty, `harvestModels(mac)`, which iterates `0 until _slotCount` and calls Librarian `GET_PRESET_FILE` for each saved slot.

The source therefore automatically queries saved slots 0–99 on a typical 100-slot AMPLIFi as part of Android session startup. The slot-name path may retry a failed request once. This behavior is outside the current hardware-validation boundary.

There are additional automatic Editor exchanges on the same startup path:

- `readMaster()` sends `GET_DSP_MODEL_PARAM` (`0x09`) for the global Master parameter and then `REGISTER_DSP_EVENT` (`0x0B`).
- After the active preset is read and published, `startSubscribe()` registers parameter events for the live preset's blocks and parameters. This can issue many `REGISTER_DSP_EVENT` commands in succession.

Those Editor parameter-query/subscription exchanges are not part of the validated Windows read-only probe and are not cleared for the present hardware test.

**Operational consequence:** do not use the current Android app to connect to the test amplifier while the no-slot-scan and no-unvalidated-command restrictions are active. This review did not run the app or send any commands. A future code change should gate or remove automatic saved-slot discovery and automatic Editor parameter/event traffic before Android hardware testing resumes.

The same manager also exposes user-invoked load, save, rename, restore, and debug write-back paths. They were not invoked during this review and must remain unused until a separately approved protocol-validation plan exists.

## Parser and command-dispatch hardening findings

These are static findings in the current Android implementation; they are not evidence of a hardware protocol failure.

### 1. A short response can appear to have result code zero

In `Record.result`, a response data array shorter than four bytes currently returns `0`. Zero is also the success code. Consequently, a malformed or truncated response with fewer than four data bytes can look successful to callers that only check `result == 0`. In particular, the service handshake path checks the result value but does not independently require a four-byte result field.

Before expanding application-command use, make the result-code accessor fail closed (for example, expose an explicit `hasResultCode` / nullable result) and add tests for 0-, 1-, 2-, and 3-byte response bodies. Do not silently map a missing result code to success.

### 2. Responses are paired by FIFO order, not by transaction identifier

The Android `call()` path serializes one outstanding command per service with a mutex, drains queued responses before sending, and waits for the next response record. There is no transaction ID in the command record. After a timeout it waits a one-second grace period, then clears the suspect flag. A sufficiently late reply arriving after that grace period could be mistaken for the next command's reply.

Before using additional commands, add offline tests for late responses on both sides of the grace interval and prefer closing/reopening a suspect service over reusing it when command/reply alignment cannot be established.

### 3. Record framing is length-delimited and cannot safely resynchronize after an invalid header

`RecordParser` correctly buffers fragmented records and rejects negative or over-limit lengths. On an invalid length it marks the parser broken and requires the owner to reopen the stream. Preserve this fail-closed behavior; do not attempt heuristic scanning for a new record header because the record stream has no sync marker.

## Safe next engineering steps

1. Keep all hardware interaction read-only and limited to the already confirmed active-preset read path and service setup.
2. Add pure offline tests for response result-code length validation and late-response/timeout behavior.
3. Gate Android startup slot discovery so a normal connection cannot silently issue `GET_PRESET_NAME` or `GET_PRESET_FILE` for slots 0–99.
4. Keep all write/load/save/rename and DSP mutation entry points disabled for hardware testing until each operation has its own approved protocol evidence and recovery plan.
5. Only after the offline changes pass the appropriate Android build/test workflow should a new physical test be considered. No physical test is needed for the static findings in this report.

## Files reviewed

- `android/app/src/main/java/io/github/zz9pa/amplifree/bluetooth/AmplifiProtocol.kt`
- `android/app/src/main/java/io/github/zz9pa/amplifree/bluetooth/AmplifiBluetoothManager.kt`
- `android/app/src/main/java/io/github/zz9pa/amplifree/bluetooth/StreamLayer.kt`
- `android/app/src/main/java/io/github/zz9pa/amplifree/bluetooth/SymbolTable.kt`
- `tools/windows/Probe-AmplifiEditorReadOnly.ps1`
- `docs/protocol/SPP_TRANSPORT_VALIDATION_2026-11-28.md`
- `docs/reverse-engineering/2026-11-26-editor-read-only-probe.md`
- `docs/reverse-engineering/captures/2026-11-25-amplifi75-spp-diagnostic.md`

No COM port was opened, no Bluetooth session was started, and no bytes were sent to an amplifier during this review.

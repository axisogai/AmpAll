# SPP transport diagnostic — 2026-11-28

## Result

**PASS — SPP/RFCOMM transport-control smoke test only.**

The diagnostic run used the AMPLIFi 75 / ToneMatch firmware 2.60 profile on COM3 at 115200 baud, 8 data bits, no parity, 1 stop bit, and no flow control. The serial port was opened passively; protocol startup occurred only after the explicit user action.

The test sequence was limited to the original IAP startup/stop exchange and empty RobustSerial control frames. It did not send ToneMatch application commands, preset commands, or preset data.

## Audited counters

Values copied from the user's PowerShell audit of `AMPLIFi_20261128_224549.txt`:

| Counter | Result |
|---|---:|
| Parsed frames validated with CRCs OK | 70 |
| RX log events | 90 |
| Empty-frame TX log events | 68 |
| CRC errors reported by the audit pattern | 0 |
| IAP STOP transmissions | 1 |

The TX counter uses the exact audit expression `[TX SPP]`; the separately tagged `[TX SPP STOP]` is counted in the STOP row, not in the 68 empty-frame TX events.

## Frame observations

The observed empty control frame was:

```text
55 55 00 00 00 08 00 00 00 00 03 6B
```

The parser reported the following decoded fields for the observed frames:

- control: `0x00`
- TX sequence: `0`
- ACK: `0`
- RX window end: `8`
- payload length: `0`
- header/payload CRC validation: OK

The receive stream included fragmented serial reads (including a final byte arriving in a later read) and at least one receive event containing two concatenated frames. Therefore, RX event count and parsed-frame count are different measurements and must not be expected to match one-to-one.

At shutdown, IAP STOP was transmitted and the serial port was closed. One RX/frame callback was logged 16 ms after the close event. This is consistent with data already buffered or a pending read callback; this single event does not establish that the port remained connected after close.

## What this test establishes

- The selected COM port could be opened at the configured serial settings.
- The explicit IAP startup sequence was transmitted.
- Repeated empty RobustSerial control frames were transmitted and valid empty control frames were received.
- The stream parser handled fragmented and coalesced serial data in the observed run.
- All 70 parsed frames counted by the audit were reported with valid CRCs; the audit found zero CRC error lines.
- The STOP sequence was transmitted and the serial port was closed.

## What this test does not establish

- It does not validate any ToneMatch application command or response.
- It does not validate additional preset reads, preset-slot enumeration, or preset-file transfer.
- It does not validate preset write, load, save, rename, or any other write operation.
- It does not establish semantic meanings for the decoded control fields beyond the current parser's labels.
- It does not prove that all 90 RX log events each contain one complete frame.

## Safety boundary / next protocol gate

Keep physical-amplifier interactions read-only. Do not send preset write/load/save/rename commands, do not query preset slots 0–99, and do not use GET_PRESET_FILE_SIZE. The already validated active-preset read path (`GET_PRESET_FILE`, index `-1`) remains the only preset retrieval path established by prior evidence.

Any future protocol work must first define and independently test a specific, read-only application-layer exchange, including request framing, response parsing, sequence/window handling, timeout behavior, and captured evidence. The SPP smoke-test PASS must not be treated as authorization to write to the amplifier.

## Offline regression and Windows build follow-up — 2026-11-29

The RSMC Python test suite was expanded with:

- The exact captured AMPLIFi empty control-frame fixture `55 55 00 00 00 08 00 00 00 00 03 6B`, including its zero payload-CRC field.
- Exhaustive two-chunk split positions for representative zero-, one-, medium-, and 228-byte payload frames.
- A check that incomplete prefixes do not emit a frame before the remaining bytes arrive.

The Windows workflow now installs Python 3 and runs both `tools/test_rsmc.py` and `tools/test_bsp.py` before compiling the .NET Framework application. Changes to `tools/*.py` also trigger the Windows workflow.

**GitHub Actions result:** [Build Windows run 46213465213](https://github.com/axisogai/AmpAll/actions/runs/46213465213) — completed / success on branch `integration/import-source-baselines`, head commit `c51ecc8ad007b1bbc1b0a604c1e329bafe0c5212`.

Successful steps included the read-only probe self-test, offline RSMC/BSP tests, preset codec self-test, .NET Framework 4.8 build, and both artifact uploads.

### Build artifacts

| Artifact | Size | SHA-256 digest |
|---|---:|---|
| `ampall-windows-net48-release` | 596,728 bytes | `bc7651cb0a122dc0d93797f2e168494b50420732fcf0f3eb2bccba57dedaef40` |
| `ampall-windows-source-inspection` | 20,523 bytes | `361731298e2b9acb9f117720b0d6e87a8af70f6b1e7fd057bf4de1bb078e9134` |

Downloads:
- [Windows .NET Framework 4.8 Release artifact](https://github.com/axisogai/AmpAll/actions/runs/46213465213/artifacts/15290324038)
- [Windows Source Inspection artifact](https://github.com/axisogai/AmpAll/actions/runs/46213465213/artifacts/15291121428)

These are GitHub artifact archive digests, not hashes of the extracted executable or individual files. The test run was entirely offline with respect to the physical amplifier; no hardware commands were sent.


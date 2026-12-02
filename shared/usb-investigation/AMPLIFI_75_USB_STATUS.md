# AMPLIFi 75 USB investigation

Status date: 2026-11-27  
Target: Line 6 AMPLIFi 75, USB hardware ID reported by Windows: `VID_0E41&PID_5061`.

## Evidence already collected

- Windows enumerates a Line 6 USB device and the installed Line 6 driver package was inspected.
- Earlier inspection identified the Line 6 interposer device interface GUID used by the vendor driver.
- No USB command channel for Editor/Librarian, preset transfer, or parameter editing has yet been demonstrated.
- The official AMPLIFi 75 pilot guide documents USB as a stereo in/out audio interface and recommends it for firmware updates; it does not document preset editing or Librarian/Editor control over USB. See [Line 6 AMPLIFi Pilot's Guide](https://line6.com/data/6/0a020a3d73c35841adf80a266/application/pdf/AMPLIFi%20Pilot) and [Line 6 USB firmware-update instructions](https://kb.line6.com/how-to-update-amplifi-30-75-150-fx100-tt-with-windows-or-osx).
- Bluetooth SPP remains the only proven application-control transport.

## Safe diagnostic stages

1. **Inventory only** — `Inspect-AmplifiUsb.ps1` enumerates present Plug and Play devices, IDs, services, parent relationships, audio endpoints, and USB hubs. It does not open a device or send transfers.
2. **One read-only version request** — `Query-AmplifiUsbVersion.ps1` opens the Line 6 interposer interface and issues one vendor/device control-IN request (request type `0xC0`, request `0x01`, four response bytes). It does not issue an OUT transfer, bulk transfer, preset operation, firmware update, or write command. A successful result proves only that this driver path can perform this version query; it does not prove Editor/Librarian or preset protocol support.
3. **MIDI inventory** — `Inspect-AmplifiMidi.ps1` lists Windows MIDI endpoints without opening them or sending MIDI.
4. **Passive capture, only if needed** — if the version query works but does not reveal an editor channel, capture USB traffic while the official Line 6 application performs a harmless read-only action, if that application still supports the device. Do not capture or replay preset writes.

## Interpretation rules

- A failed version query is not sufficient to declare USB impossible. It may indicate a missing interface, driver mismatch, exclusive handle, unsupported IOCTL, or a different device protocol.
- A successful version query is not proof of a general USB command channel.
- Do not infer that the Linux Line 6 audio/MIDI driver supports this exact product solely because the vendor is the same; verify the exact VID/PID and interface match.
- Do not send undocumented OUT/control, bulk, MIDI SysEx, preset, firmware, or write requests during discovery.

## Decision gate

USB can be considered a viable parallel transport only after we identify a documented or repeatable read-only command channel that exposes the same Editor/Librarian operations needed by AmpAll. Until then, Bluetooth remains the implementation baseline and USB stays an isolated research track.

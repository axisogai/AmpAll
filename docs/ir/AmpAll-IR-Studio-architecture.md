# AmpAll IR Studio — architecture proposal

Status: proposed architecture; no hardware audio test performed.

## Goal

Add a Windows-side real-time impulse-response (IR) processor that can run alongside the effects and amplifier model already configured in an AMPLIFi preset. The first target is the AMPLIFi 75 connected to Windows over USB for stereo audio capture and playback.

The IR engine runs on the computer. It does not install IRs in the AMPLIFi, alter firmware, or use the Bluetooth preset-control protocol.

## Repository and application boundaries

- Keep the existing Windows AMPLIFiRemoteTest application and its .NET Framework 4.8 target stable.
- Implement the audio engine as a separate Windows process/application using a currently supported .NET runtime and a dedicated audio/DSP layer. Communicate with the existing AmpAll desktop UI through a versioned local IPC contract only after the audio engine has an independently testable core.
- Keep Android as a preset/library companion initially. Android may store IR references and preset metadata later, but real-time USB audio processing is out of its first scope.
- Do not add cloud accounts or remote tone-library dependencies.

## Proposed signal path

Intended logical route:

1. Guitar and AMPLIFi internal effects/amp processing.
2. AMPLIFi USB audio capture to Windows.
3. Optional input trim and channel mapping.
4. Real-time cabinet/microphone IR convolution.
5. Optional post-IR high/low-pass filters and output trim.
6. AMPLIFi USB playback for monitoring, if the device/driver exposes a stable full-duplex route.

This order treats the IR as a cabinet/microphone stage after the AMPLIFi's amp/effect chain. The application must warn when a preset already includes cabinet simulation, because applying another cabinet IR can produce an unintended double-cabinet result.

## Critical routing validation

The manufacturer's documentation and the repository's USB investigation support USB stereo audio capture and playback on AMPLIFi 75. They do not yet prove the exact signal tap point, whether the capture contains the intended processed guitar signal, whether playback can be monitored without a feedback/doubling path, or the achievable end-to-end latency on the user's Windows driver configuration.

Therefore:
- Do not claim the full guitar → USB capture → IR → USB playback loop is validated until a dedicated test confirms it.
- Do not automatically enable software monitoring when opening the engine.
- Provide explicit input/output device selection, channel selection, monitor mute, master output mute, and a conservative startup output level.
- Detect and reject identical capture/render endpoints only if the selected driver cannot safely open them full-duplex; do not assume all drivers behave the same.
- Provide a fallback route through a separate audio interface if the AMPLIFi driver cannot provide stable full-duplex monitoring or a suitable capture tap.
- Never send USB vendor-specific control transfers, firmware commands, or preset-control messages as part of audio setup.

## Audio engine requirements

- Real-time audio callback must not allocate, block on disk/network, or perform UI work.
- Preload and validate IR WAV files before switching them into the live DSP chain.
- Initial supported IR format: PCM WAV, mono or stereo, with explicit sample-rate conversion and channel policy. Reject malformed files with actionable errors.
- Use partitioned convolution or another measured low-latency convolution implementation; select algorithm only after benchmark tests at common sample rates and buffer sizes.
- Support mono guitar input and stereo output; preserve stereo IR behavior when present.
- Expose input trim, IR enable/bypass, IR selection, wet/dry mix (default 100% wet for cabinet IR), output trim, high-pass and low-pass filters, and a latency/buffer status display.
- Provide click-free IR changes using a short crossfade or equivalent safe state swap.
- Save IR files in a user-selected local library and keep original files unchanged.
- Store a stable relative path or library asset identifier in AmpAll's local preset metadata; do not embed large WAV data in the amplifier preset binary.
- Preset recall must restore IR metadata without sending any command to the amplifier.

## Suggested component separation

- AudioDeviceCatalog: enumerate Windows capture/render endpoints and channel capabilities.
- AudioSession: own full-duplex stream lifecycle and device-change/error handling.
- IrFileLoader: parse WAV metadata, validate samples and prepare resampled buffers.
- ConvolutionProcessor: real-time DSP with deterministic buffer behavior.
- PostIrProcessor: filters, trim, bypass and output protection.
- IrLibrary: local file indexing, tags, favorites and integrity metadata.
- IrPresetBinding: versioned AmpAll-side metadata binding an IR asset and settings to a local preset.
- AudioDiagnostics: report device, sample rate, buffer size, measured/estimated latency, xruns and clipping.

The existing Windows .NET Framework 4.8 app should not host the real-time engine directly unless a later technical review proves that target/runtime and audio dependencies are appropriate. A separate process avoids forcing an audio-stack migration into the legacy desktop baseline.

## Preset and safety behavior

- Keep AMPLIFi hardware control read-only under the current project policy.
- Do not load, save, rename, or modify hardware presets as a side effect of IR selection.
- The IR association is local AmpAll metadata, separate from the amplifier's binary preset format.
- Preserve the original captured preset file and create new local metadata files rather than overwriting user data.
- Never auto-start audio playback at application launch.

## Delivery phases

1. Design and offline DSP core: document contracts; implement WAV validation, convolution and deterministic unit tests using generated audio buffers, with no hardware connected.
2. Device discovery UI: enumerate Windows audio endpoints and show capabilities without opening streams.
3. Loopback/virtual-device tests: validate signal levels, channel routing, latency and no-feedback behavior using virtual audio endpoints or test fixtures.
4. AMPLIFi USB audio test: only after the user explicitly authorizes a physical audio test; verify capture tap, playback route, monitoring, latency and stability at conservative levels. No preset/control writes.
5. Preset binding and UX: connect local IR metadata to AmpAll presets and add library management.
6. Release packaging: separate installer/runtime checks, diagnostics and recovery behavior.

## Acceptance criteria

- Offline tests verify impulse identity, convolution response, channel mapping, sample-rate conversion, malformed WAV rejection, bypass, filter behavior and click-free IR replacement.
- Audio callback remains allocation-free and avoids blocking under test.
- Device loss and buffer underruns fail safely, mute output when necessary, and present actionable diagnostics.
- User can run the DSP core without an AMPLIFi connected.
- Physical USB audio loop is not marked supported until the dedicated user-authorized test passes.

## Open technical questions (must be answered by measurement, not assumption)

- Does AMPLIFi 75 USB capture expose the processed guitar signal at the point needed for post-amp cabinet IR?
- Does USB playback return to the desired AMPLIFi speaker/headphone monitoring path?
- Can capture and render run simultaneously on the installed Line 6 driver without excessive latency or duplicated direct monitoring?
- Which sample rates and buffer sizes are stable on the user's Windows 10 system?
- Is a separate audio interface required for reliable monitoring?
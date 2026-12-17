# AmpAll

AmpAll is a multiplatform desktop and mobile application for local control of Line 6 AMPLiFi amplifiers.

## Platforms

- **Windows** — desktop application based on the AMPLIFiRemoteTest C# / Windows Forms baseline, targeting .NET Framework 4.8.
- **Android** — mobile application based on the Kotlin / Jetpack Compose project.

## Project principles

- Local Bluetooth communication for amplifier control; investigate USB as a separate transport/audio capability. No dependency on Line 6 cloud services.
- Preserve source provenance for both platforms.
- Treat protocol reverse-engineering notes and hardware observations as evidence, distinguishing confirmed behavior from hypotheses.
- Protect presets: reads and exports first; writes to the amplifier and destructive operations require verified backups and read-back confirmation.
- Keep platform-specific Bluetooth transports separate while documenting shared protocol and preset formats.

## Repository layout

```text
windows/       Windows desktop baseline archive and source overlays
android/       Android application
shared/        Platform-neutral specifications and preset codec
docs/          Architecture, migration and hardware-validation notes
tests/         Cross-platform protocol fixtures and validation material
.github/       CI workflows
```

## Migration and build status

The Android source tree was imported in full from the `graphic-ui` baseline (127/127 files, including binary resources). The Windows v1.5.7 source archive is committed unchanged at `windows/source/AMPLIFiRemoteTest-v1.5.7-net48-source.zip`. The repository also contains the shared C# preset codec and Windows source overlays for the local binary preset editor and SPP state-machine updates.

The Windows workflow extracts the archived baseline, applies the overlays and shared codec, runs the offline codec self-tests, and builds the .NET Framework 4.8 application. Both Android and Windows CI builds passed on the merge commit `72320dfa9a0b03790029525b74083beb16dc47aa`. The original 70-file Windows baseline is retained as an archive rather than fully expanded into tracked source files; see [migration status](docs/MIGRATION.md).

The local binary editor has automated coverage for shorter/longer preset names, offset recalculation, later parameter edits and trailing-byte preservation. The Build 116 Windows application also passed the manual local rename/save/reopen check with both shorter and longer names. The subsequent manual parameter-edit test also passed: `Amp / Solo100Head / GainState` (`Key=3`, `Type=1`) was changed locally from `1` to `2`, saved to a new file, and remained `2` after closing and reopening that file. This confirms local integer-value persistence only; it does not establish a valid hardware range or authorize sending the file to the amplifier. This validates the local file workflow only; no hardware write test has been performed or authorized.

## USB status

The AMPLIFi 75 enumerates as USB Audio Class 2.0 stereo I/O and exposes two vendor-specific Bulk interfaces. Static analysis of the supplied Line 6 driver confirms a proprietary message IOCTL and distinct RAWUSB / USB-control-packet message paths. Independent reverse-engineering of the sibling AMPLIFi TT maps the matching interface/endpoint layout to CtrlPipe and MsgPipe and identifies EP0 requests used by the official firmware updater. That same TT investigation found that the stock Bluetooth Editor session does not open when simply sent over either USB Bulk pipe. This is strong family-level evidence, not a direct negative test on the AMPLIFi 75: USB preset/effect editing on its stock firmware remains unproven and is not implemented. AmpAll has not sent USB commands. A fixed, read-only version-query script is prepared but has not been run: `tools/windows/Query-AmplifiUsbVersion.ps1`. See [USB feasibility and safe test plan](docs/usb/amplifi75-usb-feasibility.md) for the evidence and limits. The read-only inventory script is at `tools/windows/Inspect-AmplifiUsb.ps1`.

## Project documentation

See [migration status](docs/MIGRATION.md) and [architecture](docs/ARCHITECTURE.md).

## AI / Graphify knowledge map

This README is the primary documentation entry point for Graphify. The Graphify workspace currently indexes repository code and, on the Free plan, only `README.md` from the documentation set. Keep this section accurate and update it whenever architecture, important paths, safety rules, build commands or project status change. Do not assume that every file under `docs/` is present in the knowledge graph.

### Project identity and boundaries

AmpAll is the local, multiplatform AMPLIFi project. Do not confuse it with the separate `amplifree-grafico` Android fork or the BOSS GT-1 Pedalboard project. Its main concerns are Windows desktop control, Android control, shared preset/protocol knowledge, and safe local preset inspection/editing.

### Where to look first

- `docs/ARCHITECTURE.md` — system boundaries and architecture.
- `docs/MIGRATION.md` — provenance and migration status.
- `shared/` — platform-neutral specifications and preset codec.
- `windows/` — Windows baseline archive and source overlays; inspect the build workflow before changing the archived baseline.
- `android/` — Android application.
- `tests/` — protocol fixtures and validation material.
- `.github/workflows/` — authoritative CI build/test commands.
- `docs/usb/` — USB evidence, feasibility and safe test plans.
- `tools/windows/` — diagnostic scripts; inspect whether each script is read-only before running it.

Use these paths as a navigation map, not as a substitute for checking the current tree. Find the exact implementation and tests relevant to a change before editing.

### Architectural invariants

- Keep Windows and Android transport implementations platform-specific; share protocol/preset specifications only where their semantics are genuinely common.
- Keep local file operations distinct from operations that communicate with the amplifier.
- Treat observed protocol behavior, reverse-engineering hypotheses and confirmed hardware behavior as separate evidence levels.
- Do not infer that USB editing works from USB enumeration, audio support, driver analysis or behavior of another AMPLIFi model.
- Preserve preset bytes/records not explicitly understood or intentionally changed; use fixtures and round-trip tests.
- Preserve source provenance for imported baselines and overlays.

### Hardware and data safety

- Default to offline, local and read-only investigation.
- Never send preset writes, loads, firmware commands, destructive commands or other state-changing traffic to an amplifier unless the user explicitly authorizes that exact operation.
- Before any authorized write test, require a verified backup, a narrowly scoped operation and read-back verification.
- Do not run diagnostic scripts against hardware until their commands and side effects have been inspected.
- Do not treat successful compilation or local preset-file persistence as proof of hardware compatibility.

### Graphify-assisted workflow

1. Confirm the repository and indexed commit with Graphify before relying on retrieved context.
2. Ask Graphify targeted natural-language questions to locate architecture, protocol, preset codec, transports, UI and tests. Use symbol/file lookup and impact analysis for specific changes.
3. Retrieve only the relevant source definitions and then inspect the actual current files/diffs. The graph can lag behind GitHub and may not include all documentation.
4. Check linked tests and run the repository's actual CI/build commands. Graph relationships and inferred patterns are navigation aids, not proof that a test passes.
5. After durable decisions or verified discoveries, record concise, evidence-labelled knowledge in Graphify when repository memory is available; keep this README as the stable, human-readable project map.

### Build and verification entry points

Use the workflow under `.github/workflows/` as the authoritative source for CI commands and required toolchains. For a change, identify the affected platform and run its focused tests/build plus relevant shared-code tests. Report the exact commit, commands, outcomes and any manual hardware validation still outstanding. Never claim a hardware test that was not performed.

### Index maintenance

When changing project structure, build entry points, protocol boundaries, safety rules or major features, update this README in the same change. Prefer concise summaries and stable repository-relative paths. Do not copy entire source files into the README; use it to tell Graphify and future agents what exists, where to find it, how components relate, what must not be changed casually, and how to verify changes.

# Read-only inventory of Windows MIDI input/output endpoints.
# This script only calls WinMM enumeration/capability APIs. It does not open
# MIDI handles and does not send MIDI messages, SysEx, notes, CC, or presets.
$ErrorActionPreference = 'Stop'

$source = @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class AmpAllMidiInventory
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MIDIINCAPSW
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwSupport;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MIDIOUTCAPSW
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public ushort wTechnology;
        public ushort wVoices;
        public ushort wNotes;
        public ushort wChannelMask;
        public uint dwSupport;
    }

    [DllImport("winmm.dll", EntryPoint = "midiInGetNumDevs")]
    private static extern uint midiInGetNumDevs();

    [DllImport("winmm.dll", EntryPoint = "midiOutGetNumDevs")]
    private static extern uint midiOutGetNumDevs();

    [DllImport("winmm.dll", EntryPoint = "midiInGetDevCapsW",
        CharSet = CharSet.Unicode)]
    private static extern uint midiInGetDevCaps(
        UIntPtr deviceId, out MIDIINCAPSW caps, uint size);

    [DllImport("winmm.dll", EntryPoint = "midiOutGetDevCapsW",
        CharSet = CharSet.Unicode)]
    private static extern uint midiOutGetDevCaps(
        UIntPtr deviceId, out MIDIOUTCAPSW caps, uint size);

    private static string Version(uint value)
    {
        return String.Format("{0}.{1:00}", (value >> 8) & 0xFF, value & 0xFF);
    }

    public static string Run()
    {
        StringBuilder output = new StringBuilder();
        uint inputCount = midiInGetNumDevs();
        uint outputCount = midiOutGetNumDevs();

        output.AppendLine("=== WINDOWS MIDI INVENTORY (READ ONLY) ===");
        output.AppendLine("MIDI input devices: " + inputCount);

        for (uint i = 0; i < inputCount; i++)
        {
            MIDIINCAPSW caps;
            uint result = midiInGetDevCaps(
                new UIntPtr(i), out caps,
                (uint)Marshal.SizeOf(typeof(MIDIINCAPSW)));

            if (result != 0)
            {
                output.AppendLine(String.Format(
                    "IN[{0}] ERROR=MMRESULT 0x{1:X}", i, result));
                continue;
            }

            output.AppendLine(String.Format(
                "IN[{0}] Name={1} MID=0x{2:X4} PID=0x{3:X4} Driver={4} Support=0x{5:X8}",
                i, caps.szPname, caps.wMid, caps.wPid,
                Version(caps.vDriverVersion), caps.dwSupport));
        }

        output.AppendLine("MIDI output devices: " + outputCount);

        for (uint i = 0; i < outputCount; i++)
        {
            MIDIOUTCAPSW caps;
            uint result = midiOutGetDevCaps(
                new UIntPtr(i), out caps,
                (uint)Marshal.SizeOf(typeof(MIDIOUTCAPSW)));

            if (result != 0)
            {
                output.AppendLine(String.Format(
                    "OUT[{0}] ERROR=MMRESULT 0x{1:X}", i, result));
                continue;
            }

            output.AppendLine(String.Format(
                "OUT[{0}] Name={1} MID=0x{2:X4} PID=0x{3:X4} Driver={4} Technology={5} Voices={6} Notes={7} Channels=0x{8:X4} Support=0x{9:X8}",
                i, caps.szPname, caps.wMid, caps.wPid,
                Version(caps.vDriverVersion), caps.wTechnology,
                caps.wVoices, caps.wNotes, caps.wChannelMask, caps.dwSupport));
        }

        output.AppendLine("No MIDI device was opened; no MIDI data was sent.");
        return output.ToString();
    }
}
'@

if (-not ("AmpAllMidiInventory" -as [type])) {
    Add-Type -TypeDefinition $source -Language CSharp
}

[AmpAllMidiInventory]::Run()

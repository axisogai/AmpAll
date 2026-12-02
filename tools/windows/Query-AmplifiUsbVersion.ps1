# Read-only AMPLIFi 75 USB firmware-version query.
# Sends exactly one vendor/device IN control request (bRequest=0x01, 4 bytes)
# through the installed Line 6 driver. No Bulk endpoint, OUT transfer, preset
# operation, firmware command, or update operation is available in this script.
$ErrorActionPreference = 'Stop'

$source = @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class AmpAllUsbVersionProbe
{
    private const uint DIGCF_PRESENT = 0x00000002;
    private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;
    private const uint FILE_SHARE_READ = 0x00000001;
    private const uint FILE_SHARE_WRITE = 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint IOCTL_L6_MESSAGE = 0x80002000;
    private const uint IM_USB_CONTROL_PACKET = 0x0207;

    private static readonly Guid Line6InterposerInterface =
        new Guid("DB88D911-BDE3-443A-9BFF-D29F59653E89");

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVICE_INTERFACE_DATA
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public int Flags;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevs(
        ref Guid ClassGuid, IntPtr Enumerator, IntPtr hwndParent, uint Flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr DeviceInfoSet, IntPtr DeviceInfoData, ref Guid InterfaceClassGuid,
        uint MemberIndex, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData);

    [DllImport("setupapi.dll", EntryPoint = "SetupDiGetDeviceInterfaceDetailW",
        CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetail(
        IntPtr DeviceInfoSet, ref SP_DEVICE_INTERFACE_DATA DeviceInterfaceData,
        IntPtr DeviceInterfaceDetailData, int DeviceInterfaceDetailDataSize,
        out int RequiredSize, IntPtr DeviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFile(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode,
        IntPtr lpSecurityAttributes, uint dwCreationDisposition,
        uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice, uint dwIoControlCode, byte[] lpInBuffer,
        uint nInBufferSize, byte[] lpOutBuffer, uint nOutBufferSize,
        out uint lpBytesReturned, IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static Exception Win32(string operation)
    {
        return new Win32Exception(Marshal.GetLastWin32Error(), operation);
    }

    public static string Query()
    {
        Guid guid = Line6InterposerInterface;
        IntPtr set = SetupDiGetClassDevs(
            ref guid, IntPtr.Zero, IntPtr.Zero,
            DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
        if (set == new IntPtr(-1))
            throw Win32("SetupDiGetClassDevs failed");

        string devicePath = null;
        try
        {
            for (uint index = 0; ; index++)
            {
                SP_DEVICE_INTERFACE_DATA item = new SP_DEVICE_INTERFACE_DATA();
                item.cbSize = Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));

                if (!SetupDiEnumDeviceInterfaces(
                    set, IntPtr.Zero, ref guid, index, ref item))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error == 259) break; // ERROR_NO_MORE_ITEMS
                    throw new Win32Exception(error,
                        "SetupDiEnumDeviceInterfaces failed");
                }

                int required;
                SetupDiGetDeviceInterfaceDetail(
                    set, ref item, IntPtr.Zero, 0, out required, IntPtr.Zero);
                int detailError = Marshal.GetLastWin32Error();
                if (required <= 0 || detailError != 122) // ERROR_INSUFFICIENT_BUFFER
                    throw new Win32Exception(detailError,
                        "Could not size USB device-interface path");

                IntPtr detail = Marshal.AllocHGlobal(required);
                try
                {
                    // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize is 8 on x64,
                    // 6 on x86. DevicePath begins at byte offset 4 in both.
                    Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                    if (!SetupDiGetDeviceInterfaceDetail(
                        set, ref item, detail, required, out required, IntPtr.Zero))
                        throw Win32("SetupDiGetDeviceInterfaceDetail failed");

                    string candidate = Marshal.PtrToStringUni(
                        IntPtr.Add(detail, 4));
                    if (candidate != null &&
                        candidate.IndexOf("VID_0E41&PID_5061",
                            StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        devicePath = candidate;
                        break;
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detail);
                }
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        if (devicePath == null)
            throw new InvalidOperationException(
                "Line 6 InterposerDevice interface for AMPLIFi 75 (VID_0E41, PID_5061) not found.");

        IntPtr handle = CreateFile(
            devicePath, GENERIC_READ | GENERIC_WRITE,
            FILE_SHARE_READ | FILE_SHARE_WRITE, IntPtr.Zero,
            OPEN_EXISTING, 0, IntPtr.Zero);
        if (handle == new IntPtr(-1))
            throw Win32("Could not open the AMPLIFi USB device interface");

        try
        {
            // Interposer message 0x207, 20-byte header + USB SETUP packet:
            // bmRequestType=C0 (vendor/device IN), bRequest=01,
            // wValue=0, wIndex=0, wLength=4.
            byte[] input = new byte[20];
            Buffer.BlockCopy(BitConverter.GetBytes((uint)20), 0, input, 0, 4);
            Buffer.BlockCopy(BitConverter.GetBytes(IM_USB_CONTROL_PACKET),
                0, input, 4, 4);
            input[12] = 0xC0;
            input[13] = 0x01;
            input[18] = 0x04;
            input[19] = 0x00;

            byte[] output = new byte[0x54];
            uint returned;
            if (!DeviceIoControl(handle, IOCTL_L6_MESSAGE,
                input, (uint)input.Length, output, (uint)output.Length,
                out returned, IntPtr.Zero))
                throw Win32("Read-only Line 6 USB version query failed");

            if (returned != 16 ||
                BitConverter.ToUInt32(output, 0) != returned ||
                BitConverter.ToUInt16(output, 4) != IM_USB_CONTROL_PACKET)
                throw new InvalidOperationException(
                    "Unexpected response envelope; no retry or alternate command was attempted.");

            byte[] versionBytes = new byte[4];
            Buffer.BlockCopy(output, 12, versionBytes, 0, 4);
            uint raw = BitConverter.ToUInt32(versionBytes, 0);
            uint major = (raw >> 24) & 0xFF;
            uint minorTens = (raw >> 20) & 0x0F;
            uint minorOnes = (raw >> 16) & 0x0F;
            return String.Format(
                "DevicePath={0}\nVersion={1}.{2}{3}\nRaw=0x{4:X8}\nBytes={5}",
                devicePath, major, minorTens, minorOnes, raw,
                BitConverter.ToString(versionBytes).Replace("-", " "));
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}

'@

# Reuse the type if this script is run again in the same PowerShell session.
if (-not ("AmpAllUsbVersionProbe" -as [type])) {
    Add-Type -TypeDefinition $source -Language CSharp
}
[ AmpAllUsbVersionProbe ]::Query()

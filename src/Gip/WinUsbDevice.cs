using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

/// <summary>Minimal access to a device using the WinUSB driver (overlapped I/O per pipe).</summary>
public sealed class WinUsbDevice : IDisposable
{
    public static readonly Guid MadCatzInterfaceGuid = new("A4B9366D-4522-4D54-BA11-96BA25542D7F");

    readonly SafeFileHandle _file;
    readonly IntPtr _usb;
    public string Path { get; }

    public WinUsbDevice(string path)
    {
        Path = path;
        _file = N.CreateFile(path, 0xC0000000 /*R|W*/, 3, IntPtr.Zero, 3 /*OPEN_EXISTING*/,
                             0x40000000 /*OVERLAPPED*/ | 0x80, IntPtr.Zero);
        if (_file.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateFile");
        if (!N.WinUsb_Initialize(_file, out _usb)) throw new Win32Exception(Marshal.GetLastWin32Error(), "WinUsb_Initialize");
    }

    /// <summary>
    /// WinUSB paths of the wheel. Zadig assigns a new interface GUID on every install,
    /// so it is read from the registry (DeviceInterfaceGUIDs) instead of using a fixed one.
    /// </summary>
    public static List<string> FindWheelPaths()
    {
        var guids = new HashSet<Guid> { MadCatzInterfaceGuid };
        using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\USB\" + WheelIds.UsbKey);
        if (root != null)
            foreach (var inst in root.GetSubKeyNames())
            {
                using var dp = root.OpenSubKey(inst + @"\Device Parameters");
                foreach (var v in new[] { dp?.GetValue("DeviceInterfaceGUIDs"), dp?.GetValue("DeviceInterfaceGUID") })
                    foreach (var s in v as string[] ?? (v is string one ? new[] { one } : Array.Empty<string>()))
                        if (Guid.TryParse(s, out var g)) guids.Add(g);
            }
        return guids.SelectMany(FindPaths).Distinct().ToList();
    }

    public static List<string> FindPaths(Guid ifaceGuid)
    {
        var result = new List<string>();
        var set = N.SetupDiGetClassDevs(ref ifaceGuid, IntPtr.Zero, IntPtr.Zero, 0x12);
        if (set == new IntPtr(-1)) return result;
        try
        {
            for (uint i = 0; ; i++)
            {
                var data = new N.SP_DEVICE_INTERFACE_DATA { cbSize = Marshal.SizeOf<N.SP_DEVICE_INTERFACE_DATA>() };
                if (!N.SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref ifaceGuid, i, ref data)) break;
                N.SetupDiGetDeviceInterfaceDetail(set, ref data, IntPtr.Zero, 0, out var req, IntPtr.Zero);
                var buf = Marshal.AllocHGlobal((int)req);
                try
                {
                    Marshal.WriteInt32(buf, IntPtr.Size == 8 ? 8 : 6);
                    if (N.SetupDiGetDeviceInterfaceDetail(set, ref data, buf, req, out _, IntPtr.Zero))
                        result.Add(Marshal.PtrToStringUni(buf + 4)!);
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
        }
        finally { N.SetupDiDestroyDeviceInfoList(set); }
        return result;
    }

    public byte[] GetDescriptor(byte type, byte index = 0, ushort lang = 0)
    {
        var buf = new byte[1024];
        if (!N.WinUsb_GetDescriptor(_usb, type, index, lang, buf, (uint)buf.Length, out var got))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "WinUsb_GetDescriptor");
        return buf[..(int)got];
    }

    public string? GetString(byte index)
    {
        if (index == 0) return null;
        try { var d = GetDescriptor(3, index, 0x0409); return System.Text.Encoding.Unicode.GetString(d, 2, d.Length - 2); }
        catch { return null; }
    }

    public IEnumerable<(IntPtr handle, N.USB_INTERFACE_DESCRIPTOR desc)> Interfaces()
    {
        if (N.WinUsb_QueryInterfaceSettings(_usb, 0, out var d0)) yield return (_usb, d0);
        for (byte i = 0; i < 8; i++)
        {
            if (!N.WinUsb_GetAssociatedInterface(_usb, i, out var h)) yield break;
            if (N.WinUsb_QueryInterfaceSettings(h, 0, out var d)) yield return (h, d);
        }
    }

    public static IEnumerable<N.WINUSB_PIPE_INFORMATION> Pipes(IntPtr h, byte count)
    {
        for (byte p = 0; p < count; p++)
            if (N.WinUsb_QueryPipe(h, 0, p, out var info)) yield return info;
    }

    public Pipe OpenPipe(IntPtr ifaceHandle, byte pipeId) => new(this, ifaceHandle, pipeId);

    public void Dispose()
    {
        N.WinUsb_Free(_usb);
        _file.Dispose();
    }

    /// <summary>A pipe with its own OVERLAPPED/event so reads and writes can run in parallel.</summary>
    public sealed class Pipe : IDisposable
    {
        readonly IntPtr _h; readonly byte _id;
        readonly IntPtr _ov; readonly ManualResetEvent _ev = new(false);
        readonly IntPtr _buf; const int BufSize = 4096;
        readonly object _lock = new();

        internal Pipe(WinUsbDevice dev, IntPtr h, byte id)
        {
            _h = h; _id = id;
            _ov = Marshal.AllocHGlobal(Marshal.SizeOf<NativeOverlapped>());
            _buf = Marshal.AllocHGlobal(BufSize);
        }

        public byte Id => _id;

        /// <returns>bytes transferred, or -1 on timeout.</returns>
        public int Transfer(byte[] data, int len, int timeoutMs)
        {
            lock (_lock)
            {
                bool isIn = (_id & 0x80) != 0;
                if (!isIn) Marshal.Copy(data, 0, _buf, len);
                _ev.Reset();
                Marshal.StructureToPtr(new NativeOverlapped { EventHandle = _ev.SafeWaitHandle.DangerousGetHandle() }, _ov, false);
                bool ok = isIn
                    ? N.WinUsb_ReadPipe(_h, _id, _buf, (uint)Math.Min(len, BufSize), out _, _ov)
                    : N.WinUsb_WritePipe(_h, _id, _buf, (uint)len, out _, _ov);
                if (!ok)
                {
                    int err = Marshal.GetLastWin32Error();
                    if (err != 997 /*IO_PENDING*/) throw new Win32Exception(err, isIn ? "ReadPipe" : "WritePipe");
                }
                if (!_ev.WaitOne(timeoutMs))
                {
                    N.WinUsb_AbortPipe(_h, _id);
                    N.WinUsb_GetOverlappedResult(_h, _ov, out _, true);
                    return -1;
                }
                if (!N.WinUsb_GetOverlappedResult(_h, _ov, out var got, true))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "GetOverlappedResult");
                if (isIn) Marshal.Copy(_buf, data, 0, (int)got);
                return (int)got;
            }
        }

        public void Dispose()
        {
            N.WinUsb_AbortPipe(_h, _id);
            Marshal.FreeHGlobal(_ov); Marshal.FreeHGlobal(_buf); _ev.Dispose();
        }
    }
}

public static class N
{
    [StructLayout(LayoutKind.Sequential)]
    public struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    public struct USB_INTERFACE_DESCRIPTOR
    {
        public byte bLength, bDescriptorType, bInterfaceNumber, bAlternateSetting, bNumEndpoints,
                    bInterfaceClass, bInterfaceSubClass, bInterfaceProtocol, iInterface;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINUSB_PIPE_INFORMATION { public int PipeType; public byte PipeId; public ushort MaximumPacketSize; public byte Interval; }

    [DllImport("setupapi.dll", SetLastError = true)]
    public static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr e, IntPtr hwnd, int flags);
    [DllImport("setupapi.dll", SetLastError = true)]
    public static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr info, ref Guid g, uint idx, ref SP_DEVICE_INTERFACE_DATA d);
    [DllImport("setupapi.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA d, IntPtr detail, uint size, out uint req, IntPtr info);
    [DllImport("setupapi.dll")] public static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    public static extern SafeFileHandle CreateFile(string n, uint a, uint s, IntPtr sa, uint c, uint f, IntPtr t);

    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_Initialize(SafeFileHandle f, out IntPtr h);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_Free(IntPtr h);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_GetAssociatedInterface(IntPtr h, byte idx, out IntPtr a);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_QueryInterfaceSettings(IntPtr h, byte alt, out USB_INTERFACE_DESCRIPTOR d);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_QueryPipe(IntPtr h, byte alt, byte idx, out WINUSB_PIPE_INFORMATION p);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_GetDescriptor(IntPtr h, byte type, byte idx, ushort lang, byte[] buf, uint len, out uint got);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_ReadPipe(IntPtr h, byte pipe, IntPtr buf, uint len, out uint got, IntPtr ov);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_WritePipe(IntPtr h, byte pipe, IntPtr buf, uint len, out uint got, IntPtr ov);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_GetOverlappedResult(IntPtr h, IntPtr ov, out uint got, bool wait);
    [DllImport("winusb.dll", SetLastError = true)] public static extern bool WinUsb_AbortPipe(IntPtr h, byte pipe);
}

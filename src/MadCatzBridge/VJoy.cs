using System.Reflection;
using System.Runtime.InteropServices;

/// <summary>Minimal P/Invoke for vJoyInterface.dll (vJoy 2.1.9 / 2.2.x).</summary>
public static unsafe class VJoy
{
    const string Dll = "vJoyInterface.dll";

    static VJoy()
    {
        NativeLibrary.SetDllImportResolver(typeof(VJoy).Assembly, (name, asm, path) =>
        {
            if (name != Dll) return IntPtr.Zero;
            foreach (var dir in new[] { AppContext.BaseDirectory, @"C:\Program Files\vJoy\x64" })
            {
                var p = Path.Combine(dir, Dll);
                if (File.Exists(p)) return NativeLibrary.Load(p);
            }
            return IntPtr.Zero;
        });
    }

    public const uint HID_X = 0x30, HID_Y = 0x31, HID_Z = 0x32, HID_RX = 0x33, HID_RY = 0x34, HID_RZ = 0x35;

    public enum Status { Own = 0, Free = 1, Busy = 2, Missing = 3, Unknown = 4 }

    [DllImport(Dll)] public static extern bool vJoyEnabled();
    [DllImport(Dll)] public static extern short GetvJoyVersion();
    [DllImport(Dll)] public static extern Status GetVJDStatus(uint id);
    [DllImport(Dll)] public static extern bool AcquireVJD(uint id);
    [DllImport(Dll)] public static extern void RelinquishVJD(uint id);
    [DllImport(Dll)] public static extern bool ResetVJD(uint id);
    [DllImport(Dll)] public static extern bool GetVJDAxisExist(uint id, uint axis);
    [DllImport(Dll)] public static extern int GetVJDButtonNumber(uint id);
    [DllImport(Dll)] public static extern bool SetAxis(int value, uint id, uint axis);
    [DllImport(Dll)] public static extern bool SetBtn(bool value, uint id, byte button);

    // ---- FFB ----
    [DllImport(Dll)] public static extern bool IsDeviceFfb(uint id);
    [DllImport(Dll)] public static extern bool IsDeviceFfbEffect(uint id, uint usage);
    [DllImport(Dll)] public static extern void FfbRegisterGenCB(delegate* unmanaged<IntPtr, IntPtr, void> cb, IntPtr data);

    [DllImport(Dll)] public static extern uint Ffb_h_DeviceID(IntPtr packet, out int id);
    [DllImport(Dll)] public static extern uint Ffb_h_Type(IntPtr packet, out int type);
    [DllImport(Dll)] public static extern uint Ffb_h_EBI(IntPtr packet, out int index);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Report(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Constant(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Ramp(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Period(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Cond(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_Eff_Envlp(IntPtr packet, byte* effect);
    [DllImport(Dll)] public static extern uint Ffb_h_EffOp(IntPtr packet, byte* op);
    [DllImport(Dll)] public static extern uint Ffb_h_DevCtrl(IntPtr packet, out int control);
    [DllImport(Dll)] public static extern uint Ffb_h_DevGain(IntPtr packet, out byte gain);
    [DllImport(Dll)] public static extern uint Ffb_h_EffNew(IntPtr packet, out int effectType);

    // Tipos de paquete FFB (FFBPType)
    public const int PT_EFFREP = 0x01, PT_ENVREP = 0x02, PT_CONDREP = 0x03, PT_PRIDREP = 0x04, PT_CONSTREP = 0x05,
        PT_RAMPREP = 0x06, PT_EFOPREP = 0x0A, PT_BLKFRREP = 0x0B, PT_CTRLREP = 0x0C, PT_GAINREP = 0x0D,
        PT_NEWEFREP = 0x11, PT_BLKLDREP = 0x12, PT_POOLREP = 0x13;

    // Tipos de efecto (FFBEType)
    public const int ET_NONE = 0, ET_CONST = 1, ET_RAMP = 2, ET_SQR = 3, ET_SINE = 4, ET_TRNGL = 5, ET_STUP = 6,
        ET_STDN = 7, ET_SPRNG = 8, ET_DMPR = 9, ET_INRT = 10, ET_FRCTN = 11, ET_CSTM = 12;

    // Control de dispositivo (FFB_CTRL)
    public const int CTRL_ENACT = 1, CTRL_DISACT = 2, CTRL_STOPALL = 3, CTRL_DEVRST = 4, CTRL_DEVPAUSE = 5, CTRL_DEVCONT = 6;

    // Effect operation (FFBOP)
    public const int EFF_START = 1, EFF_SOLO = 2, EFF_STOP = 3;
}

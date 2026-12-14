/// <summary>
/// GIP session over WinUSB with the wheel (see WheelIds): start-up, ACKs, reassembly
/// of chunked messages and decoding of input report 0x20.
/// </summary>
public sealed class GipSession : IDisposable
{
    readonly WinUsbDevice _dev;
    readonly WinUsbDevice.Pipe _in, _out;
    readonly CancellationTokenSource _cts = new();
    readonly Task _reader;
    readonly object _sendLock = new();
    byte _seq = 1;
    readonly Dictionary<byte, (byte[] data, int got)> _chunks = new();

    /// <summary>Last decoded input state.</summary>
    public volatile WheelState State = new();
    /// <summary>Messages that are not INPUT or ACK: (cmd, opt, seq, payload).</summary>
    public event Action<byte, byte, byte, byte[]>? Message;
    public event Action<WheelState>? Input;
    public Action<string>? Log;
    /// <summary>Log every sent packet (very noisy with FFB active).</summary>
    public bool LogTraffic = true;
    /// <summary>Set when the wheel is unplugged (repeated read errors).</summary>
    public readonly ManualResetEventSlim Disconnected = new(false);

    public GipSession()
    {
        var paths = WinUsbDevice.FindWheelPaths();
        if (paths.Count == 0) throw new InvalidOperationException("Wheel with WinUSB driver not found.");
        _dev = new WinUsbDevice(paths[0]);
        WinUsbDevice.Pipe? i = null, o = null;
        foreach (var (h, d) in _dev.Interfaces())
            foreach (var p in WinUsbDevice.Pipes(h, d.bNumEndpoints))
                if (d.bInterfaceNumber == 0 && p.PipeType == 3)
                {
                    if ((p.PipeId & 0x80) != 0) i ??= _dev.OpenPipe(h, p.PipeId);
                    else o ??= _dev.OpenPipe(h, p.PipeId);
                }
        _in = i ?? throw new InvalidOperationException("No IN endpoint");
        _out = o ?? throw new InvalidOperationException("No OUT endpoint");
        _reader = Task.Run(ReadLoop);
    }

    readonly ManualResetEventSlim _announced = new(false), _alive = new(false);

    /// <summary>
    /// Powers the wheel on: waits for its ANNOUNCE (if just plugged in), sends POWER ON and
    /// confirms it is alive by requesting the descriptor (if it was already on, the wheel
    /// sends nothing until something changes). Retries up to 3 times.
    /// </summary>
    public bool PowerOn()
    {
        _announced.Wait(1500);
        for (int i = 0; i < 3; i++)
        {
            _alive.Reset();
            SendRaw(0x05, 0x20, 0x00);
            Thread.Sleep(100);
            SendRaw(0x04, 0x20);
            if (_alive.Wait(800)) { SetLed(0x01, 0x14); return true; }
            Log?.Invoke("No response, retrying...");
        }
        return false;
    }

    /// <summary>
    /// Xbox button LED (system message 0x0A, as the Xbox / Linux xpad drivers send it after
    /// power on). mode 0x00 = off, 0x01 = on; brightness 0x00..0x20.
    /// </summary>
    public void SetLed(byte mode, byte brightness) => SendRaw(0x0A, 0x20, 0x00, mode, brightness);

    /// <summary>Sends a GIP message. opt: 0x20 = system, 0x10 = request ACK.</summary>
    public byte SendRaw(byte cmd, byte opt, params byte[] payload)
    {
        lock (_sendLock)
        {
            byte seq = _seq; _seq = (byte)(_seq == 255 ? 1 : _seq + 1);
            var hdr = new List<byte> { cmd, opt, seq };
            int len = payload.Length;
            do { byte b = (byte)(len & 0x7F); len >>= 7; if (len > 0) b |= 0x80; hdr.Add(b); } while (len > 0);
            var pkt = hdr.Concat(payload).ToArray();
            if (Disconnected.IsSet) return seq;
            int n = _out.Transfer(pkt, pkt.Length, 1000);
            if (LogTraffic || n < 0) Log?.Invoke($"--> {Hex(pkt)}{(n < 0 ? " (TIMEOUT)" : "")}");
            return seq;
        }
    }

    void ReadLoop()
    {
        var buf = new byte[64];
        int errors = 0;
        while (!_cts.IsCancellationRequested)
        {
            int n;
            try { n = _in.Transfer(buf, 64, 200); errors = 0; }
            catch (Exception e)
            {
                if (_cts.IsCancellationRequested) break;
                Log?.Invoke($"Read error: {e.Message}");
                if (++errors >= 3) { Disconnected.Set(); break; }
                Thread.Sleep(200); continue;
            }
            if (n <= 0) continue;
            var pkt = buf[..n];
            for (int start = 0; start + 4 <= n;)
                start += Handle(pkt, start, n);
        }
    }

    static (int v, int size) Varint(byte[] b, int off)
    {
        int v = 0, shift = 0, i = 0;
        while (off + i < b.Length) { byte x = b[off + i++]; v |= (x & 0x7F) << shift; if ((x & 0x80) == 0) break; shift += 7; }
        return (v, i);
    }

    int Handle(byte[] b, int start, int end)
    {
        byte cmd = b[start], opt = b[start + 1], seq = b[start + 2];
        var (len, lsz) = Varint(b, start + 3);
        int pos = start + 3 + lsz;
        bool chunked = (opt & 0x80) != 0, chunkStart = (opt & 0x40) != 0;
        int chunkOff = 0;
        if (chunked) { var (o, osz) = Varint(b, pos); chunkOff = o; pos += osz; }
        int msgEnd = Math.Min(end, pos + len);
        var payload = b[pos..msgEnd];

        if (chunked)
        {
            _alive.Set();
            // Chunked message: every chunk is ACKed (otherwise the wheel does not continue).
            if (chunkStart) _chunks[cmd] = (new byte[chunkOff], 0);
            if (!_chunks.TryGetValue(cmd, out var c)) return Math.Max(msgEnd - start, 4);
            int total = c.data.Length;
            if (len > 0)
            {
                int at = chunkStart ? 0 : chunkOff;
                if (at + len <= total) Array.Copy(b, pos, c.data, at, len);
                int got = Math.Max(c.got, at + len);
                _chunks[cmd] = (c.data, got);
                Ack(cmd, opt, seq, got, Math.Max(0, total - got));
            }
            else
            {
                // Empty chunk = end of message. Delivered only once.
                Ack(cmd, opt, seq, total, 0);
                if (c.got <= total) { _chunks[cmd] = (c.data, total + 1); Message?.Invoke(cmd, opt, seq, c.data); }
            }
            return Math.Max(msgEnd - start, 4);
        }

        if (cmd == 0x02) _announced.Set();
        if (cmd == 0x03 || cmd == 0x20) _alive.Set();
        if (cmd == 0x20) { var st = WheelState.Parse(payload); State = st; Input?.Invoke(st); }
        else Message?.Invoke(cmd, opt, seq, payload);

        if ((opt & 0x10) != 0) Ack(cmd, opt, seq, len, 0);
        return Math.Max(msgEnd - start, 4);
    }

    void Ack(byte cmd, byte opt, byte seq, int length, int remaining)
    {
        var pkt = new byte[] { 0x01, 0x20, seq, 0x09, 0x00, cmd, (byte)(0x20 | (opt & 0x0F)),
            (byte)length, (byte)(length >> 8), 0, 0, (byte)remaining, (byte)(remaining >> 8) };
        try { lock (_sendLock) _out.Transfer(pkt, pkt.Length, 1000); }
        catch (Exception e) { Log?.Invoke($"ACK error: {e.Message}"); }
    }

    // ---------- Wheel messages (Microsoft spec H001861) ----------

    /// <summary>0x0A type 0: requests the static configuration (0x21) and state (0x20).</summary>
    public void RequestInitialReports() => SendRaw(0x0A, 0x00, 0x00, 0x00, 0x00);
    /// <summary>0x0A type 2: FFB power level (0..255, perceptually linear).</summary>
    public void SetPowerLevel(byte level) => SendRaw(0x0A, 0x00, 0x02, level, 0x00);
    /// <summary>0x0A type 1: rotation angle in degrees.</summary>
    public void SetAngle(ushort degrees) => SendRaw(0x0A, 0x00, 0x01, (byte)degrees, (byte)(degrees >> 8));

    /// <summary>0x0B: writes up to 10 application memory cells (32-bit floats).</summary>
    public void SetMemory(params (ushort addr, float value)[] entries)
    {
        for (int start = 0; start < entries.Length; start += 10)
        {
            var p = new byte[60];
            for (int i = 0; i < 10; i++)
            {
                int o = i * 6;
                if (start + i < entries.Length)
                {
                    var (a, v) = entries[start + i];
                    p[o] = (byte)a; p[o + 1] = (byte)(a >> 8);
                    BitConverter.GetBytes(v).CopyTo(p, o + 2); // little-endian
                }
                else { p[o] = 0xFF; p[o + 1] = 0xFF; } // 0xFFFF = entry ignored
            }
            SendRaw(0x0B, 0x00, p);
        }
    }

    /// <summary>0x0D: uploads the code of an equation (0..15) in 48-byte chunks.</summary>
    public void SetEquation(int index, byte[] code)
    {
        for (int off = 0; off < Math.Max(code.Length, 1); off += 48)
        {
            var p = new byte[53];
            p[0] = (byte)index;
            p[1] = (byte)code.Length; p[2] = (byte)(code.Length >> 8);
            p[3] = (byte)off; p[4] = (byte)(off >> 8);
            Array.Copy(code, off, p, 5, Math.Min(48, code.Length - off));
            SendRaw(0x0D, 0x00, p);
        }
    }

    public enum EqState : byte { Unset = 0x0, Start = 0x1, Stop = 0x2, Pause = 0x3, Continue = 0x4, Ignore = 0xF }

    /// <summary>0x0C: changes equation states (unlisted ones: Ignore) and the loop state (0 normal, 1 pause, 2 forces off).</summary>
    public void SetEquationStates(IDictionary<int, EqState> states, byte loopState = 0x00)
    {
        var p = new byte[9];
        for (int i = 0; i < 8; i++)
        {
            byte hi = (byte)(states.TryGetValue(i * 2, out var a) ? a : EqState.Ignore);
            byte lo = (byte)(states.TryGetValue(i * 2 + 1, out var b) ? b : EqState.Ignore);
            p[i] = (byte)(hi << 4 | lo);
        }
        p[8] = loopState;
        SendRaw(0x0C, 0x00, p);
    }

    public static string Hex(byte[] b) => BitConverter.ToString(b).Replace('-', ' ');

    public void Dispose()
    {
        _cts.Cancel();
        try { _reader.Wait(1000); } catch { }
        _in.Dispose(); _out.Dispose(); _dev.Dispose();
    }
}

public sealed record WheelState
{
    public ushort Buttons;      // bytes 0-1
    public ushort Steering;     // 0 = left, 32767 = center, 65535 = right
    public ushort Throttle;
    public ushort Brake;
    public byte[] Raw = Array.Empty<byte>();

    public static WheelState Parse(byte[] p) => p.Length < 8 ? new WheelState { Raw = p } : new WheelState
    {
        Buttons = (ushort)(p[0] | p[1] << 8),
        Steering = (ushort)(p[2] | p[3] << 8),
        Throttle = (ushort)(p[4] | p[5] << 8),
        Brake = (ushort)(p[6] | p[7] << 8),
        Raw = p,
    };
}

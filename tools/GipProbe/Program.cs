// GipProbe: habla GIP (protocolo Xbox One) con el volante a través de WinUSB y registra todo lo que envía.
// Uso: GipProbe [segundos=15] [--no-desc] [--no-power] [--ack-all]
//   --ack-all : confirma (ACK) todos los trozos de mensajes fragmentados, no solo los que lo piden.

int seconds = args.FirstOrDefault(a => int.TryParse(a, out _)) is string s ? int.Parse(s) : 15;
bool askDesc = !args.Contains("--no-desc");
bool powerOn = !args.Contains("--no-power");
bool ackAll = args.Contains("--ack-all");

var capDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "captures"));
Directory.CreateDirectory(capDir);
var logPath = Path.Combine(capDir, $"gip-{DateTime.Now:yyyyMMdd-HHmmss}.txt");
var log = new StreamWriter(logPath) { AutoFlush = true };
var sw = System.Diagnostics.Stopwatch.StartNew();
var logLock = new object();
void Log(string msg) { lock (logLock) { var line = $"[{sw.ElapsedMilliseconds,6} ms] {msg}"; Console.WriteLine(line); log.WriteLine(line); } }
static string Hex(byte[] b, int off, int len) => BitConverter.ToString(b, off, len).Replace('-', ' ');

var paths = WinUsbDevice.FindWheelPaths();
if (paths.Count == 0) { Log("No se encontró el volante con WinUSB."); return 1; }
using var dev = new WinUsbDevice(paths[0]);
Log($"Abierto: {dev.Path}");

WinUsbDevice.Pipe? inPipe = null, outPipe = null;
foreach (var (h, d) in dev.Interfaces())
    foreach (var p in WinUsbDevice.Pipes(h, d.bNumEndpoints))
        if (d.bInterfaceNumber == 0 && p.PipeType == 3)
        {
            if ((p.PipeId & 0x80) != 0) inPipe ??= dev.OpenPipe(h, p.PipeId);
            else outPipe ??= dev.OpenPipe(h, p.PipeId);
        }
if (inPipe == null || outPipe == null) { Log("No encontré endpoints interrupt IN/OUT en la interfaz 0."); return 1; }
Log($"Usando IN=0x{inPipe.Id:X2} OUT=0x{outPipe.Id:X2}");

// ---------------- GIP ----------------
byte hostSeq = 1;
byte NextSeq() { var v = hostSeq; hostSeq = (byte)(hostSeq == 255 ? 1 : hostSeq + 1); return v; }

void Send(string what, params byte[] pkt)
{
    int n = outPipe.Transfer(pkt, pkt.Length, 1000);
    Log($"--> {what}: {Hex(pkt, 0, pkt.Length)} {(n < 0 ? "(TIMEOUT)" : "")}");
}

static (int value, int size) Varint(byte[] b, int off)
{
    int v = 0, shift = 0, i = 0;
    while (off + i < b.Length) { byte x = b[off + i++]; v |= (x & 0x7F) << shift; if ((x & 0x80) == 0) break; shift += 7; }
    return (v, i);
}

static string CmdName(byte c) => c switch
{
    0x01 => "ACK", 0x02 => "ANNOUNCE", 0x03 => "STATUS", 0x04 => "DESCRIPTOR", 0x05 => "POWER",
    0x06 => "AUTH", 0x07 => "GUIDE_BTN", 0x09 => "RUMBLE", 0x0A => "LED", 0x1E => "SERIAL",
    0x20 => "INPUT", _ => $"CMD_{c:X2}"
};

var chunks = new Dictionary<byte, (byte[] data, int total, int got)>();
byte[]? lastInput = null; int inputCount = 0;

// Procesa un mensaje GIP que empieza en buf[start]; devuelve cuántos bytes ocupó.
int HandleMessage(byte[] buf, int start, int end)
{
    byte cmd = buf[start], opt = buf[start + 1], seq = buf[start + 2];
    var (len, lsz) = Varint(buf, start + 3);
    int pos = start + 3 + lsz;
    bool chunked = (opt & 0x80) != 0, chunkStart = (opt & 0x40) != 0;
    int chunkOff = 0;
    if (chunked) { var (o, osz) = Varint(buf, pos); chunkOff = o; pos += osz; }
    int msgEnd = Math.Min(end, pos + len);

    if (cmd == 0x20 && !chunked)
    {
        inputCount++;
        var payload = buf[pos..msgEnd];
        if (lastInput == null || !payload.SequenceEqual(lastInput))
        {
            Log($"<-- INPUT seq={seq:X2} len={len}: {Hex(payload, 0, payload.Length)}");
            lastInput = payload;
        }
    }
    else
    {
        Log($"<-- {CmdName(cmd)} opt={opt:X2} seq={seq:X2} len={len}{(chunked ? $" chunk{(chunkStart ? "START" : "")} off={chunkOff}" : "")}: {Hex(buf, start, msgEnd - start)}");
    }

    int acked = len, remaining = 0;
    if (chunked)
    {
        if (chunkStart) chunks[cmd] = (new byte[chunkOff], chunkOff, 0);
        if (chunks.TryGetValue(cmd, out var c))
        {
            int at = chunkStart ? 0 : chunkOff;
            if (len > 0 && at + len <= c.total) Array.Copy(buf, pos, c.data, at, len);
            acked = Math.Max(c.got, at + len);
            chunks[cmd] = (c.data, c.total, acked);
            remaining = Math.Max(0, c.total - acked);
            if (len == 0 || acked >= c.total)
            {
                Log($"=== {CmdName(cmd)} completo ({c.total} bytes):");
                for (int i = 0; i < c.total; i += 32)
                    Log($"    {i:X4}: {Hex(c.data, i, Math.Min(32, c.total - i)),-95} {new string(c.data.Skip(i).Take(32).Select(x => x >= 32 && x < 127 ? (char)x : '.').ToArray())}");
                File.WriteAllBytes(Path.ChangeExtension(logPath, $".{CmdName(cmd).ToLower()}.bin"), c.data);
                if (len == 0) chunks.Remove(cmd);
            }
        }
    }

    if ((opt & 0x10) != 0 || (chunked && ackAll))
        Send($"ACK de {CmdName(cmd)}", 0x01, 0x20, seq, 0x09, 0x00, cmd, (byte)(0x20 | (opt & 0x0F)),
             (byte)acked, (byte)(acked >> 8), 0x00, 0x00, (byte)remaining, (byte)(remaining >> 8));

    return Math.Max(msgEnd - start, 4);
}

var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
var reader = Task.Run(() =>
{
    var buf = new byte[64];
    while (!cts.IsCancellationRequested)
    {
        int n;
        // Leer de a un paquete USB (64 bytes): con un buffer mayor WinUSB pega mensajes seguidos.
        try { n = inPipe.Transfer(buf, 64, 250); }
        catch (Exception e) { Log($"Error de lectura: {e.Message}"); Thread.Sleep(200); continue; }
        if (n <= 0) continue;
        var copy = buf[..n];
        for (int start = 0; start + 4 <= n;)
            start += HandleMessage(copy, start, n);
    }
});

await Task.Delay(300);
if (powerOn) Send("POWER ON", 0x05, 0x20, NextSeq(), 0x01, 0x00);
if (askDesc) { await Task.Delay(500); Send("Pedir DESCRIPTOR", 0x04, 0x20, NextSeq(), 0x00); }

await reader;
Log($"Fin. Paquetes INPUT recibidos: {inputCount} (solo se muestran los que cambian).");
Log($"Log guardado en: {logPath}");
inPipe.Dispose(); outPipe.Dispose();
return 0;

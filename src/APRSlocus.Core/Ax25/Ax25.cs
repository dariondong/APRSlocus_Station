using System.Text;

namespace APRSlocus.Core.Ax25;

/// <summary>AX.25 UI 帧。</summary>
public sealed class Ax25Frame
{
    public required string Source { get; init; }
    public required string Destination { get; init; }
    public IReadOnlyList<string> Digipeaters { get; init; } = Array.Empty<string>();
    public IReadOnlyList<bool> DigipeaterUsed { get; init; } = Array.Empty<bool>();
    public byte[] InfoBytes { get; init; } = Array.Empty<byte>();
    public string Info { get; init; } = "";
    public bool IsUi { get; init; } = true;

    public string ToTnc2()
    {
        var digis = "";
        if (Digipeaters.Count > 0)
        {
            var parts = new List<string>(Digipeaters.Count);
            for (var i = 0; i < Digipeaters.Count; i++)
                parts.Add(Digipeaters[i] + (i < DigipeaterUsed.Count && DigipeaterUsed[i] ? "*" : ""));
            digis = "," + string.Join(",", parts);
        }
        return $"{Source}>{Destination}{digis}:{Info}";
    }
}

/// <summary>KISS 帧。</summary>
public sealed record KissFrame(int Port, int Command, byte[] Payload)
{
    public bool IsData => Command == 0;
}

/// <summary>KISS 常量与编解码。</summary>
public static class Kiss
{
    public const byte Fend = 0xC0;
    public const byte Fesc = 0xDB;
    public const byte Tfend = 0xDC;
    public const byte Tfesc = 0xDD;

    public const int CmdTxDelay = 0x01;
    public const int CmdPersistence = 0x02;
    public const int CmdSlotTime = 0x03;
    public const int CmdTxTail = 0x04;
    public const int CmdFullDuplex = 0x05;
    public const int CmdSetHardware = 0x06;
    public const int CmdReturn = 0x0F;

    public static byte[] Escape(ReadOnlySpan<byte> data)
    {
        var outBuf = new List<byte>(data.Length + 8) { Fend };
        foreach (var b in data)
        {
            if (b == Fend)
            {
                outBuf.Add(Fesc);
                outBuf.Add(Tfend);
            }
            else if (b == Fesc)
            {
                outBuf.Add(Fesc);
                outBuf.Add(Tfesc);
            }
            else
            {
                outBuf.Add(b);
            }
        }
        outBuf.Add(Fend);
        return outBuf.ToArray();
    }

    public static byte[] DataFrame(int port, ReadOnlySpan<byte> ax25)
    {
        var buf = new byte[ax25.Length + 1];
        buf[0] = (byte)((port & 0x0F) << 4);
        ax25.CopyTo(buf.AsSpan(1));
        return Escape(buf);
    }

    public static byte[] ParamFrame(int port, int command, int value) =>
        Escape(new[] { (byte)((port & 0x0F) << 4 | (command & 0x0F)), (byte)(value & 0xFF) });

    public static byte[] CommandFrame(int port, int command) =>
        Escape(new[] { (byte)((port & 0x0F) << 4 | (command & 0x0F)) });
}

/// <summary>流式 KISS 解码器。TNC 是字节流，必须增量喂入。</summary>
public sealed class KissDecoder
{
    private readonly List<byte> _buf = new(512);
    private bool _inFrame;
    private bool _escaped;

    public List<KissFrame> Feed(ReadOnlySpan<byte> bytes)
    {
        var outFrames = new List<KissFrame>();
        foreach (var b in bytes)
        {
            if (b == Kiss.Fend)
            {
                if (_inFrame && _buf.Count > 0)
                {
                    var f = Finish();
                    if (f is not null) outFrames.Add(f);
                }
                _buf.Clear();
                _inFrame = true;
                _escaped = false;
                continue;
            }
            if (!_inFrame) continue;
            if (b == Kiss.Fesc)
            {
                _escaped = true;
                continue;
            }
            if (_escaped)
            {
                _escaped = false;
                if (b == Kiss.Tfend) _buf.Add(Kiss.Fend);
                else if (b == Kiss.Tfesc) _buf.Add(Kiss.Fesc);
                else _buf.Add(b);
                continue;
            }
            _buf.Add(b);
            if (_buf.Count > 2048) _buf.Clear(); // 防止噪声撑爆内存
        }
        return outFrames;
    }

    private KissFrame? Finish()
    {
        if (_buf.Count == 0) return null;
        var head = _buf[0];
        var port = (head >> 4) & 0x0F;
        var cmd = head & 0x0F;
        var payload = new byte[_buf.Count - 1];
        _buf.CopyTo(1, payload, 0, payload.Length);
        return new KissFrame(port, cmd, payload);
    }

    public void Reset()
    {
        _buf.Clear();
        _inFrame = false;
        _escaped = false;
    }
}

/// <summary>HDLC 帧定界、FCS 与位填充。</summary>
public static class Hdlc
{
    public const int Flag = 0x7E;

    /// <summary>CRC-16/X.25（poly 0x1021 反射 0x8408，初值 0xFFFF，取反输出）。</summary>
    public static ushort Crc16X25(ReadOnlySpan<byte> bytes, ushort crc = 0xFFFF)
    {
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (ushort)((crc >> 1) ^ 0x8408) : (ushort)(crc >> 1);
            }
        }
        return crc;
    }

    public static bool CheckFcs(ReadOnlySpan<byte> frameWithFcs) =>
        Crc16X25(frameWithFcs) == 0xF0B8;

    public static byte[] AppendFcs(ReadOnlySpan<byte> payload)
    {
        var fcs = (ushort)(Crc16X25(payload) ^ 0xFFFF);
        var outBuf = new byte[payload.Length + 2];
        payload.CopyTo(outBuf);
        outBuf[^2] = (byte)(fcs & 0xFF);
        outBuf[^1] = (byte)(fcs >> 8);
        return outBuf;
    }

    public static void AppendFcs(List<byte> payload)
    {
        var fcs = (ushort)(Crc16X25(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(payload)) ^ 0xFFFF);
        payload.Add((byte)(fcs & 0xFF));
        payload.Add((byte)(fcs >> 8));
    }

    public static byte[] Bits(ReadOnlySpan<byte> bytes)
    {
        var outBits = new byte[bytes.Length * 8];
        for (var i = 0; i < bytes.Length; i++)
        {
            for (var b = 0; b < 8; b++) outBits[i * 8 + b] = (byte)((bytes[i] >> b) & 1);
        }
        return outBits;
    }

    public static byte[] Stuff(ReadOnlySpan<byte> raw)
    {
        var outBits = new List<byte>(raw.Length + raw.Length / 5 + 2);
        var ones = 0;
        foreach (var b in raw)
        {
            outBits.Add(b);
            if (b == 1)
            {
                ones++;
                if (ones == 5)
                {
                    outBits.Add(0);
                    ones = 0;
                }
            }
            else
            {
                ones = 0;
            }
        }
        return outBits.ToArray();
    }

    public static byte[] FrameBits(byte[] payload, int preambleFlags, int tailFlags)
    {
        var bits = new List<byte>();
        for (var i = 0; i < preambleFlags; i++) bits.AddRange(Bits(new[] { (byte)Flag }));
        var withFcs = AppendFcs(payload);
        bits.AddRange(Stuff(Bits(withFcs)));
        for (var i = 0; i < tailFlags; i++) bits.AddRange(Bits(new[] { (byte)Flag }));
        return bits.ToArray();
    }
}

/// <summary>流式 HDLC 比特解码器。输入为 NRZI 解码后的比特（1 = 不变号）。</summary>
public sealed class HdlcDecoder
{
    public const int MinFrame = 16;
    public const int MaxFrame = 1024;

    private int _shift;
    private int _ones;
    private int _byte;
    private int _bitCount;
    private readonly List<byte> _buf = new(512);
    private bool _inFrame;

    public Action<byte[]>? OnFrame { get; set; }
    public Action? OnBadFrame { get; set; }
    public bool InFrame => _inFrame;

    public void Reset()
    {
        _shift = 0;
        _ones = 0;
        _byte = 0;
        _bitCount = 0;
        _buf.Clear();
        _inFrame = false;
    }

    public void FeedBit(int bit)
    {
        var b = bit & 1;
        _shift = ((_shift >> 1) | (b << 7)) & 0xFF;
        if (_shift == Hdlc.Flag)
        {
            if (_inFrame) Finish();
            _inFrame = true;
            _buf.Clear();
            _ones = 0;
            _byte = 0;
            _bitCount = 0;
            return;
        }
        if (!_inFrame) return;

        if (_ones >= 6)
        {
            if (_inFrame) OnBadFrame?.Invoke();
            Reset();
            return;
        }
        if (b == 0 && _ones == 5)
        {
            _ones = 0;
            return;
        }
        _ones = b == 1 ? _ones + 1 : 0;
        _byte = (_byte >> 1) | (b << 7);
        if (++_bitCount == 8)
        {
            _buf.Add((byte)_byte);
            _byte = 0;
            _bitCount = 0;
            if (_buf.Count > MaxFrame)
            {
                OnBadFrame?.Invoke();
                Reset();
            }
        }
    }

    private void Finish()
    {
        var n = _buf.Count;
        if (n - 2 < MinFrame) return;
        var withFcs = _buf.ToArray();
        if (!Hdlc.CheckFcs(withFcs))
        {
            OnBadFrame?.Invoke();
            return;
        }
        var frame = new byte[n - 2];
        Array.Copy(withFcs, frame, frame.Length);
        OnFrame?.Invoke(frame);
    }
}

/// <summary>AX.25 UI 编解码（APRS 只使用 UI 帧）。</summary>
public static class Ax25Codec
{
    private static readonly Encoding Gbk;
    private static readonly UTF8Encoding Utf8Strict = new(false, true);

    static Ax25Codec()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        Gbk = Encoding.GetEncoding("GBK");
    }

    public static (string Call, int Ssid) SplitCall(string raw)
    {
        var s = raw.Trim().ToUpperInvariant();
        var i = s.LastIndexOf('-');
        if (i <= 0) return (s, 0);
        if (!int.TryParse(s[(i + 1)..], out var ssid)) return (s, 0);
        return (s[..i], Math.Clamp(ssid, 0, 15));
    }

    public static byte[] Address(string callSsid, bool last, bool dest = false)
    {
        var (call, ssid) = SplitCall(callSsid);
        var padded = call.PadRight(6)[..6];
        var outBuf = new byte[7];
        for (var i = 0; i < 6; i++) outBuf[i] = (byte)((padded[i] << 1) & 0xFF);
        var cr = dest ? 0x80 : 0x00;
        outBuf[6] = (byte)(cr | 0x60 | ((ssid & 0x0F) << 1) | (last ? 1 : 0));
        return outBuf;
    }

    public static (string Call, int Ssid, bool Last, bool Repeated) ReadAddress(ReadOnlySpan<byte> b, int offset)
    {
        var chars = new char[6];
        for (var i = 0; i < 6; i++) chars[i] = (char)((b[offset + i] >> 1) & 0x7F);
        var ssidByte = b[offset + 6];
        var ssid = (ssidByte >> 1) & 0x0F;
        var last = (ssidByte & 0x01) == 1;
        var repeated = (ssidByte & 0x80) != 0; // H 位（已转发）
        var call = new string(chars).Trim();
        if (call.Length == 0) call = "?";
        return (call, ssid, last, repeated);
    }

    public static byte[]? EncodeTnc2(string tnc2)
    {
        var gt = tnc2.IndexOf('>');
        if (gt <= 0) return null;
        var src = tnc2[..gt].Trim();
        var rest = tnc2[(gt + 1)..];
        var colon = rest.IndexOf(':');
        if (colon < 0) return null;
        var header = rest[..colon];
        var info = rest[(colon + 1)..];
        if (src.Length == 0) return null;

        var parts = header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s != "*")
            .ToList();
        if (parts.Count == 0) return null;
        var dest = parts[0];
        var digis = parts.Skip(1)
            .Where(d => !d.StartsWith("TCPIP", StringComparison.OrdinalIgnoreCase) &&
                        !d.StartsWith("TCPXX", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        return EncodeUi(src, dest, digis, Encoding.UTF8.GetBytes(info));
    }

    public static byte[] EncodeUi(string source, string dest, IReadOnlyList<string>? digis, byte[] info)
    {
        digis ??= Array.Empty<string>();
        var outBuf = new List<byte>(20 + digis.Count * 7 + info.Length);
        outBuf.AddRange(Address(dest, false, true));
        outBuf.AddRange(Address(source, digis.Count == 0));
        for (var i = 0; i < digis.Count; i++)
            outBuf.AddRange(Address(digis[i], i == digis.Count - 1));
        outBuf.Add(0x03); // UI
        outBuf.Add(0xF0); // no layer 3
        outBuf.AddRange(info);
        return outBuf.ToArray();
    }

    public static Ax25Frame? Decode(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < 16) return null;
        var off = 0;
        var dest = ReadAddress(frame, off);
        off += 7;
        if (off + 7 > frame.Length) return null;
        var src = ReadAddress(frame, off);
        off += 7;

        var digis = new List<string>();
        var digiUsed = new List<bool>();
        var last = dest.Last || src.Last;
        while (!last && off + 7 <= frame.Length && digis.Count < 8)
        {
            var d = ReadAddress(frame, off);
            off += 7;
            last = d.Last;
            digis.Add(d.Ssid > 0 ? $"{d.Call}-{d.Ssid}" : d.Call);
            digiUsed.Add(d.Repeated);
        }

        if (off + 2 > frame.Length) return null;
        var ctrl = frame[off++];
        if ((ctrl & 0xEF) != 0x03) return null;
        if (off < frame.Length) off++; // PID
        if (off > frame.Length) return null;

        var infoBytes = frame[off..].ToArray();
        return new Ax25Frame
        {
            Source = src.Ssid > 0 ? $"{src.Call}-{src.Ssid}" : src.Call,
            Destination = dest.Call,
            Digipeaters = digis,
            DigipeaterUsed = digiUsed,
            InfoBytes = infoBytes,
            Info = DecodeInfo(infoBytes),
            IsUi = true
        };
    }

    public static string? DecodeToTnc2(ReadOnlySpan<byte> frame)
    {
        var f = Decode(frame);
        return f?.ToTnc2();
    }

    /// <summary>信息字段解码：UTF-8 → GBK → Latin-1。</summary>
    public static string DecodeInfo(byte[] bytes)
    {
        try
        {
            return Utf8Strict.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            try
            {
                return Gbk.GetString(bytes);
            }
            catch
            {
                return Encoding.Latin1.GetString(bytes);
            }
        }
    }
}

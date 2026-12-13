using APRSlocus.Core.Ax25;
using APRSlocus.Core.Modem;
using Xunit;

namespace APRSlocus.Tests;

public class ModemTests
{
    private const string Tnc2Position = "BG7LZQ-9>APALOC,WIDE1-1,WIDE2-1:!2230.00N/11400.00E>Test";
    private const string Tnc2Status = "BG7LZQ>APALOC:>APRSlocus Pro 1.0";
    private const string Tnc2Message = "BG7LZQ-9>APALOC::BA7KSM   :Hello from APRSlocus Pro";

    [Fact]
    public void CrcMatchesKnownVector()
    {
        var data = System.Text.Encoding.ASCII.GetBytes("123456789");
        Assert.Equal(0x6F91, Hdlc.Crc16X25(data));
        Assert.Equal(0x906E, Hdlc.Crc16X25(data) ^ 0xFFFF);
    }

    [Fact]
    public void FcsRoundTripAndCorruption()
    {
        var payload = Ax25Codec.EncodeTnc2(Tnc2Position)!;
        var withFcs = Hdlc.AppendFcs(payload);
        Assert.True(Hdlc.CheckFcs(withFcs));
        withFcs[5] ^= 0x01;
        Assert.False(Hdlc.CheckFcs(withFcs));
    }

    [Fact]
    public void HdlcBitRoundTripWithStuffing()
    {
        var payload = new byte[16];
        for (var i = 0; i < payload.Length; i++) payload[i] = new byte[] { 0x7E, 0xFF, 0x00, 0xAA }[i % 4];
        var bits = Hdlc.FrameBits(payload, 2, 1);
        var got = new List<byte[]>();
        var dec = new HdlcDecoder { OnFrame = got.Add };
        foreach (var b in bits) dec.FeedBit(b);
        Assert.Single(got);
        Assert.Equal(payload, got[0]);
    }

    [Theory]
    [InlineData(22050)]
    [InlineData(44100)]
    [InlineData(48000)]
    public void AfskLoopbackAllFrameTypes(int sampleRate)
    {
        var prm = new AfskParameters { SampleRate = sampleRate, TxDelayMs = 120 };
        foreach (var text in new[] { Tnc2Position, Tnc2Status, Tnc2Message })
        {
            var frame = Ax25Codec.EncodeTnc2(text)!;
            var audio = new AfskModulator(prm).Modulate(frame);
            var got = new AfskDemodulator(prm).Feed(audio);
            Assert.Single(got);
            Assert.Equal(frame, got[0]);
            Assert.StartsWith("BG7LZQ", Ax25Codec.DecodeToTnc2(got[0]));
        }
    }

    [Fact]
    public void AfskStreamingChunksAndMultipleFrames()
    {
        var prm = new AfskParameters { SampleRate = 22050, TxDelayMs = 100 };
        var mod = new AfskModulator(prm);
        var dem = new AfskDemodulator(prm);
        var a = Ax25Codec.EncodeTnc2(Tnc2Status)!;
        var b = Ax25Codec.EncodeTnc2(Tnc2Position)!;

        var got = new List<byte[]>();
        var audio = mod.Modulate(a);
        for (var i = 0; i < audio.Length; i += 512)
        {
            var end = Math.Min(audio.Length, i + 512);
            got.AddRange(dem.Feed(audio.AsSpan(i, end - i)));
        }
        got.AddRange(dem.Feed(new short[22050 * 3 / 10]));
        got.AddRange(dem.Feed(mod.Modulate(b)));

        Assert.Equal(2, got.Count);
        Assert.Equal(a, got[0]);
        Assert.Equal(b, got[1]);
    }

    [Fact]
    public void AfskSurvivesNoiseAndDcOffset()
    {
        var prm = new AfskParameters { SampleRate = 22050, TxDelayMs = 100 };
        var frame = Ax25Codec.EncodeTnc2(Tnc2Position)!;
        var audio = new AfskModulator(prm).Modulate(frame);
        var rnd = new Random(7);
        var noisy = new short[audio.Length];
        for (var i = 0; i < audio.Length; i++)
        {
            var noise = (rnd.NextDouble() * 2 - 1) * 3000;
            noisy[i] = (short)Math.Clamp(audio[i] * 0.6 + noise + 800, short.MinValue, short.MaxValue);
        }
        var got = new AfskDemodulator(prm).Feed(noisy);
        Assert.Single(got);
        Assert.Equal(frame, got[0]);
    }

    [Fact]
    public void KissRoundTrip()
    {
        var ax25 = Ax25Codec.EncodeTnc2(Tnc2Message)!;
        var kiss = Kiss.DataFrame(0, ax25);
        var frames = new KissDecoder().Feed(kiss);
        Assert.Single(frames);
        Assert.True(frames[0].IsData);
        Assert.Equal(ax25, frames[0].Payload);
    }

    [Fact]
    public void Ax25AddressAndUiRoundTrip()
    {
        var encoded = Ax25Codec.EncodeUi("BG7LZQ-9", "APALOC",
            new[] { "WIDE1-1", "WIDE2-1" }, System.Text.Encoding.UTF8.GetBytes("!2230.00N/11400.00E>"));
        var decoded = Ax25Codec.Decode(encoded);
        Assert.NotNull(decoded);
        Assert.Equal("BG7LZQ-9", decoded!.Source);
        Assert.Equal("APALOC", decoded.Destination);
        Assert.Equal(new[] { "WIDE1-1", "WIDE2-1" }, decoded.Digipeaters);
        Assert.Equal("!2230.00N/11400.00E>", decoded.Info);
    }

    [Fact]
    public void SpectrumFindsTone()
    {
        var sr = 22050;
        var n = 4096;
        var samples = new float[n];
        for (var i = 0; i < n; i++) samples[i] = (float)Math.Sin(2 * Math.PI * 1200 * i / sr);
        var db = Spectrum.MagnitudeDb(samples);
        var bin = (int)Math.Round(1200.0 / (sr / 2.0) * (db.Length - 1));
        var max = Array.IndexOf(db, db.Max());
        Assert.InRange(max, bin - 2, bin + 2);
    }
}

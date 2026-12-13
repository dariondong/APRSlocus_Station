using APRSlocus.Core.Aprs;
using APRSlocus.Core.Modem;
using APRSlocus.Core.Services;
using Xunit;

namespace APRSlocus.Tests;

public class FeatureTests
{
    [Fact]
    public void DigipeaterWideRules()
    {
        var digi = new DigipeaterService
        {
            Enabled = true,
            MyCall = "BG7LZQ-1",
            Alias = "WIDE1",
            MaxHops = 3
        };

        Assert.Equal("W1ABC>APRS,BG7LZQ-1*,WIDE2-1:a",
            digi.BuildDigipeated("W1ABC>APRS,WIDE2-2:a"));
        Assert.Equal("W1ABC>APRS,BG7LZQ-1*:b",
            digi.BuildDigipeated("W1ABC>APRS,WIDE2-1:b"));
        Assert.Equal("W1ABC>APRS,BG7LZQ-1*:c",
            digi.BuildDigipeated("W1ABC>APRS,WIDE1-1:c"));
        Assert.Null(digi.BuildDigipeated("W1ABC>APRS,BG7LZQ-1*,WIDE2-1:x"));
        Assert.Null(digi.BuildDigipeated("W1ABC>APRS,WIDE2-2:a"));
        Assert.Null(digi.BuildDigipeated("BG7LZQ-1>APRS,WIDE2-1:x"));
    }

    [Fact]
    public void DtmfDetectorDecodesTones()
    {
        const int sr = 22050;
        var samples = new List<float>();
        foreach (var digit in "123A*#")
        {
            // 标准 DTMF 频率对
            var (r, c) = digit switch
            {
                '1' => (697.0, 1209.0),
                '2' => (697.0, 1336.0),
                '3' => (697.0, 1477.0),
                'A' => (697.0, 1633.0),
                '*' => (941.0, 1209.0),
                '#' => (941.0, 1477.0),
                _ => (697.0, 1209.0)
            };
            var n = sr * 100 / 1000; // 100 ms
            for (var i = 0; i < n; i++)
                samples.Add((float)(0.5 * Math.Sin(2 * Math.PI * r * i / sr) +
                                    0.5 * Math.Sin(2 * Math.PI * c * i / sr)));
            // 40ms 静音
            for (var i = 0; i < sr * 40 / 1000; i++) samples.Add(0);
        }

        var detector = new DtmfDetector(sr);
        var got = new List<char>();
        detector.DigitDetected += got.Add;
        detector.Feed(samples.ToArray());
        Assert.Equal("123A*#", new string(got.ToArray()));
    }

    [Fact]
    public void AprsTtDecodesCallsignAndPosition()
    {
        var svc = new AprsTtService
        {
            Enabled = true,
            MyCall = "BG7LZQ",
            OriginLatitude = 22.54,
            OriginLongitude = 114.05,
            GridKm = 1.609344
        };
        var packets = new List<string>();
        svc.SendAsync = (line, _) => { packets.Add(line); return Task.FromResult(true); };
        svc.ProcessDigit('A');
        foreach (var d in "9A2B42A7A7C91#") svc.ProcessDigit(d);
        svc.ProcessDigit('B');
        foreach (var d in "25025*") svc.ProcessDigit(d);
        Assert.Contains(packets, p => p.StartsWith("WB4APR-12>APRS:!"));
        Assert.True(packets.Count >= 2);
    }
}

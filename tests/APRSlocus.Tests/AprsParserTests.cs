using APRSlocus.Core.Aprs;
using APRSlocus.Core.Ax25;
using APRSlocus.Core.Geo;
using APRSlocus.Core.Modem;
using APRSlocus.Core.Nmea;
using Xunit;

namespace APRSlocus.Tests;

public class AprsParserTests
{
    public static IEnumerable<object[]> PositionCases => new[]
    {
        new object[] { "!5000.00ND00300.00W&/A=00000070cm MMDVM Voice", "APDG03", 50.0, -3.0, "&", "D", null, null, 0.0, "70cm MMDVM Voice" },
        new object[] { "!5308.04N/02311.99EV https://github.com/SP3KON/ESP32-HAM-CLOC", "APRS", 53.134, 23.199833, "V", "/", null, null, null, "https://github.com/SP3KON/ESP32-HAM-CLOC" },
        new object[] { "=L9L^{L:/z# !GLoRa APRS Remote DIGI", "APLRG1", 41.572148, -8.775452, "#", "L", null, null, null, "LoRa APRS Remote DIGI" },
        new object[] { "=/4g#nRK4_>G_Q", "APLRT1", 50.890624, 15.705056, ">", "/", null, null, 345.46, null },
        new object[] { "/100452z2647.57S/02749.70E>151/052/A=004801 37C 1Mv", "APCLEY", -26.792833, 27.828333, ">", "/", 151.0, 96.304, 1463.34, "37C 1Mv" },
        new object[] { "/100452z/7/[rSd!d-7xQ YO2MAS HOME2", "APE32I", 46.159845, 20.739482, "-", "/", null, null, 19.8, "YO2MAS HOME2" },
        new object[] { "@100452I4146.78N/11210.74W#Riverside Gateway", "APMI06", 41.779667, -112.179, "#", "/", null, null, null, "Riverside Gateway" },
        new object[] { "@100430z2220.00N/11411.00E_100/009g...t...b10230 Hong Kong", "APRS", 22.333333, 114.183333, "_", "/", 100.0, 16.668, null, "g...t...b10230 Hong Kong" },
        new object[] { "'p3ol \x1c#1]Georgia Tech ARC -- NET 9PM Thursdays=", "SSTV5U", 33.7758, -84.3972, "#", "1", null, null, null, "Georgia Tech ARC -- NET 9PM Thursdays=" },
        new object[] { "`h(|l \x1c-/12.61V\"5U}", "T3PS5V", 43.0593, -76.216, "-", "/", null, null, null, "12.61V\"5U}" },
        new object[] { "`-6G HQ>/]\"5H}145.500MHz Adam=", "UTPX60", 54.1433, 17.4405, ">", "/", 53.0, 81.5, null, "145.500MHz Adam=" },
    };

    [Theory]
    [MemberData(nameof(PositionCases))]
    public void PositionParsingMatchesReference(
        string info, string dest, double lat, double lon, string symbol, string table,
        double? course, double? speed, double? alt, string? comment)
    {
        var p = AprsParser.ParsePositionBody(info, dest, info[0] is '\'' or '`');
        Assert.NotNull(p);
        Assert.InRange(p!.Latitude, lat - 0.0005, lat + 0.0005);
        Assert.InRange(p.Longitude, lon - 0.0005, lon + 0.0005);
        Assert.Equal(symbol, p.Symbol);
        Assert.Equal(table, p.SymbolTable);
        if (course is not null) Assert.InRange(p.CourseDegrees!.Value, course.Value - 0.51, course.Value + 0.51);
        if (speed is not null) Assert.InRange(p.SpeedKmh!.Value, speed.Value - 0.51, speed.Value + 0.51);
        if (alt is not null) Assert.InRange(p.AltitudeMeters!.Value, alt.Value - 0.51, alt.Value + 0.51);
        if (comment is not null) Assert.Equal(comment, p.Comment);
    }

    [Fact]
    public void CstMustBeAnchoredAtStart()
    {
        var a = AprsParser.ParsePositionBody("!3821.72NT00025.22W& APRS iGate 438.650/144.640MHz 1200bps", null, false);
        Assert.NotNull(a);
        Assert.Null(a!.SpeedKmh);
        Assert.Null(a.CourseDegrees);
        Assert.Contains("438.650/144.640MHz", a.Comment);

        var b = AprsParser.ParsePositionBody("!3904.25N/11624.44E>/031/000/A=000064Don", null, false);
        Assert.NotNull(b);
        Assert.Null(b!.CourseDegrees);
        Assert.Contains("/031/000", b.Comment);

        var c = AprsParser.ParsePositionBody("!3904.25N/11624.44E>151/052/A=004801 37C", null, false);
        Assert.NotNull(c);
        Assert.InRange(c!.CourseDegrees!.Value, 150.5, 151.5);
        Assert.InRange(c.SpeedKmh!.Value, 95.8, 96.8);
        Assert.Equal("37C", c.Comment);

        var d = AprsParser.ParsePositionBody("!3114.52N/12125.85E[ /A=000046 255/003 Bat:35% APRSlocus 移动台", null, false);
        Assert.NotNull(d);
        Assert.InRange(d!.CourseDegrees!.Value, 254.5, 255.5);
        Assert.InRange(d.SpeedKmh!.Value, 5.0, 6.1);
        Assert.Equal("Bat:35% APRSlocus 移动台", d.Comment);
    }

    [Fact]
    public void InvalidFramesReturnNull()
    {
        Assert.Null(AprsParser.ParsePositionBody("", null, false));
        Assert.Null(AprsParser.ParsePositionBody(">status text", null, false));
        Assert.Null(AprsParser.ParsePositionBody(":BLAH     :hello", null, false));
        Assert.Null(AprsParser.ParsePositionBody("'p3ol \x1c#1]Georgia", null, true));
    }

    [Fact]
    public void ParsesMessageWithAckSemantics()
    {
        var p = AprsParser.ParseTnc2("BG7LZQ-9>APALOC,WIDE1-1::BA7KSM   :hello world{AB12");
        Assert.NotNull(p);
        Assert.Equal(AprsPacketKind.Message, p!.Kind);
        Assert.Equal("BA7KSM", p.Message!.Addressee);
        Assert.Equal("hello world", p.Message.Text);
        Assert.Equal("AB12", p.Message.Id);
        Assert.True(p.Message.RequiresAck);

        var noAck = AprsParser.ParseTnc2("A>APRS::B        :hi{AB12_");
        Assert.NotNull(noAck);
        Assert.False(noAck!.Message!.RequiresAck);

        var ack = AprsParser.ParseTnc2("A>APRS::B        :ackAB12");
        Assert.NotNull(ack);
        Assert.Equal(AprsMessageKind.Ack, ack!.Message!.Kind);
        Assert.Equal("AB12", ack.Message.AckId);
    }

    [Fact]
    public void ParsesWeather()
    {
        var w = AprsParser.ParseWeather("220/004g005t077r000p000P000h50b09900");
        Assert.NotNull(w);
        Assert.Equal(220, w!.WindDirection);
        Assert.InRange(w.WindSpeedKmh!.Value, 6.4, 6.5);
        Assert.InRange(w.TemperatureC!.Value, 25.0, 25.1);
        Assert.Equal(50, w.HumidityPercent);
        Assert.InRange(w.PressureHpa!.Value, 990.0, 990.1);
    }

    [Fact]
    public void ParsesThirdPartyAndObject()
    {
        var p = AprsParser.ParseTnc2("RELAY>APRS,WIDE2*:}INNER>APRS,TCPIP*:!4903.50N/07201.75W-Test");
        Assert.NotNull(p);
        Assert.Equal("INNER", p!.Source);
        Assert.Equal("RELAY", p.Relay);
        Assert.NotNull(p.Position);

        var o = AprsParser.ParseTnc2("OWNER>APRS:;OBJNAME  *111111z4903.50N/07201.75W-Test object");
        Assert.NotNull(o);
        Assert.Equal(AprsPacketKind.Object, o!.Kind);
        Assert.Equal("OBJNAME", o.ObjectName);
        Assert.NotNull(o.Position);
    }

    [Fact]
    public void ParsesTelemetryAndPasscode()
    {
        var t = AprsParser.ParseTelemetry("T#005,1,2,3,4,5,10101010");
        Assert.NotNull(t);
        Assert.Equal("005", t!.Sequence);
        Assert.Equal(5, t.Analog.Count);
        Assert.True(t.Bits[0]);
        Assert.Equal(13023, AprsPasscode.Compute("N0CALL"));
        Assert.Equal(-1, AprsPasscode.Compute(""));
    }

    [Fact]
    public void GeoRoundTrip()
    {
        var s = GeoMath.ToAprsUncompressed(22.5, 113.9, 0);
        Assert.Equal("2230.00N/11354.00E", s);
        Assert.Equal("OL62", GeoMath.Maidenhead(22.5, 113.9)[..4]);
        var gcj = ChinaCoordinates.Wgs84ToGcj02(39.9087, 116.3975);
        var back = ChinaCoordinates.Gcj02ToWgs84(gcj.Latitude, gcj.Longitude);
        Assert.InRange(back.Latitude, 39.9086, 39.9088);
        Assert.InRange(back.Longitude, 116.3974, 116.3976);
    }

    [Fact]
    public void NmeaParsesGgaAndRmc()
    {
        Assert.True(NmeaParser.TryParse("$GPGGA,123519,4807.038,N,01131.000,E,1,08,0.9,545.4,M,46.9,M,,*47", out var fix));
        Assert.InRange(fix.Latitude, 48.11, 48.12);
        Assert.InRange(fix.Longitude, 11.51, 11.52);
        Assert.InRange(fix.AltitudeMeters!.Value, 545.3, 545.5);

        Assert.True(NmeaParser.TryParse("$GPRMC,123519,A,4807.038,N,01131.000,E,022.4,084.4,230394,003.1,W*6A", out var rmc));
        Assert.InRange(rmc.SpeedKmh!.Value, 41.4, 41.5);
    }
}

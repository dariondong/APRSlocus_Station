namespace APRSlocus.Core.Modem;

/// <summary>AFSK 调制解调参数（APRS 标准 Bell 202）。</summary>
public sealed record AfskParameters
{
    public int SampleRate { get; init; } = 22050;
    public double Baud { get; init; } = 1200;
    public double MarkHz { get; init; } = 1200;
    public double SpaceHz { get; init; } = 2200;
    public int TxDelayMs { get; init; } = 300;
    public int TailFlags { get; init; } = 2;
    public double Amplitude { get; init; } = 0.6;

    public double SamplesPerBit => SampleRate / Baud;

    public int PreambleFlags
    {
        get
        {
            var n = (int)Math.Ceiling(TxDelayMs / 1000.0 * Baud / 8.0);
            return Math.Max(4, n);
        }
    }

    public static AfskParameters Vhf1200 { get; } = new();

    /// <summary>HF APRS 300 baud（1600/1800 Hz）。</summary>
    public static AfskParameters Hf300 { get; } = new()
    {
        Baud = 300,
        MarkHz = 1600,
        SpaceHz = 1800,
        TxDelayMs = 500
    };

    public AfskParameters With(int? sampleRate = null, int? txDelayMs = null, double? amplitude = null) => this with
    {
        SampleRate = sampleRate ?? SampleRate,
        TxDelayMs = txDelayMs ?? TxDelayMs,
        Amplitude = amplitude ?? Amplitude
    };
}

/// <summary>流式线性重采样器（单声道 float，用于 48k 声卡 → 22.05k 解调）。</summary>
public sealed class PcmResampler
{
    private readonly double _step;
    private double _pos;
    private float _prev;
    private bool _hasPrev;

    public PcmResampler(int inputRate, int outputRate)
    {
        if (inputRate <= 0) throw new ArgumentOutOfRangeException(nameof(inputRate));
        if (outputRate <= 0) throw new ArgumentOutOfRangeException(nameof(outputRate));
        InputRate = inputRate;
        OutputRate = outputRate;
        _step = (double)inputRate / outputRate;
    }

    public int InputRate { get; }
    public int OutputRate { get; }

    public int Process(ReadOnlySpan<float> input, Span<float> output)
    {
        if (input.Length == 0) return 0;
        var count = 0;
        var pos = _pos;
        var max = output.Length;
        while (pos < input.Length && count < max)
        {
            var i = (int)Math.Floor(pos);
            var frac = pos - i;
            float a = i < 0 ? _prev : input[i];
            float b = i + 1 < input.Length ? input[i + 1] : input[^1];
            if (i < 0 && !_hasPrev) a = b;
            output[count++] = a + (b - a) * (float)frac;
            pos += _step;
        }
        _prev = input[^1];
        _hasPrev = true;
        _pos = pos - input.Length;
        return count;
    }

    public void Reset()
    {
        _pos = 0;
        _prev = 0;
        _hasPrev = false;
    }
}

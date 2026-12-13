namespace APRSlocus.Core.Modem;

/// <summary>轻量 FFT 频谱分析（用于调制解调器频谱/瀑布图）。</summary>
public static class Spectrum
{
    /// <summary>计算 0..Nyquist 的 dB 幅度谱。长度必须是 2 的幂。</summary>
    public static double[] MagnitudeDb(ReadOnlySpan<float> samples, bool applyHann = true)
    {
        var n = 1;
        while (n * 2 <= samples.Length) n *= 2;
        if (n < 64) return Array.Empty<double>();

        var re = new double[n];
        var im = new double[n];
        for (var i = 0; i < n; i++)
        {
            var w = applyHann ? 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1)) : 1.0;
            re[i] = samples[i] * w;
        }

        Fft(re, im, false);

        var half = n / 2;
        var result = new double[half];
        for (var i = 0; i < half; i++)
        {
            var mag = Math.Sqrt(re[i] * re[i] + im[i] * im[i]) / half;
            result[i] = 20.0 * Math.Log10(Math.Max(mag, 1e-9));
        }
        return result;
    }

    private static void Fft(double[] re, double[] im, bool inverse)
    {
        var n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            var bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j)
            {
                (re[i], re[j]) = (re[j], re[i]);
                (im[i], im[j]) = (im[j], im[i]);
            }
        }

        for (var len = 2; len <= n; len <<= 1)
        {
            var ang = 2 * Math.PI / len * (inverse ? 1 : -1);
            var wlenRe = Math.Cos(ang);
            var wlenIm = Math.Sin(ang);
            for (var i = 0; i < n; i += len)
            {
                double wRe = 1, wIm = 0;
                for (var j = 0; j < len / 2; j++)
                {
                    var uRe = re[i + j];
                    var uIm = im[i + j];
                    var vRe = re[i + j + len / 2] * wRe - im[i + j + len / 2] * wIm;
                    var vIm = re[i + j + len / 2] * wIm + im[i + j + len / 2] * wRe;
                    re[i + j] = uRe + vRe;
                    im[i + j] = uIm + vIm;
                    re[i + j + len / 2] = uRe - vRe;
                    im[i + j + len / 2] = uIm - vIm;
                    var nwRe = wRe * wlenRe - wIm * wlenIm;
                    wIm = wRe * wlenIm + wIm * wlenRe;
                    wRe = nwRe;
                }
            }
        }

        if (inverse)
        {
            for (var i = 0; i < n; i++)
            {
                re[i] /= n;
                im[i] /= n;
            }
        }
    }
}

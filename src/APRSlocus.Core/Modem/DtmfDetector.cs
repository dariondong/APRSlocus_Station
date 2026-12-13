namespace APRSlocus.Core.Modem;

/// <summary>
/// DTMF（APRStt）解码器。Goertzel 检测 8 个标准频率，输出 0-9 / A-D / * / #。
/// </summary>
public sealed class DtmfDetector
{
    private static readonly double[] Rows = { 697, 770, 852, 941 };
    private static readonly double[] Cols = { 1209, 1336, 1477, 1633 };
    private const int RowsCount = 4;
    private const int ColsCount = 4;

    private readonly int _sampleRate;
    private readonly int _blockSize;
    private readonly float[] _buffer;
    private int _bufferPos;
    private char _current;
    private int _stable;
    private int _silence;

    public DtmfDetector(int sampleRate = 22050)
    {
        _sampleRate = sampleRate;
        _blockSize = Math.Max(80, sampleRate * 40 / 1000); // ~40ms window
        _buffer = new float[_blockSize];
    }

    public event Action<char>? DigitDetected;

    public void Feed(ReadOnlySpan<float> samples)
    {
        foreach (var sample in samples)
        {
            _buffer[_bufferPos++] = sample;
            if (_bufferPos >= _blockSize)
            {
                _bufferPos = 0;
                ProcessBlock();
            }
        }
    }

    private void ProcessBlock()
    {
        var rowEnergy = new double[RowsCount];
        var colEnergy = new double[ColsCount];
        double total = 0;
        for (var i = 0; i < _blockSize; i++) total += _buffer[i] * _buffer[i];
        if (total < 1e-6) { Silence(); return; }

        for (var r = 0; r < RowsCount; r++) rowEnergy[r] = Goertzel(Rows[r]);
        for (var c = 0; c < ColsCount; c++) colEnergy[c] = Goertzel(Cols[c]);

        var row = IndexOfMax(rowEnergy);
        var col = IndexOfMax(colEnergy);
        var maxRow = rowEnergy[row];
        var maxCol = colEnergy[col];
        var secondRow = rowEnergy.Where((_, i) => i != row).Max();
        var secondCol = colEnergy.Where((_, i) => i != col).Max();

        // 两个单音都必须明显高于其它频率与噪声
        if (maxRow < 0.035 || maxCol < 0.035 ||
            maxRow < secondRow * 1.8 || maxCol < secondCol * 1.8)
        {
            Silence();
            return;
        }

        var ch = ToneToChar(row, col);
        if (ch == '\0') { Silence(); return; }
        _silence = 0;
        if (ch == _current)
        {
            _stable++;
        }
        else
        {
            _current = ch;
            _stable = 1;
        }
        // 约 80ms 稳定后输出一次；按住同一键不会重复
        if (_stable == 2) DigitDetected?.Invoke(ch);
    }

    private void Silence()
    {
        _silence++;
        if (_silence >= 2)
        {
            _current = '\0';
            _stable = 0;
        }
    }

    private double Goertzel(double frequency)
    {
        var omega = 2.0 * Math.PI * frequency / _sampleRate;
        var coeff = 2.0 * Math.Cos(omega);
        double s0 = 0, s1 = 0, s2 = 0;
        for (var i = 0; i < _blockSize; i++)
        {
            s0 = _buffer[i] + coeff * s1 - s2;
            s2 = s1;
            s1 = s0;
        }
        var power = s1 * s1 + s2 * s2 - coeff * s1 * s2;
        return Math.Sqrt(Math.Max(0, power)) / _blockSize;
    }

    private static int IndexOfMax(double[] values)
    {
        var best = 0;
        for (var i = 1; i < values.Length; i++)
            if (values[i] > values[best]) best = i;
        return best;
    }

    private static char ToneToChar(int row, int col) => (row, col) switch
    {
        (0, 0) => '1', (0, 1) => '2', (0, 2) => '3', (0, 3) => 'A',
        (1, 0) => '4', (1, 1) => '5', (1, 2) => '6', (1, 3) => 'B',
        (2, 0) => '7', (2, 1) => '8', (2, 2) => '9', (2, 3) => 'C',
        (3, 0) => '*', (3, 1) => '0', (3, 2) => '#', (3, 3) => 'D',
        _ => '\0'
    };
}

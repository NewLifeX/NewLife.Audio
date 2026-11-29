namespace NewLife.Audio.DSP;

/// <summary>常 Q 变换。按对数频率轴分析，适合音乐音高与色度特征</summary>
/// <remarks>
/// 每个频点用一个中心频率为 f、长度为 Q·fs/f 的加窗复指数核做投影，
/// 因此低频窗长、高频窗短，频率分辨率随频率等比变化，正好对应十二平均律。
/// 核在构造时预计算并归一化为信号幅度；逐帧计算为时域乘加，低频较慢，
/// 适合离线或稀疏帧分析。与 STFT 的等宽 Hz 格子互为补充。
/// </remarks>
/// <example>
/// <code>
/// var cqt = new ConstantQTransform(16000, 65.41f, 12, 5, 256);
/// var frames = cqt.Analyze(samples);          // 帧数 × 60 个对数频点
/// var chroma = cqt.GetChroma(frames[0]);      // 映射到 12 个音高类
/// </code>
/// </example>
public sealed class ConstantQTransform
{
    #region 字段
    private readonly Single[][] _kernelReal;
    private readonly Single[][] _kernelImag;
    private readonly Int32[] _lengths;
    private readonly Int32 _maxLength;
    #endregion

    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>最低中心频率（Hz）</summary>
    public Single MinFrequency { get; }

    /// <summary>每八度频点数</summary>
    public Int32 BinsPerOctave { get; }

    /// <summary>频点总数</summary>
    public Int32 BinCount { get; }

    /// <summary>帧移（样本数）</summary>
    public Int32 HopSize { get; }

    /// <summary>每个频点的中心频率（Hz）</summary>
    public Single[] CenterFrequencies { get; }

    /// <summary>品质因数 Q</summary>
    public Double Q { get; }
    #endregion

    #region 构造
    /// <summary>初始化常 Q 变换</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="minFrequency">最低中心频率（Hz），默认约 C2</param>
    /// <param name="binsPerOctave">每八度频点数，默认 12（十二平均律）</param>
    /// <param name="octaves">八度数量，默认 5（约 65 Hz ~ 2 kHz）</param>
    /// <param name="hopSize">帧移（样本数），默认 256</param>
    public ConstantQTransform(Int32 sampleRate = 16000, Single minFrequency = 65.41f, Int32 binsPerOctave = 12, Int32 octaves = 5, Int32 hopSize = 256)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (minFrequency <= 0) throw new ArgumentOutOfRangeException(nameof(minFrequency));
        if (binsPerOctave <= 0) throw new ArgumentOutOfRangeException(nameof(binsPerOctave));
        if (octaves <= 0) throw new ArgumentOutOfRangeException(nameof(octaves));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));

        SampleRate = sampleRate;
        MinFrequency = minFrequency;
        BinsPerOctave = binsPerOctave;
        HopSize = hopSize;
        BinCount = binsPerOctave * octaves;
        Q = 1.0 / (Math.Pow(2, 1.0 / binsPerOctave) - 1);

        CenterFrequencies = new Single[BinCount];
        _kernelReal = new Single[BinCount][];
        _kernelImag = new Single[BinCount][];
        _lengths = new Int32[BinCount];

        for (var k = 0; k < BinCount; k++)
        {
            var frequency = (Double)minFrequency * Math.Pow(2, (Double)k / binsPerOctave);
            CenterFrequencies[k] = (Single)frequency;

            var length = Math.Max(2, (Int32)Math.Ceiling(Q * sampleRate / frequency));
            _lengths[k] = length;
            if (length > _maxLength) _maxLength = length;

            var window = WindowFunctions.Build(length, FftAnalyzer.WindowType.Hann);
            var windowSum = 0.0;
            foreach (var value in window) windowSum += value;
            var scale = windowSum > 0 ? 2.0 / windowSum : 0;

            var real = new Single[length];
            var imag = new Single[length];
            for (var n = 0; n < length; n++)
            {
                var angle = 2 * Math.PI * frequency * n / sampleRate;
                real[n] = (Single)(scale * window[n] * Math.Cos(angle));
                imag[n] = (Single)(-scale * window[n] * Math.Sin(angle));
            }
            _kernelReal[k] = real;
            _kernelImag[k] = imag;
        }
    }
    #endregion

    #region 方法
    /// <summary>分析整段信号，返回每帧的幅度谱</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="padTail">是否为末尾不足一帧的数据补零输出</param>
    /// <returns>帧数 × BinCount 的幅度谱</returns>
    public Single[][] Analyze(Single[] samples, Boolean padTail = false)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));

        var frames = new List<Single[]>();
        var offset = 0;
        for (; offset + _maxLength <= samples.Length; offset += HopSize)
            frames.Add(AnalyzeFrame(samples, offset));

        if (padTail && offset < samples.Length) frames.Add(AnalyzeFrame(samples, offset));

        return frames.ToArray();
    }

    /// <summary>分析单帧，不足最长窗的部分按零填充</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="offset">帧起点</param>
    /// <returns>长度等于 BinCount 的幅度谱</returns>
    public Single[] AnalyzeFrame(Single[] samples, Int32 offset = 0)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (offset < 0 || offset >= samples.Length) throw new ArgumentOutOfRangeException(nameof(offset));

        var result = new Single[BinCount];
        var available = samples.Length - offset;
        for (var k = 0; k < BinCount; k++)
        {
            var length = Math.Min(_lengths[k], available);
            var real = _kernelReal[k];
            var imag = _kernelImag[k];
            var sumReal = 0.0;
            var sumImag = 0.0;
            for (var n = 0; n < length; n++)
            {
                var sample = samples[offset + n];
                sumReal += sample * real[n];
                sumImag += sample * imag[n];
            }
            result[k] = (Single)Math.Sqrt(sumReal * sumReal + sumImag * sumImag);
        }

        return result;
    }

    /// <summary>把一帧常 Q 幅度谱折叠为 12 维音高类向量</summary>
    /// <param name="magnitudes">长度至少 BinCount 的幅度谱</param>
    /// <returns>12 维色度向量，未归一化</returns>
    public Single[] GetChroma(Single[] magnitudes)
    {
        if (magnitudes == null) throw new ArgumentNullException(nameof(magnitudes));
        if (magnitudes.Length < BinCount) throw new ArgumentException("Magnitude array is shorter than BinCount.", nameof(magnitudes));

        var chroma = new Single[12];
        for (var k = 0; k < BinCount; k++)
        {
            var pitchClass = ChromaExtractor.GetPitchClass(CenterFrequencies[k]);
            if (pitchClass >= 0) chroma[pitchClass] += magnitudes[k];
        }
        return chroma;
    }
    #endregion
}

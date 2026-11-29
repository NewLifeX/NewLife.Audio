namespace NewLife.Audio.DSP;

/// <summary>MFCC 提取器。梅尔滤波器组 + 对数 + DCT-II，输出每帧倒谱系数</summary>
/// <remarks>
/// 步骤：预加重（y[n]=x[n]-αx[n-1]）→ 分帧 → Hamming 窗 → FFT 功率谱 →
/// 梅尔三角滤波器组 → 取对数 → 正交 DCT-II，取前 N 个系数（含 c0）。
/// 这是语音/说话人识别的经典前端；c0 反映帧能量，c1 以上反映谱包络形状。
/// </remarks>
/// <example>
/// <code>
/// var mfcc = new MfccExtractor(16000, 512, 160, 26, 13);
/// var frames = mfcc.Compute(samples); // 每帧 13 个系数
/// </code>
/// </example>
public sealed class MfccExtractor
{
    #region 字段
    private readonly Single[] _window;
    private readonly Single[][] _filters;
    private readonly FftEngine _fft;
    private readonly Int32 _binCount;
    private readonly Single[] _input;
    private readonly Single[] _real;
    private readonly Single[] _imag;
    private readonly Double[] _power;
    private readonly Double[] _logEnergies;
    #endregion

    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>帧长（样本数）</summary>
    public Int32 FrameSize { get; }

    /// <summary>帧移（样本数）</summary>
    public Int32 HopSize { get; }

    /// <summary>实际 FFT 点数（不小于帧长的 2 的幂）</summary>
    public Int32 FftSize => _fft.Size;

    /// <summary>梅尔滤波器数量</summary>
    public Int32 FilterCount { get; }

    /// <summary>输出的倒谱系数数量</summary>
    public Int32 CoefficientCount { get; }

    /// <summary>预加重系数</summary>
    public Single PreEmphasis { get; }
    #endregion

    #region 构造
    /// <summary>初始化 MFCC 提取器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="frameSize">帧长（样本数），默认 512</param>
    /// <param name="hopSize">帧移（样本数），默认 160</param>
    /// <param name="filterCount">梅尔滤波器数量，默认 26</param>
    /// <param name="coefficientCount">倒谱系数数量，默认 13</param>
    /// <param name="preEmphasis">预加重系数，默认 0.97</param>
    public MfccExtractor(Int32 sampleRate = 16000, Int32 frameSize = 512, Int32 hopSize = 160, Int32 filterCount = 26, Int32 coefficientCount = 13, Single preEmphasis = 0.97f)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (frameSize < 16) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0 || hopSize > frameSize) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (filterCount < 2) throw new ArgumentOutOfRangeException(nameof(filterCount));
        if (coefficientCount <= 0 || coefficientCount > filterCount) throw new ArgumentOutOfRangeException(nameof(coefficientCount));
        if (preEmphasis < 0 || preEmphasis >= 1) throw new ArgumentOutOfRangeException(nameof(preEmphasis));

        SampleRate = sampleRate;
        FrameSize = frameSize;
        HopSize = hopSize;
        FilterCount = filterCount;
        CoefficientCount = coefficientCount;
        PreEmphasis = preEmphasis;

        _fft = new FftEngine(FftEngine.NextPowerOfTwo(frameSize));
        _binCount = _fft.Size / 2 + 1;
        _window = WindowFunctions.Build(frameSize, FftAnalyzer.WindowType.Hamming);
        _filters = BuildFilterBank(sampleRate, _fft.Size, _binCount, filterCount);
        _input = new Single[_fft.Size];
        _real = new Single[_fft.Size];
        _imag = new Single[_fft.Size];
        _power = new Double[_binCount];
        _logEnergies = new Double[filterCount];
    }
    #endregion

    #region 方法
    /// <summary>计算整段音频的 MFCC</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="padTail">是否对末尾不足一帧的数据补零</param>
    /// <returns>帧数 × 系数数量的二维数组</returns>
    public Single[][] Compute(Single[] samples, Boolean padTail = false)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));

        // 预加重：全段连续处理，避免帧边界重复放大
        var preEmphasized = new Single[samples.Length];
        if (samples.Length > 0)
        {
            preEmphasized[0] = samples[0];
            for (var i = 1; i < samples.Length; i++) preEmphasized[i] = samples[i] - PreEmphasis * samples[i - 1];
        }

        var frames = new List<Single[]>();
        for (var start = 0; start + FrameSize <= samples.Length; start += HopSize) frames.Add(ComputeFrame(preEmphasized, start, FrameSize));
        if (padTail && samples.Length > 0 && (samples.Length - FrameSize) % HopSize != 0)
        {
            var start = frames.Count * HopSize;
            if (start < samples.Length) frames.Add(ComputeFrame(preEmphasized, start, samples.Length - start));
        }

        return frames.ToArray();
    }
    #endregion

    #region 帧处理
    private Single[] ComputeFrame(Single[] samples, Int32 offset, Int32 count)
    {
        Array.Clear(_input, 0, _input.Length);
        for (var i = 0; i < count; i++) _input[i] = samples[offset + i] * _window[i];

        _fft.Forward(_input, 0, count, _real, _imag);

        for (var k = 0; k < _binCount; k++) _power[k] = (Double)_real[k] * _real[k] + (Double)_imag[k] * _imag[k];

        for (var m = 0; m < FilterCount; m++)
        {
            var filter = _filters[m];
            var energy = 0.0;
            for (var k = 0; k < _binCount; k++) energy += _power[k] * filter[k];
            _logEnergies[m] = Math.Log(Math.Max(energy, 1e-10));
        }

        var coefficients = new Single[CoefficientCount];
        for (var c = 0; c < CoefficientCount; c++)
        {
            var sum = 0.0;
            for (var m = 0; m < FilterCount; m++)
                sum += _logEnergies[m] * Math.Cos(Math.PI * c * (m + 0.5) / FilterCount);

            var scale = c == 0 ? Math.Sqrt(1.0 / FilterCount) : Math.Sqrt(2.0 / FilterCount);
            coefficients[c] = (Single)(scale * sum);
        }

        return coefficients;
    }
    #endregion

    #region 滤波器组
    private static Single[][] BuildFilterBank(Int32 sampleRate, Int32 fftSize, Int32 binCount, Int32 filterCount)
    {
        var maxMel = ToMel(sampleRate / 2.0);
        var points = new Double[filterCount + 2];
        for (var i = 0; i < points.Length; i++)
            points[i] = FromMel(maxMel * i / (filterCount + 1));

        var filters = new Single[filterCount][];
        for (var m = 0; m < filterCount; m++)
        {
            var filter = new Single[binCount];
            var left = points[m];
            var center = points[m + 1];
            var right = points[m + 2];

            for (var k = 0; k < binCount; k++)
            {
                var frequency = (Double)k * sampleRate / fftSize;
                if (frequency <= left || frequency >= right) continue;

                filter[k] = frequency <= center
                    ? (Single)((frequency - left) / (center - left))
                    : (Single)((right - frequency) / (right - center));
            }
            filters[m] = filter;
        }

        return filters;
    }

    private static Double ToMel(Double frequency) => 2595 * Math.Log10(1 + frequency / 700.0);

    private static Double FromMel(Double mel) => 700 * (Math.Pow(10, mel / 2595.0) - 1);
    #endregion
}

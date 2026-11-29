namespace NewLife.Audio.DSP;

/// <summary>短时傅里叶变换合成器。把频谱帧重叠相加还原为时域信号</summary>
/// <remarks>
/// 每帧先加合成窗再累积，同时累积窗平方和作为归一化分母，
/// 因此未修改的频谱可以近似精确重建（含首尾渐入渐出）。合成结果按帧序号乘以 hop 定位，
/// 帧序列需连续且属于同一 FFT 点数。
/// </remarks>
public sealed class StftSynthesizer
{
    #region 字段
    private readonly Int32 _fftSize;
    private readonly Int32 _frameSize;
    private readonly Int32 _hopSize;
    private readonly Int32 _sampleRate;
    private readonly FftAnalyzer.WindowType _windowType;
    private readonly Single[] _window;
    private readonly FftEngine _fft;
    #endregion

    #region 属性
    /// <summary>FFT 点数</summary>
    public Int32 FftSize => _fftSize;

    /// <summary>窗长（每帧实际重建的样本数）</summary>
    public Int32 FrameSize => _frameSize;

    /// <summary>帧移</summary>
    public Int32 HopSize => _hopSize;

    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate => _sampleRate;

    /// <summary>窗函数类型</summary>
    public FftAnalyzer.WindowType WindowType => _windowType;
    #endregion

    #region 构造
    /// <summary>初始化 STFT 合成器</summary>
    /// <param name="fftSize">FFT 点数（2 的幂）</param>
    /// <param name="hopSize">帧移，默认 frameSize/4</param>
    /// <param name="windowType">窗函数类型，需与分析端一致</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="frameSize">窗长，0 表示等于 fftSize。需与分析端一致</param>
    public StftSynthesizer(Int32 fftSize = 1024, Int32 hopSize = 0, FftAnalyzer.WindowType windowType = FftAnalyzer.WindowType.Hann, Int32 sampleRate = 16000, Int32 frameSize = 0)
    {
        if (fftSize < 2 || (fftSize & (fftSize - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be a power of two greater than one.");
        if (frameSize <= 0) frameSize = fftSize;
        if (frameSize > fftSize) throw new ArgumentOutOfRangeException(nameof(frameSize), "Frame size must not exceed FFT size.");
        if (hopSize <= 0) hopSize = frameSize / 4;
        if (hopSize > frameSize) throw new ArgumentOutOfRangeException(nameof(hopSize), "Hop size must not exceed frame size.");
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        _fftSize = fftSize;
        _frameSize = frameSize;
        _hopSize = hopSize;
        _sampleRate = sampleRate;
        _windowType = windowType;
        _window = WindowFunctions.Build(frameSize, windowType);
        _fft = new FftEngine(fftSize);
    }
    #endregion

    #region 方法
    /// <summary>把频谱帧序列重叠相加为时域信号</summary>
    /// <param name="frames">频谱帧序列，按时间顺序且连续</param>
    /// <param name="outputLength">输出长度，0 表示自动计算</param>
    /// <returns>时域采样，幅度约在 ±1.0</returns>
    public Single[] Synthesize(IReadOnlyList<StftFrame> frames, Int32 outputLength = 0)
    {
        if (frames == null) throw new ArgumentNullException(nameof(frames));
        if (frames.Count == 0) return [];

        var count = frames.Count;
        if (outputLength <= 0) outputLength = (count - 1) * _hopSize + _frameSize;

        var acc = new Double[outputLength];
        var weight = new Double[outputLength];
        var real = new Single[_fftSize];
        var imag = new Single[_fftSize];

        for (var f = 0; f < count; f++)
        {
            var frame = frames[f];
            if (frame.FftSize != _fftSize) throw new ArgumentException("All frames must share the synthesizer FFT size.", nameof(frames));

            // 半谱展开为共轭对称的完整谱
            var half = _fftSize / 2;
            for (var k = 0; k <= half; k++)
            {
                real[k] = frame.Real[k];
                imag[k] = frame.Imag[k];
            }
            for (var k = 1; k < half; k++)
            {
                real[_fftSize - k] = frame.Real[k];
                imag[_fftSize - k] = -frame.Imag[k];
            }

            _fft.Inverse(real, imag);

            var pos = f * _hopSize;
            var n = Math.Min(_frameSize, outputLength - pos);
            for (var i = 0; i < n; i++)
            {
                var w = _window[i];
                acc[pos + i] += real[i] * w;
                weight[pos + i] += (Double)w * w;
            }
        }

        var output = new Single[outputLength];
        for (var i = 0; i < outputLength; i++)
            output[i] = weight[i] > 1e-8 ? (Single)(acc[i] / weight[i]) : 0;

        return output;
    }
    #endregion
}

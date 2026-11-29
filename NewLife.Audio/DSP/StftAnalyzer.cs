namespace NewLife.Audio.DSP;

/// <summary>短时傅里叶变换分析器。把音频切成重叠帧并输出复数半谱</summary>
/// <remarks>
/// 与 <see cref="FftAnalyzer"/> 的单帧一次性分析不同，本类按固定 hop 连续分帧，
/// 支持离线整段分析与 Push 流式分帧；配合 <see cref="StftSynthesizer"/>
/// 可完成分析—修改—合成的往返。频率不是 PCM 自带的量，而是从这里开始被计算出来的。
/// </remarks>
/// <example>
/// <code>
/// var analyzer = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
/// var frames = analyzer.AnalyzeAll(samples);
/// var synthesizer = new StftSynthesizer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
/// var restored = synthesizer.Synthesize(frames, samples.Length);
/// </code>
/// </example>
public sealed class StftAnalyzer
{
    #region 字段
    private readonly Int32 _fftSize;
    private readonly Int32 _frameSize;
    private readonly Int32 _hopSize;
    private readonly Int32 _sampleRate;
    private readonly FftAnalyzer.WindowType _windowType;
    private readonly Single[] _window;
    private readonly Single _windowSum;
    private readonly FftEngine _fft;

    private Single[] _pending = [];
    private Int32 _pendingCount;
    private Int64 _streamOffset;
    #endregion

    #region 属性
    /// <summary>FFT 点数（含零填充后的长度）</summary>
    public Int32 FftSize => _fftSize;

    /// <summary>窗长（每帧实际分析的样本数）</summary>
    public Int32 FrameSize => _frameSize;

    /// <summary>帧移（相邻帧起点间隔）</summary>
    public Int32 HopSize => _hopSize;

    /// <summary>窗函数系数之和</summary>
    public Single WindowSum => _windowSum;

    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate => _sampleRate;

    /// <summary>窗函数类型</summary>
    public FftAnalyzer.WindowType WindowType => _windowType;

    /// <summary>窗函数系数</summary>
    public Single[] Window => _window;

    /// <summary>每帧时长（秒）</summary>
    public Double FrameDuration => (Double)_frameSize / _sampleRate;

    /// <summary>帧移时长（秒）</summary>
    public Double HopDuration => (Double)_hopSize / _sampleRate;
    #endregion

    #region 构造
    /// <summary>初始化 STFT 分析器</summary>
    /// <param name="fftSize">FFT 点数（2 的幂），默认 1024</param>
    /// <param name="hopSize">帧移，默认 fftSize/4（75% 重叠，Hann 窗可完整重建）</param>
    /// <param name="windowType">窗函数类型</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="frameSize">窗长，0 表示等于 fftSize。小于 fftSize 时零填充，可加密频率抽样但不提高真实分辨率</param>
    public StftAnalyzer(Int32 fftSize = 1024, Int32 hopSize = 0, FftAnalyzer.WindowType windowType = FftAnalyzer.WindowType.Hann, Int32 sampleRate = 16000, Int32 frameSize = 0)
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
        _windowSum = Sum(_window);
        _fft = new FftEngine(fftSize);
    }
    #endregion

    #region 方法
    /// <summary>分析单帧。不足一帧时补零，便于处理尾部</summary>
    /// <param name="samples">时域采样</param>
    /// <param name="offset">帧起点在 samples 中的偏移</param>
    /// <param name="sampleOffset">帧起点在原始信号中的绝对位置，用于计算时间戳</param>
    /// <returns>频谱帧</returns>
    public StftFrame Analyze(Single[] samples, Int32 offset = 0, Int64 sampleOffset = 0)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (offset < 0 || offset > samples.Length) throw new ArgumentOutOfRangeException(nameof(offset));

        var count = Math.Min(_frameSize, samples.Length - offset);
        var real = new Single[_fftSize];
        var imag = new Single[_fftSize];
        _fft.Forward(samples, offset, count, real, imag, _window);

        var bins = _fftSize / 2 + 1;
        var re = new Single[bins];
        var im = new Single[bins];
        Array.Copy(real, re, bins);
        Array.Copy(imag, im, bins);

        return new StftFrame(_fftSize, _sampleRate, sampleOffset, re, im, _frameSize, _windowSum);
    }

    /// <summary>离线分析整段信号</summary>
    /// <param name="samples">时域采样</param>
    /// <param name="padTail">是否在末尾补零输出残余帧</param>
    /// <returns>按时间顺序排列的频谱帧</returns>
    public List<StftFrame> AnalyzeAll(Single[] samples, Boolean padTail = false)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));

        var frames = new List<StftFrame>();
        var pos = 0;
        while (pos + _frameSize <= samples.Length)
        {
            frames.Add(Analyze(samples, pos, pos));
            pos += _hopSize;
        }
        if (padTail && pos < samples.Length) frames.Add(Analyze(samples, pos, pos));
        return frames;
    }

    /// <summary>流式分帧，把新数据追加到内部缓冲并输出已就绪的帧</summary>
    /// <param name="samples">新输入的时域采样</param>
    /// <param name="frames">输出帧列表</param>
    /// <returns>本次产出的帧数</returns>
    public Int32 Push(Single[] samples, List<StftFrame> frames) => Push(samples, 0, samples?.Length ?? 0, frames);

    /// <summary>流式分帧，把新数据追加到内部缓冲并输出已就绪的帧</summary>
    /// <param name="samples">新输入的时域采样</param>
    /// <param name="offset">输入起始偏移</param>
    /// <param name="count">输入样本数</param>
    /// <param name="frames">输出帧列表</param>
    /// <returns>本次产出的帧数</returns>
    public Int32 Push(Single[] samples, Int32 offset, Int32 count, List<StftFrame> frames)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (frames == null) throw new ArgumentNullException(nameof(frames));
        if (offset < 0 || count < 0 || offset + count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));
        if (count == 0) return 0;

        EnsureCapacity(_pendingCount + count);
        Array.Copy(samples, offset, _pending, _pendingCount, count);
        _pendingCount += count;

        var produced = 0;
        var pos = 0;
        while (pos + _frameSize <= _pendingCount)
        {
            frames.Add(Analyze(_pending, pos, _streamOffset + pos));
            pos += _hopSize;
            produced++;
        }

        if (pos > 0)
        {
            var remain = _pendingCount - pos;
            if (remain > 0) Array.Copy(_pending, pos, _pending, 0, remain);
            _pendingCount = remain;
            _streamOffset += pos;
        }

        return produced;
    }

    /// <summary>冲刷内部残余数据，补零输出最后一帧</summary>
    /// <returns>剩余帧列表，无残余时为空列表</returns>
    public List<StftFrame> Flush()
    {
        var frames = new List<StftFrame>();
        if (_pendingCount > 0)
        {
            frames.Add(Analyze(_pending, 0, _streamOffset));
            _streamOffset += _pendingCount;
            _pendingCount = 0;
        }
        return frames;
    }

    /// <summary>重置流式状态</summary>
    public void Reset()
    {
        _pendingCount = 0;
        _streamOffset = 0;
    }
    #endregion

    #region 辅助
    private void EnsureCapacity(Int32 needed)
    {
        if (needed <= _pending.Length) return;

        var size = Math.Max(_frameSize * 2, _pending.Length);
        while (size < needed) size <<= 1;
        var buffer = new Single[size];
        if (_pendingCount > 0) Array.Copy(_pending, buffer, _pendingCount);
        _pending = buffer;
    }

    private static Single Sum(Single[] values)
    {
        var sum = 0f;
        foreach (var value in values) sum += value;
        return sum;
    }
    #endregion
}

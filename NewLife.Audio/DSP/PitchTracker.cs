namespace NewLife.Audio.DSP;

/// <summary>音高跟踪器。按帧调用 YIN 基频检测，支持离线与流式输入</summary>
/// <remarks>
/// 每个短时帧先做能量门限，低于阈值直接判为无声；否则交给 <see cref="YinPitchDetector"/>。
/// 输出可经 <see cref="Smooth"/> 做中值平滑，抑制单帧八度跳变。
/// 与逐帧瞬时频率不同，这里跟踪的是振动周期（F0），适合语音韵律与单音乐器。
/// </remarks>
/// <example>
/// <code>
/// var tracker = new PitchTracker(16000, 1024, 160);
/// var frames = tracker.Analyze(samples);
/// var smoothed = PitchTracker.Smooth(frames, 3);
/// </code>
/// </example>
public sealed class PitchTracker
{
    #region 字段
    private readonly YinPitchDetector _detector;
    private Single[] _pending = [];
    private Int32 _pendingCount;
    private Int64 _streamOffset;
    #endregion

    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>帧长（样本数）</summary>
    public Int32 FrameSize { get; }

    /// <summary>帧移（样本数）</summary>
    public Int32 HopSize { get; }

    /// <summary>静音门限（帧 RMS），低于该值判为无声</summary>
    public Single SilenceThreshold { get; }

    /// <summary>底层 YIN 检测器</summary>
    public YinPitchDetector Detector => _detector;
    #endregion

    #region 构造
    /// <summary>初始化音高跟踪器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="frameSize">帧长，默认 1024</param>
    /// <param name="hopSize">帧移，默认 160</param>
    /// <param name="threshold">YIN 阈值，默认 0.1</param>
    /// <param name="minFrequency">最小基频（Hz）</param>
    /// <param name="maxFrequency">最大基频（Hz）</param>
    /// <param name="silenceThreshold">静音门限（RMS）</param>
    public PitchTracker(Int32 sampleRate = 16000, Int32 frameSize = 1024, Int32 hopSize = 160, Single threshold = 0.1f, Single minFrequency = 50f, Single maxFrequency = 1000f, Single silenceThreshold = 1e-4f)
    {
        if (frameSize < 16) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0 || hopSize > frameSize) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (silenceThreshold < 0) throw new ArgumentOutOfRangeException(nameof(silenceThreshold));

        SampleRate = sampleRate;
        FrameSize = frameSize;
        HopSize = hopSize;
        SilenceThreshold = silenceThreshold;
        _detector = new YinPitchDetector(sampleRate, threshold, minFrequency, maxFrequency);
    }
    #endregion

    #region 方法
    /// <summary>离线分析整段信号</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="padTail">是否对末尾不足一帧的数据补零</param>
    /// <returns>按时间顺序排列的音高帧</returns>
    public PitchFrame[] Analyze(Single[] samples, Boolean padTail = false)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));

        var frames = new List<PitchFrame>();
        var offset = 0;
        for (; offset + FrameSize <= samples.Length; offset += HopSize)
            frames.Add(AnalyzeFrame(samples, offset, FrameSize));

        if (padTail && offset < samples.Length) frames.Add(AnalyzeFrame(samples, offset, samples.Length - offset));

        return frames.ToArray();
    }

    /// <summary>分析单帧</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="offset">帧起点</param>
    /// <param name="count">帧长度，0 表示 FrameSize</param>
    /// <returns>音高帧</returns>
    public PitchFrame AnalyzeFrame(Single[] samples, Int32 offset = 0, Int32 count = 0)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (offset < 0 || offset >= samples.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (count <= 0) count = Math.Min(FrameSize, samples.Length - offset);
        if (offset + count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));

        var sum = 0.0;
        for (var i = 0; i < count; i++)
        {
            var value = samples[offset + i];
            sum += value * value;
        }
        var rms = (Single)Math.Sqrt(sum / count);

        var time = (Double)offset / SampleRate;
        if (rms < SilenceThreshold) return new PitchFrame(time, 0, 0, rms);

        var result = _detector.Detect(samples, offset, count);
        return new PitchFrame(time, result.Frequency, result.Probability, rms);
    }

    /// <summary>流式分帧，把新数据追加到内部缓冲并输出已就绪的帧</summary>
    /// <param name="samples">新输入的时域采样</param>
    /// <param name="frames">输出帧列表</param>
    /// <returns>本次产出的帧数</returns>
    public Int32 Push(Single[] samples, List<PitchFrame> frames) => Push(samples, 0, samples?.Length ?? 0, frames);

    /// <summary>流式分帧，把新数据追加到内部缓冲并输出已就绪的帧</summary>
    /// <param name="samples">新输入的时域采样</param>
    /// <param name="offset">输入起始偏移</param>
    /// <param name="count">输入样本数</param>
    /// <param name="frames">输出帧列表</param>
    /// <returns>本次产出的帧数</returns>
    public Int32 Push(Single[] samples, Int32 offset, Int32 count, List<PitchFrame> frames)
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
        while (pos + FrameSize <= _pendingCount)
        {
            var frame = AnalyzeFrame(_pending, pos, FrameSize);
            frames.Add(new PitchFrame((Double)(_streamOffset + pos) / SampleRate, frame.Frequency, frame.Probability, frame.Rms));
            pos += HopSize;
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
    /// <returns>剩余帧列表</returns>
    public List<PitchFrame> Flush()
    {
        var frames = new List<PitchFrame>();
        if (_pendingCount > 0)
        {
            var frame = AnalyzeFrame(_pending, 0, _pendingCount);
            frames.Add(new PitchFrame((Double)_streamOffset / SampleRate, frame.Frequency, frame.Probability, frame.Rms));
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

    /// <summary>对音高帧做中值平滑，抑制单帧跳变</summary>
    /// <param name="frames">输入帧</param>
    /// <param name="window">窗口长度（奇数），默认 3</param>
    /// <returns>平滑后的新数组；时间、能量与置信度保持原值</returns>
    public static PitchFrame[] Smooth(PitchFrame[] frames, Int32 window = 3)
    {
        if (frames == null) throw new ArgumentNullException(nameof(frames));
        if (window <= 0) throw new ArgumentOutOfRangeException(nameof(window));
        if (frames.Length == 0) return [];

        var half = window / 2;
        var result = new PitchFrame[frames.Length];
        var buffer = new List<Single>(window);

        for (var i = 0; i < frames.Length; i++)
        {
            buffer.Clear();
            var start = Math.Max(0, i - half);
            var end = Math.Min(frames.Length - 1, i + half);
            for (var j = start; j <= end; j++)
                if (frames[j].IsVoiced) buffer.Add(frames[j].Frequency);

            var current = frames[i];
            if (buffer.Count == 0)
            {
                result[i] = new PitchFrame(current.TimeSeconds, 0, 0, current.Rms);
                continue;
            }

            buffer.Sort();
            var middle = buffer.Count / 2;
            var median = buffer.Count % 2 == 0 ? (buffer[middle - 1] + buffer[middle]) / 2 : buffer[middle];
            result[i] = new PitchFrame(current.TimeSeconds, median, current.Probability, current.Rms);
        }

        return result;
    }
    #endregion

    #region 辅助
    private void EnsureCapacity(Int32 needed)
    {
        if (needed <= _pending.Length) return;

        var size = Math.Max(FrameSize * 2, _pending.Length);
        while (size < needed) size <<= 1;
        var buffer = new Single[size];
        if (_pendingCount > 0) Array.Copy(_pending, buffer, _pendingCount);
        _pending = buffer;
    }
    #endregion
}

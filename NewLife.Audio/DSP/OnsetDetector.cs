namespace NewLife.Audio.DSP;

/// <summary>起音检测器。用谱通量构造新奇函数，再做自适应阈值峰值挑选</summary>
/// <remarks>
/// 谱通量取相邻帧幅度谱的正向差之和，只对能量上升敏感，因此起音对应峰而不是衰减。
/// 阈值取局部均值加固定增量，并限制最小起音间隔，避免一个瞬态被重复检出。
/// 估计速度时对新奇函数做自相关，在给定 BPM 范围内取最大峰。
/// </remarks>
/// <example>
/// <code>
/// var detector = new OnsetDetector(16000, 1024, 256);
/// var onsets = detector.Detect(samples);      // 起音时间（秒）
/// var bpm = OnsetDetector.EstimateTempo(detector.ComputeNovelty(samples), 256, 16000);
/// </code>
/// </example>
public sealed class OnsetDetector
{
    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>帧长（样本数）</summary>
    public Int32 FrameSize { get; }

    /// <summary>帧移（样本数）</summary>
    public Int32 HopSize { get; }

    /// <summary>峰值阈值相对增量（作用在归一化新奇函数上）</summary>
    public Single ThresholdDelta { get; set; } = 0.1f;

    /// <summary>阈值局部均值窗口（帧数）</summary>
    public Int32 ThresholdWindow { get; set; } = 16;

    /// <summary>最小起音间隔（帧数）</summary>
    public Int32 WaitFrames { get; set; } = 3;

    /// <summary>峰值前后比较窗口（帧数）</summary>
    public Int32 PeakWindow { get; set; } = 2;
    #endregion

    #region 构造
    /// <summary>初始化起音检测器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="frameSize">帧长，默认 1024</param>
    /// <param name="hopSize">帧移，默认 256</param>
    public OnsetDetector(Int32 sampleRate = 16000, Int32 frameSize = 1024, Int32 hopSize = 256)
    {
        if (frameSize < 16) throw new ArgumentOutOfRangeException(nameof(frameSize));
        if (hopSize <= 0 || hopSize > frameSize) throw new ArgumentOutOfRangeException(nameof(hopSize));

        SampleRate = sampleRate;
        FrameSize = frameSize;
        HopSize = hopSize;
    }
    #endregion

    #region 方法
    /// <summary>计算归一化谱通量（新奇函数）</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <returns>每帧一个值，范围 0~1；首帧为 0</returns>
    public Single[] ComputeNovelty(Single[] samples)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));

        var analyzer = new StftAnalyzer(FrameSize, HopSize, FftAnalyzer.WindowType.Hann, SampleRate);
        var frames = analyzer.AnalyzeAll(samples);
        var novelty = new Single[frames.Count];
        if (frames.Count == 0) return novelty;

        var previous = frames[0].GetMagnitudes();
        for (var t = 1; t < frames.Count; t++)
        {
            var current = frames[t].GetMagnitudes();
            var flux = 0.0;
            var count = Math.Min(previous.Length, current.Length);
            for (var k = 0; k < count; k++)
            {
                var difference = current[k] - previous[k];
                if (difference > 0) flux += difference;
            }
            novelty[t] = (Single)(flux / count);
            previous = current;
        }

        var max = 0f;
        foreach (var value in novelty) if (value > max) max = value;
        if (max > 0)
        {
            var scale = 1f / max;
            for (var i = 0; i < novelty.Length; i++) novelty[i] *= scale;
        }

        return novelty;
    }

    /// <summary>检测起音时间</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <returns>起音时间（秒），升序</returns>
    public Double[] Detect(Single[] samples) => PeakPick(ComputeNovelty(samples), HopSize, SampleRate, ThresholdDelta, ThresholdWindow, WaitFrames, PeakWindow);

    /// <summary>从新奇函数挑选峰值</summary>
    /// <param name="novelty">归一化新奇函数</param>
    /// <param name="hopSize">帧移（样本数）</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="delta">阈值相对增量</param>
    /// <param name="thresholdWindow">阈值局部均值窗口（帧数）</param>
    /// <param name="waitFrames">最小起音间隔（帧数）</param>
    /// <param name="peakWindow">峰值前后比较窗口（帧数）</param>
    /// <returns>起音时间（秒）</returns>
    public static Double[] PeakPick(Single[] novelty, Int32 hopSize, Int32 sampleRate, Single delta = 0.1f, Int32 thresholdWindow = 16, Int32 waitFrames = 3, Int32 peakWindow = 2)
    {
        if (novelty == null) throw new ArgumentNullException(nameof(novelty));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));

        var onsets = new List<Double>();
        var last = -999;
        for (var t = 0; t < novelty.Length; t++)
        {
            var value = novelty[t];
            if (value <= 0) continue;

            // 局部极大值
            var isPeak = true;
            var start = Math.Max(0, t - peakWindow);
            var end = Math.Min(novelty.Length - 1, t + peakWindow);
            for (var i = start; i <= end; i++)
            {
                if (novelty[i] > value)
                {
                    isPeak = false;
                    break;
                }
            }
            if (!isPeak) continue;

            // 自适应阈值：局部均值 + 增量
            var thresholdStart = Math.Max(0, t - thresholdWindow);
            var thresholdEnd = Math.Min(novelty.Length - 1, t + thresholdWindow);
            var mean = 0.0;
            for (var i = thresholdStart; i <= thresholdEnd; i++) mean += novelty[i];
            mean /= thresholdEnd - thresholdStart + 1;

            if (value < mean + delta) continue;
            if (t - last < waitFrames) continue;

            onsets.Add((Double)t * hopSize / sampleRate);
            last = t;
        }

        return onsets.ToArray();
    }

    /// <summary>从新奇函数估计速度（BPM）</summary>
    /// <param name="novelty">新奇函数</param>
    /// <param name="hopSize">帧移（样本数）</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="minBpm">最小 BPM</param>
    /// <param name="maxBpm">最大 BPM</param>
    /// <returns>估计的 BPM；无法估计时返回 0</returns>
    public static Single EstimateTempo(Single[] novelty, Int32 hopSize, Int32 sampleRate, Single minBpm = 40, Single maxBpm = 200)
    {
        if (novelty == null) throw new ArgumentNullException(nameof(novelty));
        if (hopSize <= 0) throw new ArgumentOutOfRangeException(nameof(hopSize));
        if (minBpm <= 0 || maxBpm <= minBpm) throw new ArgumentOutOfRangeException(nameof(maxBpm));
        if (novelty.Length < 4) return 0;

        var framesPerSecond = (Double)sampleRate / hopSize;
        var minLag = Math.Max(1, (Int32)Math.Floor(framesPerSecond * 60 / maxBpm));
        var maxLag = Math.Min(novelty.Length - 1, (Int32)Math.Ceiling(framesPerSecond * 60 / minBpm));
        if (maxLag <= minLag) return 0;

        var mean = 0.0;
        foreach (var value in novelty) mean += value;
        mean /= novelty.Length;

        var bestLag = -1;
        var bestValue = Double.MinValue;
        for (var lag = minLag; lag <= maxLag; lag++)
        {
            var sum = 0.0;
            for (var i = 0; i + lag < novelty.Length; i++) sum += (novelty[i] - mean) * (novelty[i + lag] - mean);
            if (sum > bestValue)
            {
                bestValue = sum;
                bestLag = lag;
            }
        }

        return bestLag > 0 ? (Single)(framesPerSecond * 60 / bestLag) : 0;
    }
    #endregion
}

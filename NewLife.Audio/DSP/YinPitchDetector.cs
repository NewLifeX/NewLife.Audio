namespace NewLife.Audio.DSP;

/// <summary>YIN 基频检测器。用语谱差分函数估计单声源基频</summary>
/// <remarks>
/// 依次计算差分函数、累积均值归一化差分（CMND）、阈值筛选与抛物线插值。
/// 对单声源、准周期信号（语音、乐器单音）有效；复音或强噪声下应视为无效。
/// 每次检测为 O(帧长 × 最大延迟)，适合逐帧调用，不建议对整段音频逐样本调用。
/// </remarks>
/// <example>
/// <code>
/// var detector = new YinPitchDetector(16000);
/// var result = detector.Detect(frame);
/// if (result.IsVoiced) Console.WriteLine($"{result.Frequency:F1} Hz，MIDI {result.MidiNote:F1}");
/// </code>
/// </example>
public sealed class YinPitchDetector
{
    #region 字段
    private readonly Int32 _sampleRate;
    private readonly Single _threshold;
    private readonly Single _minFrequency;
    private readonly Single _maxFrequency;
    private Single[] _diff = [];
    #endregion

    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate => _sampleRate;

    /// <summary>CMND 绝对阈值，越小越严格</summary>
    public Single Threshold => _threshold;

    /// <summary>最小可检测基频（Hz）</summary>
    public Single MinFrequency => _minFrequency;

    /// <summary>最大可检测基频（Hz）</summary>
    public Single MaxFrequency => _maxFrequency;

    /// <summary>最长检测延迟（样本）。由最小基频换算</summary>
    public Int32 MaxLag => (Int32)Math.Floor(_sampleRate / (Double)_minFrequency);

    /// <summary>建议的最小帧长（样本），约为最低基频的两个周期</summary>
    public Int32 RecommendedFrameSize => (Int32)Math.Ceiling(2.0 * _sampleRate / _minFrequency);
    #endregion

    #region 构造
    /// <summary>初始化 YIN 基频检测器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="threshold">CMND 绝对阈值，常用 0.1~0.15</param>
    /// <param name="minFrequency">最小基频（Hz），默认 50</param>
    /// <param name="maxFrequency">最大基频（Hz），默认 2000</param>
    public YinPitchDetector(Int32 sampleRate = 16000, Single threshold = 0.1f, Single minFrequency = 50f, Single maxFrequency = 2000f)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (minFrequency <= 0) throw new ArgumentOutOfRangeException(nameof(minFrequency));
        if (maxFrequency <= minFrequency) throw new ArgumentOutOfRangeException(nameof(maxFrequency));
        if (threshold <= 0 || threshold >= 1) throw new ArgumentOutOfRangeException(nameof(threshold));

        _sampleRate = sampleRate;
        _threshold = threshold;
        _minFrequency = minFrequency;
        _maxFrequency = maxFrequency;
    }
    #endregion

    #region 方法
    /// <summary>检测整段采样的基频</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <returns>检测结果，未检出时 Frequency 为 0</returns>
    public PitchResult Detect(Single[] samples) => Detect(samples, 0, 0);

    /// <summary>检测指定区间采样的基频</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="count">样本数，0 表示到末尾</param>
    /// <returns>检测结果，未检出时 Frequency 为 0</returns>
    public PitchResult Detect(Single[] samples, Int32 offset, Int32 count)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (offset < 0 || offset > samples.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (count <= 0) count = samples.Length - offset;
        if (count < 0 || offset + count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));

        var minLag = Math.Max(2, (Int32)Math.Floor(_sampleRate / (Double)_maxFrequency));
        var maxLag = MaxLag;
        if (maxLag >= count) maxLag = count / 2;
        if (maxLag <= minLag) return default;

        var window = count - maxLag;
        if (window < 16) return default;

        if (_diff.Length < maxLag + 1) _diff = new Single[maxLag + 2];

        // 差分函数 d(tau) = Σ (x[j] - x[j+tau])²
        for (var tau = 0; tau <= maxLag; tau++)
        {
            var sum = 0.0;
            for (var j = 0; j < window; j++)
            {
                var d = samples[offset + j] - samples[offset + j + tau];
                sum += d * d;
            }
            _diff[tau] = (Single)sum;
        }

        // 累积均值归一化差分，压制高延迟处的整体衰减
        var running = 0.0;
        _diff[0] = 1.0f;
        for (var tau = 1; tau <= maxLag; tau++)
        {
            running += _diff[tau];
            _diff[tau] = running > 0 ? (Single)(_diff[tau] * tau / running) : 1.0f;
        }

        // 取第一个低于阈值的延迟，并滑向局部极小
        var best = -1;
        for (var tau = minLag; tau <= maxLag; tau++)
        {
            if (_diff[tau] < _threshold)
            {
                while (tau + 1 <= maxLag && _diff[tau + 1] < _diff[tau]) tau++;
                best = tau;
                break;
            }
        }

        // 无低于阈值者退化为全局极小；仍不够显著则判为无声
        if (best < 0)
        {
            var min = Single.MaxValue;
            for (var tau = minLag; tau <= maxLag; tau++)
            {
                if (_diff[tau] < min)
                {
                    min = _diff[tau];
                    best = tau;
                }
            }
            if (best < 0 || min > 0.5f) return default;
        }

        // 抛物线插值细化周期
        var refined = (Double)best;
        if (best > minLag && best < maxLag)
        {
            var prev = _diff[best - 1];
            var cur = _diff[best];
            var next = _diff[best + 1];
            var denom = prev - 2 * cur + next;
            if (Math.Abs(denom) > 1e-9) refined += 0.5 * (prev - next) / denom;
        }
        if (refined <= 0) return default;

        var frequency = (Single)(_sampleRate / refined);
        if (frequency < _minFrequency || frequency > _maxFrequency) return default;

        var probability = Math.Max(0.0f, Math.Min(1.0f, 1 - _diff[best]));
        return new PitchResult(frequency, probability);
    }
    #endregion
}

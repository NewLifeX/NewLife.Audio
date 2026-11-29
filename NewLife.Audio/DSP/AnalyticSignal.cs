namespace NewLife.Audio.DSP;

/// <summary>解析信号。用 Hilbert 变换给实信号配虚部，提供瞬时包络、展开相位与瞬时频率</summary>
/// <remarks>
/// 实现方式为频域掩码：正频率乘 2、负频率清零、直流与奈奎斯特保持，再逆变换。
/// 这是对整段的理想（非因果）Hilbert，首尾各有一段受补零影响，建议只解释中段结果。
/// 仅对窄带、单分量信号才具有明确的物理意义；多分量或宽带噪声下瞬时频率不代表任何单一振荡。
/// </remarks>
/// <example>
/// <code>
/// var analytic = AnalyticSignal.Compute(samples, 16000);
/// var envelope = analytic.Envelope;
/// var frequency = analytic.Frequency; // 逐样本瞬时频率（Hz）
/// </code>
/// </example>
public sealed class AnalyticSignal
{
    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>样本数（与输入等长）</summary>
    public Int32 Length => Envelope.Length;

    /// <summary>瞬时包络 |z|（与输入等长）</summary>
    public Single[] Envelope { get; }

    /// <summary>展开后的相位（弧度，与输入等长）</summary>
    public Single[] Phase { get; }

    /// <summary>瞬时频率（Hz，与输入等长）。首样本为 0</summary>
    public Single[] Frequency { get; }
    #endregion

    #region 构造
    private AnalyticSignal(Int32 sampleRate, Single[] envelope, Single[] phase, Single[] frequency)
    {
        SampleRate = sampleRate;
        Envelope = envelope;
        Phase = phase;
        Frequency = frequency;
    }
    #endregion

    #region 方法
    /// <summary>计算解析信号</summary>
    /// <param name="samples">实数采样（单声道）</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <returns>解析信号结果</returns>
    public static AnalyticSignal Compute(Single[] samples, Int32 sampleRate)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (samples.Length < 2) throw new ArgumentException("At least two samples are required.", nameof(samples));
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));

        var length = samples.Length;
        var n = FftEngine.NextPowerOfTwo(length);
        var fft = new FftEngine(n);
        var real = new Single[n];
        var imag = new Single[n];
        fft.Forward(samples, 0, length, real, imag);

        // 频域掩码：正频率乘 2，负频率清零，直流与奈奎斯特保持
        var half = n / 2;
        for (var k = 1; k < half; k++)
        {
            real[k] *= 2f;
            imag[k] *= 2f;
        }
        for (var k = half + 1; k < n; k++)
        {
            real[k] = 0;
            imag[k] = 0;
        }

        fft.Inverse(real, imag);

        var envelope = new Single[length];
        var phase = new Single[length];
        var frequency = new Single[length];

        var offset = 0.0;
        var previous = 0.0;
        for (var i = 0; i < length; i++)
        {
            var re = real[i];
            var im = imag[i];
            envelope[i] = (Single)Math.Sqrt(re * re + im * im);

            var angle = Math.Atan2(im, re);
            if (i > 0)
            {
                // 相位展开：把 ±π 跳变接回连续曲线
                var delta = angle - previous;
                if (delta > Math.PI) offset -= 2 * Math.PI;
                else if (delta < -Math.PI) offset += 2 * Math.PI;
            }
            previous = angle;
            phase[i] = (Single)(angle + offset);

            if (i > 0) frequency[i] = (Single)((phase[i] - phase[i - 1]) * sampleRate / (2 * Math.PI));
        }

        return new AnalyticSignal(sampleRate, envelope, phase, frequency);
    }
    #endregion
}

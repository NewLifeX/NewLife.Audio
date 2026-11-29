namespace NewLife.Audio.DSP;

/// <summary>瞬时特征。提供零交叉率、自相关系数与谱平坦度（音调性）</summary>
/// <remarks>
/// 三者从不同角度描述短时信号：零交叉率粗略反映平均频率与噪声特性；
/// 自相关揭示周期性，可用于基频估计；谱平坦度衡量频谱的“平坦程度”，
/// 越接近 1 越像白噪声，越接近 0 越有明确音调。
/// </remarks>
public static class InstantaneousFeatures
{
    #region 零交叉率
    /// <summary>计算零交叉率。每个采样周期内的双向过零次数折算，正弦约为 f/fs</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="count">样本数，0 表示到末尾</param>
    /// <returns>每样本过零次数（双向折算）</returns>
    public static Double ZeroCrossingRate(Single[] samples, Int32 offset = 0, Int32 count = 0)
    {
        Resolve(samples, ref offset, ref count);
        if (count < 2) return 0;

        var crossings = 0;
        for (var i = 1; i < count; i++)
        {
            var previous = samples[offset + i - 1] >= 0;
            var current = samples[offset + i] >= 0;
            if (previous != current) crossings++;
        }

        return (Double)crossings / (count - 1) / 2;
    }
    #endregion

    #region 自相关
    /// <summary>计算归一化自相关系数</summary>
    /// <param name="samples">时域采样（单声道）</param>
    /// <param name="maxLag">最大延迟（样本数），返回长度等于该值</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="count">样本数，0 表示到末尾</param>
    /// <returns>自相关系数数组，r[0] 归一化为 1；无能量时全 0</returns>
    public static Single[] Autocorrelation(Single[] samples, Int32 maxLag, Int32 offset = 0, Int32 count = 0)
    {
        Resolve(samples, ref offset, ref count);
        if (maxLag <= 0) throw new ArgumentOutOfRangeException(nameof(maxLag));
        maxLag = Math.Min(maxLag, count);

        var result = new Single[maxLag];
        if (count < 2) return result;

        // 去均值后计算能量
        var mean = 0.0;
        for (var i = 0; i < count; i++) mean += samples[offset + i];
        mean /= count;

        var energy = 0.0;
        for (var i = 0; i < count; i++)
        {
            var value = samples[offset + i] - mean;
            energy += value * value;
        }
        if (energy <= 0) return result;

        for (var lag = 0; lag < maxLag; lag++)
        {
            var limit = count - lag;
            var sum = 0.0;
            for (var i = 0; i < limit; i++)
            {
                var a = samples[offset + i] - mean;
                var b = samples[offset + i + lag] - mean;
                sum += a * b;
            }
            result[lag] = (Single)(sum * count / (energy * limit));
        }

        return result;
    }
    #endregion

    #region 谱平坦度
    /// <summary>计算谱平坦度（音调性反向量）</summary>
    /// <param name="magnitudes">幅度谱（如 <see cref="StftFrame.GetMagnitudes"/> 的输出）</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="count">频点数，0 表示到末尾</param>
    /// <returns>0~1；越接近 1 越接近白噪声，越接近 0 越有音调</returns>
    public static Single SpectralFlatness(Single[] magnitudes, Int32 offset = 0, Int32 count = 0)
    {
        Resolve(magnitudes, ref offset, ref count);
        if (count <= 0) return 0;

        const Double epsilon = 1e-12;
        var logSum = 0.0;
        var sum = 0.0;
        for (var i = 0; i < count; i++)
        {
            var power = (Double)magnitudes[offset + i] * magnitudes[offset + i];
            if (power < epsilon) power = epsilon;
            logSum += Math.Log(power);
            sum += power;
        }

        var arithmetic = sum / count;
        if (arithmetic <= 0) return 0;

        var geometric = Math.Exp(logSum / count);
        var flatness = geometric / arithmetic;
        return (Single)Math.Max(0, Math.Min(1, flatness));
    }
    #endregion

    #region 辅助
    private static void Resolve(Single[] samples, ref Int32 offset, ref Int32 count)
    {
        if (samples == null) throw new ArgumentNullException(nameof(samples));
        if (offset < 0 || offset > samples.Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (count <= 0) count = samples.Length - offset;
        if (offset + count > samples.Length) throw new ArgumentOutOfRangeException(nameof(count));
    }
    #endregion
}

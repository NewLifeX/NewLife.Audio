namespace NewLife.Audio.DSP;

/// <summary>STFT 频谱帧。保存一帧加窗信号的半谱（bin 0 ~ N/2）</summary>
/// <remarks>
/// 半谱即可完整描述实信号的频谱：其余 bin 按共轭对称恢复。
/// 帧由 <see cref="StftAnalyzer"/> 产生，可交给 <see cref="StftSynthesizer"/> 重建时域信号。
/// </remarks>
public sealed class StftFrame
{
    #region 属性
    /// <summary>帧起点（首个分析样本）在原始信号中的位置</summary>
    public Int64 SampleOffset { get; }

    /// <summary>帧起点时间（秒）</summary>
    public Double TimeSeconds => SampleRate > 0 ? (Double)SampleOffset / SampleRate : 0;

    /// <summary>FFT 点数</summary>
    public Int32 FftSize { get; }

    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>半谱 bin 数（N/2 + 1）</summary>
    public Int32 BinCount => FftSize / 2 + 1;

    /// <summary>频率分辨率（Hz），即相邻 bin 的间隔</summary>
    public Single FrequencyResolution => FftSize > 0 ? (Single)((Double)SampleRate / FftSize) : 0;

    /// <summary>实部（长度至少 BinCount）</summary>
    public Single[] Real { get; }

    /// <summary>虚部（长度至少 BinCount）</summary>
    public Single[] Imag { get; }
    #endregion

    #region 构造
    /// <summary>初始化频谱帧</summary>
    /// <param name="fftSize">FFT 点数</param>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="sampleOffset">帧起点样本位置</param>
    /// <param name="real">实部，长度至少 fftSize/2 + 1</param>
    /// <param name="imag">虚部，长度至少 fftSize/2 + 1</param>
    public StftFrame(Int32 fftSize, Int32 sampleRate, Int64 sampleOffset, Single[] real, Single[] imag)
    {
        if (fftSize < 2) throw new ArgumentOutOfRangeException(nameof(fftSize));
        if (real == null) throw new ArgumentNullException(nameof(real));
        if (imag == null) throw new ArgumentNullException(nameof(imag));

        var bins = fftSize / 2 + 1;
        if (real.Length < bins || imag.Length < bins) throw new ArgumentException("Spectrum arrays must contain at least fftSize/2 + 1 bins.");

        FftSize = fftSize;
        SampleRate = sampleRate;
        SampleOffset = sampleOffset;
        Real = real;
        Imag = imag;
    }
    #endregion

    #region 方法
    /// <summary>第 bin 个频点的中心频率（Hz）</summary>
    /// <param name="bin">频点序号（0 ~ N/2）</param>
    /// <returns>中心频率</returns>
    public Single GetFrequency(Int32 bin) => (Single)((Double)bin * SampleRate / FftSize);

    /// <summary>第 bin 个频点的幅度</summary>
    /// <param name="bin">频点序号（0 ~ N/2）</param>
    /// <returns>线性幅度</returns>
    public Single GetMagnitude(Int32 bin) => (Single)Math.Sqrt(Real[bin] * Real[bin] + Imag[bin] * Imag[bin]);

    /// <summary>第 bin 个频点的相位（弧度）</summary>
    /// <param name="bin">频点序号（0 ~ N/2）</param>
    /// <returns>相位，范围 (-π, π]</returns>
    public Single GetPhase(Int32 bin) => (Single)Math.Atan2(Imag[bin], Real[bin]);

    /// <summary>提取幅度谱（长度 BinCount）</summary>
    /// <returns>线性幅度数组</returns>
    public Single[] GetMagnitudes()
    {
        var result = new Single[BinCount];
        for (var i = 0; i < result.Length; i++) result[i] = GetMagnitude(i);
        return result;
    }
    #endregion
}

namespace NewLife.Audio.DSP;

/// <summary>FFT 频谱分析器。基于 Cooley-Tukey 基数-2 实数 FFT</summary>
/// <remarks>
/// 支持多种窗函数（Hann/Hamming/Blackman/矩形）。
/// 输出幅度谱和功率谱（dBFS）。
/// </remarks>
public class FftAnalyzer : IAudioProcessor
{
    private readonly AudioFormat _inputFormat;
    private readonly AudioFormat _outputFormat;
    private readonly Int32 _fftSize;
    private readonly Single[] _window;
    private readonly FftEngine _fft;

    /// <summary>FFT 点数（2的幂）</summary>
    public Int32 FftSize => _fftSize;

    /// <summary>频率分辨率（Hz）</summary>
    public Single FrequencyResolution => (Single)_inputFormat.SampleRate / _fftSize;

    /// <summary>输入格式</summary>
    public AudioFormat InputFormat => _inputFormat;

    /// <summary>输出格式</summary>
    public AudioFormat OutputFormat => _outputFormat;

    /// <summary>上游源</summary>
    public IAudioProcessor Source { get; set; }

    /// <summary>窗函数类型</summary>
    public enum WindowType
    {
        /// <summary>矩形窗（不做加窗）</summary>
        Rectangular,
        /// <summary>Hann 窗</summary>
        Hann,
        /// <summary>Hamming 窗</summary>
        Hamming,
        /// <summary>Blackman 窗</summary>
        Blackman,
    }

    /// <summary>初始化 FFT 分析器</summary>
    /// <param name="fftSize">FFT 点数（2的幂，默认1024）</param>
    /// <param name="windowType">窗函数类型</param>
    /// <param name="inputFormat">输入格式</param>
    public FftAnalyzer(Int32 fftSize = 1024, WindowType windowType = WindowType.Hann, AudioFormat inputFormat = null)
    {
        _inputFormat = inputFormat?.Clone() ?? AudioFormat.Default;
        _outputFormat = _inputFormat.Clone();
        _fftSize = fftSize;

        // 预计算窗口与 FFT 引擎
        _window = WindowFunctions.Build(fftSize, windowType);
        _fft = new FftEngine(fftSize);
    }

    /// <summary>读取处理后的数据（传递原始数据，不改变）</summary>
    public Int32 Read(Single[] buffer, Int32 offset, Int32 count)
    {
        if (Source == null) return 0;
        return Source.Read(buffer, offset, count);
    }

    /// <summary>重置</summary>
    public void Reset() { }

    /// <summary>计算幅度谱（线性幅度）</summary>
    /// <param name="samples">时域采样数据（长度 = fftSize）</param>
    /// <returns>幅度谱（长度 = fftSize/2 + 1）</returns>
    public Single[] ComputeMagnitudeSpectrum(Single[] samples)
    {
        var real = new Single[_fftSize];
        var imag = new Single[_fftSize];

        // 加窗并行正向 FFT
        _fft.Forward(samples, 0, Math.Min(samples.Length, _fftSize), real, imag, _window);

        // 计算幅度谱
        var spectrum = new Single[_fftSize / 2 + 1];
        for (var i = 0; i < spectrum.Length; i++)
            spectrum[i] = (Single)Math.Sqrt(real[i] * real[i] + imag[i] * imag[i]);

        return spectrum;
    }

    /// <summary>计算功率谱（dBFS）</summary>
    /// <param name="samples">时域采样数据</param>
    /// <returns>功率谱（dBFS，长度 = fftSize/2 + 1）</returns>
    public Single[] ComputePowerSpectrumDB(Single[] samples)
    {
        var magnitude = ComputeMagnitudeSpectrum(samples);
        var power = new Single[magnitude.Length];
        var norm = _fftSize * 0.5f; // 归一化因子
        for (var i = 0; i < power.Length; i++)
        {
            var val = magnitude[i] / norm;
            power[i] = val > 1e-10f ? 20f * (Single)Math.Log10(val) : -120f;
        }
        return power;
    }

    /// <summary>计算复数频谱（含实部和虚部）</summary>
    /// <param name="samples">时域采样数据（长度 = fftSize）</param>
    /// <param name="real">输出实部</param>
    /// <param name="imag">输出虚部</param>
    public void ComputeComplexSpectrum(Single[] samples, out Single[] real, out Single[] imag)
    {
        real = new Single[_fftSize];
        imag = new Single[_fftSize];

        _fft.Forward(samples, 0, Math.Min(samples.Length, _fftSize), real, imag, _window);
    }

    /// <summary>逆 FFT 变换（复数频谱 → 时域信号）</summary>
    /// <param name="real">实部</param>
    /// <param name="imag">虚部</param>
    /// <returns>时域采样数据（长度 = fftSize）</returns>
    public Single[] ComputeInverseFft(Single[] real, Single[] imag)
    {
        // 由于正向 FFT 加了窗，IFFT 后无需叠加窗（由 OLA 负责）
        var re = (Single[])real.Clone();
        var im = (Single[])imag.Clone();
        _fft.Inverse(re, im);
        return re;
    }
}

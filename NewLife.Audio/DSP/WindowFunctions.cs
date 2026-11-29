namespace NewLife.Audio.DSP;

/// <summary>窗函数工厂。统一生成 FFT 分析、STFT 与相位声码器使用的窗</summary>
internal static class WindowFunctions
{
    /// <summary>生成窗函数</summary>
    /// <param name="size">窗长度</param>
    /// <param name="type">窗类型</param>
    /// <returns>窗系数数组</returns>
    public static Single[] Build(Int32 size, FftAnalyzer.WindowType type)
    {
        if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));

        var window = new Single[size];
        if (size == 1)
        {
            window[0] = 1.0f;
            return window;
        }

        var denom = size - 1;
        for (var i = 0; i < size; i++)
        {
            window[i] = type switch
            {
                FftAnalyzer.WindowType.Hann => 0.5f * (1 - (Single)Math.Cos(2 * Math.PI * i / denom)),
                FftAnalyzer.WindowType.Hamming => 0.54f - 0.46f * (Single)Math.Cos(2 * Math.PI * i / denom),
                FftAnalyzer.WindowType.Blackman => 0.42f - 0.5f * (Single)Math.Cos(2 * Math.PI * i / denom) + 0.08f * (Single)Math.Cos(4 * Math.PI * i / denom),
                _ => 1.0f,
            };
        }
        return window;
    }
}

namespace NewLife.Audio.DSP;

/// <summary>变速器。改变播放速度并保持音高</summary>
/// <remarks>
/// 内部使用 <see cref="PhaseVocoder"/> 做相位声码器变速：
/// 按 1/SpeedRatio 的时间伸缩比重新安排合成帧移，跨 Read 调用保留重叠区与相位状态，
/// 因此块边界不会出现断点，重叠区按窗平方和归一化，不会随速度比改变增益。
/// </remarks>
/// <example>
/// <code>
/// var changer = new SpeedChanger(1.5f, inputFormat) { Source = source };
/// var buffer = new Single[1600];
/// var count = changer.Read(buffer, 0, buffer.Length);
/// </code>
/// </example>
public class SpeedChanger : IAudioProcessor
{
    private readonly AudioFormat _inputFormat;
    private readonly AudioFormat _outputFormat;
    private readonly Single _speedRatio;
    private readonly PhaseVocoder _vocoder;

    /// <summary>输入格式</summary>
    public AudioFormat InputFormat => _inputFormat;

    /// <summary>输出格式</summary>
    public AudioFormat OutputFormat => _outputFormat;

    /// <summary>上游数据源</summary>
    public IAudioProcessor Source
    {
        get => _vocoder.Source;
        set => _vocoder.Source = value;
    }

    /// <summary>速度比率（1.0 = 原速，2.0 = 两倍速，0.5 = 半速），限制在 0.25~4.0</summary>
    public Single SpeedRatio => _speedRatio;

    /// <summary>初始化变速器</summary>
    /// <param name="speedRatio">速度比率</param>
    /// <param name="inputFormat">输入格式</param>
    /// <param name="fftSize">FFT 点数，0 表示按采样率自动选择</param>
    /// <param name="hopSize">分析帧移，0 表示 fftSize/4</param>
    public SpeedChanger(Single speedRatio, AudioFormat inputFormat = null, Int32 fftSize = 0, Int32 hopSize = 0)
    {
        _speedRatio = Math.Max(0.25f, Math.Min(4.0f, speedRatio));
        _inputFormat = inputFormat?.Clone() ?? AudioFormat.Default;
        _outputFormat = _inputFormat.Clone();
        _vocoder = new PhaseVocoder(_speedRatio, _inputFormat, fftSize, hopSize);
    }

    /// <summary>读取变速后的采样数据</summary>
    /// <param name="buffer">输出缓冲</param>
    /// <param name="offset">输出起始偏移</param>
    /// <param name="count">期望的采样总数（交错，非帧数）</param>
    /// <returns>实际写入的采样数，0 表示结束</returns>
    public Int32 Read(Single[] buffer, Int32 offset, Int32 count) => _vocoder.Read(buffer, offset, count);

    /// <summary>重置变速器状态</summary>
    public void Reset() => _vocoder.Reset();
}

namespace NewLife.Audio.DSP;

/// <summary>变调器。改变音高并保持时长</summary>
/// <remarks>
/// 先用 <see cref="PhaseVocoder"/> 按 1/PitchRatio 做保持音高的时间伸缩，再按原采样率重采样回原时长，
/// 两次变换后音高乘以 PitchRatio、时长不变。重采样保留跨 Read 调用的分数位置与重叠区，
/// 因此块边界连续，且输出增益不随音高比变化。
/// </remarks>
/// <example>
/// <code>
/// var shifter = new PitchShifter(PitchShifter.SemitonesToRatio(12), inputFormat) { Source = source }; // 升八度
/// var buffer = new Single[1600];
/// var count = shifter.Read(buffer, 0, buffer.Length);
/// </code>
/// </example>
public class PitchShifter : IAudioProcessor
{
    private const Int32 PullSize = 4096;

    private readonly AudioFormat _inputFormat;
    private readonly AudioFormat _outputFormat;
    private readonly Single _pitchRatio;
    private readonly Int32 _channels;
    private readonly PhaseVocoder _vocoder;
    private readonly Single[] _pull;

    private Single[] _stretch = new Single[8192];
    private Int32 _stretchCount;
    private Double _position;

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

    /// <summary>音高比率（1.0=原音高，2.0=升八度，0.5=降八度），限制在 0.25~4.0</summary>
    public Single PitchRatio => _pitchRatio;

    /// <summary>以半音数表示的变调量（12=升八度，-12=降八度）</summary>
    /// <param name="semitones">半音数</param>
    /// <returns>音高比率</returns>
    public static Single SemitonesToRatio(Single semitones) => (Single)Math.Pow(2.0, semitones / 12.0);

    /// <summary>初始化变调器</summary>
    /// <param name="pitchRatio">音高比率</param>
    /// <param name="inputFormat">输入格式</param>
    /// <param name="fftSize">声码器 FFT 点数，0 表示按采样率自动选择</param>
    /// <param name="hopSize">声码器分析帧移，0 表示 fftSize/4</param>
    public PitchShifter(Single pitchRatio, AudioFormat inputFormat = null, Int32 fftSize = 0, Int32 hopSize = 0)
    {
        _pitchRatio = Math.Max(0.25f, Math.Min(4.0f, pitchRatio));
        _inputFormat = inputFormat?.Clone() ?? AudioFormat.Default;
        _outputFormat = _inputFormat.Clone();
        _channels = Math.Max(1, _inputFormat.Channels);
        _vocoder = new PhaseVocoder(1.0f / _pitchRatio, _inputFormat, fftSize, hopSize);
        _pull = new Single[Math.Max(_channels, PullSize / _channels * _channels)];
    }

    /// <summary>读取变调后的采样数据</summary>
    /// <param name="buffer">输出缓冲</param>
    /// <param name="offset">输出起始偏移</param>
    /// <param name="count">期望的采样总数（交错，非帧数）</param>
    /// <returns>实际写入的采样数，0 表示结束</returns>
    public Int32 Read(Single[] buffer, Int32 offset, Int32 count)
    {
        if (Source == null || count <= 0) return 0;

        var frames = count / _channels;
        var produced = 0;

        for (var f = 0; f < frames; f++)
        {
            var index = (Int32)_position;
            if (!Ensure(index + 2)) break;

            var frac = (Single)(_position - index);
            for (var c = 0; c < _channels; c++)
            {
                var s0 = _stretch[index * _channels + c];
                var s1 = _stretch[(index + 1) * _channels + c];
                buffer[offset + f * _channels + c] = s0 + (s1 - s0) * frac;
            }

            _position += _pitchRatio;
            produced++;
        }

        Compact();
        return produced * _channels;
    }

    /// <summary>重置变调器状态</summary>
    public void Reset()
    {
        _vocoder.Reset();
        _stretchCount = 0;
        _position = 0;
    }

    #region 辅助
    private Boolean Ensure(Int32 requiredFrames)
    {
        var need = requiredFrames * _channels;
        while (_stretchCount < need)
        {
            var got = _vocoder.Read(_pull, 0, _pull.Length);
            if (got <= 0) return false;

            EnsureCapacity(_stretchCount + got);
            Array.Copy(_pull, 0, _stretch, _stretchCount, got);
            _stretchCount += got;
        }
        return true;
    }

    private void Compact()
    {
        var drop = (Int32)_position;
        if (drop <= 0) return;

        var maxFrames = _stretchCount / _channels;
        if (drop > maxFrames) drop = maxFrames;

        var remain = _stretchCount - drop * _channels;
        if (remain > 0) Array.Copy(_stretch, drop * _channels, _stretch, 0, remain);
        _stretchCount = remain;
        _position -= drop;
    }

    private void EnsureCapacity(Int32 needed)
    {
        if (needed <= _stretch.Length) return;

        var size = _stretch.Length;
        while (size < needed) size <<= 1;
        var buffer = new Single[size];
        if (_stretchCount > 0) Array.Copy(_stretch, buffer, _stretchCount);
        _stretch = buffer;
    }
    #endregion
}

namespace NewLife.Audio.DSP;

/// <summary>音高色度提取器。把频谱能量映射到 12 个音高类，忽略八度差异</summary>
/// <remarks>
/// 对每个频谱 bin 按频率换算出 MIDI 音符号，就近归入 0~11 的音高类（0=C，9=A），
/// 再对帧序列求和并做 L2 归一化。默认只看 65~2000 Hz，避开低频噪声与高频泛音。
/// 基于 STFT 的等宽频率格子，属于近似色度；需要严格对数频率分辨率时应改用 Constant-Q。
/// </remarks>
/// <example>
/// <code>
/// var chroma = new ChromaExtractor(16000).Extract(frames); // 12 维，L2 归一化
/// var pitchClass = ChromaExtractor.GetPitchClass(440);     // 9 = A
/// </code>
/// </example>
public sealed class ChromaExtractor
{
    #region 属性
    /// <summary>采样率（Hz）</summary>
    public Int32 SampleRate { get; }

    /// <summary>参与统计的最低频率（Hz）</summary>
    public Single MinFrequency { get; set; } = 65;

    /// <summary>参与统计的最高频率（Hz）</summary>
    public Single MaxFrequency { get; set; } = 2000;

    /// <summary>是否对结果做 L2 归一化</summary>
    public Boolean Normalize { get; set; } = true;

    /// <summary>音高类数量（固定 12）</summary>
    public Int32 PitchClassCount => 12;
    #endregion

    #region 构造
    /// <summary>初始化音高色度提取器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="minFrequency">最低频率（Hz）</param>
    /// <param name="maxFrequency">最高频率（Hz）</param>
    /// <param name="normalize">是否 L2 归一化</param>
    public ChromaExtractor(Int32 sampleRate = 16000, Single minFrequency = 65, Single maxFrequency = 2000, Boolean normalize = true)
    {
        if (sampleRate <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (minFrequency <= 0) throw new ArgumentOutOfRangeException(nameof(minFrequency));
        if (maxFrequency <= minFrequency) throw new ArgumentOutOfRangeException(nameof(maxFrequency));

        SampleRate = sampleRate;
        MinFrequency = minFrequency;
        MaxFrequency = maxFrequency;
        Normalize = normalize;
    }
    #endregion

    #region 方法
    /// <summary>提取单帧的色度向量</summary>
    /// <param name="frame">STFT 频谱帧</param>
    /// <returns>12 维色度向量</returns>
    public Single[] Extract(StftFrame frame)
    {
        if (frame == null) throw new ArgumentNullException(nameof(frame));

        var chroma = new Single[PitchClassCount];
        Accumulate(chroma, frame);
        if (Normalize) NormalizeL2(chroma);
        return chroma;
    }

    /// <summary>提取多帧累计的色度向量</summary>
    /// <param name="frames">STFT 频谱帧序列</param>
    /// <returns>12 维色度向量</returns>
    public Single[] Extract(IReadOnlyList<StftFrame> frames)
    {
        if (frames == null) throw new ArgumentNullException(nameof(frames));

        var chroma = new Single[PitchClassCount];
        for (var i = 0; i < frames.Count; i++) Accumulate(chroma, frames[i]);
        if (Normalize) NormalizeL2(chroma);
        return chroma;
    }

    /// <summary>把频率换算为音高类（0=C … 9=A … 11=B）</summary>
    /// <param name="frequency">频率（Hz）</param>
    /// <returns>音高类；非法频率返回 -1</returns>
    public static Int32 GetPitchClass(Single frequency)
    {
        if (frequency <= 0) return -1;

        var midi = 69 + 12 * Math.Log(frequency / 440.0) / Math.Log(2);
        var nearest = (Int32)Math.Round(midi);
        var pitchClass = nearest % 12;
        if (pitchClass < 0) pitchClass += 12;
        return pitchClass;
    }
    #endregion

    #region 辅助
    private void Accumulate(Single[] chroma, StftFrame frame)
    {
        var bins = frame.BinCount;
        for (var k = 1; k < bins; k++)
        {
            var frequency = frame.GetFrequency(k);
            if (frequency < MinFrequency || frequency > MaxFrequency) continue;

            var pitchClass = GetPitchClass(frequency);
            if (pitchClass >= 0) chroma[pitchClass] += frame.GetMagnitude(k);
        }
    }

    private static void NormalizeL2(Single[] chroma)
    {
        var sum = 0.0;
        for (var i = 0; i < chroma.Length; i++) sum += chroma[i] * chroma[i];

        if (sum <= 0) return;

        var scale = (Single)(1 / Math.Sqrt(sum));
        for (var i = 0; i < chroma.Length; i++) chroma[i] *= scale;
    }
    #endregion
}

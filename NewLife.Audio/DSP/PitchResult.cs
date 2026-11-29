namespace NewLife.Audio.DSP;

/// <summary>基频检测结果</summary>
public readonly struct PitchResult
{
    /// <summary>基频（Hz）。0 表示无声或未检出</summary>
    public Single Frequency { get; }

    /// <summary>置信度（0~1，YIN 的 1 减去累积均值归一化差分）</summary>
    public Single Probability { get; }

    /// <summary>是否检出有声</summary>
    public Boolean IsVoiced => Frequency > 0;

    /// <summary>对应的 MIDI 音符号（A4=69）。未检出时为 0</summary>
    public Double MidiNote => Frequency > 0 ? 69 + 12 * Math.Log(Frequency / 440.0) / Math.Log(2) : 0;

    /// <summary>初始化基频检测结果</summary>
    /// <param name="frequency">基频（Hz）</param>
    /// <param name="probability">置信度（0~1）</param>
    public PitchResult(Single frequency, Single probability)
    {
        Frequency = frequency;
        Probability = probability;
    }
}

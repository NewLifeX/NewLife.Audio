namespace NewLife.Audio.DSP;

/// <summary>音高跟踪帧。记录某一帧的基频、置信度与能量</summary>
public readonly struct PitchFrame
{
    /// <summary>帧起点时间（秒）</summary>
    public Double TimeSeconds { get; }

    /// <summary>基频（Hz），0 表示无声或未检出</summary>
    public Single Frequency { get; }

    /// <summary>置信度（0~1）</summary>
    public Single Probability { get; }

    /// <summary>帧均方根能量</summary>
    public Single Rms { get; }

    /// <summary>是否检出有声</summary>
    public Boolean IsVoiced => Frequency > 0;

    /// <summary>初始化音高跟踪帧</summary>
    /// <param name="timeSeconds">帧起点时间（秒）</param>
    /// <param name="frequency">基频（Hz）</param>
    /// <param name="probability">置信度（0~1）</param>
    /// <param name="rms">帧均方根能量</param>
    public PitchFrame(Double timeSeconds, Single frequency, Single probability, Single rms)
    {
        TimeSeconds = timeSeconds;
        Frequency = frequency;
        Probability = probability;
        Rms = rms;
    }
}

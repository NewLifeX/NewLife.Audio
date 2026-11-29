using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class YinPitchDetectorTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "YIN 检测440Hz正弦")]
    public void Detect_440Hz_Returns440()
    {
        var detector = new YinPitchDetector(SampleRate);
        var frame = CreateSine(440, 2048);

        var result = detector.Detect(frame);

        Assert.True(result.IsVoiced);
        Assert.InRange(result.Frequency, 438f, 442f);
        Assert.True(result.Probability > 0.8f, $"置信度 {result.Probability}");
    }

    [Fact(DisplayName = "YIN 检测100Hz低频")]
    public void Detect_100Hz_Returns100()
    {
        var detector = new YinPitchDetector(SampleRate);
        var frame = CreateSine(100, 4096);

        var result = detector.Detect(frame);

        Assert.True(result.IsVoiced);
        Assert.InRange(result.Frequency, 99f, 101f);
    }

    [Fact(DisplayName = "YIN 检测880Hz高频")]
    public void Detect_880Hz_Returns880()
    {
        var detector = new YinPitchDetector(SampleRate);
        var frame = CreateSine(880, 2048);

        var result = detector.Detect(frame);

        Assert.True(result.IsVoiced);
        Assert.InRange(result.Frequency, 876f, 884f);
    }

    [Fact(DisplayName = "YIN 静音判定无声")]
    public void Detect_Silence_NotVoiced()
    {
        var detector = new YinPitchDetector(SampleRate);
        var frame = new Single[2048];

        var result = detector.Detect(frame);

        Assert.False(result.IsVoiced);
        Assert.Equal(0f, result.Frequency);
    }

    [Fact(DisplayName = "YIN 440Hz对应MIDI 69")]
    public void Detect_440Hz_MidiNote69()
    {
        var detector = new YinPitchDetector(SampleRate);
        var result = detector.Detect(CreateSine(440, 2048));

        Assert.Equal(69.0, result.MidiNote, 2);
    }

    [Fact(DisplayName = "YIN 指定区间检测与整段一致")]
    public void Detect_WithRange_MatchesFullFrame()
    {
        var detector = new YinPitchDetector(SampleRate);
        var padding = CreateSine(440, 512);
        var frame = new Single[3072];
        Array.Copy(padding, 0, frame, 0, 512);
        Array.Copy(CreateSine(440, 2048), 0, frame, 512, 2048);

        var result = detector.Detect(frame, 512, 2048);

        Assert.InRange(result.Frequency, 438f, 442f);
    }

    private static Single[] CreateSine(Double frequency, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = 0.6f * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

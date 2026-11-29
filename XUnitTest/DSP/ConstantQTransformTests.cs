using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class ConstantQTransformTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "常Q变换 440Hz正弦峰值落在A4频点且幅度正确")]
    public void Analyze_440Hz_PeaksAtA4()
    {
        var samples = CreateSine(440, 0.5f, SampleRate * 3);
        var cqt = new ConstantQTransform(SampleRate, 65.41f, 12, 5, 256);

        var frames = cqt.Analyze(samples);
        Assert.True(frames.Length > 10);

        var middle = frames[frames.Length / 2];
        var peak = 0;
        for (var i = 1; i < middle.Length; i++) if (middle[i] > middle[peak]) peak = i;

        Assert.InRange(cqt.CenterFrequencies[peak], 425f, 455f);
        Assert.InRange(middle[peak], 0.4f, 0.6f);
    }

    [Fact(DisplayName = "常Q变换 220Hz比440Hz低一个八度频点")]
    public void Analyze_220Hz_OneOctaveLowerBin()
    {
        var cqt = new ConstantQTransform(SampleRate, 65.41f, 12, 5, 256);

        var low = cqt.AnalyzeFrame(CreateSine(220, 0.5f, SampleRate * 3), 0);
        var high = cqt.AnalyzeFrame(CreateSine(440, 0.5f, SampleRate * 3), 0);

        var lowPeak = ArgMax(low);
        var highPeak = ArgMax(high);

        Assert.Equal(lowPeak + 12, highPeak);
    }

    [Fact(DisplayName = "常Q变换 色度折叠后A音高类占优")]
    public void GetChroma_440Hz_PeaksAtA()
    {
        var cqt = new ConstantQTransform(SampleRate, 65.41f, 12, 5, 256);
        var magnitudes = cqt.AnalyzeFrame(CreateSine(440, 0.5f, SampleRate * 3), 0);

        var chroma = cqt.GetChroma(magnitudes);
        var peak = ArgMax(chroma);

        Assert.Equal(9, peak);
    }

    private static Int32 ArgMax(Single[] values)
    {
        var peak = 0;
        for (var i = 1; i < values.Length; i++) if (values[i] > values[peak]) peak = i;
        return peak;
    }

    private static Single[] CreateSine(Double frequency, Single amplitude, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = amplitude * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

using System;
using System.Collections.Generic;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class ChromaExtractorTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "音高类换算 A4=9、C4=0、E4=4")]
    public void GetPitchClass_KnownNotes()
    {
        Assert.Equal(9, ChromaExtractor.GetPitchClass(440f));
        Assert.Equal(0, ChromaExtractor.GetPitchClass(261.63f));
        Assert.Equal(4, ChromaExtractor.GetPitchClass(329.63f));
        Assert.Equal(-1, ChromaExtractor.GetPitchClass(0f));
    }

    [Fact(DisplayName = "色度 440Hz 主峰落在A音高类")]
    public void Extract_Sine440_PeaksAtA()
    {
        var frames = Analyze(CreateSine(440, 8192));
        var chroma = new ChromaExtractor(SampleRate).Extract(frames);

        var peak = 0;
        for (var i = 1; i < chroma.Length; i++) if (chroma[i] > chroma[peak]) peak = i;

        Assert.Equal(9, peak);
        Assert.True(chroma[9] > 0.5f, $"A 音高类能量 {chroma[9]}");
    }

    [Fact(DisplayName = "色度 双音 440+660 在A与E音高类有双峰")]
    public void Extract_TwoTones_TwoPeaks()
    {
        var samples = new Single[8192];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = 0.4f * (Single)Math.Sin(2 * Math.PI * 440 * i / SampleRate)
                       + 0.4f * (Single)Math.Sin(2 * Math.PI * 660 * i / SampleRate);
        }

        var chroma = new ChromaExtractor(SampleRate).Extract(Analyze(samples));

        var top = TopTwo(chroma);
        Assert.Contains(9, top);
        Assert.Contains(4, top);
    }

    [Fact(DisplayName = "色度 默认输出 L2 归一化")]
    public void Extract_Normalized_HasUnitNorm()
    {
        var chroma = new ChromaExtractor(SampleRate).Extract(Analyze(CreateSine(440, 4096)));

        var sum = 0.0;
        foreach (var value in chroma) sum += value * value;

        Assert.Equal(1.0, Math.Sqrt(sum), 3);
    }

    private static List<StftFrame> Analyze(Single[] samples)
    {
        var analyzer = new StftAnalyzer(1024, 512, FftAnalyzer.WindowType.Hann, SampleRate);
        return analyzer.AnalyzeAll(samples);
    }

    private static Int32[] TopTwo(Single[] values)
    {
        var first = 0;
        var second = 1;
        for (var i = 1; i < values.Length; i++)
        {
            if (values[i] > values[first])
            {
                second = first;
                first = i;
            }
            else if (values[i] > values[second] && i != first)
            {
                second = i;
            }
        }
        return [first, second];
    }

    private static Single[] CreateSine(Double frequency, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = 0.6f * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

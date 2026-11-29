using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class MfccExtractorTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "MFCC 输出维度为帧数乘系数数")]
    public void Compute_DimensionsCorrect()
    {
        var samples = CreateSine(440, 0.6f, SampleRate);
        var mfcc = new MfccExtractor(SampleRate, 512, 160, 26, 13).Compute(samples);

        Assert.Equal(97, mfcc.Length);
        Assert.All(mfcc, frame => Assert.Equal(13, frame.Length));
    }

    [Fact(DisplayName = "MFCC 所有系数有限")]
    public void Compute_AllFinite()
    {
        var samples = CreateSine(1000, 0.5f, 8000);
        var mfcc = new MfccExtractor(SampleRate).Compute(samples);

        Assert.All(mfcc, frame => Assert.All(frame, value => Assert.True(Single.IsFinite(value))));
    }

    [Fact(DisplayName = "MFCC 不同频率得到不同系数")]
    public void Compute_DifferentTones_DifferentCoefficients()
    {
        var low = new MfccExtractor(SampleRate).Compute(CreateSine(440, 0.6f, 8000));
        var high = new MfccExtractor(SampleRate).Compute(CreateSine(1000, 0.6f, 8000));

        var difference = 0.0;
        for (var i = 0; i < low[0].Length; i++) difference += Math.Abs(low[0][i] - high[0][i]);

        Assert.True(difference > 1.0, $"系数差 {difference}");
    }

    [Fact(DisplayName = "MFCC c0 随能量增大")]
    public void Compute_LouderSignalLargerC0()
    {
        var soft = new MfccExtractor(SampleRate).Compute(CreateSine(440, 0.2f, 8000));
        var loud = new MfccExtractor(SampleRate).Compute(CreateSine(440, 0.8f, 8000));

        var softC0 = Mean(soft, 0);
        var loudC0 = Mean(loud, 0);

        Assert.True(loudC0 > softC0 + 2.0, $"c0: {softC0} → {loudC0}");
    }

    [Fact(DisplayName = "MFCC padTail 为残余数据补一帧")]
    public void Compute_PadTail_AddsPartialFrame()
    {
        var samples = CreateSine(440, 0.6f, 1000);
        var extractor = new MfccExtractor(SampleRate, 512, 160);

        var noPadding = extractor.Compute(samples);
        var padded = extractor.Compute(samples, true);

        Assert.Equal(4, noPadding.Length);
        Assert.Equal(5, padded.Length);
    }

    private static Double Mean(Single[][] frames, Int32 index)
    {
        var sum = 0.0;
        foreach (var frame in frames) sum += frame[index];
        return sum / frames.Length;
    }

    private static Single[] CreateSine(Double frequency, Single amplitude, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = amplitude * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

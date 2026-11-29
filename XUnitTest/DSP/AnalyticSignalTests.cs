using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class AnalyticSignalTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "Hilbert 解析信号包络与瞬时频率正确")]
    public void Compute_Sine_EnvelopeAndFrequency()
    {
        var samples = CreateSine(440, 0.8f, 4096);
        var analytic = AnalyticSignal.Compute(samples, SampleRate);

        Assert.Equal(samples.Length, analytic.Length);

        var envelope = AnalyticFeatures.Mean(analytic.Envelope, 1024, 2048);
        Assert.InRange(envelope, 0.76f, 0.84f);

        var frequency = AnalyticFeatures.Mean(analytic.Frequency, 1024, 2048);
        Assert.InRange(frequency, 438f, 442f);
    }

    [Fact(DisplayName = "Hilbert 解析信号包络跟随调幅")]
    public void Compute_AmplitudeModulated_EnvelopeFollows()
    {
        var samples = new Single[8192];
        for (var i = 0; i < samples.Length; i++)
        {
            var envelope = 0.5f + 0.4f * (Single)Math.Sin(2 * Math.PI * 4 * i / SampleRate);
            samples[i] = envelope * (Single)Math.Sin(2 * Math.PI * 440 * i / SampleRate);
        }

        var analytic = AnalyticSignal.Compute(samples, SampleRate);
        var min = AnalyticFeatures.Min(analytic.Envelope, 1024, 6144);
        var max = AnalyticFeatures.Max(analytic.Envelope, 1024, 6144);

        Assert.True(max - min > 0.6f, $"包络范围 {min}~{max}");
    }

    private static Single[] CreateSine(Double frequency, Single amplitude, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = amplitude * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }

    private static class AnalyticFeatures
    {
        public static Single Mean(Single[] values, Int32 offset, Int32 count)
        {
            var sum = 0.0;
            for (var i = 0; i < count; i++) sum += values[offset + i];
            return (Single)(sum / count);
        }

        public static Single Min(Single[] values, Int32 offset, Int32 count)
        {
            var min = Single.MaxValue;
            for (var i = 0; i < count; i++) if (values[offset + i] < min) min = values[offset + i];
            return min;
        }

        public static Single Max(Single[] values, Int32 offset, Int32 count)
        {
            var max = Single.MinValue;
            for (var i = 0; i < count; i++) if (values[offset + i] > max) max = values[offset + i];
            return max;
        }
    }
}

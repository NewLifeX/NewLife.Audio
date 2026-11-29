using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class OnsetDetectorTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "起音检测 三次脉冲在正确时间附近")]
    public void Detect_ThreeClicks_FindsOnsets()
    {
        var samples = CreateClicks([0.5, 1.5, 2.5]);
        var detector = new OnsetDetector(SampleRate, 1024, 256);

        var onsets = detector.Detect(samples);

        Assert.InRange(onsets.Length, 3, 6);
        foreach (var target in new[] { 0.5, 1.5, 2.5 })
        {
            var found = false;
            foreach (var onset in onsets)
            {
                if (Math.Abs(onset - target) <= 0.06)
                {
                    found = true;
                    break;
                }
            }
            Assert.True(found, $"未检出 {target}s 的起音；实际 {String.Join(",", onsets)}");
        }
    }

    [Fact(DisplayName = "起音检测 120BPM脉冲速度估计正确")]
    public void EstimateTempo_120Bpm()
    {
        var samples = CreateClicks([0.5, 1.0, 1.5, 2.0, 2.5, 3.0, 3.5]);
        var detector = new OnsetDetector(SampleRate, 1024, 256);
        var novelty = detector.ComputeNovelty(samples);

        var bpm = OnsetDetector.EstimateTempo(novelty, detector.HopSize, SampleRate);

        Assert.InRange(bpm, 115f, 125f);
    }

    [Fact(DisplayName = "起音检测 静音无起音")]
    public void Detect_Silence_NoOnsets()
    {
        var detector = new OnsetDetector(SampleRate, 1024, 256);

        var onsets = detector.Detect(new Single[SampleRate]);

        Assert.Empty(onsets);
    }

    private static Single[] CreateClicks(Double[] times)
    {
        var samples = new Single[SampleRate * 4];
        var length = (Int32)(0.02 * SampleRate);
        foreach (var time in times)
        {
            var start = (Int32)(time * SampleRate);
            for (var i = 0; i < length && start + i < samples.Length; i++)
            {
                var window = 0.5f * (1 - (Single)Math.Cos(2 * Math.PI * i / (length - 1)));
                samples[start + i] += 0.8f * window * (Single)Math.Sin(2 * Math.PI * 1000 * i / SampleRate);
            }
        }
        return samples;
    }
}

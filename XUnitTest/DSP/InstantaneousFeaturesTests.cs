using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class InstantaneousFeaturesTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "零交叉率 440Hz 正弦约为 f/fs")]
    public void ZeroCrossingRate_Sine_MatchesFrequencyOverSampleRate()
    {
        var frame = CreateSine(440, 2048);

        var zcr = InstantaneousFeatures.ZeroCrossingRate(frame);

        Assert.InRange(zcr, 440.0 / SampleRate - 0.001, 440.0 / SampleRate + 0.001);
    }

    [Fact(DisplayName = "零交叉率 静音为0")]
    public void ZeroCrossingRate_Silence_ReturnsZero()
    {
        var frame = new Single[2048];
        Assert.Equal(0, InstantaneousFeatures.ZeroCrossingRate(frame));
    }

    [Fact(DisplayName = "自相关 100Hz 正弦在周期处出现峰值")]
    public void Autocorrelation_Sine_PeaksAtPeriod()
    {
        var frame = CreateSine(100, 4096);

        var autocorr = InstantaneousFeatures.Autocorrelation(frame, 400);

        Assert.Equal(400, autocorr.Length);
        Assert.Equal(1.0f, autocorr[0], 3);

        var peak = 1;
        for (var i = 2; i < autocorr.Length; i++)
            if (autocorr[i] > autocorr[peak]) peak = i;

        // 100 Hz @ 16 kHz → 周期 160 样本
        Assert.InRange(peak, 159, 161);
        Assert.True(autocorr[peak] > 0.9f, $"峰值 {autocorr[peak]}");
    }

    [Fact(DisplayName = "谱平坦度 正弦低、白噪声高")]
    public void SpectralFlatness_SineLowNoiseHigh()
    {
        var analyzer = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, SampleRate);
        var sine = analyzer.Analyze(CreateSine(440, 1024));
        var sineFlatness = InstantaneousFeatures.SpectralFlatness(sine.GetMagnitudes());

        var random = new Random(7);
        var noise = new Single[1024];
        for (var i = 0; i < noise.Length; i++) noise[i] = (Single)(random.NextDouble() * 2 - 1) * 0.5f;
        var noiseFrame = analyzer.Analyze(noise);
        var noiseFlatness = InstantaneousFeatures.SpectralFlatness(noiseFrame.GetMagnitudes());

        Assert.True(sineFlatness < 0.05f, $"正弦谱平坦度 {sineFlatness}");
        Assert.True(noiseFlatness > 0.3f, $"噪声谱平坦度 {noiseFlatness}");
        Assert.True(noiseFlatness > sineFlatness);
    }

    private static Single[] CreateSine(Double frequency, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = 0.6f * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

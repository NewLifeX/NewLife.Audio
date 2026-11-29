using System;
using System.Collections.Generic;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class StftTests
{
    [Fact(DisplayName = "STFT 分析合成往返重建误差极小")]
    public void AnalyzeSynthesize_RoundTrip_RestoresSignal()
    {
        const Int32 length = 8192;
        var random = new Random(42);
        var samples = new Single[length];
        for (var i = 0; i < length; i++) samples[i] = (Single)(random.NextDouble() * 2 - 1) * 0.5f;

        var analyzer = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
        var frames = analyzer.AnalyzeAll(samples);
        var synthesizer = new StftSynthesizer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
        var restored = synthesizer.Synthesize(frames, length);

        // 首尾各一帧只被单帧覆盖，窗口两端权重趋零，比较中段
        var maxError = 0f;
        for (var i = 1024; i < length - 1024; i++)
        {
            var error = Math.Abs(restored[i] - samples[i]);
            if (error > maxError) maxError = error;
        }
        Assert.True(maxError < 1e-4f, $"最大误差 {maxError}");
    }

    [Fact(DisplayName = "STFT 1kHz正弦峰值落在第64个频点")]
    public void Analyze_Sine_PeakAtExpectedBin()
    {
        const Int32 sampleRate = 16000;
        var samples = new Single[1024];
        for (var i = 0; i < samples.Length; i++) samples[i] = (Single)Math.Sin(2 * Math.PI * 1000 * i / sampleRate);

        var analyzer = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, sampleRate);
        var frame = analyzer.Analyze(samples);
        var magnitudes = frame.GetMagnitudes();

        var peak = 0;
        for (var i = 1; i < magnitudes.Length; i++)
            if (magnitudes[i] > magnitudes[peak]) peak = i;

        // 1000 Hz / (16000 / 1024) = 64
        Assert.InRange(peak, 63, 65);
        Assert.Equal(15.625f, frame.FrequencyResolution);
        Assert.Equal(1000f, frame.GetFrequency(64));
    }

    [Fact(DisplayName = "STFT 流式分帧与离线分析帧数一致")]
    public void Push_ProducesSameFramesAsOffline()
    {
        var samples = new Single[5000];
        for (var i = 0; i < samples.Length; i++) samples[i] = (Single)Math.Sin(i * 0.1);

        var offline = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, 16000).AnalyzeAll(samples);

        var streaming = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
        var frames = new List<StftFrame>();
        var pos = 0;
        while (pos < samples.Length)
        {
            var chunk = Math.Min(777, samples.Length - pos);
            streaming.Push(samples, pos, chunk, frames);
            pos += chunk;
        }
        frames.AddRange(streaming.Flush());

        Assert.Equal(offline.Count + 1, frames.Count);
        for (var i = 0; i < offline.Count; i++) Assert.Equal(offline[i].SampleOffset, frames[i].SampleOffset);
        Assert.Equal(4096, frames[^1].SampleOffset);
    }

    [Fact(DisplayName = "STFT 零填充加密频点且可完整重建")]
    public void Analyze_ZeroPadded_Reconstructs()
    {
        const Int32 length = 8192;
        var random = new Random(11);
        var samples = new Single[length];
        for (var i = 0; i < length; i++) samples[i] = (Single)(random.NextDouble() * 2 - 1) * 0.5f;

        var analyzer = new StftAnalyzer(2048, 512, FftAnalyzer.WindowType.Hann, 16000, 1024);
        var frames = analyzer.AnalyzeAll(samples);
        Assert.Equal(1024, frames[0].FrameSize);
        Assert.Equal(1025, frames[0].BinCount);
        Assert.Equal(7.8125f, frames[0].FrequencyResolution);

        var synthesizer = new StftSynthesizer(2048, 512, FftAnalyzer.WindowType.Hann, 16000, 1024);
        var restored = synthesizer.Synthesize(frames, length);

        var maxError = 0f;
        for (var i = 1024; i < length - 1024; i++)
        {
            var error = Math.Abs(restored[i] - samples[i]);
            if (error > maxError) maxError = error;
        }
        Assert.True(maxError < 1e-4f, $"最大误差 {maxError}");
    }

    [Fact(DisplayName = "STFT 幅度按窗增益标定")]
    public void Analyze_AmplitudeCompensated()
    {
        const Int32 sampleRate = 16000;
        var samples = new Single[1024];
        for (var i = 0; i < samples.Length; i++) samples[i] = 0.8f * (Single)Math.Sin(2 * Math.PI * 1000 * i / sampleRate);

        var frame = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, sampleRate).Analyze(samples);

        Assert.InRange(frame.GetAmplitude(64), 0.78f, 0.82f);
    }

    [Fact(DisplayName = "STFT 频谱帧记录时间戳与采样偏移")]
    public void Analyze_RecordsTimestamp()
    {
        var samples = new Single[3200];
        var analyzer = new StftAnalyzer(1024, 256, FftAnalyzer.WindowType.Hann, 16000);
        var frames = analyzer.AnalyzeAll(samples);

        Assert.Equal(9, frames.Count);
        Assert.Equal(256, frames[1].SampleOffset);
        Assert.Equal(0.016, frames[1].TimeSeconds, 6);
        Assert.Equal(513, frames[2].BinCount);
    }
}

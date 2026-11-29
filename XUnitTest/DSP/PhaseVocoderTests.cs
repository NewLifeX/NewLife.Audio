using System;
using System.Collections.Generic;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class PhaseVocoderTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "相位声码器 无源时返回0")]
    public void Read_NoSource_ReturnsZero()
    {
        var vocoder = new PhaseVocoder(2f);
        var buffer = new Single[100];
        Assert.Equal(0, vocoder.Read(buffer, 0, buffer.Length));
    }

    [Fact(DisplayName = "相位声码器 2倍速输出约为一半且音高保持")]
    public void Speed2_OutputHalfLengthAndPitchPreserved()
    {
        var input = CreateSine(440, 1.0);
        var vocoder = new PhaseVocoder(2f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(vocoder, 1024);

        Assert.InRange(output.Length, 7600, 8300);
        Assert.InRange(EstimateFrequency(output), 430, 450);
    }

    [Fact(DisplayName = "相位声码器 输出幅度不被窗叠加放大")]
    public void Speed2_OutputNotClipped()
    {
        var input = CreateSine(440, 1.0, 0.8f);
        var vocoder = new PhaseVocoder(2f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(vocoder, 1024);

        var peak = 0f;
        foreach (var sample in output) peak = Math.Max(peak, Math.Abs(sample));
        Assert.InRange(peak, 0.3f, 1.0f);
    }

    [Fact(DisplayName = "相位声码器 立体声左右声道独立处理")]
    public void Stereo_ChannelsProcessedIndependently()
    {
        var left = CreateSine(440, 1.0);
        var right = CreateSine(660, 1.0);
        var input = new Single[left.Length * 2];
        for (var i = 0; i < left.Length; i++)
        {
            input[i * 2] = left[i];
            input[i * 2 + 1] = right[i];
        }

        var vocoder = new PhaseVocoder(1f, CreateFormat(2)) { Source = new ArraySource(input) };
        var output = ReadAll(vocoder, 1024);

        var frames = output.Length / 2;
        var l = new Single[frames];
        var r = new Single[frames];
        for (var i = 0; i < frames; i++)
        {
            l[i] = output[i * 2];
            r[i] = output[i * 2 + 1];
        }

        Assert.InRange(EstimateFrequency(l), 430, 450);
        Assert.InRange(EstimateFrequency(r), 650, 670);
    }

    [Fact(DisplayName = "相位声码器 小块读取不产生块边界断点")]
    public void SmallReads_NoDiscontinuityAtBoundaries()
    {
        var input = CreateSine(440, 1.0);
        var vocoder = new PhaseVocoder(1.5f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(vocoder, 160);

        var maxDelta = 0f;
        for (var i = 256; i < output.Length; i++)
        {
            var delta = Math.Abs(output[i] - output[i - 1]);
            if (delta > maxDelta) maxDelta = delta;
        }

        // 440 Hz 正弦在 16 kHz 下相邻样本最大差约 0.17，出现块边界断点时会显著超过
        Assert.True(maxDelta < 0.3f, $"最大相邻样本差 {maxDelta}");
    }

    [Fact(DisplayName = "变速器 2倍速输出约一半且音高保持")]
    public void SpeedChanger_Speed2_HalfLength()
    {
        var input = CreateSine(440, 1.0);
        var changer = new SpeedChanger(2f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(changer, 1024);

        Assert.InRange(output.Length, 7600, 8300);
        Assert.InRange(EstimateFrequency(output), 430, 450);
    }

    [Fact(DisplayName = "变调器 升八度输出约880Hz且时长不变")]
    public void PitchShifter_OctaveUp_KeepsDuration()
    {
        var input = CreateSine(440, 1.0);
        var shifter = new PitchShifter(2f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(shifter, 1024);

        Assert.InRange(output.Length, 15000, 16500);
        Assert.InRange(EstimateFrequency(output), 860, 900);
    }

    [Fact(DisplayName = "变调器 降八度输出约220Hz")]
    public void PitchShifter_OctaveDown()
    {
        var input = CreateSine(440, 1.0);
        var shifter = new PitchShifter(0.5f, CreateFormat(1)) { Source = new ArraySource(input) };

        var output = ReadAll(shifter, 1024);

        Assert.InRange(output.Length, 15000, 16800);
        Assert.InRange(EstimateFrequency(output), 215, 225);
    }

    [Fact(DisplayName = "相位锁定 变速后双音分量仍保留")]
    public void PhaseLocking_MultiTone_PreservesPartials()
    {
        const Int32 size = 4096;
        var input = new Single[SampleRate];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = 0.4f * (Single)Math.Sin(2 * Math.PI * 440 * i / SampleRate)
                     + 0.4f * (Single)Math.Sin(2 * Math.PI * 660 * i / SampleRate);
        }

        var vocoder = new PhaseVocoder(2f, CreateFormat(1)) { Source = new ArraySource(input) };
        var output = ReadAll(vocoder, 1024);
        var segment = new Single[size];
        Array.Copy(output, (output.Length - size) / 2, segment, 0, size);

        var analyzer = new FftAnalyzer(size, FftAnalyzer.WindowType.Hann, CreateFormat(1));
        var magnitudes = analyzer.ComputeMagnitudeSpectrum(segment);

        var global = 0f;
        foreach (var value in magnitudes) if (value > global) global = value;

        Assert.True(magnitudes[(Int32)Math.Round(440.0 * size / SampleRate)] > global * 0.2f, "440 Hz 分量丢失");
        Assert.True(magnitudes[(Int32)Math.Round(660.0 * size / SampleRate)] > global * 0.2f, "660 Hz 分量丢失");
    }

    #region 辅助
    private static AudioFormat CreateFormat(Int32 channels) => new() { SampleRate = SampleRate, Channels = channels };

    private static Single[] CreateSine(Double frequency, Double seconds, Single amplitude = 0.6f)
    {
        var count = (Int32)(SampleRate * seconds);
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = amplitude * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }

    private static Single[] ReadAll(IAudioProcessor processor, Int32 chunk)
    {
        var result = new List<Single>();
        var buffer = new Single[chunk];
        while (true)
        {
            var read = processor.Read(buffer, 0, buffer.Length);
            if (read <= 0) break;
            for (var i = 0; i < read; i++) result.Add(buffer[i]);
        }
        return result.ToArray();
    }

    private static Double EstimateFrequency(Single[] samples)
    {
        var size = 4096;
        if (samples.Length < size + 4096) size = 2048;
        if (samples.Length < size) return 0;

        var offset = (samples.Length - size) / 2;
        var segment = new Single[size];
        Array.Copy(samples, offset, segment, 0, size);

        var analyzer = new FftAnalyzer(size, FftAnalyzer.WindowType.Hann, CreateFormat(1));
        var magnitudes = analyzer.ComputeMagnitudeSpectrum(segment);

        var peak = 0;
        for (var i = 1; i < magnitudes.Length; i++)
            if (magnitudes[i] > magnitudes[peak]) peak = i;

        return (Double)peak * SampleRate / size;
    }

    private sealed class ArraySource : IAudioProcessor
    {
        private readonly Single[] _data;
        private Int32 _pos;

        public ArraySource(Single[] data) => _data = data;

        public AudioFormat InputFormat => CreateFormat(1);
        public AudioFormat OutputFormat => CreateFormat(1);
        public IAudioProcessor Source { get; set; }

        public Int32 Read(Single[] buffer, Int32 offset, Int32 count)
        {
            var remain = _data.Length - _pos;
            var read = Math.Min(count, remain);
            if (read <= 0) return 0;

            Array.Copy(_data, _pos, buffer, offset, read);
            _pos += read;
            return read;
        }

        public void Reset() => _pos = 0;
    }
    #endregion
}

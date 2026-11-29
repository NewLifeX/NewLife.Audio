using System;
using System.Collections.Generic;
using System.Linq;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class PitchTrackerTests
{
    private const Int32 SampleRate = 16000;

    [Fact(DisplayName = "音高跟踪 440Hz正弦逐帧检出")]
    public void Analyze_Sine_AllFramesVoiced()
    {
        var tracker = new PitchTracker(SampleRate, 1024, 160);
        var frames = tracker.Analyze(CreateSine(440, 0.6f, SampleRate));

        Assert.Equal(94, frames.Length);
        Assert.All(frames, frame => Assert.True(frame.IsVoiced));
        Assert.All(frames, frame => Assert.InRange(frame.Frequency, 438f, 442f));
    }

    [Fact(DisplayName = "音高跟踪 静音全部判为无声")]
    public void Analyze_Silence_NotVoiced()
    {
        var tracker = new PitchTracker(SampleRate, 1024, 160);
        var frames = tracker.Analyze(new Single[SampleRate]);

        Assert.All(frames, frame => Assert.False(frame.IsVoiced));
    }

    [Fact(DisplayName = "音高跟踪 流式与离线帧一致")]
    public void Push_MatchesOfflineFrames()
    {
        var samples = CreateSine(440, 0.6f, SampleRate);
        var offline = new PitchTracker(SampleRate, 1024, 160).Analyze(samples);

        var tracker = new PitchTracker(SampleRate, 1024, 160);
        var streaming = new List<PitchFrame>();
        var pos = 0;
        while (pos < samples.Length)
        {
            var chunk = Math.Min(777, samples.Length - pos);
            tracker.Push(samples, pos, chunk, streaming);
            pos += chunk;
        }
        streaming.AddRange(tracker.Flush());

        Assert.Equal(offline.Length + 1, streaming.Count);
        for (var i = 0; i < offline.Length; i++) Assert.Equal(offline[i].TimeSeconds, streaming[i].TimeSeconds, 6);
    }

    [Fact(DisplayName = "音高跟踪 中值平滑抑制单帧跳变")]
    public void Smooth_ReplacesOutlier()
    {
        var frames = new[]
        {
            new PitchFrame(0.00, 440, 1, 0.5f),
            new PitchFrame(0.01, 440, 1, 0.5f),
            new PitchFrame(0.02, 880, 1, 0.5f),
            new PitchFrame(0.03, 440, 1, 0.5f),
            new PitchFrame(0.04, 440, 1, 0.5f),
        };

        var smoothed = PitchTracker.Smooth(frames, 3);

        Assert.Equal(440f, smoothed[2].Frequency);
        Assert.All(smoothed, frame => Assert.Equal(440f, frame.Frequency));
    }

    private static Single[] CreateSine(Double frequency, Single amplitude, Int32 count)
    {
        var samples = new Single[count];
        for (var i = 0; i < count; i++) samples[i] = amplitude * (Single)Math.Sin(2 * Math.PI * frequency * i / SampleRate);
        return samples;
    }
}

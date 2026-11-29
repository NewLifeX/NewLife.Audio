using System;
using NewLife.Audio.DSP;
using Xunit;

namespace XUnitTest.DSP;

public class DynamicTimeWarpingTests
{
    [Fact(DisplayName = "DTW 相同序列距离为0且路径对角")]
    public void Compute_IdenticalSequences_ZeroDistance()
    {
        var a = new Single[] { 0, 1, 2, 3 };

        var result = DynamicTimeWarping.Compute(a, a);

        Assert.Equal(0.0, result.Distance, 6);
        Assert.Equal(a.Length, result.Path.Length);
        for (var i = 0; i < result.Path.Length; i++) Assert.Equal(result.Path[i][0], result.Path[i][1]);
    }

    [Fact(DisplayName = "DTW 重复帧可被规整且距离为0")]
    public void Compute_RepeatedFrames_ZeroDistance()
    {
        var a = new Single[] { 0, 1, 2 };
        var b = new Single[] { 0, 1, 1, 2 };

        var result = DynamicTimeWarping.Compute(a, b);

        Assert.Equal(0.0, result.Distance, 6);
        Assert.Equal(4, result.Path.Length);
        Assert.Equal(0, result.Path[0][0]);
        Assert.Equal(0, result.Path[0][1]);
        Assert.Equal(2, result.Path[^1][0]);
        Assert.Equal(3, result.Path[^1][1]);
    }

    [Fact(DisplayName = "DTW 带宽限制路径偏离对角线")]
    public void Compute_Window_KeepsPathInBand()
    {
        var random = new Random(3);
        var a = new Single[20];
        var b = new Single[20];
        for (var i = 0; i < a.Length; i++)
        {
            a[i] = (Single)random.NextDouble();
            b[i] = (Single)random.NextDouble();
        }

        var result = DynamicTimeWarping.Compute(a, b, 2);

        Assert.All(result.Path, pair => Assert.True(Math.Abs(pair[0] - pair[1]) <= 2));
    }

    [Fact(DisplayName = "DTW 多维特征序列可对齐")]
    public void Compute_MultiDimensional()
    {
        var a = new[] { new Single[] { 1, 0 }, new Single[] { 0, 1 }, new Single[] { 1, 1 } };

        var result = DynamicTimeWarping.Compute(a, a);

        Assert.Equal(0.0, result.Distance, 6);
        Assert.Equal(3, result.Path.Length);
    }

    [Fact(DisplayName = "DTW 不同序列距离大于0")]
    public void Compute_DifferentSequences_PositiveDistance()
    {
        var a = new Single[] { 0, 0, 0 };
        var b = new Single[] { 1, 1, 1 };

        var result = DynamicTimeWarping.Compute(a, b);

        Assert.True(result.Distance > 0);
        Assert.True(result.NormalizedDistance > 0);
    }
}

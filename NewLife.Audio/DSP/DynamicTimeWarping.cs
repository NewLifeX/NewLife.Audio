namespace NewLife.Audio.DSP;

/// <summary>动态时间规整。用动态规划在两个特征序列间找单调最优对齐路径</summary>
/// <remarks>
/// 局部距离为特征向量的欧氏距离，累积距离取左上、上、左三个前驱的最小值。
/// 可选 Sakoe-Chiba 带宽限制路径偏离对角线的程度；带宽小于长度差时自动放宽。
/// 序列通常是帧级特征（MFCC、色度等），不建议直接对原始采样点做 DTW。
/// 复杂度 O(n·m)，长音频应先降采样特征或使用 FastDTW。
/// </remarks>
/// <example>
/// <code>
/// var result = DynamicTimeWarping.Compute(featuresA, featuresB, 20);
/// foreach (var pair in result.Path) Console.WriteLine($"{pair[0]} ↔ {pair[1]}");
/// </code>
/// </example>
public static class DynamicTimeWarping
{
    #region 方法
    /// <summary>计算一维序列的 DTW</summary>
    /// <param name="a">序列 A</param>
    /// <param name="b">序列 B</param>
    /// <param name="window">Sakoe-Chiba 带宽（帧数），0 表示不限制</param>
    /// <returns>规整结果</returns>
    public static DtwResult Compute(Single[] a, Single[] b, Int32 window = 0)
    {
        if (a == null) throw new ArgumentNullException(nameof(a));
        if (b == null) throw new ArgumentNullException(nameof(b));

        var featuresA = new Single[a.Length][];
        for (var i = 0; i < a.Length; i++) featuresA[i] = [a[i]];

        var featuresB = new Single[b.Length][];
        for (var i = 0; i < b.Length; i++) featuresB[i] = [b[i]];

        return Compute(featuresA, featuresB, window);
    }

    /// <summary>计算多维特征序列的 DTW</summary>
    /// <param name="a">特征序列 A（每帧一个向量）</param>
    /// <param name="b">特征序列 B（每帧一个向量）</param>
    /// <param name="window">Sakoe-Chiba 带宽（帧数），0 表示不限制</param>
    /// <returns>规整结果</returns>
    public static DtwResult Compute(Single[][] a, Single[][] b, Int32 window = 0)
    {
        if (a == null) throw new ArgumentNullException(nameof(a));
        if (b == null) throw new ArgumentNullException(nameof(b));
        if (a.Length == 0 || b.Length == 0) throw new ArgumentException("Feature sequences must not be empty.");
        if (window < 0) throw new ArgumentOutOfRangeException(nameof(window));

        var n = a.Length;
        var m = b.Length;
        var band = Math.Max(window, Math.Abs(n - m));

        var accumulated = new Double[n, m];
        for (var i = 0; i < n; i++)
            for (var j = 0; j < m; j++) accumulated[i, j] = Double.PositiveInfinity;

        accumulated[0, 0] = Distance(a[0], b[0]);
        for (var i = 0; i < n; i++)
        {
            var start = Math.Max(0, i - band);
            var end = Math.Min(m - 1, i + band);
            for (var j = start; j <= end; j++)
            {
                if (i == 0 && j == 0) continue;

                var best = Double.PositiveInfinity;
                if (i > 0 && j > 0) best = Math.Min(best, accumulated[i - 1, j - 1]);
                if (i > 0) best = Math.Min(best, accumulated[i - 1, j]);
                if (j > 0) best = Math.Min(best, accumulated[i, j - 1]);

                if (!Double.IsPositiveInfinity(best)) accumulated[i, j] = Distance(a[i], b[j]) + best;
            }
        }

        var path = new List<Int32[]>();
        var row = n - 1;
        var column = m - 1;
        if (Double.IsPositiveInfinity(accumulated[row, column]))
        {
            // 带宽过窄时退化为对角线路径，保证调用方可继续
            while (row > 0 && column > 0)
            {
                path.Add([row, column]);
                row--;
                column--;
            }
            path.Add([0, 0]);
            path.Reverse();
            return new DtwResult(Double.PositiveInfinity, path.ToArray());
        }

        while (row > 0 || column > 0)
        {
            path.Add([row, column]);
            if (row == 0)
            {
                column--;
                continue;
            }
            if (column == 0)
            {
                row--;
                continue;
            }

            var diagonal = accumulated[row - 1, column - 1];
            var up = accumulated[row - 1, column];
            var left = accumulated[row, column - 1];

            if (diagonal <= up && diagonal <= left)
            {
                row--;
                column--;
            }
            else if (up <= left)
                row--;
            else
                column--;
        }
        path.Add([0, 0]);
        path.Reverse();

        return new DtwResult(accumulated[n - 1, m - 1], path.ToArray());
    }
    #endregion

    #region 辅助
    private static Double Distance(Single[] a, Single[] b)
    {
        var count = Math.Min(a.Length, b.Length);
        var sum = 0.0;
        for (var i = 0; i < count; i++)
        {
            var difference = (Double)a[i] - b[i];
            sum += difference * difference;
        }
        return Math.Sqrt(sum);
    }
    #endregion
}

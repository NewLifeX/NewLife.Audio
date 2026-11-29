namespace NewLife.Audio.DSP;

/// <summary>动态时间规整结果</summary>
public sealed class DtwResult
{
    /// <summary>累积距离（越小越相似）</summary>
    public Double Distance { get; }

    /// <summary>按路径长度平均后的距离</summary>
    public Double NormalizedDistance => Path.Length > 0 ? Distance / Path.Length : 0;

    /// <summary>对齐路径，(行索引, 列索引) 序列，首元素为 (0,0)</summary>
    public Int32[][] Path { get; }

    /// <summary>初始化规整结果</summary>
    /// <param name="distance">累积距离</param>
    /// <param name="path">对齐路径</param>
    public DtwResult(Double distance, Int32[][] path)
    {
        Distance = distance;
        Path = path;
    }
}

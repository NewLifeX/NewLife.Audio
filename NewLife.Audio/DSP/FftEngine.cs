namespace NewLife.Audio.DSP;

/// <summary>基数-2 复数 FFT 引擎。预计算位反转索引与旋转因子，供频谱分析与短时傅里叶变换复用</summary>
/// <remarks>
/// 正向变换接受实数输入并输出完整 N 点复数谱；逆向变换按自然顺序输入频谱，
/// 原位输出时域信号并除以 N。实例内部带有临时缓冲，不是线程安全的。
/// </remarks>
internal sealed class FftEngine
{
    #region 字段
    private readonly Int32 _size;
    private readonly Int32[] _bitReversed;
    private readonly Single[] _cosTable;
    private readonly Single[] _sinTable;
    private readonly Single[] _scratchReal;
    private readonly Single[] _scratchImag;
    #endregion

    #region 属性
    /// <summary>变换点数（2 的幂）</summary>
    public Int32 Size => _size;
    #endregion

    #region 构造
    /// <summary>初始化 FFT 引擎</summary>
    /// <param name="size">变换点数，必须是大于 1 的 2 的幂</param>
    public FftEngine(Int32 size)
    {
        if (size < 2 || (size & (size - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(size), "FFT size must be a power of two greater than one.");

        _size = size;
        _scratchReal = new Single[size];
        _scratchImag = new Single[size];

        // 预计算位反转索引
        _bitReversed = new Int32[size];
        var bits = (Int32)Math.Log(size, 2);
        for (var i = 0; i < size; i++) _bitReversed[i] = BitReverse(i, bits);

        // 预计算旋转因子
        _cosTable = new Single[size / 2];
        _sinTable = new Single[size / 2];
        for (var i = 0; i < size / 2; i++)
        {
            var angle = -2.0 * Math.PI * i / size;
            _cosTable[i] = (Single)Math.Cos(angle);
            _sinTable[i] = (Single)Math.Sin(angle);
        }
    }
    #endregion

    #region 方法
    /// <summary>返回不小于指定长度的最小 2 的幂（最小为 2）</summary>
    /// <param name="length">所需长度</param>
    /// <returns>2 的幂</returns>
    public static Int32 NextPowerOfTwo(Int32 length)
    {
        if (length <= 2) return 2;

        var size = 2;
        while (size < length) size <<= 1;
        return size;
    }

    /// <summary>实数输入的正向 FFT，输出完整 N 点复数谱</summary>
    /// <param name="input">实数输入缓冲</param>
    /// <param name="inputOffset">输入起始偏移</param>
    /// <param name="inputCount">有效输入样本数，超过 N 的部分忽略，不足部分补零</param>
    /// <param name="real">输出实部（长度 N）</param>
    /// <param name="imag">输出虚部（长度 N）</param>
    /// <param name="window">窗函数（长度 N）。为空表示矩形窗</param>
    public void Forward(Single[] input, Int32 inputOffset, Int32 inputCount, Single[] real, Single[] imag, Single[] window = null)
    {
        Array.Clear(real, 0, _size);
        Array.Clear(imag, 0, _size);

        var count = Math.Min(inputCount, _size);
        for (var i = 0; i < count; i++)
        {
            var sample = input[inputOffset + i];
            if (window != null) sample *= window[i];
            real[_bitReversed[i]] = sample;
        }

        Butterflies(real, imag, false);
    }

    /// <summary>复数频谱逆变换回时域（原位）。输入按自然顺序，输出按 N 归一化</summary>
    /// <param name="real">实部输入，输出时域实部</param>
    /// <param name="imag">虚部输入，输出时域虚部（理论上为 0）</param>
    public void Inverse(Single[] real, Single[] imag)
    {
        // 位反转排序到临时缓冲，避免覆盖待读输入
        for (var i = 0; i < _size; i++)
        {
            _scratchReal[_bitReversed[i]] = real[i];
            _scratchImag[_bitReversed[i]] = imag[i];
        }

        Butterflies(_scratchReal, _scratchImag, true);

        var scale = 1.0f / _size;
        for (var i = 0; i < _size; i++)
        {
            real[i] = _scratchReal[i] * scale;
            imag[i] = _scratchImag[i] * scale;
        }
    }
    #endregion

    #region 辅助
    private void Butterflies(Single[] real, Single[] imag, Boolean inverse)
    {
        var n = _size;
        for (var len = 2; len <= n; len <<= 1)
        {
            var halfLen = len >> 1;
            var step = n / len;
            for (var i = 0; i < n; i += len)
            {
                for (var j = 0; j < halfLen; j++)
                {
                    var twiddleIdx = j * step;
                    var cos = _cosTable[twiddleIdx];
                    var sin = inverse ? -_sinTable[twiddleIdx] : _sinTable[twiddleIdx];

                    var tReal = real[i + j + halfLen] * cos - imag[i + j + halfLen] * sin;
                    var tImag = real[i + j + halfLen] * sin + imag[i + j + halfLen] * cos;

                    real[i + j + halfLen] = real[i + j] - tReal;
                    imag[i + j + halfLen] = imag[i + j] - tImag;
                    real[i + j] += tReal;
                    imag[i + j] += tImag;
                }
            }
        }
    }

    private static Int32 BitReverse(Int32 x, Int32 bits)
    {
        var y = 0;
        for (var i = 0; i < bits; i++)
        {
            y = (y << 1) | (x & 1);
            x >>= 1;
        }
        return y;
    }
    #endregion
}

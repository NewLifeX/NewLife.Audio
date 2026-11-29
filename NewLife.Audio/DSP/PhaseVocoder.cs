namespace NewLife.Audio.DSP;

/// <summary>相位声码器。基于 STFT 分析—相位推进—重叠相加实现变速不变调</summary>
/// <remarks>
/// 每帧对分析频谱按相位差推进合成相位，再逆变换并按窗平方和归一化重叠相加。
/// 支持任意声道（逐声道独立处理）与流式读取，跨 Read 调用保留重叠区，边界不会产生断点。
/// 输出比输入多约一个合成帧移的尾巴；时间伸缩比 = 1/SpeedRatio。
/// </remarks>
/// <example>
/// <code>
/// var vocoder = new PhaseVocoder(2.0f, inputFormat) { Source = source }; // 两倍速、音高不变
/// var buffer = new Single[1600];
/// var count = vocoder.Read(buffer, 0, buffer.Length);
/// </code>
/// </example>
public sealed class PhaseVocoder : IAudioProcessor
{
    #region 常量
    private const Int32 PullSize = 4096;
    #endregion

    #region 字段
    private readonly AudioFormat _inputFormat;
    private readonly AudioFormat _outputFormat;
    private readonly Single _speedRatio;
    private readonly Int32 _fftSize;
    private readonly Int32 _hopSize;
    private readonly Int32 _synHop;
    private readonly Double _hopRatio;
    private readonly Int32 _channels;

    private readonly FftEngine _fft;
    private readonly Single[] _window;
    private readonly Single[] _theta;
    private readonly ChannelState[] _states;

    private readonly SampleFifo _inFifo = new();
    private readonly SampleFifo _outFifo = new();
    private readonly Single[] _pull;
    private readonly Single[] _frameIn;
    private readonly Single[] _frameOut;

    private Boolean _sourceEnded;
    private Boolean _tailFlushed;
    private Boolean _firstEmission = true;
    #endregion

    #region 属性
    /// <summary>输入格式</summary>
    public AudioFormat InputFormat => _inputFormat;

    /// <summary>输出格式</summary>
    public AudioFormat OutputFormat => _outputFormat;

    /// <summary>上游数据源</summary>
    public IAudioProcessor Source { get; set; }

    /// <summary>速度比率（1.0 = 原速，2.0 = 两倍速，0.5 = 半速），限制在 0.25~4.0</summary>
    public Single SpeedRatio => _speedRatio;

    /// <summary>FFT 点数</summary>
    public Int32 FftSize => _fftSize;

    /// <summary>分析帧移</summary>
    public Int32 HopSize => _hopSize;

    /// <summary>合成帧移，约等于 HopSize / SpeedRatio</summary>
    public Int32 SynthesisHop => _synHop;

    /// <summary>是否启用相位锁定。以谱峰为锚，保持同一峰区内的相对相位，减少变速后的相位散乱</summary>
    public Boolean PhaseLocking { get; set; } = true;
    #endregion

    #region 构造
    /// <summary>初始化相位声码器</summary>
    /// <param name="speedRatio">速度比率（1.0 = 原速，2.0 = 两倍速）</param>
    /// <param name="inputFormat">输入格式</param>
    /// <param name="fftSize">FFT 点数（2 的幂），0 表示按采样率自动选择约 20~32 ms 的窗长</param>
    /// <param name="hopSize">分析帧移，0 表示 fftSize/4</param>
    public PhaseVocoder(Single speedRatio, AudioFormat inputFormat = null, Int32 fftSize = 0, Int32 hopSize = 0)
    {
        _inputFormat = inputFormat?.Clone() ?? AudioFormat.Default;
        _outputFormat = _inputFormat.Clone();
        _speedRatio = Math.Max(0.25f, Math.Min(4.0f, speedRatio));
        _channels = Math.Max(1, _inputFormat.Channels);

        if (fftSize <= 0) fftSize = DefaultFftSize(_inputFormat.SampleRate);
        if (fftSize < 2 || (fftSize & (fftSize - 1)) != 0) throw new ArgumentOutOfRangeException(nameof(fftSize), "FFT size must be a power of two greater than one.");
        if (hopSize <= 0) hopSize = fftSize / 4;
        if (hopSize > fftSize) throw new ArgumentOutOfRangeException(nameof(hopSize), "Hop size must not exceed FFT size.");

        _fftSize = fftSize;
        _hopSize = hopSize;
        _synHop = Math.Max(1, Math.Min(fftSize, (Int32)Math.Round(hopSize / (Double)_speedRatio)));
        _hopRatio = (Double)_synHop / _hopSize;

        _fft = new FftEngine(fftSize);
        _window = WindowFunctions.Build(fftSize, FftAnalyzer.WindowType.Hann);

        var bins = fftSize / 2 + 1;
        _theta = new Single[bins];
        for (var k = 0; k < bins; k++) _theta[k] = (Single)(2 * Math.PI * k * hopSize / fftSize);

        _states = new ChannelState[_channels];
        for (var i = 0; i < _channels; i++) _states[i] = new ChannelState(fftSize);

        _pull = new Single[Math.Max(_channels, PullSize / _channels * _channels)];
        _frameIn = new Single[fftSize * _channels];
        _frameOut = new Single[_synHop * _channels];
    }
    #endregion

    #region 方法
    /// <summary>读取变速后的交错采样</summary>
    /// <param name="buffer">输出缓冲</param>
    /// <param name="offset">输出起始偏移</param>
    /// <param name="count">期望的采样总数（交错，非帧数）</param>
    /// <returns>实际写入的采样数，0 表示结束</returns>
    public Int32 Read(Single[] buffer, Int32 offset, Int32 count)
    {
        if (Source == null || count <= 0) return 0;

        while (_outFifo.Count < count)
        {
            if (_inFifo.Count >= _fftSize * _channels)
            {
                ProcessFrame();
                continue;
            }

            if (_sourceEnded)
            {
                if (_inFifo.Count > 0 && !_tailFlushed)
                {
                    ProcessFrame();
                    if (_inFifo.Count == 0) _tailFlushed = true;
                    continue;
                }
                break;
            }

            var got = Source.Read(_pull, 0, _pull.Length);
            if (got <= 0)
            {
                _sourceEnded = true;
                continue;
            }
            _inFifo.Write(_pull, 0, got);
        }

        return _outFifo.Read(buffer, offset, count);
    }

    /// <summary>重置声码器与流式缓冲</summary>
    public void Reset()
    {
        _inFifo.Clear();
        _outFifo.Clear();
        _sourceEnded = false;
        _tailFlushed = false;
        _firstEmission = true;
        foreach (var state in _states) state.Reset();
    }
    #endregion

    #region 帧处理
    private void ProcessFrame()
    {
        var n = _fftSize;
        var ch = _channels;
        var need = n * ch;

        if (_inFifo.Count >= need)
            _inFifo.CopyTo(_frameIn, need);
        else
        {
            Array.Clear(_frameIn, 0, need);
            var available = _inFifo.Count;
            if (available > 0) _inFifo.CopyTo(_frameIn, available);
        }

        var consume = Math.Min(_hopSize * ch, _inFifo.Count);
        _inFifo.Remove(consume);

        for (var c = 0; c < ch; c++)
        {
            var state = _states[c];

            // 解交织单声道帧并加分析窗
            for (var i = 0; i < n; i++) state.Input[i] = _frameIn[i * ch + c];
            _fft.Forward(state.Input, 0, n, state.Real, state.Imag, _window);

            var bins = n / 2 + 1;
            for (var k = 0; k < bins; k++)
            {
                var re = state.Real[k];
                var im = state.Imag[k];

                // DC 与奈奎斯特点没有相位旋转意义，保持原实部
                if (k == 0 || k == n / 2)
                {
                    state.LastPhase[k] = Math.Atan2(im, re);
                    state.SumPhase[k] = 0;
                    state.Real[k] = re;
                    state.Imag[k] = 0;
                    continue;
                }

                var magnitude = (Single)Math.Sqrt(re * re + im * im);
                var phase = Math.Atan2(im, re);
                state.Magnitude[k] = magnitude;
                state.Phase[k] = (Single)phase;

                if (!state.Started)
                {
                    state.SumPhase[k] = phase;
                }
                else
                {
                    // 实际相位推进 = 期望推进 + 环绕偏差
                    var delta = PrincArg(phase - state.LastPhase[k] - _theta[k]);
                    var omega = _theta[k] + delta;
                    state.SumPhase[k] += omega * _hopRatio;
                }
                state.LastPhase[k] = phase;
            }
            state.Started = true;

            if (PhaseLocking) ApplyPhaseLocking(state, n);

            // 由幅度与合成相位重建频谱
            for (var k = 1; k < bins - 1; k++)
            {
                state.Real[k] = state.Magnitude[k] * (Single)Math.Cos(state.SumPhase[k]);
                state.Imag[k] = state.Magnitude[k] * (Single)Math.Sin(state.SumPhase[k]);
            }

            // 恢复共轭对称并逆变换
            for (var k = 1; k < n / 2; k++)
            {
                state.Real[n - k] = state.Real[k];
                state.Imag[n - k] = -state.Imag[k];
            }
            _fft.Inverse(state.Real, state.Imag);

            // 加合成窗并累积到重叠缓冲
            for (var i = 0; i < n; i++)
            {
                var w = _window[i];
                state.Ola[i] += state.Real[i] * w;
                state.Weight[i] += w * w;
            }

            // 输出前 synHop 个样本，剩余部分留给后续帧重叠。
            // 首帧输出区只有当前帧覆盖，窗在起点趋零，用线性淡入避免起播爆音
            for (var i = 0; i < _synHop; i++)
            {
                var weight = state.Weight[i];
                var value = weight > 1e-6f ? state.Ola[i] / weight : 0;
                if (_firstEmission) value *= (Single)(i + 1) / _synHop;
                _frameOut[i * ch + c] = value;
            }

            Array.Copy(state.Ola, _synHop, state.Ola, 0, n - _synHop);
            Array.Clear(state.Ola, n - _synHop, _synHop);
            Array.Copy(state.Weight, _synHop, state.Weight, 0, n - _synHop);
            Array.Clear(state.Weight, n - _synHop, _synHop);
        }

        _firstEmission = false;
        _outFifo.Write(_frameOut, 0, _synHop * ch);
    }

    private static void ApplyPhaseLocking(ChannelState state, Int32 fftSize)
    {
        var bins = fftSize / 2 + 1;
        var magnitudes = state.Magnitude;

        // 找局部谱峰（排除直流与奈奎斯特）
        var peakCount = 0;
        for (var k = 1; k < bins - 1; k++)
        {
            if (magnitudes[k] > magnitudes[k - 1] && magnitudes[k] >= magnitudes[k + 1])
                state.Peaks[peakCount++] = k;
        }
        if (peakCount == 0) return;

        // 以相邻峰的中点为界，把同一峰区内的相位锁到峰上
        var start = 1;
        for (var i = 0; i < peakCount; i++)
        {
            var peak = state.Peaks[i];
            var end = i + 1 < peakCount ? (peak + state.Peaks[i + 1]) / 2 : bins - 2;
            if (end < start) continue;

            for (var k = start; k <= end; k++)
            {
                if (k != peak)
                    state.SumPhase[k] = state.SumPhase[peak] + (state.Phase[k] - state.Phase[peak]);
            }
            start = end + 1;
        }
    }

    private static Single PrincArg(Double phase)
    {
        const Double twoPi = 2 * Math.PI;
        phase -= twoPi * Math.Floor((phase + Math.PI) / twoPi);
        return (Single)phase;
    }

    private static Int32 DefaultFftSize(Int32 sampleRate)
    {
        // 目标窗长约 20~46 ms（受 2 的幂档位影响），取不小于该长度的 2 的幂
        var target = Math.Max(256, sampleRate / 40);
        var size = 256;
        while (size < target && size < 4096) size <<= 1;
        return size;
    }
    #endregion

    #region 内部类型
    /// <summary>单声道声码器状态</summary>
    private sealed class ChannelState
    {
        public readonly Single[] Input;
        public readonly Single[] Real;
        public readonly Single[] Imag;
        public readonly Double[] LastPhase;
        public readonly Double[] SumPhase;
        public readonly Single[] Magnitude;
        public readonly Single[] Phase;
        public readonly Int32[] Peaks;
        public readonly Single[] Ola;
        public readonly Single[] Weight;
        public Boolean Started;

        public ChannelState(Int32 fftSize)
        {
            var bins = fftSize / 2 + 1;
            Input = new Single[fftSize];
            Real = new Single[fftSize];
            Imag = new Single[fftSize];
            LastPhase = new Double[bins];
            SumPhase = new Double[bins];
            Magnitude = new Single[bins];
            Phase = new Single[bins];
            Peaks = new Int32[bins];
            Ola = new Single[fftSize];
            Weight = new Single[fftSize];
        }

        public void Reset()
        {
            Array.Clear(Input, 0, Input.Length);
            Array.Clear(Real, 0, Real.Length);
            Array.Clear(Imag, 0, Imag.Length);
            Array.Clear(LastPhase, 0, LastPhase.Length);
            Array.Clear(SumPhase, 0, SumPhase.Length);
            Array.Clear(Magnitude, 0, Magnitude.Length);
            Array.Clear(Phase, 0, Phase.Length);
            Array.Clear(Ola, 0, Ola.Length);
            Array.Clear(Weight, 0, Weight.Length);
            Started = false;
        }
    }

    /// <summary>采样环形缓冲</summary>
    private sealed class SampleFifo
    {
        private Single[] _buffer = new Single[4096];
        private Int32 _head;
        private Int32 _count;

        public Int32 Count => _count;

        public void Write(Single[] data, Int32 offset, Int32 count)
        {
            if (count <= 0) return;
            EnsureCapacity(_count + count);

            var tail = (_head + _count) % _buffer.Length;
            var first = Math.Min(count, _buffer.Length - tail);
            Array.Copy(data, offset, _buffer, tail, first);
            if (first < count) Array.Copy(data, offset + first, _buffer, 0, count - first);
            _count += count;
        }

        public Int32 Read(Single[] dest, Int32 offset, Int32 count)
        {
            count = Math.Min(count, _count);
            if (count <= 0) return 0;

            var first = Math.Min(count, _buffer.Length - _head);
            Array.Copy(_buffer, _head, dest, offset, first);
            if (first < count) Array.Copy(_buffer, 0, dest, offset + first, count - first);

            _head = (_head + count) % _buffer.Length;
            _count -= count;
            return count;
        }

        public void CopyTo(Single[] dest, Int32 count)
        {
            count = Math.Min(count, _count);
            if (count <= 0) return;

            var first = Math.Min(count, _buffer.Length - _head);
            Array.Copy(_buffer, _head, dest, 0, first);
            if (first < count) Array.Copy(_buffer, 0, dest, first, count - first);
        }

        public void Remove(Int32 count)
        {
            count = Math.Min(count, _count);
            if (count <= 0) return;

            _head = (_head + count) % _buffer.Length;
            _count -= count;
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
        }

        private void EnsureCapacity(Int32 needed)
        {
            if (needed <= _buffer.Length) return;

            var size = _buffer.Length;
            while (size < needed) size <<= 1;

            var buffer = new Single[size];
            CopyTo(buffer, _count);
            _buffer = buffer;
            _head = 0;
        }
    }
    #endregion
}

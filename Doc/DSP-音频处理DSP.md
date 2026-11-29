# DSP-音频处理DSP

> 版本：v1.8 | 日期：2026-11-29 | [← 返回 README](../README.zh-CN.md) | [English README](../README.md)
> 需求对应：[需求文档](需求文档.md) 第 4 章 | 功能清单：[模块清单](模块清单.md)

---

## 1. 模块职责

| 职责 | 说明 |
|---|---|
| 信号链管线 | 提供 `AudioPipeline` 将多个 DSP 处理器串联，数据依次流过每个节点 |
| 基础变换 | 重采样、声道转换、位深度/采样格式转换——任何音频流都可能用到的通用处理 |
| 效果处理 | 音量、均衡器、滤波器、压缩器、变速变调等艺术/工程向处理 |
| 频谱分析 | FFT 频谱输出，用于可视化、音频特征提取和计量 |
| 混音 | 多路音频流按权重混合，保持精度避免溢出 |

---

## 2. 核心组件

| 组件 | 说明 |
|---|---|
| `AudioFormat` | 音频格式描述：采样率、声道、位深、`SampleFormat`、平面/交错、有效位与声道掩码 |
| `AudioFrame` | 公共音频帧：格式 + 时间戳 + PCM 缓冲 + 所有权标记 + `Offset`/`Count` 借用视图，可与 `AudioPcm` 互转；`Rent` 从数组池取缓冲，`Dispose` 归还 |
| `IAudioProcessor` | DSP 处理器统一接口：输入 32-bit 浮点样本 → 处理 → 输出 32-bit 浮点样本 |
| `AudioPipeline` | 信号链管线：有序持有多个 `IAudioProcessor`，数据流式传递 |
| `Resampler` | 重采样器：`ResamplerQuality.Linear` 与 `Sinc`（Blackman 窗，核半长 16，即 32 抽头）两档；Sinc 档支持抗混叠降采样、流式跨块连续与群延迟上报；`ResamplePcm` 静态助手用于整段 PCM |
| `ChannelConverter` | 声道转换：`Read` 在管线内真正重排采样（单声道复制、多声道下混取平均、按索引映射并补零）；另提供 `Convert` 静态方法与 `MonoToStereo`/`StereoToMono` 助手 |
| `BitDepthConverter` | 位深转换：管线内部统一 ±1.0 浮点，`Read` 按设计直通；真正的字节↔浮点转换由 `PcmToFloat`/`FloatToPcm` 在字节流交界处按 `SampleFormat` 完成 |
| `LoudnessMeter` | EBU R128 / BS.1770 K 加权响度计：瞬时/短时/综合 LUFS 与真峰值近似 |
| `LoudnessNormalizer` | 响度归一化：固定增益 + 峰值上限 |
| `VolumeControl` | 音量控制：线性/对数增益，静音检测，峰值限幅 |
| `AudioMixer` | 混音器：多通道加权混合，32-bit 累加后归一化 |
| `FftAnalyzer` | FFT 分析：窗函数、幅度谱/功率谱、频率分辨率 |
| `StftAnalyzer` | 短时傅里叶分析：按 hop 连续分帧、加窗输出复数半谱，支持零填充、离线与流式分帧 |
| `StftFrame` | STFT 频谱帧：采样偏移、时间戳、频率分辨率、窗增益与幅度/相位查询 |
| `StftSynthesizer` | STFT 重叠相加合成：逐样本窗平方和归一化，可将未修改频谱近似精确重建 |
| `PhaseVocoder` | 相位声码器：逐声道相位推进实现变速不变调，跨 Read 调用保留相位与重叠区，可选相位锁定 |
| `YinPitchDetector` | YIN 基频检测：差分函数 + CMND + 阈值 + 抛物线插值，输出频率与置信度 |
| `PitchResult` | 基频检测结果：频率、置信度、MIDI 音符号 |
| `AnalyticSignal` | 解析信号：频域掩码 Hilbert，输出包络、展开相位与瞬时频率 |
| `InstantaneousFeatures` | 瞬时特征：零交叉率、归一化自相关与谱平坦度 |
| `ChromaExtractor` | 音高色度：STFT bin 按 MIDI 音高类聚合成 12 维向量 |
| `MfccExtractor` | MFCC：预加重 + 梅尔滤波器组 + 对数 + DCT-II，附差分与倒谱均值归一化 |
| `ConstantQTransform` | 常 Q 变换：对数频率轴、按频率变化的窗长，支持色度折叠 |
| `PitchTracker` | 音高跟踪：逐帧 YIN + 静音门限 + 流式输入 + 中值平滑 |
| `PitchFrame` | 音高跟踪帧：时间、基频、置信度与 RMS |
| `OnsetDetector` | 起音检测：谱通量新奇函数 + 自适应峰值 + 自相关 BPM |
| `DynamicTimeWarping` | 动态时间规整：一维/多维特征、Sakoe-Chiba 带宽与路径回溯 |
| `DtwResult` | 规整结果：累积距离、平均距离与对齐路径 |
| `Equalizer` | 均衡器：多段参数均衡，低架/峰值/高架组合 |
| `BiQuadFilter` | BiQuad 滤波器：低通/高通/带通/带阻/峰值/低架/高架 |
| `DynamicCompressor` | 压缩器：阈值/压缩比/启音/释放/增益补偿 |
| `FadeProcessor` | 淡入淡出：线性/对数/余弦曲线 |
| `PitchShifter` | 变调器：相位声码器时间伸缩 + 重采样，改变音高保持时长 |
| `SpeedChanger` | 变速器：相位声码器变速，保持音高 |

---

## 3. 关键流程

### 3.1 信号链管线处理流程

```mermaid
flowchart LR
    A[输入 PCM] --> B[BitDepthConverter<br/>→ float32]
    B --> C[ChannelConverter<br/>声道转换]
    C --> D[VolumeControl<br/>音量调节]
    D --> E[BiQuadFilter<br/>滤波器]
    E --> F[Resampler<br/>重采样]
    F --> G[BitDepthConverter<br/>→ 目标格式]
    G --> H[输出 PCM]
```

### 3.2 混音流程

```mermaid
sequenceDiagram
    participant App as 调用方
    participant Mixer as AudioMixer
    participant S1 as 流 1 (权重0.5)
    participant S2 as 流 2 (权重0.7)
    participant S3 as 流 3 (权重0.3)
    App->>Mixer: AddInputStream(S1, 0.5)
    App->>Mixer: AddInputStream(S2, 0.7)
    App->>Mixer: AddInputStream(S3, 0.3)
    App->>Mixer: Read(count)
    Mixer->>S1: Read(count) × 0.5
    Mixer->>S2: Read(count) × 0.7
    Mixer->>S3: Read(count) × 0.3
    Note over Mixer: 累加 → 限幅 → 归一化
    Mixer-->>App: 混合输出
```

### 3.3 STFT 分析与相位声码器流程

```mermaid
flowchart LR
    A[输入 float32] --> B[按 hop 分帧 + 加窗]
    B --> C[FFT → 复数半谱]
    C --> D{分析还是变速}
    D -->|分析| E[StftFrame 序列]
    E --> F[StftSynthesizer<br/>窗平方和归一化 + OLA]
    D -->|变速| G[相位差 → 真实频率<br/>合成相位 += ω·Hs/Ha]
    G --> H[IFFT + 合成窗 + OLA]
    H --> I[按窗平方和归一化输出]
```

### 3.4 特征分析链

```mermaid
flowchart LR
    A[float32 单声道] --> B[STFT 分帧]
    B --> C[StftFrame 复数半谱]
    C --> D[ChromaExtractor<br/>12 维音高类]
    C --> E[InstantaneousFeatures<br/>谱平坦度]
    A --> F[InstantaneousFeatures<br/>ZCR / 自相关]
    A --> G[Hilbert 解析信号<br/>包络 + 瞬时频率]
    A --> H[MfccExtractor<br/>梅尔倒谱 + 差分/CMN]
    A --> I[ConstantQTransform<br/>对数频率谱 + 色度]
    A --> J[PitchTracker<br/>逐帧 YIN + 平滑]
    C --> K[OnsetDetector<br/>谱通量 + 峰值 + BPM]
    E --> L[DynamicTimeWarping<br/>特征序列对齐]
```

### 3.5 重采样流程

```mermaid
flowchart TD
    A[输入 48kHz PCM] --> B{目标采样率?}
    B -->|降采样 8kHz| C[低通滤波防混叠]
    C --> D[抽取 6x]
    D --> E[输出 8kHz PCM]
    B -->|升采样 96kHz| F[插值 2x]
    F --> G[低通滤波器]
    G --> H[输出 96kHz PCM]
    B -->|非整数比| I[Sinc 插值 + 抽取]
    I --> E & H
```

---

## 4. 接口/数据结构

### 4.1 核心接口

```csharp
/// <summary>DSP 处理器统一接口</summary>
public interface IAudioProcessor
{
    /// <summary>处理器的输入格式</summary>
    AudioFormat InputFormat { get; }

    /// <summary>处理器的输出格式（可能因处理改变）</summary>
    AudioFormat OutputFormat { get; }

    /// <summary>上游数据源。设为 null 表示这是管线起点</summary>
    IAudioProcessor Source { get; set; }

    /// <summary>从处理器拉取处理后的浮点采样数据</summary>
    /// <param name="buffer">输出缓冲区（32-bit 浮点，交错声道）</param>
    /// <param name="offset">起始偏移</param>
    /// <param name="count">采样数（非字节数）</param>
    /// <returns>实际读取的采样数，0 表示结束</returns>
    Int32 Read(Single[] buffer, Int32 offset, Int32 count);

    /// <summary>重置处理器状态</summary>
    void Reset();
}

/// <summary>音频处理管线</summary>
public class AudioPipeline : IAudioProcessor
{
    /// <summary>添加处理器到管线末尾（流畅 API，返回自身）</summary>
    public AudioPipeline AddProcessor(IAudioProcessor processor);

    /// <summary>移除处理器</summary>
    public Boolean RemoveProcessor(IAudioProcessor processor);

    /// <summary>处理器列表</summary>
    public IReadOnlyList<IAudioProcessor> Processors { get; }
}
```

### 4.2 混音器接口

```csharp
/// <summary>混音器</summary>
public class AudioMixer : IAudioProcessor
{
    /// <summary>添加输入流</summary>
    /// <param name="source">输入源</param>
    /// <param name="gain">增益系数（0.0 ~ 1.0）</param>
    public void AddInputStream(IAudioProcessor source, Single gain = 1.0f);

    /// <summary>移除输入流</summary>
    public Boolean RemoveInputStream(IAudioProcessor source);
}
```

### 4.3 通用处理器构造

```csharp
// 处理器链的流畅 API
var pipeline = new AudioPipeline();
pipeline
    .AddProcessor(new VolumeControl(0.8f))                              // 80% 音量
    .AddProcessor(new BiQuadFilter(BiQuadFilter.FilterType.LowPass, 3000)) // 3kHz 低通
    .AddProcessor(new Resampler(8000));                                 // 重采样到 8kHz
pipeline.Source = source;   // 上游数据源
```

---

## 5. 设计决策

| 决策 | 理由 |
|---|---|
| 内部统一 32-bit 浮点处理 | 避免整数溢出，支持负增益和效果叠加，业界通行的信号链内部格式 |
| `IAudioProcessor.Source` 链式组合 | 借鉴业界信号链模式，每个处理器只有一个上游源，天然形成单向处理链 |
| 处理器不关心具体传输层 | 处理器只从 `Source.Read()` 拉数据，不关心数据来自文件/网络/设备 |
| WaveOut/WASAPI 等播放后端不实现 `IAudioProcessor` | 播放器是**推模式**（`Write(Byte[])`），DSP 链是**拉模式**（`Read()`）；两者在管线终点由调用方衔接，避免把推/拉两种时序混在一个接口里 |
| 混音器同步等待所有输入 | 避免异步时序复杂性。多源时间对齐由调用方保证 |
| BiQuad 滤波器使用 Robert Bristow-Johnson 公式 | 系数计算标准、稳定，业界广泛使用该算法 |
| STFT 合成按逐样本窗平方和归一化 | 不依赖“窗必须满足 COLA”的前提，Hann 任意 hop 与首尾边界都能重建，代价是每样本一次除法 |
| 变速变调统一走相位声码器 | 原 OLA 实现跨块丢重叠、增益随速度比放大；声码器以相位推进保持音高，且分析/合成可复用同一套 FFT 内核 |
| 相位声码器逐声道独立处理 | 交错流按声道拆分状态，避免立体声左右声道互相污染；代价是状态内存随声道数线性增长 |
| STFT 窗长与 FFT 点数分离 | 零填充可加密频率抽样、便于与固定 FFT 管线对齐，但不提高真实分辨率；默认二者相等，保持旧行为 |
| 频谱帧提供窗增益补偿后的幅度 | 不同窗的相干增益不同，直接比较加窗幅度会失真；`GetAmplitude` 除以窗和，1 kHz 满幅正弦可还原到 0.8 |
| 色度基于 STFT 近似而非完整 CQT | 复用现有 FFT 内核、零新依赖；低音区频率分辨率有限，严格对数分析留待后续 Constant-Q |
| MFCC 使用正交 DCT-II | 与 librosa 的倒谱尺度一致，c0 只反映帧能量；滤波器组在构造时预计算，逐帧只做乘加 |
| CQT 用逐频点时域核而非多相滤波器组 | 实现简单、音高对齐直观，核按窗和归一化后可直接读幅度；低频窗长导致计算量上升，适合离线或稀疏帧分析 |
| 音高跟踪带能量门限与中值平滑 | YIN 在低能量帧容易输出随机八度，先用 RMS 门限挡住静音，再用中值滤波去掉单帧跳变 |
| 相位声码器默认开启相位锁定 | 相邻 bin 按谱峰锁定相对相位，瞬态不再被各 bin 独立推进打散；纯音无相邻能量时锁定不改变结果 |
| DTW 带宽小于长度差时自动放宽 | Sakoe-Chiba 约束用于限制路径偏离对角线，但长度差本身要求最小带宽，否则无可行路径 |
| 起音阈值取局部均值增量而非全局阈值 | 音乐动态范围大，全局阈值会漏掉弱起音或把噪声当起音；局部统计随段落自适应 |

---

（完）

# FunASR 桥接设计（NewLife.Audio.Speech.FunAsr）

> 版本：v1.0 | 日期：2026-11-28
> 状态：设计完成，待实现
> 目标：在 NewLife.Audio 现有语音契约上接入 FunASR.NET，提供中文离线 ASR 与 TTS 能力，不改变核心库依赖。

---

## 1. 结论先行

**FunASR 走 Audio 子包，不新造接口、不复制流式逻辑。**

- `FunAsrSpeechRecognitionEngine : ISpeechRecognitionEngine` 只做"一段 PCM → 文本"。
- 流式输入、端点切句、部分结果、时间戳继续由 `SegmentedSpeechRecognizer` + `SpeechSegmenter` 负责。
- `FunAsrTtsEngine : TtsEngineBase` 只做"文本 → PCM 块"。
- 模型资产外置（目录 + SHA-256 + 可选下载器），不随核心包分发。
- CPU SIMD 默认，Vulkan 通过可选包显式启用。

---

## 2. 现有契约

| 类型 | 职责 |
|---|---|
| `ISpeechRecognitionEngine` | 一段 16 位小端 PCM → `SpeechRecognitionResult` |
| `ISpeechRecognizer` | 流式 PCM 输入、部分/最终结果、时间戳、端点、取消 |
| `SegmentedSpeechRecognizer` | 包装 `ISpeechRecognitionEngine`，统一端点/部分结果/时间戳 |
| `SpeechSegmenter` | 能量端点切句、最短/最长语句、静音阈值 |
| `ITtsEngine` / `TtsEngineBase` | 文本 → `TtsChunk`（16 位 PCM + `AudioFormat`） |
| `TtsClient` | 参数合并、容器封装、播放/保存 |
| `NewLife.Audio.Sherpa` | 现成桥接范例：`SherpaSpeechRecognitionEngine`、`SherpaTtsEngine` |

---

## 3. 项目与包

```text
C:\X\NewLife.Audio\
├─ NewLife.Audio.Speech.FunAsr\
│  ├─ NewLife.Audio.Speech.FunAsr.csproj   # net10.0
│  ├─ FunAsrSpeechRecognitionEngine.cs
│  ├─ FunAsrTtsEngine.cs
│  ├─ FunAsrAsrCatalog.cs
│  ├─ FunAsrTtsCatalog.cs
│  ├─ FunAsrAsrModel.cs
│  ├─ FunAsrTtsModel.cs
│  └─ FunAsrModelDownloader.cs
├─ XUnitTest.FunAsr\
│  └─ XUnitTest.FunAsr.csproj
└─ Doc\FunASR桥接与基准.md（本文件）
```

包元数据：

- `PackageId=NewLife.Audio.Speech.FunAsr`
- `TargetFramework=net10.0`（FunASR.NET 1.0.1 要求 .NET 10）
- `ProjectReference` → `NewLife.Audio`
- `PackageReference` → `FunAsrNet` 1.0.1；Vulkan 由调用方额外安装 `FunAsrNet.Vulkan`
- 强签名、MIT、SourceLink、snupkg、README.nuget.md，与 Sherpa 包一致

---

## 4. ASR 引擎

```csharp
public sealed class FunAsrSpeechRecognitionEngine : ISpeechRecognitionEngine, IDisposable
{
    public FunAsrAsrModel Model { get; }
    public Boolean IsAvailable => _engine != null;
    public String LoadError { get; }

    public SpeechRecognitionResult Transcribe(Byte[] pcm, AudioFormat format, SpeechRecognitionOptions options);
}
```

实现要点：

1. **输入归一化**：PCM 16 位小端 → `Single[]`；多声道取第一声道；重采样到 16 kHz（Audio DSP 重采样器）。
2. **整段识别**：调用 FunASR 的 `Transcribe`/等价 API，输出文本与（可选）时间戳。
3. **线程安全**：推理用 `lock` 或 `SemaphoreSlim` 串行化；常驻模型只加载一次。
4. **降级**：模型缺失/加载失败 → `IsAvailable=false`、`LoadError` 有值、`Transcribe` 返回空文本，不抛异常。
5. **VAD**：默认复用 Audio 的 `SpeechSegmenter`，不重复实现；FunASR FSMN VAD 可作为可选模式。
6. **电话音频**：G.711 → PCM → 8k→16k 重采样；单独测试。
7. **长音频**：由 `SegmentedSpeechRecognizer` 切句，引擎不处理超长输入。

使用方式：

```csharp
var model = FunAsrAsrCatalog.Find("fun-asr", root);
using var engine = new FunAsrSpeechRecognitionEngine(model);
using var recognizer = new SegmentedSpeechRecognizer(engine, AudioFormat.Default);
recognizer.Start(new SpeechRecognitionOptions { Language = "zh-CN" });
var results = recognizer.Accept(pcm);
```

---

## 5. TTS 引擎

```csharp
public sealed class FunAsrTtsEngine : TtsEngineBase
{
    public FunAsrTtsModel Model { get; }
    public Int32 Threads { get; set; }
    public String Provider { get; set; } = "cpu"; // cpu / vulkan

    public override IReadOnlyList<TtsVoice> GetVoices();
    public override async IAsyncEnumerable<TtsChunk> SynthesizeAsync(
        String text, TtsOptions options, CancellationToken cancellationToken);
}
```

实现要点：

1. **常驻模型**：构造一次加载权重，后续合成只推理；避免每次命令行重载。
2. **音色目录**：FunASR 中文 VITS 支持 175 音色；`FunAsrTtsCatalog` 提供名称/编号映射。
3. **参数**：`TtsOptions.Rate` 作为语速倍率，`Voice` 作为音色编号或名称；音量按 Audio 约定处理。
4. **输出**：每个 `TtsChunk` 携带 16 位 PCM + `AudioFormat`；容器封装由 `TtsClient` 完成。
5. **后端**：CPU SIMD 默认；Vulkan 通过 `FunAsrNet.Vulkan` + `FloatBackend` 配置启用，显式生命周期管理。
6. **降级**：模型缺失 `IsAvailable=false`；合成抛 `InvalidOperationException` 或返回空序列（与 Sherpa 保持一致）。

---

## 6. 模型资产

- 不随 NuGet 分发大模型；使用 `FunAsrAsrCatalog` / `FunAsrTtsCatalog` 指向本地目录。
- `FunAsrModelDownloader` 可选：下载到缓存目录（默认 `%LocalAppData%/NewLife/FunAsr` 或 `~/.cache/newlife/funasr`），支持断点/重试。
- 每个模型记录 `Name`、`Kind`（ASR/VAD/TTS）、`Path`、`Sha256`、`SampleRate`、`Languages`、`Voices`。
- 加载前校验 SHA-256；校验失败标记 `LoadError`，不抛异常。
- 文档给出模型准备清单与校验命令。

---

## 7. 基准与验收

### 7.1 基准

| 指标 | 方法 |
|---|---|
| CER | 中文测试集，字错率 |
| RTF | 音频时长 / 推理耗时 |
| 首字延迟 | 流式首包时间 |
| 内存 | 加载后工作集 |
| 电话音频 | 8 kHz G.711 样本 |
| TTS 自然度 | 人工抽听 + 主观评分（1-5） |

对比对象：`NewLife.Audio.Sherpa`（SenseVoice/Paraformer 等）与系统识别。用同一批样本、同一硬件。

### 7.2 验收

- 16k 单声道 WAV 转写正确。
- 8k 电话音频重采样后可用。
- 流式部分结果/端点/取消语义一致。
- TTS 可保存 WAV/MP3；音色切换可用。
- 模型缺失时优雅降级。
- 基准报告落盘，给出默认引擎建议。

---

## 8. 风险

| 风险 | 应对 |
|---|---|
| 模型资产大 | 外置 + 下载器 + 缓存 + 离线导入 |
| .NET 10 限定 | 桥接包 net10，核心 Audio 不变 |
| Vulkan 驱动差异 | CPU 默认；Vulkan 显式启用 + 失败回退 |
| 中文 CER 不达标 | 场景样本集、模型选择（tiny/small/medium）、后处理 |
| FunASR API 变动 | 锁定 1.0.1，适配层隔离 |

---

## 9. 实施清单

1. 新建 `NewLife.Audio.Speech.FunAsr` 项目与包元数据。
2. 实现 `FunAsrAsrModel`/`FunAsrAsrCatalog`/`FunAsrSpeechRecognitionEngine`。
3. 实现 `FunAsrTtsModel`/`FunAsrTtsCatalog`/`FunAsrTtsEngine`。
4. 新建 `XUnitTest.FunAsr`，模型缺失时 Skip。
5. 加入 Audio 解决方案与 CI（仅 net10 作业）。
6. 写基准脚本与报告。
7. 更新 Audio README 的 TTS/ASR 章节与生态版图。

---

（完）

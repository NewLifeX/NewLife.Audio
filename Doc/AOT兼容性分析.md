# NewLife.Audio AOT 兼容性现状与边界

> 基线：NewLife.Audio 1.4｜评估方式：**NativeAOT 真实编译 + 运行实测**（.NET 10）+ **库内 IL2xxx/IL3xxx 分析器门禁**｜冒烟工程：`AotSmoke/`

## 1. 现状摘要

- **核心链路实测全通**：23 场景冒烟 JIT/AOT 双通，覆盖编解码往返、容器读写、RTP 封包组帧、DSP 信号链、语音处理、芯片头、统一工厂入口，**31 种语言词表查表与英文回退**，以及 **TTS 系统语音探测、WASAPI 设备降级契约、ID3 ISO-8859-1 文本读取**。
- **编译期门禁**：库 `NewLife.Audio.csproj` 在 `net8.0` 目标开启 `IsAotCompatible`（含裁剪/AOT/单文件分析器）与 `TrimmerSingleWarn=false`，告警逐条可见；`aot.yml` 的「AOT Analyzer Gate」步骤把 IL2xxx/IL3xxx 视为错误，反射/封送调用必须补 DAM 标注或写明理由的豁免。
- **反射路径显式降级**：`SystemSpeechEngine` / `SystemSpeechRecognitionEngine` 的反射目标来自 `System.Speech` 程序集（不在本程序集内），分析器无法跟踪其成员；代码侧以带理由的 `UnconditionalSuppressMessage` 收敛，并把「解析失败 → `IsAvailable == false` 且不抛异常」写成契约，由冒烟场景断言。解析失败不再静默，会记录一次告警日志。
- **原生互操作**：`FaacEncoder` 仅为兼容保留并已标记 `[Obsolete]`，AAC 编解码主链路不再引用 libfaac；其非泛型 `Marshal.SizeOf`/`StructureToPtr` 的按需封送告警（IL3050）已在方法上按设计豁免，下一主版本移除后可一并删除。
- **纯托管 Opus**：Opus 包解析与范围编解码器为纯托管实现，无反射与动态代码，纳入 AOT 冒烟；托管 CELT/SILK 完成前可选用系统 ffmpeg 子进程降级，未找到时抛出清晰异常，不影响 AOT 编译。
- **纯托管 Vorbis**：解码覆盖 floor0/1、residue 0/1/2、声道耦合与长短块，编码为长块基线；无反射、无动态代码、无原生依赖，AOT 冒烟包含真实编解码往返。
- **不变全球化**：同一 AOT 二进制在 `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` 下运行，语言表注册被跳过，运行时按英文回退且不抛异常；ID3 标签的 ISO-8859-1 文本改为按字节直映射，不依赖运行时编码提供程序。
- **Android NativeAOT**：`Samples/MobileSmoke/pack-android.ps1` 支持 JIT/AOT/NativeAOT 打包；NativeAOT arm64 APK 本机实测 6.32 MB，`mobile.yml` 手动触发可选择 NativeAot 模式跑模拟器冒烟。
- **设备 I/O 边界**：冒烟不调用 winmm/ASIO 真实设备，避免 CI 无音频设备；WASAPI 仅验证「激活失败时抛出可诊断的 `PlatformNotSupportedException`」这一降级契约。

## 2. 覆盖矩阵

| 平台/RID | 运行方式 | CI 状态 |
|---|---|---|
| win-x64 | NativeAOT | 阻断门禁 |
| linux-x64 / linux-arm64 | NativeAOT | 阻断门禁 |
| win-x86 / win-arm64 / osx-arm64 / osx-x64 | NativeAOT | 观察期（continue-on-error） |
| linux-musl-x64 / linux-musl-arm64 | Alpine 容器内 NativeAOT | 观察期 |
| linux-loongarch64 | QEMU + 龙芯 SDK，JIT 冒烟 | 人工触发 |

工作流：[aot.yml](../.github/workflows/aot.yml)。arm32 / riscv64 / s390x 的 JIT 冒烟由 [arch.yml](../.github/workflows/arch.yml) 覆盖，不属于 NativeAOT 范围。

## 3. 能力边界（什么能承诺，什么只能降级）

| 能力 | AOT 承诺 | 不可用时的表现 |
|---|---|---|
| 编解码 / 容器 / DSP / 流媒体 | ✅ 原生 AOT 可承诺 | — |
| 多语言词表 | ✅ 可承诺（不变全球化下回退英文） | — |
| TTS（`SystemSpeechEngine`）、语音识别（`SystemSpeechRecognitionEngine`） | ⚠️ 条件可用，依赖 `System.Speech` 是否随应用发布 | `IsAvailable == false`，不抛异常；需注入 `ProcessTtsEngine` / `HttpTtsEngine` / 自定义 `ITtsEngine` |
| WASAPI 设备枚举与播放（COM） | ⚠️ 条件可用，依赖系统 COM 激活 | 抛出 `PlatformNotSupportedException`（含失败原因），不再静默返回空实现 |
| 设备热插拔通知（`AudioDeviceWatcher`） | ⚠️ 条件可用 | `IsSupported == false` 并记录异常，播放/采集不受影响 |

## 4. 已知边界

- **动态能力**：除 TTS 系统语音外，本库不使用反射发射、脚本或插件动态加载，AOT 裁剪下无相关回退路径。
- **TTS 系统语音**：`SystemSpeechEngine` 通过反射加载 `System.Speech`（Windows SAPI），NativeAOT/裁剪下不保证可用；AOT 场景请注入 `ProcessTtsEngine`、`HttpTtsEngine` 或自定义 `ITtsEngine`。冒烟只探测 `IsAvailable`，不触发音频设备或反射调用。
- **原生库**：`Audio/libfaac.dll` 仅服务于已标记 `[Obsolete]` 的 `FaacEncoder`，AAC 编解码主链路不再使用；下一主版本移除，不影响 AOT 编译与核心编解码。Opus 自研实现不使用 P/Invoke；系统 ffmpeg 仅为可选降级路径，缺失时由托管包解析与范围编解码器继续工作。
- **目标框架**：AOT 冒烟以 `net10.0` 运行；`net8.0` 的 AOT/裁剪分析器随常规构建执行（`IsAotCompatible`），并以 `AotSmoke` 间接覆盖运行时行为；`net461` / `netstandard2.0` / `netstandard2.1` 目标不参与 AOT 编译，只验证常规构建。
- **音频设备**：winmm/WASAPI/ASIO 的真实设备调用需要宿主音频栈，CI 不覆盖；相关 P/Invoke 为静态绑定，WASAPI 的 COM 激活使用受控反射（已附豁免理由），其余无新增告警。

## 5. 本地复现

```powershell
# JIT 对照
dotnet run -c Release --project AotSmoke/AotSmoke.csproj

# NativeAOT
dotnet publish AotSmoke/AotSmoke.csproj -c Release -r win-x64 -o AotSmoke/bin/aot-out
.\AotSmoke\bin\aot-out\AotSmoke.exe

# 不变全球化
$env:DOTNET_SYSTEM_GLOBALIZATION_INVARIANT = '1'
.\AotSmoke\bin\aot-out\AotSmoke.exe

# 库内 AOT 分析器（与 CI 门禁同一条命令）
dotnet build NewLife.Audio/NewLife.Audio.csproj -c Release -f net8.0 "-p:WarningsAsErrors=IL2026;IL2070;IL2072;IL2074;IL2075;IL2077;IL2080;IL3050"
```

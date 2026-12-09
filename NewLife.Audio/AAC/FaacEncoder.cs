using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using NewLife;

namespace NewLife.Audio.AAC;

/// <summary>FAAC AAC 编码器（可选 libfaac 原生实现）</summary>
/// <remarks>
/// 仅为兼容保留并已标记 <see cref="ObsoleteAttribute"/>；AAC 编解码主链路不再使用本类型，原生库不可用时直接抛出 <see cref="DllNotFoundException"/>。
/// 编码器需要凑满一帧（<see cref="FrameSize"/> 字节）后才能输出，调用方应持续写入并处理返回的 0 长度结果。
/// </remarks>
[Obsolete("FaacEncoder will be removed in the next major version; AAC encoding will be provided by the pure-managed AacCodec implementation.")]
public class FaacEncoder : DisposeBase
{
    private IntPtr _handle = IntPtr.Zero;

    /// <summary>每帧输入采样数</summary>
    public Int32 InputSamples { get; private set; }

    /// <summary>每帧最大输出字节数</summary>
    public Int32 MaxOutput { get; private set; }

    /// <summary>每帧输入字节数（采样数 × 声道数 × 位深 / 8）</summary>
    public Int32 FrameSize { get; private set; }

    private Stream _cache = new MemoryStream();

    /// <summary>创建 FAAC 编码器</summary>
    /// <param name="sampleRate">采样率（Hz）</param>
    /// <param name="channels">声道数</param>
    /// <param name="sampleBit">采样位深</param>
    /// <param name="adts">是否输出 ADTS 封装，默认 false 输出原始 AAC</param>
    public FaacEncoder(Int32 sampleRate, Int32 channels, Int32 sampleBit, Boolean adts = false)
    {
        var inputSampleBytes = new Byte[4];
        var maxOutputBytes = new Byte[4];

        _handle = FaacEncOpen(sampleRate, channels, inputSampleBytes, maxOutputBytes);
        InputSamples = BitConverter.ToInt32(inputSampleBytes, 0);
        MaxOutput = BitConverter.ToInt32(maxOutputBytes, 0);
        FrameSize = InputSamples * channels * sampleBit / 8;

        var ptr = FaacEncGetCurrentConfiguration(_handle);
        var configuration = InteropExtensions.IntPtrToStruct<FaacEncConfiguration>(ptr);
        configuration.inputFormat = 1;
        configuration.outputFormat = adts ? 1 : 0;
        configuration.useTns = 0;
        configuration.useLfe = 0;
        configuration.aacObjectType = 2;
        configuration.shortctl = 0;
        configuration.quantqual = 100;
        configuration.bandWidth = 0;
        configuration.bitRate = 0;
        InteropExtensions.IntPtrSetValue(ptr, configuration);

        if (FaacEncSetConfiguration(_handle, ptr) < 0) throw new Exception(L.T("Failed to set the FAAC configuration."));
    }

    /// <summary>释放原生编码器句柄</summary>
    /// <param name="disposing">是否释放托管资源</param>
    protected override void Dispose(Boolean disposing)
    {
        base.Dispose(disposing);

        if (_handle != IntPtr.Zero)
        {
            FaacEncClose(_handle);
            _handle = IntPtr.Zero;
        }
    }

    /// <summary>写入 PCM 数据并编码一帧</summary>
    /// <param name="input">PCM 数据；为空时只尝试输出已缓存的完整帧</param>
    /// <param name="output">接收 AAC 数据的缓冲区，长度应不小于 <see cref="MaxOutput"/></param>
    /// <returns>实际写入 <paramref name="output"/> 的字节数；数据不足一帧时返回 0</returns>
    public Int32 Encode(Byte[] input, Byte[] output)
    {
        // 写入缓存数据尾部
        if (input != null && input.Length > 0)
        {
            var p = _cache.Position;
            _cache.Position = _cache.Length;
            _cache.Write(input);
            _cache.Position = p;
        }

        // faac必须达到一帧数据后才能正常编码
        var retain = _cache.Length - _cache.Position;
        if (retain < FrameSize) return 0;

        var buf = _cache.ReadBytes(FrameSize);
        if (buf == null || buf.Length != FrameSize) return 0;

        // 重用缓冲区
        if (_cache.Position == _cache.Length) _cache.SetLength(0);

        return FaacEncEncode(_handle, buf, InputSamples, output, output.Length);
    }

    /// <summary>从输入流逐帧读取 PCM 并编码到输出流</summary>
    /// <param name="inStream">PCM 输入流</param>
    /// <param name="outStream">AAC 输出流</param>
    /// <returns>累计写入输出流的字节数</returns>
    public async Task<Int32> EncodeAsync(Stream inStream, Stream outStream)
    {
        var input = new Byte[FrameSize];
        var output = new Byte[MaxOutput];
        var rs = 0;

        while (true)
        {
            // 读取一帧数据
            var count = await inStream.ReadAsync(input, 0, input.Length);
            if (count == 0) break;

            var buf = input;
            if (count < input.Length) buf = input.ReadBytes(0, count);

            // 编码数据
            var len = FaacEncEncode(_handle, buf, InputSamples, output, output.Length);

            // 写入结果
            if (len > 0) await outStream.WriteAsync(output, 0, len);

            rs += len;
        }

        return rs;
    }

    private const String DLLFile = @"Audio/libfaac.dll";

    [DllImport(DLLFile, EntryPoint = "faacEncGetVersion")]
    //int FAACAPI faacEncGetVersion(char **faac_id_string, char **faac_copyright_string);
    private static extern Int32 FaacEncGetVersion(ref IntPtr faac_id_string, ref IntPtr faac_copyright_string);

    [DllImport(DLLFile, EntryPoint = "faacEncGetCurrentConfiguration", CallingConvention = CallingConvention.StdCall)]
    //faacEncConfigurationPtr FAACAPI faacEncGetCurrentConfiguration(faacEncHandle hEncoder);
    private static extern IntPtr FaacEncGetCurrentConfiguration(IntPtr hEncoder);

    [DllImport(DLLFile, EntryPoint = "faacEncSetConfiguration", CallingConvention = CallingConvention.StdCall)]
    //int FAACAPI faacEncSetConfiguration(faacEncHandle hEncoder,faacEncConfigurationPtr config);
    private static extern Int32 FaacEncSetConfiguration(IntPtr hEncoder, IntPtr config);

    [DllImport(DLLFile, EntryPoint = "faacEncOpen", CallingConvention = CallingConvention.StdCall)]
    //faacEncHandle FAACAPI faacEncOpen(unsigned long sampleRate, unsigned int numChannels, unsigned long *inputSamples, unsigned long *maxOutputBytes);
    private static extern IntPtr FaacEncOpen(Int32 sampleRate, Int32 numChannels, Byte[] inputSamples, Byte[] maxOutputBytes);

    [DllImport(DLLFile, EntryPoint = "faacEncGetDecoderSpecificInfo", CallingConvention = CallingConvention.StdCall)]
    //int FAACAPI faacEncGetDecoderSpecificInfo(faacEncHandle hEncoder, unsigned char **ppBuffer,unsigned long *pSizeOfDecoderSpecificInfo);
    private static extern IntPtr FaacEncGetDecoderSpecificInfo(IntPtr hEncoder, ref IntPtr ppBuffer, ref Int32 pSizeOfDecoderSpecificInfo);

    [DllImport(DLLFile, EntryPoint = "faacEncEncode", CallingConvention = CallingConvention.StdCall)]
    //int FAACAPI faacEncEncode(faacEncHandle hEncoder, int32_t * inputBuffer, unsigned int samplesInput, unsigned char *outputBuffer, unsigned int bufferSize);
    private static extern Int32 FaacEncEncode(IntPtr hEncoder, IntPtr inputBuffer, Int32 samplesInput, IntPtr outputBuffer, Int32 bufferSize);

    [DllImport(DLLFile, EntryPoint = "faacEncEncode", CallingConvention = CallingConvention.StdCall)]
    private static extern Int32 FaacEncEncode(IntPtr hEncoder, Byte[] inputBuffer, Int32 samplesInput, Byte[] outputBuffer, Int32 bufferSize);

    [DllImport(DLLFile, EntryPoint = "faacEncClose", CallingConvention = CallingConvention.StdCall)]
    //int FAACAPI faacEncClose(faacEncHandle hEncoder);
    private static extern IntPtr FaacEncClose(IntPtr hEncoder);

    #region 配置结构
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct FaacEncConfiguration
    {
        /* config version */

        public Int32 version;

        /* library version */
        public IntPtr name;

        /* copyright string */
        public IntPtr copyright;

        /* MPEG version, 2 or 4 */
        public UInt32 mpegVersion;

        /* AAC object type
         *  #define MAIN 1
            #define LOW  2
            #define SSR  3
            #define LTP  4
         * */

        public UInt32 aacObjectType;

        /* Allow mid/side coding */
        public UInt32 allowMidside;

        /* Use one of the channels as LFE channel */
        public UInt32 useLfe;

        /* Use Temporal Noise Shaping */
        public UInt32 useTns;

        /* bitrate / channel of AAC file */
        public UInt32 bitRate;

        /* AAC file frequency bandwidth */
        public UInt32 bandWidth;

        /* Quantizer quality */
        public UInt32 quantqual;

        /* Bitstream output format (0 = Raw; 1 = ADTS) */
        public Int32 outputFormat;

        /* psychoacoustic model list */
        public IntPtr psymodellist;

        /* selected index in psymodellist */
        public Int32 psymodelidx;

        /*
            PCM Sample Input Format
            0	FAAC_INPUT_NULL			invalid, signifies a misconfigured config
            1	FAAC_INPUT_16BIT		native endian 16bit
            2	FAAC_INPUT_24BIT		native endian 24bit in 24 bits		(not implemented)
            3	FAAC_INPUT_32BIT		native endian 24bit in 32 bits		(DEFAULT)
            4	FAAC_INPUT_FLOAT		32bit floating point
        */
        public Int32 inputFormat;

        /* block type enforcing (SHORTCTL_NORMAL/SHORTCTL_NOSHORT/SHORTCTL_NOLONG) */
        // #define FAAC_INPUT_NULL    0
        //#define FAAC_INPUT_16BIT   1
        //#define FAAC_INPUT_24BIT   2
        //#define FAAC_INPUT_32BIT   3
        //#define FAAC_INPUT_FLOAT   4

        //#define SHORTCTL_NORMAL    0
        //#define SHORTCTL_NOSHORT   1
        //#define SHORTCTL_NOLONG    2
        public Int32 shortctl;

        /*
            Channel Remapping

            Default			0, 1, 2, 3 ... 63  (64 is MAX_CHANNELS in coder.h)

            WAVE 4.0		2, 0, 1, 3
            WAVE 5.0		2, 0, 1, 3, 4
            WAVE 5.1		2, 0, 1, 4, 5, 3
            AIFF 5.1		2, 0, 3, 1, 4, 5 
        */
        [MarshalAs(UnmanagedType.ByValArray, ArraySubType = UnmanagedType.I4, SizeConst = 64)]
        public Int32[] channel_map;
    }
    #endregion
}

/// <summary>FAAC 原生互操作辅助方法</summary>
/// <remarks>
/// 仅服务于已标记 <see cref="ObsoleteAttribute"/> 的 <see cref="FaacEncoder"/>，AAC 编解码主链路不再使用。
/// 为兼容 NativeAOT/裁剪，统一使用 AOT 友好的 Marshal 泛型重载并携带 DAM 标注，不产生 IL3050/IL2091。
/// </remarks>
public static class InteropExtensions
{
    /// <summary>将字节数组指定区间复制到非托管内存并解析为结构体</summary>
    /// <typeparam name="T">目标结构体类型</typeparam>
    /// <param name="bytes">源字节数组</param>
    /// <param name="startIndex">起始偏移</param>
    /// <param name="length">复制长度</param>
    /// <returns>解析出的结构体；源数组为空时返回默认值</returns>
    public static T BytesToStruct<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(Byte[] bytes, Int32 startIndex, Int32 length)
    {
        T local;
        T local2;
        if (bytes == null)
        {
            local2 = default;
            local = local2;
        }
        else if (bytes.Length <= 0)
        {
            local2 = default;
            local = local2;
        }
        else
        {
            var destination = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.Copy(bytes, startIndex, destination, length);
                local = Marshal.PtrToStructure<T>(destination);
            }
            catch (Exception exception)
            {
                throw new Exception(L.T("Error in BytesToStruct: {0}", exception.Message));
            }
            finally
            {
                Marshal.FreeHGlobal(destination);
            }
        }
        return local;
    }

    /// <summary>将结构体写入非托管指针</summary>
    /// <typeparam name="T">结构体类型</typeparam>
    /// <param name="intptr">目标非托管指针</param>
    /// <param name="structObj">待写入的结构体</param>
    public static void IntPtrSetValue<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(IntPtr intptr, T structObj) => IntPtrSetValue(intptr, StructToBytes(structObj));

    /// <summary>将对象写入非托管指针</summary>
    /// <param name="intptr">目标非托管指针</param>
    /// <param name="structObj">待写入的对象</param>
    public static void IntPtrSetValue(IntPtr intptr, Object structObj) => IntPtrSetValue(intptr, StructToBytes(structObj));

    /// <summary>将字节数组写入非托管指针</summary>
    /// <param name="intptr">目标非托管指针</param>
    /// <param name="bytes">待写入的字节数组</param>
    public static void IntPtrSetValue(IntPtr intptr, Byte[] bytes) => Marshal.Copy(bytes, 0, intptr, bytes.Length);

    /// <summary>从非托管指针读取结构体</summary>
    /// <typeparam name="T">目标结构体类型</typeparam>
    /// <param name="intptr">源非托管指针</param>
    /// <returns>解析出的结构体</returns>
    public static T IntPtrToStruct<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(IntPtr intptr)
    {
        var index = 0;
        return IntPtrToStruct<T>(intptr, index, Marshal.SizeOf<T>());
    }

    /// <summary>从非托管指针读取结构体</summary>
    /// <typeparam name="T">目标结构体类型</typeparam>
    /// <param name="intptr">源非托管指针</param>
    /// <param name="index">源偏移</param>
    /// <param name="length">读取长度</param>
    /// <returns>解析出的结构体</returns>
    public static T IntPtrToStruct<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(IntPtr intptr, Int32 index, Int32 length)
    {
        var destination = new Byte[length];
        Marshal.Copy(intptr, destination, index, length);
        return BytesToStruct<T>(destination, 0, destination.Length);
    }

    /// <summary>将结构体序列化为字节数组</summary>
    /// <typeparam name="T">结构体类型</typeparam>
    /// <param name="structObj">待序列化的结构体</param>
    /// <returns>结构体的字节表示</returns>
    public static Byte[] StructToBytes<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(T structObj)
    {
        var size = Marshal.SizeOf<T>();
        return StructToBytes(structObj, size);
    }

    /// <summary>将结构体序列化为指定长度的字节数组</summary>
    /// <typeparam name="T">结构体类型</typeparam>
    /// <param name="structObj">待序列化的结构体</param>
    /// <param name="size">序列化长度</param>
    /// <returns>结构体的字节表示</returns>
    public static Byte[] StructToBytes<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.NonPublicConstructors)] T>(T structObj, Int32 size)
    {
        Byte[] buffer2;
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr<T>(structObj, ptr, false);
            var destination = new Byte[size];
            Marshal.Copy(ptr, destination, 0, size);
            buffer2 = destination;
        }
        catch (Exception exception)
        {
            throw new Exception(L.T("Error in StructToBytes: {0}", exception.Message));
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return buffer2;
    }

    /// <summary>将对象序列化为字节数组</summary>
    /// <param name="structObj">待序列化的对象</param>
    /// <returns>对象的字节表示</returns>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "FaacEncoder 仅为兼容保留并已标记 [Obsolete]；AAC 编解码主链路不再使用该路径，下一主版本移除")]
    public static Byte[] StructToBytes(Object structObj)
    {
        var size = Marshal.SizeOf(structObj);
        return StructToBytes(structObj, size);
    }

    /// <summary>将对象序列化为指定长度的字节数组</summary>
    /// <param name="structObj">待序列化的对象</param>
    /// <param name="size">序列化长度</param>
    /// <returns>对象的字节表示</returns>
    [UnconditionalSuppressMessage("AOT", "IL3050", Justification = "FaacEncoder 仅为兼容保留并已标记 [Obsolete]；AAC 编解码主链路不再使用该路径，下一主版本移除")]
    public static Byte[] StructToBytes(Object structObj, Int32 size)
    {
        Byte[] buffer2;
        var ptr = Marshal.AllocHGlobal(size);
        try
        {
            // 泛型重载需要编译期类型，Object 入参只能走非泛型路线；这里按需封送说明（IL3050）。
            // 仅服务于已标记 [Obsolete] 的 libfaac 路径，下一主版本移除 FaacEncoder 时一并删除。
            Marshal.StructureToPtr(structObj, ptr, false);

            var destination = new Byte[size];
            Marshal.Copy(ptr, destination, 0, size);
            buffer2 = destination;
        }
        catch (Exception exception)
        {
            throw new Exception(L.T("Error in StructToBytes: {0}", exception.Message));
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        return buffer2;
    }
}
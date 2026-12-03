using System.Runtime.InteropServices;

namespace PresentationWorkload;

/// <summary>
/// Pure DXGI/D3D11 contract constants, validation and diagnostics shared by the
/// Windows-only workload and its portable checks. No native call is made here.
/// </summary>
public static class D3DContract
{
    // DXGI_SWAP_EFFECT: DISCARD=0, SEQUENTIAL=1, FLIP_SEQUENTIAL=3, FLIP_DISCARD=4.
    public const uint SwapEffectFlipSequential = 3;
    public const uint SwapEffectFlipDiscard = 4;

    // A FLIP_DISCARD chain needs at least two buffers. Two is the canonical
    // lowest-latency configuration and keeps the writable surface unambiguous.
    public const int BufferCount = 2;
    public const int MaximumBufferCount = 16;

    // DXGI_FORMAT_R8G8B8A8_UNORM and DXGI_FORMAT_B8G8R8A8_UNORM are the flip-model
    // formats documented by Microsoft. The device is created with BGRA support.
    public const uint FormatRgba8Unorm = 28;
    public const uint FormatBgra8Unorm = 87;
    public const uint UsageRenderTargetOutput = 0x20;
    // DXGI_SCALING: STRETCH=0, NONE=1, ASPECT_RATIO_STRETCH=2.
    public const uint ScalingStretch = 0;
    public const uint AlphaModeUnspecified = 0;
    public const uint SampleCount = 1;
    public const uint SampleQuality = 0;
    public const uint BindConstantBuffer = 4;
    public const uint BindRenderTarget = 0x20;

    public const int FeatureLevel11_1 = 0xB100;
    public const int FeatureLevel11_0 = 0xB000;
    public const int FeatureLevel10_1 = 0xA100;
    public const int FeatureLevel10_0 = 0xA000;

    /// <summary>
    /// Verified COM vtable slots. Sources: d3d11.h and dxgi.h/dxgi1_2.h/
    /// dxgi1_3.h/dxgi1_4.h interface order (also cross-checked against Wine IDL
    /// and MinGW-w64 headers). A wrong slot silently calls a different method, so
    /// these stay central and are asserted by the portable checks.
    /// </summary>
    public static class Vtbl
    {
        // IUnknown / IDXGIObject.
        public const int QueryInterface = 0;
        public const int Release = 2;

        // IDXGIDeviceSubObject: GetDevice is slot 7. IDXGISwapChain: Present=8, GetBuffer=9.
        public const int SwapChainGetBuffer = 9;
        public const int SwapChainPresent = 8;
        public const int SwapChain1GetDesc1 = 18;
        public const int SwapChain3GetCurrentBackBufferIndex = 36;

        // IDXGIFactory2::CreateSwapChainForHwnd.
        public const int FactoryCreateSwapChainForHwnd = 15;

        // ID3D11Device.
        public const int DeviceCreateBuffer = 3;
        public const int DeviceCreateTexture2D = 5;
        public const int DeviceCreateRenderTargetView = 9;
        public const int DeviceCreateVertexShader = 12;
        public const int DeviceCreatePixelShader = 15;

        // ID3D11DeviceChild occupies slots 3-6, so ID3D11DeviceContext starts at 7.
        public const int ContextVSSetShader = 11;
        public const int ContextPSSetShader = 9;
        public const int ContextPSSetConstantBuffers = 16;
        public const int ContextIASetPrimitiveTopology = 24;
        public const int ContextOMSetRenderTargets = 33;
        public const int ContextRSSetViewports = 44;
        public const int ContextUpdateSubresource = 48;
        public const int ContextDraw = 13;
        public const int ContextClearRenderTargetView = 50;

        // IDXGIDevice: GetAdapter=7; IDXGIAdapter: GetDesc=8.
        public const int DeviceGetAdapter = 7;
        public const int AdapterGetDesc = 8;
    }

    public static readonly Guid IidIdxgiFactory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
    public static readonly Guid IidSwapChain3 = new("94d99bdb-f1f8-4ab0-b236-7da0170edab1");
    public static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    public static readonly Guid IidDxgiDevice = new("54ec77fa-1377-44e6-8c32-88fd5f44c84c");

    [StructLayout(LayoutKind.Sequential)]
    public struct DxgiSampleDescription
    {
        public uint Count, Quality;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct DxgiSwapChainDescription1
    {
        public uint Width, Height, Format, Stereo;
        public DxgiSampleDescription SampleDesc;
        public uint BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public unsafe struct DxgiAdapterDescription
    {
        public fixed char Description[128];
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public Luid AdapterLuid;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Luid
    {
        public uint LowPart;
        public int HighPart;
    }

    public static DxgiSwapChainDescription1 CreateSwapChainDescription(int width, int height) => new()
    {
        Width = checked((uint)width),
        Height = checked((uint)height),
        Format = FormatRgba8Unorm,
        Stereo = 0,
        SampleDesc = new DxgiSampleDescription { Count = SampleCount, Quality = SampleQuality },
        BufferUsage = UsageRenderTargetOutput,
        BufferCount = BufferCount,
        Scaling = ScalingStretch,
        SwapEffect = SwapEffectFlipDiscard,
        AlphaMode = AlphaModeUnspecified,
        Flags = 0,
    };

    /// <summary>
    /// Returns the only buffer a D3D11 flip-model application may bind as a render
    /// target. DXGI documents buffer 0 as the sole read/write buffer for
    /// FLIP_DISCARD/FLIP_SEQUENTIAL and for the bitblt models; the runtime rotates
    /// the presented surface internally. Do not pre-create views for 1..N-1.
    /// </summary>
    public static int WritableBufferIndex(uint swapEffect) => swapEffect switch
    {
        SwapEffectFlipDiscard or SwapEffectFlipSequential => 0,
        0 or 1 => 0,
        _ => 0,
    };

    public static IReadOnlyList<string> Validate(DxgiSwapChainDescription1 description)
    {
        var errors = new List<string>();
        if (description.Width == 0 || description.Height == 0) errors.Add("width and height must be non-zero");
        if (description.Format is not (FormatRgba8Unorm or FormatBgra8Unorm))
            errors.Add($"format {description.Format} is not a documented flip-model format");
        if (description.Stereo != 0) errors.Add("stereo must be FALSE");
        if (description.SampleDesc.Count != 1 || description.SampleDesc.Quality != 0)
            errors.Add("flip model requires sample count 1 and quality 0");
        if ((description.BufferUsage & UsageRenderTargetOutput) == 0)
            errors.Add("BufferUsage must include DXGI_USAGE_RENDER_TARGET_OUTPUT");
        if (description.BufferCount < 2 || description.BufferCount > MaximumBufferCount)
            errors.Add($"BufferCount {description.BufferCount} is outside [{2}, {MaximumBufferCount}]");
        if (description.Scaling > 2) errors.Add($"Scaling {description.Scaling} is unknown");
        if (description.SwapEffect is not (SwapEffectFlipSequential or SwapEffectFlipDiscard))
            errors.Add($"swap effect {description.SwapEffect} is not a flip model");
        if (description.AlphaMode > 3) errors.Add($"AlphaMode {description.AlphaMode} is unknown");
        return errors;
    }

    public static string Describe(DxgiSwapChainDescription1 d) =>
        $"width={d.Width} height={d.Height} format={FormatName(d.Format)} " +
        $"bufferCount={d.BufferCount} swapEffect={SwapEffectName(d.SwapEffect)} " +
        $"scaling={ScalingName(d.Scaling)} sampleCount={d.SampleDesc.Count} " +
        $"usage=0x{d.BufferUsage:X} alphaMode={d.AlphaMode} flags=0x{d.Flags:X}";

    public static string FormatName(uint format) => format switch
    {
        FormatRgba8Unorm => "R8G8B8A8_UNORM",
        FormatBgra8Unorm => "B8G8R8A8_UNORM",
        _ => $"0x{format:X}",
    };

    public static string SwapEffectName(uint effect) => effect switch
    {
        0 => "DISCARD",
        1 => "SEQUENTIAL",
        SwapEffectFlipSequential => "FLIP_SEQUENTIAL",
        SwapEffectFlipDiscard => "FLIP_DISCARD",
        _ => $"0x{effect:X}",
    };

    public static string ScalingName(uint scaling) => scaling switch
    {
        0 => "STRETCH",
        1 => "NONE",
        2 => "ASPECT_RATIO_STRETCH",
        _ => $"0x{scaling:X}",
    };

    public static string FeatureLevelName(int level) => level switch
    {
        FeatureLevel11_1 => "11_1",
        FeatureLevel11_0 => "11_0",
        FeatureLevel10_1 => "10_1",
        FeatureLevel10_0 => "10_0",
        0x9300 => "9_3",
        0x9200 => "9_2",
        0x9100 => "9_1",
        _ => $"0x{level:X}",
    };

    public static string HResultName(int result) => unchecked((uint)result) switch
    {
        0x00000000 => "S_OK",
        0x087A0001 => "DXGI_STATUS_OCCLUDED",
        0x887A0001 => "DXGI_ERROR_INVALID_CALL",
        0x887A0002 => "DXGI_ERROR_NOT_FOUND",
        0x887A0004 => "DXGI_ERROR_UNSUPPORTED",
        0x887A0005 => "DXGI_ERROR_DEVICE_REMOVED",
        0x887A0006 => "DXGI_ERROR_DEVICE_HUNG",
        0x887A0007 => "DXGI_ERROR_DEVICE_RESET",
        0x887A000A => "DXGI_ERROR_WAS_STILL_DRAWING",
        0x887A0020 => "DXGI_ERROR_DRIVER_INTERNAL_ERROR",
        0x887A0022 => "DXGI_ERROR_NOT_CURRENTLY_AVAILABLE",
        0x887A002D => "DXGI_ERROR_SDK_COMPONENT_MISSING",
        0x80004005 => "E_FAIL",
        0x80070005 => "E_ACCESSDENIED",
        0x8007000E => "E_OUTOFMEMORY",
        0x80070057 => "E_INVALIDARG",
        var value => $"0x{value:X8}",
    };

    public static string FormatHResult(int result) => $"{HResultName(result)} (0x{unchecked((uint)result):X8})";
}

using System.Runtime.InteropServices;
using System.Text;
using static PresentationWorkload.D3DContract;

namespace PresentationWorkload;

// Minimal D3D11 flip-model renderer used only by this controlled workload.
// Manual vtable dispatch keeps the ABI visible; slot numbers live in
// D3DContract.Vtbl and are covered by the portable checks.
internal static unsafe class D3D
{
    internal const int DriverHardware = 1;
    internal const int DriverWarp = 5;
    internal const uint SdkVersion = 7;
    internal const uint CreateBgraSupport = 0x20;
    private const int StatusOccluded = 0x087A0001;

    [DllImport("d3d11.dll")]
    private static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint featureLevelCount, uint sdkVersion, out IntPtr device, out int featureLevel,
        out IntPtr context);

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory2(uint flags, in Guid riid, out IntPtr factory);

    [DllImport("d3dcompiler_47.dll")]
    private static extern int D3DCompile(byte[] source, UIntPtr sourceSize, IntPtr sourceName, IntPtr defines,
        IntPtr include, [MarshalAs(UnmanagedType.LPStr)] string entryPoint,
        [MarshalAs(UnmanagedType.LPStr)] string target, uint flags1, uint flags2,
        out IntPtr code, out IntPtr errors);

    [StructLayout(LayoutKind.Sequential)]
    internal struct Texture2DDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format;
        public DxgiSampleDescription SampleDesc;
        public uint Usage, BindFlags, CPUAccessFlags, MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct BufferDesc
    {
        public uint ByteWidth, Usage, BindFlags, CPUAccessFlags, MiscFlags, StructureByteStride;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Viewport { public float X, Y, Width, Height, MinDepth, MaxDepth; }

    private const string ShaderSource = """
        cbuffer Frame : register(b0) { float4 params; };
        struct VSOut { float4 pos : SV_Position; float2 uv : TEXCOORD0; };
        VSOut VSMain(uint id : SV_VertexID) {
            float2 p = float2((id << 1) & 2, id & 2);
            VSOut o;
            o.pos = float4(p * 2.0 - 1.0, 0.0, 1.0);
            o.uv = float2(p.x, 1.0 - p.y);
            return o;
        }
        float4 PSMain(VSOut i) : SV_Target {
            float t = params.x;
            float2 uv = i.uv;
            float bar = frac(uv.x * 10.0 + t * 0.45);
            float stripes = step(0.5, bar);
            float sweepX = frac(t * 0.22);
            float sweep = smoothstep(0.035, 0.0, abs(uv.x - sweepX));
            float checker = step(0.5, frac((uv.x + uv.y) * 14.0 + t * 0.7));
            float3 color = float3(0.08, 0.10, 0.14)
                + stripes * float3(0.30, 0.45, 0.70)
                + checker * 0.10
                + sweep * float3(0.95, 0.85, 0.25);
            color += uv.y * float3(0.05, 0.0, 0.10);
            return float4(color, 1.0);
        }
        """;

    internal sealed class Renderer : IDisposable
    {
        private void* _device, _context, _swapChain, _swapChain3, _vertexShader, _pixelShader, _constants;
        private void* _offscreenRtv;
        // FLIP_DISCARD exposes buffer 0 as the only writable buffer. The runtime
        // rotates the presented surface; the application re-binds this view after
        // every Present instead of retaining one view per chain buffer.
        private void* _backBufferRtv;
        private int _gpuLoadPasses;
        private int _featureLevel;
        private bool _disposed;
        private readonly StringBuilder _diagnostics = new();

        public string? Warning { get; private set; }
        public bool Occluded { get; private set; }
        public string Diagnostics => _diagnostics.ToString().TrimEnd();
        public string SwapChainDescription { get; private set; } = "unavailable";

        public void Create(IntPtr hwnd, int width, int height, int gpuLoadPasses)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Invalid swap-chain size.");
            SetSize(width, height);

            var description = CreateSwapChainDescription(width, height);
            var contractErrors = Validate(description);
            if (contractErrors.Count > 0)
                throw new ArgumentException("Invalid swap-chain contract: " + string.Join("; ", contractErrors));
            Note($"requestedSwapChain={Describe(description)}");
            Note($"window=hwnd=0x{hwnd.ToInt64():X} client={width}x{height}");

            int[] levels = [FeatureLevel11_1, FeatureLevel11_0, FeatureLevel10_1, FeatureLevel10_0];
            int result;
            string driver;
            fixed (int* featureLevels = levels)
            {
                result = D3D11CreateDevice(IntPtr.Zero, DriverHardware, IntPtr.Zero, CreateBgraSupport,
                    (IntPtr)featureLevels, (uint)levels.Length, SdkVersion, out IntPtr device, out int level,
                    out IntPtr context);
                driver = "hardware";
                if (result < 0)
                {
                    Warning = $"Hardware device creation failed ({FormatHResult(result)}); using WARP software rendering.";
                    Note("deviceCreation=hardware " + FormatHResult(result));
                    result = D3D11CreateDevice(IntPtr.Zero, DriverWarp, IntPtr.Zero, CreateBgraSupport,
                        (IntPtr)featureLevels, (uint)levels.Length, SdkVersion, out device, out level, out context);
                    driver = "warp";
                }
                if (result < 0) throw Failure("D3D11CreateDevice", result);
                _device = (void*)device;
                _context = (void*)context;
                _featureLevel = level;
            }
            Note($"device={driver} featureLevel={FeatureLevelName(_featureLevel)} (0x{_featureLevel:X})");
            NoteAdapter();

            int factoryResult = CreateDXGIFactory2(0, IidIdxgiFactory2, out IntPtr factory);
            if (factoryResult < 0) throw Failure("CreateDXGIFactory2", factoryResult);
            try
            {
                void* swapChain;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, IntPtr, DxgiSwapChainDescription1*, void*, void*, void**, int>)
                    Slot((void*)factory, Vtbl.FactoryCreateSwapChainForHwnd))
                    ((void*)factory, _device, hwnd, &description, null, null, &swapChain);
                if (hr < 0)
                    throw Failure("IDXGIFactory2::CreateSwapChainForHwnd", hr);
                _swapChain = swapChain;
            }
            finally { Release((void*)factory); }

            var actual = new DxgiSwapChainDescription1();
            int descResult = ((delegate* unmanaged[Stdcall]<void*, DxgiSwapChainDescription1*, int>)
                Slot(_swapChain, Vtbl.SwapChain1GetDesc1))(_swapChain, &actual);
            if (descResult < 0)
            {
                Note("GetDesc1 failed; continuing with the requested descriptor.");
                actual = description;
            }
            SwapChainDescription = Describe(actual);
            Note("actualSwapChain=" + SwapChainDescription);
            var actualErrors = Validate(actual);
            if (actualErrors.Count > 0)
                throw Failure("swap-chain contract verification", unchecked((int)0x80004005), string.Join("; ", actualErrors));

            Guid swapChain3 = IidSwapChain3;
            void* swapChain3Pointer;
            int swapResult = QueryInterface(_swapChain, &swapChain3, &swapChain3Pointer);
            if (swapResult >= 0)
            {
                _swapChain3 = swapChain3Pointer;
                uint current = ((delegate* unmanaged[Stdcall]<void*, uint>)
                    Slot(_swapChain3, Vtbl.SwapChain3GetCurrentBackBufferIndex))(_swapChain3);
                Note($"currentBackBufferIndex={current} (diagnostic only; D3D11 binds buffer 0)");
                if (current >= actual.BufferCount)
                    Note($"warning=current back-buffer index {current} is outside the {actual.BufferCount}-buffer chain");
            }
            else
            {
                Note("currentBackBufferIndex=unavailable (IDXGISwapChain3 not exposed; buffer 0 remains writable)");
            }

            _backBufferRtv = CreateRenderTargetView(GetBackBuffer(0, "back buffer 0"), "CreateRenderTargetView(buffer 0)");

            var bufferDesc = new BufferDesc
            {
                ByteWidth = 16, Usage = 0, BindFlags = BindConstantBuffer,
                CPUAccessFlags = 0, MiscFlags = 0, StructureByteStride = 0
            };
            void* constants;
            int cbResult = ((delegate* unmanaged[Stdcall]<void*, BufferDesc*, void*, void**, int>)
                Slot(_device, Vtbl.DeviceCreateBuffer))(_device, &bufferDesc, null, &constants);
            if (cbResult < 0) throw Failure("ID3D11Device::CreateBuffer(constant)", cbResult);
            _constants = constants;

            string vertexProfile = _featureLevel >= FeatureLevel11_0 ? "vs_5_0" : "vs_4_0";
            string pixelProfile = _featureLevel >= FeatureLevel11_0 ? "ps_5_0" : "ps_4_0";
            nint vs = Compile("VSMain", vertexProfile, out uint vsLength);
            try
            {
                void* shader;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, nuint, void*, void**, int>)
                    Slot(_device, Vtbl.DeviceCreateVertexShader))(_device, (void*)vs, vsLength, null, &shader);
                if (hr < 0) throw Failure($"ID3D11Device::CreateVertexShader({vertexProfile})", hr);
                _vertexShader = shader;
            }
            finally { Marshal.FreeHGlobal(vs); }

            nint ps = Compile("PSMain", pixelProfile, out uint psLength);
            try
            {
                void* shader;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, nuint, void*, void**, int>)
                    Slot(_device, Vtbl.DeviceCreatePixelShader))(_device, (void*)ps, psLength, null, &shader);
                if (hr < 0) throw Failure($"ID3D11Device::CreatePixelShader({pixelProfile})", hr);
                _pixelShader = shader;
            }
            finally { Marshal.FreeHGlobal(ps); }

            Note($"shaderProfiles={vertexProfile}/{pixelProfile}");

            if (gpuLoadPasses > 0)
            {
                try { CreateOffscreenLoad(gpuLoadPasses); }
                catch (Exception ex)
                {
                    Warning = (Warning is null ? "" : Warning + " ") + $"GPU load target unavailable ({ex.Message}); continuing without it.";
                    _gpuLoadPasses = 0;
                }
            }
        }

        private void NoteAdapter()
        {
            Guid dxgiDevice = IidDxgiDevice;
            void* deviceInterface;
            int hr = QueryInterface(_device, &dxgiDevice, &deviceInterface);
            if (hr < 0)
            {
                Note("adapter=unavailable (IDXGIDevice query failed: " + FormatHResult(hr) + ")");
                return;
            }
            void* adapter = null;
            try
            {
                hr = ((delegate* unmanaged[Stdcall]<void*, void**, int>)Slot(deviceInterface, Vtbl.DeviceGetAdapter))
                    (deviceInterface, &adapter);
                if (hr < 0 || adapter is null)
                {
                    Note("adapter=unavailable (IDXGIDevice::GetAdapter failed: " + FormatHResult(hr) + ")");
                    return;
                }
                var desc = new DxgiAdapterDescription();
                hr = ((delegate* unmanaged[Stdcall]<void*, DxgiAdapterDescription*, int>)
                    Slot(adapter, Vtbl.AdapterGetDesc))(adapter, &desc);
                if (hr < 0)
                {
                    Note("adapter=unavailable (IDXGIAdapter::GetDesc failed: " + FormatHResult(hr) + ")");
                    return;
                }
                string name = new string(desc.Description).TrimEnd('\0');
                Note($"adapter=\"{name}\" vendor=0x{desc.VendorId:X4} device=0x{desc.DeviceId:X4} " +
                    $"dedicatedVideoMiB={desc.DedicatedVideoMemory / (1024 * 1024)} flags=0x{desc.Flags:X}");
            }
            finally
            {
                if (adapter is not null) Release(adapter);
                Release(deviceInterface);
            }
        }

        private void* GetBackBuffer(uint index, string label)
        {
            Guid texture2D = IidTexture2D;
            void* buffer;
            int hr = GetBuffer(_swapChain, index, &texture2D, &buffer);
            if (hr < 0) throw Failure($"IDXGISwapChain::GetBuffer({index}, {label})", hr);
            return buffer;
        }

        private void* CreateRenderTargetView(void* resource, string operation)
        {
            void* view;
            int hr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)
                Slot(_device, Vtbl.DeviceCreateRenderTargetView))(_device, resource, null, &view);
            Release(resource);
            if (hr < 0) throw Failure(operation, hr);
            return view;
        }

        private void CreateOffscreenLoad(int passes)
        {
            var desc = new Texture2DDesc
            {
                Width = 3840, Height = 2160, MipLevels = 1, ArraySize = 1, Format = FormatRgba8Unorm,
                SampleDesc = new DxgiSampleDescription { Count = 1, Quality = 0 },
                Usage = 0, BindFlags = BindRenderTarget, CPUAccessFlags = 0, MiscFlags = 0
            };
            void* texture;
            int hr = ((delegate* unmanaged[Stdcall]<void*, Texture2DDesc*, void*, void**, int>)
                Slot(_device, Vtbl.DeviceCreateTexture2D))(_device, &desc, null, &texture);
            if (hr < 0) throw Failure("ID3D11Device::CreateTexture2D(load)", hr);
            _offscreenRtv = CreateRenderTargetView(texture, "CreateRenderTargetView(load)");
            _gpuLoadPasses = passes;
        }

        private static nint Compile(string entry, string target, out uint length)
        {
            byte[] source = Encoding.ASCII.GetBytes(ShaderSource);
            int hr = D3DCompile(source, (UIntPtr)source.Length, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                entry, target, 0, 0, out IntPtr code, out IntPtr errors);
            if (hr >= 0)
            {
                length = ((delegate* unmanaged[Stdcall]<void*, uint>)Slot((void*)code, 4))((void*)code);
                nint copy = Marshal.AllocHGlobal((int)length);
                Buffer.MemoryCopy(((delegate* unmanaged[Stdcall]<void*, void*>)Slot((void*)code, 3))((void*)code),
                    (void*)copy, length, length);
                Release((void*)code);
                return copy;
            }
            string message = errors == IntPtr.Zero ? "" : ReadBlob((void*)errors);
            if (errors != IntPtr.Zero) Release((void*)errors);
            throw new InvalidOperationException($"D3DCompile {entry} ({target}) failed: {FormatHResult(hr)}: {message}");
        }

        private static string ReadBlob(void* blob)
        {
            uint length = ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(blob, 4))(blob);
            void* data = ((delegate* unmanaged[Stdcall]<void*, void*>)Slot(blob, 3))(blob);
            return length == 0 ? "" : Marshal.PtrToStringAnsi((IntPtr)data, (int)length) ?? "";
        }

        /// <summary>
        /// Submits one frame. The render-target view for buffer 0 is re-bound every
        /// frame, satisfying the flip-model rule that the back buffer must be
        /// re-bound after Present. Throws only on a negative present/device result.
        /// </summary>
        public void Render(double seconds)
        {
            float* frame = stackalloc float[4];
            frame[0] = (float)seconds;
            frame[1] = frame[2] = frame[3] = 0;
            ((delegate* unmanaged[Stdcall]<void*, void*, uint, void*, void*, uint, uint, void>)
                Slot(_context, Vtbl.ContextUpdateSubresource))
                (_context, _constants, 0, null, frame, 0, 0);

            if (_gpuLoadPasses > 0 && _offscreenRtv != null)
            {
                float* color = stackalloc float[4];
                for (int i = 0; i < _gpuLoadPasses; i++)
                {
                    color[0] = (float)((i + 1) * 0.07 % 1.0);
                    color[1] = (float)((i + 2) * 0.11 % 1.0);
                    color[2] = (float)((i + 3) * 0.13 % 1.0);
                    color[3] = 1;
                    ((delegate* unmanaged[Stdcall]<void*, void*, float*, void>)Slot(_context, Vtbl.ContextClearRenderTargetView))
                        (_context, _offscreenRtv, color);
                }
            }

            void* rtv = _backBufferRtv;
            ((delegate* unmanaged[Stdcall]<void*, uint, void**, void*, void>)Slot(_context, Vtbl.ContextOMSetRenderTargets))
                (_context, 1, &rtv, null);
            var viewport = new Viewport { X = 0, Y = 0, Width = SwapWidth, Height = SwapHeight, MinDepth = 0, MaxDepth = 1 };
            ((delegate* unmanaged[Stdcall]<void*, uint, Viewport*, void>)Slot(_context, Vtbl.ContextRSSetViewports))
                (_context, 1, &viewport);
            ((delegate* unmanaged[Stdcall]<void*, void*, void*, uint, void>)Slot(_context, Vtbl.ContextVSSetShader))
                (_context, _vertexShader, null, 0);
            ((delegate* unmanaged[Stdcall]<void*, void*, void*, uint, void>)Slot(_context, Vtbl.ContextPSSetShader))
                (_context, _pixelShader, null, 0);
            void* constants = _constants;
            ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Slot(_context, Vtbl.ContextPSSetConstantBuffers))
                (_context, 0, 1, &constants);
            // No input layout is needed for an SV_VertexID-only shader, but the
            // primitive topology must be explicit (D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST).
            ((delegate* unmanaged[Stdcall]<void*, uint, void>)Slot(_context, Vtbl.ContextIASetPrimitiveTopology))(_context, 4);

            float* clear = stackalloc float[4];
            clear[0] = 0.02f; clear[1] = 0.02f; clear[2] = 0.03f; clear[3] = 1;
            ((delegate* unmanaged[Stdcall]<void*, void*, float*, void>)Slot(_context, Vtbl.ContextClearRenderTargetView))
                (_context, rtv, clear);
            ((delegate* unmanaged[Stdcall]<void*, uint, uint, void>)Slot(_context, Vtbl.ContextDraw))(_context, 3, 0);
            // A full-screen triangle covers all three vertices of TRIANGLELIST.

            int hr = ((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)Slot(_swapChain, Vtbl.SwapChainPresent))
                (_swapChain, 0, 0);
            if (hr == StatusOccluded) { Occluded = true; return; }
            if (hr < 0) throw Failure("IDXGISwapChain::Present", hr);
            Occluded = false;
        }

        public int SwapWidth { get; private set; }
        public int SwapHeight { get; private set; }

        public void SetSize(int width, int height) { SwapWidth = width; SwapHeight = height; }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_offscreenRtv != null) Release(_offscreenRtv);
            if (_backBufferRtv != null) Release(_backBufferRtv);
            if (_constants != null) Release(_constants);
            if (_pixelShader != null) Release(_pixelShader);
            if (_vertexShader != null) Release(_vertexShader);
            if (_swapChain3 != null) Release(_swapChain3);
            if (_swapChain != null) Release(_swapChain);
            if (_context != null) Release(_context);
            if (_device != null) Release(_device);
        }

        private void Note(string message) => _diagnostics.AppendLine(message);

        private InvalidOperationException Failure(string operation, int result, string? detail = null)
        {
            string suffix = detail is null ? "" : " (" + detail + ")";
            return new InvalidOperationException(
                $"{operation} failed: {FormatHResult(result)}{suffix}.{Environment.NewLine}" +
                "D3D diagnostics:" + Environment.NewLine + Diagnostics);
        }

        private static void* Slot(void* obj, int index) => ((void**)(*(void***)obj))[index];

        private static int QueryInterface(void* obj, Guid* iid, void** result) =>
            ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(obj, 0))(obj, iid, result);

        private static int GetBuffer(void* swapChain, uint index, Guid* iid, void** surface) =>
            ((delegate* unmanaged[Stdcall]<void*, uint, Guid*, void**, int>)Slot(swapChain, Vtbl.SwapChainGetBuffer))
                (swapChain, index, iid, surface);

        private static void Release(void* obj)
        {
            if (obj != null)
                ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, 2))(obj);
        }
    }
}

using System.Runtime.InteropServices;

namespace PresentationWorkload;

// Minimal D3D11 flip-model renderer used only by this controlled workload.
// Manual vtable dispatch keeps the ABI visible; no third-party package or shader file is required.
internal static unsafe class D3D
{
    internal const int DriverHardware = 1;
    internal const int DriverWarp = 5;
    internal const uint SdkVersion = 7;
    internal const uint CreateBgraSupport = 0x20;
    private const uint FormatBgra8 = 28;
    private const uint UsageRenderTarget = 0x20;
    private const uint SwapEffectFlipDiscard = 4;
    private const uint ScalingStretch = 1;
    private const uint BindConstantBuffer = 4;
    private const uint BindRenderTarget = 0x20;
    private const int StatusOccluded = 0x087A0001;

    private static readonly Guid IidIdxgiFactory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0");
    private static readonly Guid IidSwapChain3 = new("94d99bdb-f1f8-4ab0-b236-7da0170edab1");
    private static readonly Guid IidTexture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");
    private const int BufferCount = 3;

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
    internal struct SampleDesc { public uint Count, Quality; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SwapChainDesc1
    {
        public uint Width, Height, Format, Stereo;
        public SampleDesc SampleDesc;
        public uint BufferUsage, BufferCount, Scaling, SwapEffect, AlphaMode, Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct Texture2DDesc
    {
        public uint Width, Height, MipLevels, ArraySize, Format;
        public SampleDesc SampleDesc;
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
        // Flip-model buffers rotate, so each buffer owns its render-target view.
        private readonly IntPtr[] _renderTargets = new IntPtr[BufferCount];
        private int _gpuLoadPasses;
        private bool _disposed;

        public string? Warning { get; private set; }
        public bool Occluded { get; private set; }

        public void Create(IntPtr hwnd, int width, int height, int gpuLoadPasses)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Invalid swap-chain size.");
            SetSize(width, height);
            int[] levels = [0xB100, 0xB000, 0xA100, 0xA000];
            int result;
            fixed (int* featureLevels = levels)
            {
                result = D3D11CreateDevice(IntPtr.Zero, DriverHardware, IntPtr.Zero, CreateBgraSupport,
                    (IntPtr)featureLevels, (uint)levels.Length, SdkVersion, out IntPtr device, out int level,
                    out IntPtr context);
                if (result < 0)
                {
                    Warning = $"Hardware device creation failed (0x{result:X8}); using WARP software rendering.";
                    result = D3D11CreateDevice(IntPtr.Zero, DriverWarp, IntPtr.Zero, CreateBgraSupport,
                        (IntPtr)featureLevels, (uint)levels.Length, SdkVersion, out device, out level, out context);
                }
                if (result < 0) throw new InvalidOperationException($"D3D11CreateDevice failed (0x{result:X8}).");
                _device = (void*)device;
                _context = (void*)context;
            }

            int factoryResult = CreateDXGIFactory2(0, IidIdxgiFactory2, out IntPtr factory);
            if (factoryResult < 0) throw new InvalidOperationException($"CreateDXGIFactory2 failed (0x{factoryResult:X8}).");
            try
            {
                var desc = new SwapChainDesc1
                {
                    Width = (uint)width, Height = (uint)height, Format = FormatBgra8, Stereo = 0,
                    SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
                    BufferUsage = UsageRenderTarget, BufferCount = BufferCount, Scaling = ScalingStretch,
                    SwapEffect = SwapEffectFlipDiscard, AlphaMode = 0, Flags = 0
                };
                void* swapChain;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, IntPtr, SwapChainDesc1*, void*, void*, void**, int>)
                    Slot((void*)factory, 15))((void*)factory, _device, hwnd, &desc, null, null, &swapChain);
                if (hr < 0) throw new InvalidOperationException($"CreateSwapChainForHwnd failed (0x{hr:X8}).");
                _swapChain = swapChain;
            }
            finally { Release((void*)factory); }

            Guid swapChain3 = IidSwapChain3;
            void* swapChain3Pointer;
            int swapResult = QueryInterface(_swapChain, &swapChain3, &swapChain3Pointer);
            if (swapResult < 0)
                throw new InvalidOperationException($"IDXGISwapChain3 is required for flip-model buffer rotation (0x{swapResult:X8}).");
            _swapChain3 = swapChain3Pointer;
            Guid texture2D = IidTexture2D;
            for (int buffer = 0; buffer < BufferCount; buffer++)
            {
                void* backBuffer;
                int bufferResult = GetBuffer(_swapChain, (uint)buffer, &texture2D, &backBuffer);
                if (bufferResult < 0) throw new InvalidOperationException($"IDXGISwapChain.GetBuffer({buffer}) failed (0x{bufferResult:X8}).");
                try
                {
                    void* rtv;
                    int hr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)Slot(_device, 9))
                        (_device, backBuffer, null, &rtv);
                    if (hr < 0) throw new InvalidOperationException($"CreateRenderTargetView({buffer}) failed (0x{hr:X8}).");
                    _renderTargets[buffer] = (IntPtr)rtv;
                }
                finally { Release(backBuffer); }
            }

            var bufferDesc = new BufferDesc
            {
                ByteWidth = 16, Usage = 0, BindFlags = BindConstantBuffer,
                CPUAccessFlags = 0, MiscFlags = 0, StructureByteStride = 0
            };
            void* constants;
            int cbResult = ((delegate* unmanaged[Stdcall]<void*, BufferDesc*, void*, void**, int>)Slot(_device, 3))
                (_device, &bufferDesc, null, &constants);
            if (cbResult < 0) throw new InvalidOperationException($"CreateBuffer(constant) failed (0x{cbResult:X8}).");
            _constants = constants;

            nint vs = Compile("VSMain", "vs_5_0", out uint vsLength);
            try
            {
                void* shader;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, nuint, void*, void**, int>)Slot(_device, 12))
                    (_device, (void*)vs, vsLength, null, &shader);
                if (hr < 0) throw new InvalidOperationException($"CreateVertexShader failed (0x{hr:X8}).");
                _vertexShader = shader;
            }
            finally { Marshal.FreeHGlobal(vs); }

            nint ps = Compile("PSMain", "ps_5_0", out uint psLength);
            try
            {
                void* shader;
                int hr = ((delegate* unmanaged[Stdcall]<void*, void*, nuint, void*, void**, int>)Slot(_device, 15))
                    (_device, (void*)ps, psLength, null, &shader);
                if (hr < 0) throw new InvalidOperationException($"CreatePixelShader failed (0x{hr:X8}).");
                _pixelShader = shader;
            }
            finally { Marshal.FreeHGlobal(ps); }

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

        private void CreateOffscreenLoad(int passes)
        {
            var desc = new Texture2DDesc
            {
                Width = 3840, Height = 2160, MipLevels = 1, ArraySize = 1, Format = FormatBgra8,
                SampleDesc = new SampleDesc { Count = 1, Quality = 0 },
                Usage = 0, BindFlags = BindRenderTarget, CPUAccessFlags = 0, MiscFlags = 0
            };
            void* texture;
            int hr = ((delegate* unmanaged[Stdcall]<void*, Texture2DDesc*, void*, void**, int>)Slot(_device, 5))
                (_device, &desc, null, &texture);
            if (hr < 0) throw new InvalidOperationException($"CreateTexture2D(load) 0x{hr:X8}");
            try
            {
                void* rtv;
                hr = ((delegate* unmanaged[Stdcall]<void*, void*, void*, void**, int>)Slot(_device, 9))
                    (_device, texture, null, &rtv);
                if (hr < 0) throw new InvalidOperationException($"CreateRenderTargetView(load) 0x{hr:X8}");
                _offscreenRtv = rtv;
            }
            finally { Release(texture); }
            _gpuLoadPasses = passes;
        }

        private static nint Compile(string entry, string target, out uint length)
        {
            byte[] source = System.Text.Encoding.ASCII.GetBytes(ShaderSource);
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
            throw new InvalidOperationException($"D3DCompile {entry} failed (0x{hr:X8}): {message}");
        }

        private static string ReadBlob(void* blob)
        {
            uint length = ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(blob, 4))(blob);
            void* data = ((delegate* unmanaged[Stdcall]<void*, void*>)Slot(blob, 3))(blob);
            return length == 0 ? "" : Marshal.PtrToStringAnsi((IntPtr)data, (int)length) ?? "";
        }

        /// <summary>Submits one frame. Throws only on a negative present/device result.</summary>
        public void Render(double seconds)
        {
            float* frame = stackalloc float[4];
            frame[0] = (float)seconds;
            frame[1] = frame[2] = frame[3] = 0;
            ((delegate* unmanaged[Stdcall]<void*, void*, uint, void*, void*, uint, uint, void>)
                Slot(_context, 44))(_context, _constants, 0, null, frame, 0, 0);

            if (_gpuLoadPasses > 0 && _offscreenRtv != null)
            {
                float* color = stackalloc float[4];
                for (int i = 0; i < _gpuLoadPasses; i++)
                {
                    color[0] = (float)((i + 1) * 0.07 % 1.0);
                    color[1] = (float)((i + 2) * 0.11 % 1.0);
                    color[2] = (float)((i + 3) * 0.13 % 1.0);
                    color[3] = 1;
                    ((delegate* unmanaged[Stdcall]<void*, void*, float*, void>)Slot(_context, 46))
                        (_context, _offscreenRtv, color);
                }
            }

            uint backBufferIndex = ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(_swapChain3, 25))(_swapChain3);
            if (backBufferIndex >= BufferCount) throw new InvalidOperationException($"Invalid back-buffer index {backBufferIndex}.");
            void* rtv = (void*)_renderTargets[backBufferIndex];
            ((delegate* unmanaged[Stdcall]<void*, uint, void**, void*, void>)Slot(_context, 29))
                (_context, 1, &rtv, null);
            var viewport = new Viewport { X = 0, Y = 0, Width = SwapWidth, Height = SwapHeight, MinDepth = 0, MaxDepth = 1 };
            ((delegate* unmanaged[Stdcall]<void*, uint, Viewport*, void>)Slot(_context, 40))
                (_context, 1, &viewport);
            ((delegate* unmanaged[Stdcall]<void*, void*, void*, uint, void>)Slot(_context, 7))
                (_context, _vertexShader, null, 0);
            ((delegate* unmanaged[Stdcall]<void*, void*, void*, uint, void>)Slot(_context, 5))
                (_context, _pixelShader, null, 0);
            void* constants = _constants;
            ((delegate* unmanaged[Stdcall]<void*, uint, uint, void**, void>)Slot(_context, 12))
                (_context, 0, 1, &constants);
            // No input layout is needed for an SV_VertexID-only shader, but the
            // primitive topology must be explicit (D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST).
            ((delegate* unmanaged[Stdcall]<void*, uint, void>)Slot(_context, 20))(_context, 4);

            float* clear = stackalloc float[4];
            clear[0] = 0.02f; clear[1] = 0.02f; clear[2] = 0.03f; clear[3] = 1;
            ((delegate* unmanaged[Stdcall]<void*, void*, float*, void>)Slot(_context, 46))
                (_context, rtv, clear);
            ((delegate* unmanaged[Stdcall]<void*, uint, uint, void>)Slot(_context, 9))(_context, 3, 0);

            int hr = ((delegate* unmanaged[Stdcall]<void*, uint, uint, int>)Slot(_swapChain, 8))(_swapChain, 0, 0);
            if (hr == StatusOccluded) { Occluded = true; return; }
            if (hr < 0) throw new InvalidOperationException($"Present failed (0x{hr:X8}).");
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
            if (_constants != null) Release(_constants);
            if (_pixelShader != null) Release(_pixelShader);
            if (_vertexShader != null) Release(_vertexShader);
            foreach (IntPtr target in _renderTargets)
                if (target != IntPtr.Zero) Release((void*)target);
            if (_swapChain3 != null) Release(_swapChain3);
            if (_swapChain != null) Release(_swapChain);
            if (_context != null) Release(_context);
            if (_device != null) Release(_device);
        }

        private static void* Slot(void* obj, int index) => ((void**)(*(void***)obj))[index];

        private static int QueryInterface(void* obj, Guid* iid, void** result) =>
            ((delegate* unmanaged[Stdcall]<void*, Guid*, void**, int>)Slot(obj, 0))(obj, iid, result);

        private static int GetBuffer(void* swapChain, uint index, Guid* iid, void** surface) =>
            ((delegate* unmanaged[Stdcall]<void*, uint, Guid*, void**, int>)Slot(swapChain, 9))(swapChain, index, iid, surface);

        private static void Release(void* obj)
        {
            if (obj != null)
                ((delegate* unmanaged[Stdcall]<void*, uint>)Slot(obj, 2))(obj);
        }
    }
}

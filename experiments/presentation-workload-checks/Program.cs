using PresentationWorkload;
using System.Runtime.InteropServices;

// Portable validation of workload timeline configs. D3D presentation itself is
// Windows-only and is not exercised here.

int passed = 0;
void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
    passed++;
}

string configs = LocateConfigs();
foreach (string path in Directory.GetFiles(configs, "*.json").OrderBy(p => p, StringComparer.Ordinal))
{
    var timeline = TimelineLoader.Load(path);
    TimelineLoader.Validate(timeline);
    Check(timeline.Segments.Count > 0, $"{path}: no segments");
    Check(timeline.TotalSeconds > 0, $"{path}: no duration");
    Check(timeline.Segments.All(s => s.Seconds > 0), $"{path}: non-positive duration");
    Check(timeline.Segments.All(s => s.Fps is >= 0 and <= 1000), $"{path}: FPS out of range");
    Check(timeline.Segments.Where(s => s.Marker is not null).All(s => s.ThresholdFps is > 0), $"{path}: marker without threshold");
    Console.WriteLine($"  {Path.GetFileName(path),-24} {timeline.Segments.Count,2} segments, " +
        $"{timeline.TotalSeconds,7:0.###} s");
}

var drop = TimelineLoader.Load(Path.Combine(configs, "drop-recovery.json"));
var down = drop.Segments.Single(s => s.Marker == "below");
var up = drop.Segments.Single(s => s.Marker == "above");
Check(down.Fps < down.ThresholdFps, "drop marker must describe a downward rate");
Check(up.Fps > up.ThresholdFps, "recovery marker must describe an upward rate");
Check(drop.Segments.Any(s => s.Paused), "drop-recovery config needs a complete pause");
Check(drop.Segments.Any(s => !s.Paused && s.Seconds < 1 && s.Fps < 10), "drop-recovery config needs a short dip");

var ladder = TimelineLoader.Load(Path.Combine(configs, "fps-ladder.json"));
Check(ladder.Segments.Select(s => s.Fps).SequenceEqual(new double[] { 30, 60, 120, 240 }), "fps ladder rates changed");
Check(ladder.Segments.All(s => s.Marker is null), "a pure rate ladder must not emit transition markers");

var baseline = TimelineLoader.Load(Path.Combine(configs, "session-baseline.json"));
Check(baseline.Segments.Count == 1 && baseline.TotalSeconds == 60, "baseline config changed");

var longRun = TimelineLoader.Load(Path.Combine(configs, "long-run-60fps.json"));
Check(longRun.TotalSeconds == 600, "long-run config changed");

var constant = TimelineLoader.Constant(120, 5);
TimelineLoader.Validate(constant);
Check(constant.TotalSeconds == 5 && constant.Segments[0].Fps == 120, "constant timeline invalid");

string temp = Path.Combine(Path.GetTempPath(), "openls-timeline-checks-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
try
{
    void Rejects(string json, string message)
    {
        string file = Path.Combine(temp, Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(file, json);
        try
        {
            var timeline = TimelineLoader.Load(file);
            TimelineLoader.Validate(timeline);
        }
        catch (ArgumentException) { passed++; return; }
        throw new Exception("Invalid config accepted: " + message);
    }

    Rejects("{\"segments\":[]}", "empty segments");
    Rejects("{\"segments\":[{\"seconds\":0,\"fps\":60}]}", "zero duration");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":1001}]}", "fps above range");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":-1}]}", "negative fps");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"sideways\",\"thresholdFps\":45}]}", "unknown marker");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"below\"}]}", "marker without threshold");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":60,\"marker\":\"below\",\"thresholdFps\":0}]}", "zero threshold");
    Rejects("{\"segments\":[{\"seconds\":1,\"fps\":0,\"marker\":\"below\",\"thresholdFps\":45}]}", "paused segment with marker");
    Rejects("{\"segments\":[{\"seconds\":90000,\"fps\":60}]}", "duration above range");
}
finally { Directory.Delete(temp, recursive: true); }

// ---- DXGI/D3D11 contract regressions (pure, no graphics call) ----
var desc = D3DContract.CreateSwapChainDescription(1280, 720);
Check(D3DContract.Validate(desc).Count == 0, "default swap-chain descriptor must be valid");
Check(desc.BufferCount == 2, "flip chain must request two buffers");
Check(desc.SwapEffect == D3DContract.SwapEffectFlipDiscard, "swap effect must be FLIP_DISCARD");
Check(desc.Format == D3DContract.FormatRgba8Unorm, "format must be a documented flip-model format");
Check(desc.BufferUsage == D3DContract.UsageRenderTargetOutput, "buffer usage must be render-target output");
Check(desc.SampleDesc.Count == 1 && desc.SampleDesc.Quality == 0, "flip model must be single-sampled");
Check(desc.Scaling == D3DContract.ScalingStretch, "scaling must be STRETCH");
Check(D3DContract.WritableBufferIndex(D3DContract.SwapEffectFlipDiscard) == 0,
    "FLIP_DISCARD exposes only buffer 0 for render-target access");
Check(D3DContract.WritableBufferIndex(D3DContract.SwapEffectFlipSequential) == 0,
    "FLIP_SEQUENTIAL exposes only buffer 0 for render-target access");
Check(Marshal.SizeOf<D3DContract.DxgiSwapChainDescription1>() == 48, "DXGI_SWAP_CHAIN_DESC1 must be 48 bytes");
Check(Marshal.OffsetOf<D3DContract.DxgiSwapChainDescription1>(nameof(D3DContract.DxgiSwapChainDescription1.BufferCount)) == 28,
    "BufferCount must be at offset 28");
Check(Marshal.OffsetOf<D3DContract.DxgiSwapChainDescription1>(nameof(D3DContract.DxgiSwapChainDescription1.SampleDesc)) == 16,
    "SampleDesc must be at offset 16");
if (Environment.Is64BitProcess)
    Check(Marshal.SizeOf<D3DContract.DxgiAdapterDescription>() == 312, "DXGI_ADAPTER_DESC must be 312 bytes on x64");

void RejectsDescriptor(D3DContract.DxgiSwapChainDescription1 candidate, string message)
{
    Check(D3DContract.Validate(candidate).Count > 0, "invalid descriptor accepted: " + message);
}
var invalid = desc; invalid.BufferCount = 1; RejectsDescriptor(invalid, "one-buffer flip chain");
invalid = desc; invalid.BufferCount = 17; RejectsDescriptor(invalid, "buffer count above the DXGI maximum");
invalid = desc; invalid.SwapEffect = 0; RejectsDescriptor(invalid, "bitblt swap effect");
invalid = desc; invalid.SampleDesc.Count = 2; RejectsDescriptor(invalid, "multisampled flip chain");
invalid = desc; invalid.BufferUsage = 0; RejectsDescriptor(invalid, "missing render-target usage");
invalid = desc; invalid.Width = 0; RejectsDescriptor(invalid, "zero width");
invalid = desc; invalid.Height = 0; RejectsDescriptor(invalid, "zero height");
invalid = desc; invalid.Stereo = 1; RejectsDescriptor(invalid, "stereo chain");
var bgra = desc;
bgra.Format = D3DContract.FormatBgra8Unorm;
Check(D3DContract.Validate(bgra).Count == 0, "BGRA8 flip descriptor must be valid");

Check(D3DContract.FormatName(D3DContract.FormatRgba8Unorm) == "R8G8B8A8_UNORM", "format name");
Check(D3DContract.SwapEffectName(4) == "FLIP_DISCARD", "swap-effect name");
Check(D3DContract.ScalingName(0) == "STRETCH", "scaling name");
Check(D3DContract.FeatureLevelName(D3DContract.FeatureLevel11_1) == "11_1", "feature level 11_1 name");
Check(D3DContract.FeatureLevelName(D3DContract.FeatureLevel10_0) == "10_0", "feature level 10_0 name");
Check(D3DContract.HResultName(unchecked((int)0x887A0001)) == "DXGI_ERROR_INVALID_CALL", "INVALID_CALL name");
Check(D3DContract.HResultName(unchecked((int)0x887A0005)) == "DXGI_ERROR_DEVICE_REMOVED", "DEVICE_REMOVED name");
Check(D3DContract.HResultName(unchecked((int)0x80070057)) == "E_INVALIDARG", "E_INVALIDARG name");
Check(D3DContract.HResultName(1) == "0x00000001", "unknown HRESULT format");
Check(D3DContract.FormatHResult(unchecked((int)0x887A0001)).Contains("0x887A0001"), "formatted HRESULT includes the code");
Check(D3DContract.Describe(desc).Contains("FLIP_DISCARD") && D3DContract.Describe(desc).Contains("bufferCount=2"),
    "descriptor description carries the contract");

// Verified vtable slots: a wrong index silently calls another method.
Check(D3DContract.Vtbl.SwapChainPresent == 8, "IDXGISwapChain::Present slot");
Check(D3DContract.Vtbl.SwapChainGetBuffer == 9, "IDXGISwapChain::GetBuffer slot");
Check(D3DContract.Vtbl.SwapChain1GetDesc1 == 18, "IDXGISwapChain1::GetDesc1 slot");
Check(D3DContract.Vtbl.SwapChain3GetCurrentBackBufferIndex == 36, "IDXGISwapChain3::GetCurrentBackBufferIndex slot");
Check(D3DContract.Vtbl.FactoryCreateSwapChainForHwnd == 15, "IDXGIFactory2::CreateSwapChainForHwnd slot");
Check(D3DContract.Vtbl.DeviceCreateBuffer == 3, "ID3D11Device::CreateBuffer slot");
Check(D3DContract.Vtbl.DeviceCreateTexture2D == 5, "ID3D11Device::CreateTexture2D slot");
Check(D3DContract.Vtbl.DeviceCreateRenderTargetView == 9, "ID3D11Device::CreateRenderTargetView slot");
Check(D3DContract.Vtbl.DeviceCreateVertexShader == 12, "ID3D11Device::CreateVertexShader slot");
Check(D3DContract.Vtbl.DeviceCreatePixelShader == 15, "ID3D11Device::CreatePixelShader slot");
Check(D3DContract.Vtbl.ContextVSSetShader == 11, "ID3D11DeviceContext::VSSetShader slot");
Check(D3DContract.Vtbl.ContextPSSetShader == 9, "ID3D11DeviceContext::PSSetShader slot");
Check(D3DContract.Vtbl.ContextPSSetConstantBuffers == 16, "ID3D11DeviceContext::PSSetConstantBuffers slot");
Check(D3DContract.Vtbl.ContextIASetPrimitiveTopology == 24, "ID3D11DeviceContext::IASetPrimitiveTopology slot");
Check(D3DContract.Vtbl.ContextOMSetRenderTargets == 33, "ID3D11DeviceContext::OMSetRenderTargets slot");
Check(D3DContract.Vtbl.ContextRSSetViewports == 44, "ID3D11DeviceContext::RSSetViewports slot");
Check(D3DContract.Vtbl.ContextUpdateSubresource == 48, "ID3D11DeviceContext::UpdateSubresource slot");
Check(D3DContract.Vtbl.ContextDraw == 13, "ID3D11DeviceContext::Draw slot");
Check(D3DContract.Vtbl.ContextClearRenderTargetView == 50, "ID3D11DeviceContext::ClearRenderTargetView slot");
Check(D3DContract.Vtbl.DeviceGetAdapter == 7, "IDXGIDevice::GetAdapter slot");
Check(D3DContract.Vtbl.AdapterGetDesc == 8, "IDXGIAdapter::GetDesc slot");

Console.WriteLine($"PASS: {passed}");
return 0;

// Works from a source build (tools/win001/configs) and from the packaged
// layout (configs next to the tools folder).
static string LocateConfigs()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        string packaged = Path.Combine(directory.FullName, "configs", "session-baseline.json");
        if (File.Exists(packaged)) return Path.Combine(directory.FullName, "configs");
        string source = Path.Combine(directory.FullName, "tools", "win001", "configs", "session-baseline.json");
        if (File.Exists(source)) return Path.Combine(directory.FullName, "tools", "win001", "configs");
        directory = directory.Parent;
    }
    throw new InvalidOperationException("Workload configs not found (source or packaged layout).");
}

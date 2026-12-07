using DTechCaptureStudio.Platform.Windows.Interop;
using Microsoft.Extensions.Logging;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.DirectX.Direct3D11;

namespace DTechCaptureStudio.Platform.Windows.Graphics;

/// <summary>
/// The single Direct3D 11 device shared by capture, compositing and encoding, so textures move between
/// stages without copies through system memory. Multithread protection is on, so the immediate context
/// may be used from the capture, compositor and preview threads; each use is short.
/// </summary>
public sealed partial class GraphicsDevice : IDisposable
{
    private static readonly FeatureLevel[] FeatureLevels =
    [
        FeatureLevel.Level_11_1,
        FeatureLevel.Level_11_0,
        FeatureLevel.Level_10_1,
        FeatureLevel.Level_10_0,
    ];

    private readonly ILogger<GraphicsDevice> _logger;
    private readonly Lock _gate = new();
    private DeviceResources? _resources;

    public GraphicsDevice(ILogger<GraphicsDevice> logger) => _logger = logger;

    /// <summary>Raised after the GPU device was lost (driver update, reset, adapter removed) and recreated.</summary>
    public event EventHandler? DeviceRecreated;

    /// <summary>The D3D11 device. Created on first use.</summary>
    public ID3D11Device Device => EnsureCreated().Device;

    /// <summary>The immediate context. Lock with <see cref="EnterContext"/> while using it.</summary>
    public ID3D11DeviceContext Context => EnsureCreated().Context;

    /// <summary>WinRT wrapper of the device, for Windows Graphics Capture frame pools.</summary>
    public IDirect3DDevice WinRtDevice => EnsureCreated().WinRtDevice;

    /// <summary>Name of the GPU in use.</summary>
    public string AdapterName => EnsureCreated().AdapterName;

    /// <summary>Locally unique id of the GPU in use.</summary>
    public long AdapterLuid => EnsureCreated().AdapterLuid;

    /// <summary>
    /// Serialises use of the immediate context across threads. Dispose the returned scope when done.
    /// </summary>
    public ContextScope EnterContext()
    {
        var resources = EnsureCreated();
        resources.Multithread.Enter();
        return new ContextScope(resources.Multithread);
    }

    /// <summary>
    /// Checks whether the device was removed. If so, recreates it, raises <see cref="DeviceRecreated"/>
    /// and returns true. Capture sources call this when a D3D call fails.
    /// </summary>
    public bool RecoverIfLost()
    {
        lock (_gate)
        {
            if (_resources is null)
            {
                return false;
            }

            var reason = _resources.Device.DeviceRemovedReason;
            if (reason.Success)
            {
                return false;
            }

            LogDeviceLost(reason.Code);
            _resources.Dispose();
            _resources = null;
        }

        EnsureCreated();
        DeviceRecreated?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _resources?.Dispose();
            _resources = null;
        }
    }

    private DeviceResources EnsureCreated()
    {
        lock (_gate)
        {
            return _resources ??= Create();
        }
    }

    private DeviceResources Create()
    {
        var flags = DeviceCreationFlags.BgraSupport | DeviceCreationFlags.VideoSupport;
        var result = D3D11.D3D11CreateDevice(null, DriverType.Hardware, flags, FeatureLevels, out ID3D11Device device, out ID3D11DeviceContext context);
        if (result.Failure)
        {
            // Some older drivers reject VideoSupport; capture still works without it.
            flags &= ~DeviceCreationFlags.VideoSupport;
            D3D11.D3D11CreateDevice(null, DriverType.Hardware, flags, FeatureLevels, out device, out context).CheckError();
        }

        var multithread = context.QueryInterface<ID3D11Multithread>();
        multithread.SetMultithreadProtected(true);

        using var dxgiDevice = device.QueryInterface<IDXGIDevice>();
        using var adapter = dxgiDevice.GetAdapter();
        var description = adapter.Description;
        var winRtDevice = WinRtCaptureInterop.CreateDirect3DDevice(dxgiDevice.NativePointer);

        LogDeviceCreated(description.Description, device.FeatureLevel, (flags & DeviceCreationFlags.VideoSupport) != 0);
        return new DeviceResources(device, context, multithread, winRtDevice, description.Description, description.Luid);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Direct3D 11 device created on {Adapter}, feature level {FeatureLevel}, video support {VideoSupport}")]
    private partial void LogDeviceCreated(string adapter, FeatureLevel featureLevel, bool videoSupport);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Direct3D device lost (HRESULT 0x{Code:X8}); recreating")]
    private partial void LogDeviceLost(int code);

    /// <summary>Holds the context lock until disposed.</summary>
    public readonly struct ContextScope : IDisposable
    {
        private readonly ID3D11Multithread? _multithread;

        internal ContextScope(ID3D11Multithread multithread) => _multithread = multithread;

        /// <inheritdoc />
        public void Dispose() => _multithread?.Leave();
    }

    private sealed class DeviceResources(
        ID3D11Device device,
        ID3D11DeviceContext context,
        ID3D11Multithread multithread,
        IDirect3DDevice winRtDevice,
        string adapterName,
        long adapterLuid) : IDisposable
    {
        public ID3D11Device Device { get; } = device;

        public ID3D11DeviceContext Context { get; } = context;

        public ID3D11Multithread Multithread { get; } = multithread;

        public IDirect3DDevice WinRtDevice { get; } = winRtDevice;

        public string AdapterName { get; } = adapterName;

        public long AdapterLuid { get; } = adapterLuid;

        public void Dispose()
        {
            (WinRtDevice as IDisposable)?.Dispose();
            Multithread.Dispose();
            Context.Dispose();
            Device.Dispose();
        }
    }
}

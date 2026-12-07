using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace DTechCaptureStudio.Platform.Windows.Interop;

/// <summary>
/// Bridges Windows Graphics Capture (WinRT) and Direct3D 11 (COM). The interop interfaces are called
/// through their vtables directly, which avoids legacy COM marshalling.
/// </summary>
public static unsafe class WinRtCaptureInterop
{
    private static readonly Guid IGraphicsCaptureItemInteropIid = new("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356");
    private static readonly Guid IGraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    private static readonly Guid IDirect3DDxgiInterfaceAccessIid = new("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1");
    private static readonly Guid ID3D11Texture2DIid = new("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

    /// <summary>Creates a capture item for a top-level window.</summary>
    public static GraphicsCaptureItem CreateItemForWindow(nint hwnd) => CreateItem(hwnd, vtableSlot: 3);

    /// <summary>Creates a capture item for a monitor (HMONITOR).</summary>
    public static GraphicsCaptureItem CreateItemForMonitor(nint hmonitor) => CreateItem(hmonitor, vtableSlot: 4);

    /// <summary>Wraps a DXGI device as a WinRT <see cref="IDirect3DDevice"/> for the capture frame pool.</summary>
    public static IDirect3DDevice CreateDirect3DDevice(nint dxgiDevice)
    {
        Marshal.ThrowExceptionForHR(Win32.CreateDirect3D11DeviceFromDXGIDevice(dxgiDevice, out nint inspectable));
        try
        {
            return MarshalInterface<IDirect3DDevice>.FromAbi(inspectable);
        }
        finally
        {
            Marshal.Release(inspectable);
        }
    }

    /// <summary>
    /// Returns the ID3D11Texture2D behind a capture surface. The caller owns one reference and must release
    /// it (for example by wrapping it in a Vortice object and disposing it).
    /// </summary>
    public static nint GetTexturePointer(IDirect3DSurface surface)
    {
        nint surfaceAbi = MarshalInterface<IDirect3DSurface>.FromManaged(surface);
        try
        {
            Guid accessIid = IDirect3DDxgiInterfaceAccessIid;
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(surfaceAbi, in accessIid, out nint access));
            try
            {
                Guid textureIid = ID3D11Texture2DIid;
                nint texture;
                var getInterface = (delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)(*(nint**)access)[3];
                Marshal.ThrowExceptionForHR(getInterface(access, &textureIid, &texture));
                return texture;
            }
            finally
            {
                Marshal.Release(access);
            }
        }
        finally
        {
            Marshal.Release(surfaceAbi);
        }
    }

    private static GraphicsCaptureItem CreateItem(nint handle, int vtableSlot)
    {
        if (handle == 0)
        {
            throw new ArgumentException("Handle must not be zero.", nameof(handle));
        }

        using var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        Guid interopIid = IGraphicsCaptureItemInteropIid;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(factory.ThisPtr, in interopIid, out nint interop));
        try
        {
            Guid itemIid = IGraphicsCaptureItemIid;
            nint item;
            var create = (delegate* unmanaged[Stdcall]<nint, nint, Guid*, nint*, int>)(*(nint**)interop)[vtableSlot];
            Marshal.ThrowExceptionForHR(create(interop, handle, &itemIid, &item));
            try
            {
                return GraphicsCaptureItem.FromAbi(item);
            }
            finally
            {
                Marshal.Release(item);
            }
        }
        finally
        {
            Marshal.Release(interop);
        }
    }
}

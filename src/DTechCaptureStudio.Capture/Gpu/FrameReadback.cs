using DTechCaptureStudio.Media.Abstractions;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace DTechCaptureStudio.Capture.Gpu;

/// <summary>A frame copied to system memory as tightly packed 32-bit BGRA rows.</summary>
public sealed record CpuFrame(int Width, int Height, byte[] Pixels, long Timestamp)
{
    /// <summary>Bytes per row (width × 4).</summary>
    public int Stride => Width * 4;
}

/// <summary>
/// Copies GPU frames to system memory. Used for previews and screenshots only; the recording path
/// stays on the GPU.
/// </summary>
public sealed class FrameReadback : IDisposable
{
    private readonly GraphicsDevice _graphics;
    private ID3D11Texture2D? _staging;

    public FrameReadback(GraphicsDevice graphics) => _graphics = graphics;

    /// <summary>
    /// Copies <paramref name="frame"/> to a CPU buffer. Only 8-bit BGRA frames are supported; HDR frames
    /// are tone-mapped by the compositor before they reach this point (Phase 3).
    /// </summary>
    public CpuFrame Read(VideoFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Format != VideoPixelFormat.Bgra8)
        {
            throw new NotSupportedException($"Readback of {frame.Format} frames is not supported.");
        }

        int width = frame.Size.Width;
        int height = frame.Size.Height;
        var pixels = new byte[width * height * 4];

        using var scope = _graphics.EnterContext();
        var device = _graphics.Device;
        var context = _graphics.Context;
        EnsureStaging(device, width, height);

        using (var source = new ID3D11Texture2D(frame.NativeTexture))
        {
            // The wrapper must not release the frame's reference: add one for it to release.
            source.AddRef();
            context.CopyResource(_staging!, source);
        }

        var mapped = context.Map(_staging!, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
        try
        {
            unsafe
            {
                byte* src = (byte*)mapped.DataPointer;
                fixed (byte* dst = pixels)
                {
                    int rowBytes = width * 4;
                    for (int y = 0; y < height; y++)
                    {
                        Buffer.MemoryCopy(src + ((long)y * mapped.RowPitch), dst + ((long)y * rowBytes), rowBytes, rowBytes);
                    }
                }
            }
        }
        finally
        {
            context.Unmap(_staging!, 0);
        }

        return new CpuFrame(width, height, pixels, frame.Timestamp);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _staging?.Dispose();
        _staging = null;
    }

    private void EnsureStaging(ID3D11Device device, int width, int height)
    {
        if (_staging is not null)
        {
            var desc = _staging.Description;
            if (desc.Width == (uint)width && desc.Height == (uint)height)
            {
                return;
            }

            _staging.Dispose();
        }

        _staging = device.CreateTexture2D(new Texture2DDescription
        {
            Width = (uint)width,
            Height = (uint)height,
            MipLevels = 1,
            ArraySize = 1,
            Format = Format.B8G8R8A8_UNorm,
            SampleDescription = new SampleDescription(1, 0),
            Usage = ResourceUsage.Staging,
            BindFlags = BindFlags.None,
            CPUAccessFlags = CpuAccessFlags.Read,
            MiscFlags = ResourceOptionFlags.None,
        });
    }
}

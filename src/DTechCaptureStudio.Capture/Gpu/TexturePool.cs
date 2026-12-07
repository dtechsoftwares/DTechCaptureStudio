using System.Collections.Concurrent;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Media.Abstractions;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace DTechCaptureStudio.Capture.Gpu;

/// <summary>
/// Reuses GPU textures of one size and format, so steady-state capture allocates nothing. Frames handed
/// out by <see cref="CreateFrame"/> return their texture here when disposed. The pool never holds more
/// than <see cref="MaxTextures"/> textures; when all are in use, <see cref="CreateFrame"/> returns null
/// and the caller drops that frame instead of allocating more video memory.
/// </summary>
public sealed class TexturePool : IDisposable
{
    private readonly ID3D11Device _device;
    private readonly ConcurrentBag<ID3D11Texture2D> _free = [];
    private readonly ConcurrentDictionary<nint, ID3D11Texture2D> _all = new();
    private int _disposed;

    public TexturePool(ID3D11Device device, Resolution size, Format format, int maxTextures)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTextures, 1);
        if (!size.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "Texture size must be positive.");
        }

        _device = device;
        Size = size;
        Format = format;
        MaxTextures = maxTextures;
    }

    public Resolution Size { get; }

    public Format Format { get; }

    public int MaxTextures { get; }

    /// <summary>Textures currently allocated (free plus in use).</summary>
    public int AllocatedCount => _all.Count;

    /// <summary>
    /// Rents a texture, lets <paramref name="fill"/> write into it, and wraps it in a frame that returns
    /// the texture on dispose. Returns null when every texture is in use.
    /// </summary>
    public VideoFrame? CreateFrame(long timestamp, Action<ID3D11Texture2D> fill)
    {
        ArgumentNullException.ThrowIfNull(fill);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (!_free.TryTake(out var texture))
        {
            if (_all.Count >= MaxTextures)
            {
                return null;
            }

            texture = _device.CreateTexture2D(new Texture2DDescription
            {
                Width = (uint)Size.Width,
                Height = (uint)Size.Height,
                MipLevels = 1,
                ArraySize = 1,
                Format = Format,
                SampleDescription = new SampleDescription(1, 0),
                Usage = ResourceUsage.Default,
                BindFlags = BindFlags.ShaderResource | BindFlags.RenderTarget,
                CPUAccessFlags = CpuAccessFlags.None,
                MiscFlags = ResourceOptionFlags.None,
            });
            _all[texture.NativePointer] = texture;
        }

        try
        {
            fill(texture);
        }
        catch
        {
            Return(texture.NativePointer);
            throw;
        }

        var pixelFormat = Format == Format.R16G16B16A16_Float ? VideoPixelFormat.Rgba16Float : VideoPixelFormat.Bgra8;
        return new VideoFrame(texture.NativePointer, Size, pixelFormat, timestamp, frame => Return(frame.NativeTexture));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        // Textures still held by frames are released when those frames are disposed (see Return).
        while (_free.TryTake(out var texture))
        {
            _all.TryRemove(texture.NativePointer, out _);
            texture.Dispose();
        }
    }

    private void Return(nint pointer)
    {
        if (!_all.TryGetValue(pointer, out var texture))
        {
            return;
        }

        if (Volatile.Read(ref _disposed) != 0)
        {
            _all.TryRemove(pointer, out _);
            texture.Dispose();
            return;
        }

        _free.Add(texture);
    }
}

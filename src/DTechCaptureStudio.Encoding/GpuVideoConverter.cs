using DTechCaptureStudio.Core.Capture;
using DTechCaptureStudio.Core.Recording;
using DTechCaptureStudio.Platform.Windows.Graphics;
using Vortice;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace DTechCaptureStudio.Encoding;

/// <summary>
/// Scales a captured BGRA texture to the output size (letterboxed, aspect kept) and converts it to NV12
/// (BT.709, limited range) with the GPU's video processor. Pixels never leave video memory.
/// </summary>
public sealed class GpuVideoConverter : IDisposable
{
    private const int MaxCachedInputViews = 32;

    private readonly GraphicsDevice _graphics;
    private readonly Dictionary<nint, ID3D11VideoProcessorInputView> _inputViews = [];
    private readonly Dictionary<nint, ID3D11VideoProcessorOutputView> _outputViews = [];

    private ID3D11VideoDevice? _videoDevice;
    private ID3D11VideoContext? _videoContext;
    private ID3D11VideoProcessorEnumerator? _enumerator;
    private ID3D11VideoProcessor? _processor;
    private Resolution _inputSize;

    public GpuVideoConverter(GraphicsDevice graphics, Resolution outputSize, int framesPerSecond)
    {
        _graphics = graphics;
        OutputSize = outputSize;
        FramesPerSecond = framesPerSecond;
    }

    /// <summary>Encoded frame size.</summary>
    public Resolution OutputSize { get; }

    public int FramesPerSecond { get; }

    /// <summary>Creates an NV12 texture the converter can write and the encoder can read.</summary>
    public ID3D11Texture2D CreateOutputTexture() => _graphics.Device.CreateTexture2D(new Texture2DDescription
    {
        Width = (uint)OutputSize.Width,
        Height = (uint)OutputSize.Height,
        MipLevels = 1,
        ArraySize = 1,
        Format = Format.NV12,
        SampleDescription = new SampleDescription(1, 0),
        Usage = ResourceUsage.Default,
        BindFlags = BindFlags.RenderTarget | BindFlags.ShaderResource,
    });

    /// <summary>Writes <paramref name="source"/> (BGRA, any size) into <paramref name="destination"/> (NV12, output size).</summary>
    public void Convert(ID3D11Texture2D source, Resolution sourceSize, ID3D11Texture2D destination)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(destination);

        using var scope = _graphics.EnterContext();
        EnsureProcessor(sourceSize);

        var input = GetInputView(source);
        var output = GetOutputView(destination);
        var target = VideoLayout.Letterbox(sourceSize, OutputSize);

        _videoContext!.VideoProcessorSetStreamSourceRect(_processor!, 0, true, new RawRect(0, 0, sourceSize.Width, sourceSize.Height));
        _videoContext.VideoProcessorSetStreamDestRect(_processor!, 0, true, ToRaw(target));
        _videoContext.VideoProcessorSetOutputTargetRect(_processor!, true, new RawRect(0, 0, OutputSize.Width, OutputSize.Height));

        var streams = new[] { new VideoProcessorStream { Enable = true, InputSurface = input } };
        _videoContext.VideoProcessorBlt(_processor!, output, 0, 1, streams).CheckError();
    }

    public void Dispose()
    {
        ReleaseViews();
        _processor?.Dispose();
        _enumerator?.Dispose();
        _videoContext?.Dispose();
        _videoDevice?.Dispose();
    }

    private static RawRect ToRaw(ScreenRect r) => new(r.X, r.Y, r.Right, r.Bottom);

    private void EnsureProcessor(Resolution inputSize)
    {
        if (_processor is not null && inputSize == _inputSize)
        {
            return;
        }

        ReleaseViews();
        _processor?.Dispose();
        _enumerator?.Dispose();

        _videoDevice ??= _graphics.Device.QueryInterface<ID3D11VideoDevice>();
        _videoContext ??= _graphics.Context.QueryInterface<ID3D11VideoContext>();

        var rate = new Rational((uint)FramesPerSecond, 1);
        var description = new VideoProcessorContentDescription
        {
            InputFrameFormat = VideoFrameFormat.Progressive,
            InputWidth = (uint)inputSize.Width,
            InputHeight = (uint)inputSize.Height,
            InputFrameRate = rate,
            OutputWidth = (uint)OutputSize.Width,
            OutputHeight = (uint)OutputSize.Height,
            OutputFrameRate = rate,
            Usage = VideoUsage.OptimalQuality,
        };
        _videoDevice.CreateVideoProcessorEnumerator(ref description, out _enumerator).CheckError();
        _videoDevice.CreateVideoProcessor(_enumerator, 0, out _processor).CheckError();
        _inputSize = inputSize;

        _videoContext.VideoProcessorSetStreamFrameFormat(_processor, 0, VideoFrameFormat.Progressive);
        _videoContext.VideoProcessorSetOutputBackgroundColor(_processor, false, new VideoColor { Rgba = new VideoColorRgba { R = 0, G = 0, B = 0, A = 1 } });
        using var context1 = _videoContext.QueryInterfaceOrNull<ID3D11VideoContext1>();
        if (context1 is not null)
        {
            context1.VideoProcessorSetStreamColorSpace1(_processor, 0, ColorSpaceType.RgbFullG22NoneP709);
            context1.VideoProcessorSetOutputColorSpace1(_processor, ColorSpaceType.YcbcrStudioG22LeftP709);
        }
    }

    private ID3D11VideoProcessorInputView GetInputView(ID3D11Texture2D texture)
    {
        if (_inputViews.TryGetValue(texture.NativePointer, out var view))
        {
            return view;
        }

        if (_inputViews.Count >= MaxCachedInputViews)
        {
            foreach (var old in _inputViews.Values)
            {
                old.Dispose();
            }

            _inputViews.Clear();
        }

        var description = new VideoProcessorInputViewDescription
        {
            FourCC = 0,
            ViewDimension = VideoProcessorInputViewDimension.Texture2D,
            Texture2D = new Texture2DVideoProcessorInputView { MipSlice = 0, ArraySlice = 0 },
        };
        _videoDevice!.CreateVideoProcessorInputView(texture, _enumerator!, description, out view).CheckError();
        _inputViews[texture.NativePointer] = view;
        return view;
    }

    private ID3D11VideoProcessorOutputView GetOutputView(ID3D11Texture2D texture)
    {
        if (_outputViews.TryGetValue(texture.NativePointer, out var view))
        {
            return view;
        }

        var description = new VideoProcessorOutputViewDescription
        {
            ViewDimension = VideoProcessorOutputViewDimension.Texture2D,
            Texture2D = new Texture2DVideoProcessorOutputView { MipSlice = 0 },
        };
        _videoDevice!.CreateVideoProcessorOutputView(texture, _enumerator!, description, out view).CheckError();
        _outputViews[texture.NativePointer] = view;
        return view;
    }

    private void ReleaseViews()
    {
        foreach (var view in _inputViews.Values)
        {
            view.Dispose();
        }

        foreach (var view in _outputViews.Values)
        {
            view.Dispose();
        }

        _inputViews.Clear();
        _outputViews.Clear();
    }
}

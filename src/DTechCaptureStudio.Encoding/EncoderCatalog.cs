using DTechCaptureStudio.Platform.Windows.Media;
using DTechCaptureStudio.Core.Recording;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Encoding;

/// <summary>A video encoder installed on this PC.</summary>
/// <param name="Name">Driver-supplied name, for example "NVIDIA H.264 Encoder MFT".</param>
/// <param name="Codec">What it produces.</param>
/// <param name="IsHardware">True for GPU encoders.</param>
public sealed record EncoderInfo(string Name, VideoCodec Codec, bool IsHardware);

/// <summary>Lists the Media Foundation video encoders available, hardware first.</summary>
public static class EncoderCatalog
{
    private const uint EnumHardware = 0x04;
    private const uint EnumSyncMft = 0x01;
    private const uint EnumSortAndFilter = 0x40;

    /// <summary>Encoders for <paramref name="codec"/>; hardware ones first.</summary>
    public static IReadOnlyList<EncoderInfo> Find(VideoCodec codec)
    {
        using var lease = MediaFoundationRuntime.Acquire();
        var output = new RegisterTypeInfo
        {
            GuidMajorType = MediaTypeGuids.Video,
            GuidSubtype = codec == VideoCodec.Hevc ? MediaGuids.Hevc : MediaGuids.H264,
        };

        var result = new List<EncoderInfo>();
        result.AddRange(Enumerate(EnumHardware | EnumSortAndFilter, output, codec, isHardware: true));
        result.AddRange(Enumerate(EnumSyncMft | EnumSortAndFilter, output, codec, isHardware: false));
        return result;
    }

    /// <summary>True when a GPU encoder for <paramref name="codec"/> is installed.</summary>
    public static bool HasHardwareEncoder(VideoCodec codec) => Find(codec).Any(e => e.IsHardware);

    private static List<EncoderInfo> Enumerate(uint flags, RegisterTypeInfo output, VideoCodec codec, bool isHardware)
    {
        var list = new List<EncoderInfo>();
        using var activates = MediaFactory.MFTEnumEx(TransformCategoryGuids.VideoEncoder, flags, null, output);
        foreach (var activate in activates)
        {
            string name = TryGetName(activate) ?? (isHardware ? "Hardware encoder" : "Software encoder");
            list.Add(new EncoderInfo(name, codec, isHardware));
        }

        return list;
    }

    private static string? TryGetName(IMFActivate activate)
    {
        try
        {
            return activate.GetAllocatedString(TransformAttributeKeys.MftFriendlyNameAttribute);
        }
        catch (SharpGen.Runtime.SharpGenException)
        {
            return null;
        }
    }
}

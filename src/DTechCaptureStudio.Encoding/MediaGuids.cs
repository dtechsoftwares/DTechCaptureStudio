using Vortice;
using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Encoding;

/// <summary>GUIDs Vortice does not expose by name. Values from codecapi.h and mfapi.h.</summary>
internal static class MediaGuids
{
    public static readonly Guid Nv12 = VideoFormatGuids.FromFourCC(new FourCC("NV12"));
    public static readonly Guid H264 = VideoFormatGuids.FromFourCC(new FourCC("H264"));
    public static readonly Guid Hevc = VideoFormatGuids.FromFourCC(new FourCC("HEVC"));

    public static readonly Guid RateControlMode = new("1c0608e9-370c-4710-8a58-cb6181c42423");
    public static readonly Guid Quality = new("fcbf57a3-7ea5-4b0c-9644-69b40c39c391");
    public static readonly Guid QualityVsSpeed = new("98332df8-03cd-476b-89fa-3f9e442dec9f");
    public static readonly Guid MeanBitRate = new("f7222374-2144-4815-b550-a37f8e12ee52");
    public static readonly Guid MaxBitRate = new("9651eae4-39b9-4ebf-85ef-d7f444ec7465");
    public static readonly Guid GopSize = new("95f31b26-95a4-41aa-9303-246a7fc6eef1");

    public static readonly Guid ID3D11Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    /// <summary>eAVEncCommonRateControlMode values.</summary>
    public const uint RateControlCbr = 0;
    public const uint RateControlPeakConstrainedVbr = 1;
    public const uint RateControlQuality = 3;

    public static ulong Pack(int high, int low) => ((ulong)(uint)high << 32) | (uint)low;
}

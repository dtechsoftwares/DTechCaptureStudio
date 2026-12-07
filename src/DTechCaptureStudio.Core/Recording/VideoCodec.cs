namespace DTechCaptureStudio.Core.Recording;

/// <summary>Video compression format of a recording.</summary>
public enum VideoCodec
{
    /// <summary>H.264 / AVC: plays everywhere.</summary>
    H264,

    /// <summary>H.265 / HEVC: about 30% smaller at the same quality; needs a GPU that encodes it.</summary>
    Hevc,
}

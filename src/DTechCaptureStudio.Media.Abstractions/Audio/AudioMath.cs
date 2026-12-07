namespace DTechCaptureStudio.Media.Abstractions.Audio;

/// <summary>Sample arithmetic for mixing.</summary>
public static class AudioMath
{
    /// <summary>Adds <paramref name="source"/> times <paramref name="gain"/> into <paramref name="mix"/>.</summary>
    public static void MixInto(Span<float> mix, ReadOnlySpan<float> source, float gain)
    {
        int n = Math.Min(mix.Length, source.Length);
        for (int i = 0; i < n; i++)
        {
            mix[i] += source[i] * gain;
        }
    }

    /// <summary>Largest absolute sample value (0 to 1 for unclipped audio).</summary>
    public static float Peak(ReadOnlySpan<float> samples)
    {
        float peak = 0;
        foreach (float s in samples)
        {
            peak = Math.Max(peak, Math.Abs(s));
        }

        return peak;
    }

    /// <summary>Converts float samples to 16-bit PCM, clipping to the valid range.</summary>
    public static void ToPcm16(ReadOnlySpan<float> source, Span<short> destination)
    {
        int n = Math.Min(source.Length, destination.Length);
        for (int i = 0; i < n; i++)
        {
            float clamped = Math.Clamp(source[i], -1f, 1f);
            destination[i] = (short)MathF.Round(clamped * short.MaxValue);
        }
    }

    /// <summary>
    /// Converts interleaved audio with <paramref name="sourceChannels"/> channels to stereo: mono is copied to both
    /// sides, the first two channels of multichannel audio are kept. Returns the number of stereo samples written.
    /// </summary>
    public static int ToStereo(ReadOnlySpan<float> source, int sourceChannels, Span<float> destination)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(sourceChannels, 1);
        int frames = Math.Min(source.Length / sourceChannels, destination.Length / 2);
        for (int f = 0; f < frames; f++)
        {
            float left = source[f * sourceChannels];
            float right = sourceChannels > 1 ? source[(f * sourceChannels) + 1] : left;
            destination[f * 2] = left;
            destination[(f * 2) + 1] = right;
        }

        return frames * 2;
    }
}

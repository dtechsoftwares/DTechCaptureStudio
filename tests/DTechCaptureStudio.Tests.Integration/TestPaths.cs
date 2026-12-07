using DTechCaptureStudio.Infrastructure;

namespace DTechCaptureStudio.Tests.Integration;

internal static class TestPaths
{
    public static AppPaths Create(TempFolder folder) => new(
        Path.Combine(folder.Path, "data"),
        Path.Combine(folder.Path, "videos"),
        Path.Combine(folder.Path, "pictures"));
}

using Vortice.MediaFoundation;

namespace DTechCaptureStudio.Platform.Windows.Media;

/// <summary>Starts Media Foundation once per process and shuts it down when the last user is gone.</summary>
public static class MediaFoundationRuntime
{
    private static readonly Lock Gate = new();
    private static int _users;

    public static IDisposable Acquire()
    {
        lock (Gate)
        {
            if (_users == 0)
            {
                MediaFactory.MFStartup(false).CheckError();
            }

            _users++;
        }

        return new Lease();
    }

    private sealed class Lease : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            lock (Gate)
            {
                _users--;
                if (_users == 0)
                {
                    MediaFactory.MFShutdown().CheckError();
                }
            }
        }
    }
}

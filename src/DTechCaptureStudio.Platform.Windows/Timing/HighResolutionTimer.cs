using System.ComponentModel;
using System.Runtime.InteropServices;
using DTechCaptureStudio.Platform.Windows.Interop;

namespace DTechCaptureStudio.Platform.Windows.Timing;

/// <summary>
/// Sleeps with sub-millisecond accuracy using a high-resolution waitable timer (Windows 10 1803+),
/// so frame pacing does not depend on the 15.6 ms default timer tick.
/// </summary>
public sealed class HighResolutionTimer : IDisposable
{
    private const uint CreateWaitableTimerHighResolution = 0x2;
    private const uint TimerAllAccess = 0x1F0003;
    private const uint WaitFailed = 0xFFFFFFFF;

    private nint _handle;

    public HighResolutionTimer()
    {
        _handle = Win32.CreateWaitableTimerExW(0, null, CreateWaitableTimerHighResolution, TimerAllAccess);
        if (_handle == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not create a high-resolution timer.");
        }
    }

    /// <summary>Blocks the calling thread for <paramref name="duration"/>. Returns at once for zero or negative values.</summary>
    public void Sleep(TimeSpan duration)
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        if (duration <= TimeSpan.Zero)
        {
            return;
        }

        long due = -duration.Ticks; // negative = relative, in 100 ns units
        if (!Win32.SetWaitableTimer(_handle, in due, 0, 0, 0, false))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }

        if (Win32.WaitForSingleObject(_handle, uint.MaxValue) == WaitFailed)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    public void Dispose()
    {
        var handle = Interlocked.Exchange(ref _handle, 0);
        if (handle != 0)
        {
            Win32.CloseHandle(handle);
        }
    }
}

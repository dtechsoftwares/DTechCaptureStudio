using System.Runtime.InteropServices;

namespace DTechCaptureStudio.Platform.Windows.Interop;

/// <summary>Moves files to the Recycle Bin, so a deletion can be undone from Explorer.</summary>
public static partial class RecycleBin
{
    private const uint FO_DELETE = 3;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;
    private const ushort FOF_NOERRORUI = 0x0400;

    /// <summary>Sends <paramref name="path"/> to the Recycle Bin. Throws <see cref="IOException"/> on failure.</summary>
    public static unsafe void Send(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path);
        if (!File.Exists(full))
        {
            throw new FileNotFoundException("The file was not found.", full);
        }

        // pFrom is a list of paths ended by an extra null character.
        nint from = Marshal.StringToHGlobalUni(full + "\0");
        try
        {
            var op = new SHFILEOPSTRUCTW
            {
                wFunc = FO_DELETE,
                pFrom = from,
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI,
            };
            int result = SHFileOperationW(&op);
            if (result != 0 || op.fAnyOperationsAborted != 0)
            {
                throw new IOException($"Windows could not move the file to the Recycle Bin (error {result}). It may be open in another program.");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(from);
        }
    }

    [LibraryImport("shell32.dll")]
    private static unsafe partial int SHFileOperationW(SHFILEOPSTRUCTW* operation);

    [StructLayout(LayoutKind.Sequential)]
    private struct SHFILEOPSTRUCTW
    {
        public nint hwnd;
        public uint wFunc;
        public nint pFrom;
        public nint pTo;
        public ushort fFlags;
        public int fAnyOperationsAborted;
        public nint hNameMappings;
        public nint lpszProgressTitle;
    }
}

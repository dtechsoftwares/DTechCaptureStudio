using System.IO.Compression;
using System.Security.Cryptography;

namespace DTechCaptureStudio.Updater;

/// <summary>Checks and unpacks update packages (zip files of the app folder).</summary>
public static class UpdatePackage
{
    /// <summary>The program every package must contain.</summary>
    public const string RequiredExecutable = "DTechCaptureStudio.exe";

    /// <summary>Lower-case hex SHA-256 of a file.</summary>
    public static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>
    /// Throws <see cref="UpdateVerificationException"/> unless the zip is readable, contains the app, and has no
    /// entry that would land outside the target folder.
    /// </summary>
    public static void Validate(string zipPath)
    {
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            bool hasExe = false;
            foreach (var entry in zip.Entries)
            {
                string name = entry.FullName.Replace('\\', '/');
                if (name.StartsWith('/') || name.Contains("../", StringComparison.Ordinal) || name.Contains(':', StringComparison.Ordinal) || name == "..")
                {
                    throw new UpdateVerificationException($"The package contains an unsafe path: {entry.FullName}");
                }

                hasExe |= string.Equals(name, RequiredExecutable, StringComparison.OrdinalIgnoreCase);
            }

            if (!hasExe)
            {
                throw new UpdateVerificationException($"The package does not contain {RequiredExecutable}.");
            }
        }
        catch (InvalidDataException ex)
        {
            throw new UpdateVerificationException("The package is not a valid zip file.", ex);
        }
    }

    /// <summary>Extracts a validated package into an empty folder, refusing any entry that escapes it.</summary>
    public static void Extract(string zipPath, string folder)
    {
        Validate(zipPath);
        Directory.CreateDirectory(folder);
        string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            string target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new UpdateVerificationException($"The package contains an unsafe path: {entry.FullName}");
            }

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: false);
        }
    }
}

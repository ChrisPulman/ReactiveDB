// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;

namespace ReactiveDB.UI.Updates;

/// <summary>Extracts a verified update into a private, empty staging directory.</summary>
internal static class UpdateArchive
{
    /// <summary>Extracts regular files and directories, rejecting links and unsafe paths.</summary>
    /// <param name="archive">Downloaded archive.</param>
    /// <param name="destination">Existing empty staging directory.</param>
    /// <param name="rid">Target runtime identifier.</param>
    /// <param name="expectedDigest">Signed archive digest when staging an update.</param>
    /// <exception cref="InvalidDataException">The archive or runtime is invalid.</exception>
    /// <exception cref="IOException">Staging is not an empty directory without links.</exception>
    internal static void Extract(string archive, string destination, string rid, string? expectedDigest = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(archive);
        ArgumentException.ThrowIfNullOrWhiteSpace(destination);
        ValidateRuntime(rid);

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destination));
        using var entries = Directory.EnumerateFileSystemEntries(root).GetEnumerator();
        if (entries.MoveNext() || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException("Update staging must be an empty directory without links.");
        }

        var wrapper = rid.StartsWith("osx-", StringComparison.Ordinal) ? "ReactiveDB.app" : "ReactiveDB";
        var extraction = new Extraction(root, wrapper);
        using var input = File.OpenRead(archive);
        if (expectedDigest is not null)
        {
            // Verify the very handle used below. Another download can replace the cache path.
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(input), Convert.FromHexString(expectedDigest)))
            {
                throw new IOException("The cached archive changed before extraction.");
            }

            input.Position = 0;
        }

        if (rid.StartsWith("win-", StringComparison.Ordinal))
        {
            extraction.Zip(input);
        }
        else
        {
            extraction.Tar(input);
        }

        if (!Directory.Exists(Path.Combine(root, wrapper)))
        {
            throw new InvalidDataException("The update archive is empty.");
        }
    }

    /// <summary>Rejects runtimes without a release archive contract.</summary>
    /// <param name="rid">Requested release runtime.</param>
    /// <exception cref="InvalidDataException">The runtime is unsupported.</exception>
    private static void ValidateRuntime(string rid)
    {
        if (rid is not ("win-x64" or "win-arm64" or "linux-x64" or "linux-arm64" or "osx-x64" or "osx-arm64"))
        {
            throw new InvalidDataException("Unsupported update runtime.");
        }
    }

    /// <summary>Tracks per-archive limits and portable destination names.</summary>
    /// <param name="root">Private staging directory.</param>
    /// <param name="wrapper">Expected top-level directory.</param>
    private sealed class Extraction(string root, string wrapper)
    {
        /// <summary>Largest individual application file.</summary>
        private const long MaximumFile = 512L * 1024 * 1024;

        /// <summary>Largest expanded release, including TAR metadata.</summary>
        private const long MaximumTotal = 2L * 1024 * 1024 * 1024;

        /// <summary>Maximum number of filesystem entries.</summary>
        private const int MaximumEntries = 20_000;

        /// <summary>Bounded streaming copy buffer.</summary>
        private const int BufferSize = 81_920;

        /// <summary>Unix mode bit position in ZIP external attributes.</summary>
        private const int UnixModeShift = 16;

        /// <summary>Unix file type bits in ZIP attributes.</summary>
        private const int FileTypeMask = 0xF000;

        /// <summary>Unix directory file type.</summary>
        private const int DirectoryType = 0x4000;

        /// <summary>Unix regular file type.</summary>
        private const int RegularType = 0x8000;

        /// <summary>Permissions retained from an authenticated release.</summary>
        private const UnixFileMode SafeMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

        /// <summary>Characters forbidden in portable archive names.</summary>
        private static readonly SearchValues<char> UnsafeCharacters = SearchValues.Create("\\:\0<>\"|?*");

        /// <summary>Names already seen, including case aliases.</summary>
#if NET11_0_OR_GREATER
        private readonly HashSet<string> _names = [with(comparer: StringComparer.OrdinalIgnoreCase)];
#else
        private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
#endif

        /// <summary>Expanded file bytes.</summary>
        private long _total;

        /// <summary>Number of processed entries.</summary>
        private int _count;

        /// <summary>Extracts a Windows ZIP release.</summary>
        /// <param name="input">ZIP archive stream.</param>
        /// <exception cref="InvalidDataException">An entry is a link or special file.</exception>
        internal void Zip(Stream input)
        {
            using var zip = new ZipArchive(input, ZipArchiveMode.Read);
            foreach (var entry in zip.Entries)
            {
                var kind = (entry.ExternalAttributes >> UnixModeShift) & FileTypeMask;
                var directory = entry.FullName.EndsWith('/');
                if ((kind != 0 && kind != (directory ? DirectoryType : RegularType)) || (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0)
                {
                    throw new InvalidDataException("Update archives cannot contain links or special files.");
                }

                var target = Target(entry.FullName, directory);
                if (directory)
                {
                    _ = Directory.CreateDirectory(target);
                    continue;
                }

                using var content = entry.Open();
                Write(content, target, entry.Length);
            }
        }

        /// <summary>Extracts a Unix TAR release with bounded metadata and padding.</summary>
        /// <param name="input">Gzipped TAR stream.</param>
        /// <exception cref="InvalidDataException">An entry is a link or special file.</exception>
        internal void Tar(Stream input)
        {
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var tarData = new FileStream(Path.Combine(root, ".archive.tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, BufferSize, FileOptions.DeleteOnClose);
            _ = Copy(gzip, tarData, MaximumTotal);
            tarData.Position = 0;
            using var tar = new TarReader(tarData, leaveOpen: true);
            while (tar.GetNextEntry() is { } entry)
            {
                var directory = entry.EntryType == TarEntryType.Directory;
                if (!directory && entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile))
                {
                    throw new InvalidDataException("Update archives cannot contain links or special files.");
                }

                var target = Target(entry.Name, directory);
                if (directory)
                {
                    _ = Directory.CreateDirectory(target);
                    continue;
                }

                Write(entry.DataStream ?? Stream.Null, target, entry.Length);
                if (!OperatingSystem.IsWindows())
                {
                    File.SetUnixFileMode(target, entry.Mode & SafeMode);
                }
            }
        }

        /// <summary>Copies at most the specified number of expanded bytes.</summary>
        /// <param name="input">Archive content.</param>
        /// <param name="output">Staged output.</param>
        /// <param name="limit">Maximum expanded length.</param>
        /// <returns>Bytes copied.</returns>
        /// <exception cref="InvalidDataException">The expanded length exceeds the limit.</exception>
        private static long Copy(Stream input, Stream output, long limit)
        {
            var buffer = new byte[BufferSize];
            long total = 0;
            int read;
            while ((read = input.Read(buffer)) != 0)
            {
                if (read > limit - total)
                {
                    throw new InvalidDataException("Update archive exceeds its extraction limit.");
                }

                output.Write(buffer.AsSpan(0, read));
                total += read;
            }

            return total;
        }

        /// <summary>Determines whether one path component is portable and unambiguous.</summary>
        /// <param name="part">Path component.</param>
        /// <returns>Whether the component is unsafe.</returns>
        private static bool UnsafePart(string part)
        {
            if (part.Length == 0 || part is "." or ".." || part.EndsWith('.') || part.EndsWith(' ') || part.AsSpan().ContainsAny(UnsafeCharacters))
            {
                return true;
            }

            foreach (var character in part)
            {
                if (char.IsControl(character))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Validates a name and resolves it within staging.</summary>
        /// <param name="name">Archive path.</param>
        /// <param name="directory">Whether this is a directory entry.</param>
        /// <returns>Absolute destination path.</returns>
        /// <exception cref="InvalidDataException">The path is unsafe or the entry limit is exceeded.</exception>
        private string Target(string name, bool directory)
        {
            _count++;
            if (_count > MaximumEntries)
            {
                throw new InvalidDataException("Update archive has too many entries.");
            }

            var clean = directory ? name.TrimEnd('/') : name;
            var parts = clean.Split('/');
            if (parts[0] != wrapper || (!directory && parts.Length == 1) || Array.Exists(parts, UnsafePart))
            {
                throw new InvalidDataException("Update archive contains an unsafe path.");
            }

            if (!_names.Add(clean))
            {
                throw new InvalidDataException("Update archive contains duplicate paths.");
            }

            var target = Path.GetFullPath(Path.Combine(root, clean.Replace('/', Path.DirectorySeparatorChar)));
            if (!target.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidDataException("Update archive path escapes staging.");
            }

            return target;
        }

        /// <summary>Writes one bounded regular file without overwriting existing paths.</summary>
        /// <param name="content">Entry stream.</param>
        /// <param name="target">Absolute staging filename.</param>
        /// <param name="length">Declared file length.</param>
        /// <exception cref="InvalidDataException">The entry length is invalid or exceeds a limit.</exception>
        private void Write(Stream content, string target, long length)
        {
            if (length is < 0 or > MaximumFile || length > MaximumTotal - _total)
            {
                throw new InvalidDataException("Update archive exceeds its extraction limit.");
            }

            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var written = Copy(content, output, length);
            if (written != length)
            {
                throw new InvalidDataException("Update archive entry has an incorrect length.");
            }

            _total += written;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.Verification;

/// <summary>Calls the Linux C library through source-generated, Native AOT-compatible bindings.</summary>
/// <remarks>O_RDONLY is zero, so read-only opens pass only the directory and close-on-exec flags.</remarks>
internal static partial class LinuxDirectoryBarrier
{
    /// <summary>Linux O_CLOEXEC, identical on x86, x64, Arm and Arm64.</summary>
    private const int CloseOnExec = 0x80000;

    /// <summary>Linux RENAME_NOREPLACE flag for renameat2.</summary>
    private const uint NoReplace = 1;

    /// <summary>Linux EEXIST.</summary>
    private const int Exists = 17;

    /// <summary>Linux ENOSYS, returned when the kernel lacks renameat2.</summary>
    private const int NotImplemented = 38;

    /// <summary>Linux ENOTDIR.</summary>
    private const int NotDirectory = 20;

    /// <summary>Linux EINVAL, returned when a filesystem cannot synchronize the descriptor.</summary>
    private const int InvalidArgument = 22;

    /// <summary>Linux EROFS.</summary>
    private const int ReadOnlyFileSystem = 30;

    /// <summary>Linux EOPNOTSUPP.</summary>
    private const int NotSupported = 95;

    /// <summary>Width of a mountinfo octal escape.</summary>
    private const int OctalDigits = 3;

    /// <summary>Octal radix.</summary>
    private const int Octal = 8;

    /// <summary>Fields before the optional mountinfo fields.</summary>
    private const int FixedFields = 6;

    /// <summary>Halves of a mountinfo line around the separator.</summary>
    private const int MountInfoParts = 2;

    /// <summary>Fields after the mountinfo separator.</summary>
    private const int TailFields = 3;

    /// <summary>Gets the ENOTDIR value the O_DIRECTORY self-check expects.</summary>
    internal static int ExpectedSelfCheckError => NotDirectory;

    /// <summary>Gets the EEXIST value a no-replace rename onto an existing name must return.</summary>
    internal static int ExpectedExistsError => Exists;

    /// <summary>Gets a value indicating whether the process architecture has a verified O_DIRECTORY value.</summary>
    internal static bool IsArchitectureSupported => DirectoryFlag != 0;

    /// <summary>Gets O_DIRECTORY from the Linux UAPI headers for the process architecture.</summary>
    private static int DirectoryFlag => RuntimeInformation.ProcessArchitecture switch
    {
        Architecture.X64 or Architecture.X86 => 0x10000,
        Architecture.Arm64 or Architecture.Arm => 0x4000,
        _ => 0,
    };

    /// <summary>Opens a directory read-only and calls fsync on its descriptor once, without retrying.</summary>
    /// <param name="directory">Owned directory.</param>
    /// <param name="call">Receives the failed libc function, if any.</param>
    /// <returns>Zero on success; otherwise the reported errno.</returns>
    internal static int Sync(string directory, out string call)
    {
        call = "open";
        var descriptor = Open(directory, DirectoryFlag | CloseOnExec);
        if (descriptor < 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        var synchronized = Fsync(descriptor) == 0;
        var syncError = Marshal.GetLastPInvokeError();
        var closed = Close(descriptor) == 0;
        var closeError = Marshal.GetLastPInvokeError();
        if (!synchronized)
        {
            call = "fsync";
            return syncError;
        }

        call = "close";
        return closed ? 0 : closeError;
    }

    /// <summary>Atomically publishes one entry with renameat2(RENAME_NOREPLACE), then calls fsync on the same held directory descriptor.</summary>
    /// <param name="directory">Owned directory containing both names.</param>
    /// <param name="source">Single-component staging name.</param>
    /// <param name="destination">Single-component published name.</param>
    /// <param name="call">Receives the failed libc function, if any.</param>
    /// <returns>Zero on success; otherwise the reported errno. No fallback rename is ever attempted.</returns>
    /// <remarks>A missing libc export is reported as ENOSYS, so callers fail closed instead of using File.Move.</remarks>
    internal static int RenameNoReplaceAndSync(string directory, string source, string destination, out string call)
    {
        call = "open";
        var descriptor = Open(directory, DirectoryFlag | CloseOnExec);
        if (descriptor < 0)
        {
            return Marshal.GetLastPInvokeError();
        }

        var error = RenameAndSync(descriptor, source, destination, out call);
        var closed = Close(descriptor) == 0;
        var closeError = Marshal.GetLastPInvokeError();
        if (error != 0)
        {
            return error;
        }

        call = "close";
        return closed ? 0 : closeError;
    }

    /// <summary>Calls fsync once on an open file without the error filtering performed by FileStream.Flush(true).</summary>
    /// <param name="handle">Open file handle.</param>
    /// <returns>Zero on success; otherwise the reported errno.</returns>
    internal static int SyncFile(SafeFileHandle handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        return FsyncHandle(handle) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    /// <summary>Attempts to open a regular file with O_DIRECTORY to prove the flag value.</summary>
    /// <param name="file">Owned regular file.</param>
    /// <returns>The errno from open, or -1 when the file was incorrectly opened.</returns>
    internal static int OpenFileAsDirectory(string file)
    {
        var descriptor = Open(file, DirectoryFlag | CloseOnExec);
        var error = Marshal.GetLastPInvokeError();
        if (descriptor < 0)
        {
            return error;
        }

        _ = Close(descriptor);
        return -1;
    }

    /// <summary>Determines whether an errno means the filesystem does not support the barrier.</summary>
    /// <param name="errno">Reported error.</param>
    /// <returns>Whether the barrier is unsupported rather than failed.</returns>
    internal static bool IsUnsupported(int errno) => errno is InvalidArgument or NotSupported or ReadOnlyFileSystem or NotImplemented;

    /// <summary>Determines whether a filesystem type is on the allowlist eligible for a successful probe result.</summary>
    /// <param name="type">Filesystem type from mountinfo.</param>
    /// <returns>Whether the type is allowlisted; this is not a durability qualification.</returns>
    /// <remarks>tmpfs and ramfs succeed without persistence; 9p, FUSE, NFS, SMB and virtiofs delegate barriers to another host.</remarks>
    internal static bool IsAllowlistedFileSystem(string type) => type is "ext4" or "xfs" or "btrfs";

    /// <summary>Finds the deepest mount containing a path from /proc/self/mountinfo.</summary>
    /// <param name="path">Absolute path.</param>
    /// <param name="type">Receives the filesystem type, or "unknown".</param>
    /// <returns>Mount point, filesystem type, source and options.</returns>
    internal static string DescribeMount(string path, out string type)
    {
        type = "unknown";
        var best = "unknown";
        var bestLength = -1;
        foreach (var line in File.ReadLines("/proc/self/mountinfo"))
        {
            var halves = line.Split(" - ", MountInfoParts);
            var fields = halves[0].Split(' ');
            if (halves.Length != MountInfoParts || fields.Length < FixedFields)
            {
                continue;
            }

            var tail = halves[1].Split(' ');
            var mountPoint = Unescape(fields[4]);
            var contains = mountPoint == "/" || path == mountPoint || path.StartsWith($"{mountPoint}/", StringComparison.Ordinal);
            if (tail.Length < TailFields || !contains || mountPoint.Length < bestLength)
            {
                continue;
            }

            bestLength = mountPoint.Length;
            type = tail[0];
            best = $"{mountPoint} type={tail[0]} source={Unescape(tail[1])} mount-options={fields[5]} super-options={tail[2]}";
        }

        return best;
    }

    /// <summary>Decodes octal escapes used by mountinfo.</summary>
    /// <param name="value">Escaped field.</param>
    /// <returns>Decoded field.</returns>
    private static string Unescape(string value)
    {
        var builder = new StringBuilder(value.Length);
        for (var index = 0; index < value.Length; index++)
        {
            if (value[index] != '\\' || index + OctalDigits >= value.Length)
            {
                _ = builder.Append(value[index]);
                continue;
            }

            _ = builder.Append((char)Convert.ToInt32(value.Substring(index + 1, OctalDigits), Octal));
            index += OctalDigits;
        }

        return builder.ToString();
    }

    /// <summary>Renames relative to a held descriptor and synchronizes that descriptor.</summary>
    /// <param name="descriptor">Open directory descriptor.</param>
    /// <param name="source">Single-component staging name.</param>
    /// <param name="destination">Single-component published name.</param>
    /// <param name="call">Receives the failed libc function, if any.</param>
    /// <returns>Zero on success; otherwise the reported errno.</returns>
    private static int RenameAndSync(int descriptor, string source, string destination, out string call)
    {
        call = "renameat2";
        try
        {
            if (RenameAt2(descriptor, source, descriptor, destination, NoReplace) != 0)
            {
                return Marshal.GetLastPInvokeError();
            }
        }
        catch (EntryPointNotFoundException)
        {
            call = "renameat2 (C library export missing)";
            return NotImplemented;
        }

        call = "fsync";
        return Fsync(descriptor) == 0 ? 0 : Marshal.GetLastPInvokeError();
    }

    /// <summary>Calls renameat2(2), exported by glibc 2.28 and later.</summary>
    /// <param name="sourceDirectory">Source directory descriptor.</param>
    /// <param name="source">UTF-8 source name.</param>
    /// <param name="destinationDirectory">Destination directory descriptor.</param>
    /// <param name="destination">UTF-8 destination name.</param>
    /// <param name="flags">Rename flags.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "renameat2", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int RenameAt2(int sourceDirectory, string source, int destinationDirectory, string destination, uint flags);

    /// <summary>Calls open(2) without O_CREAT, so the variadic mode argument is never read.</summary>
    /// <param name="path">UTF-8 path.</param>
    /// <param name="flags">Open flags.</param>
    /// <returns>Descriptor, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Open(string path, int flags);

    /// <summary>Calls fsync(2).</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "fsync", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Fsync(int descriptor);

    /// <summary>Calls fsync(2) on a reference-counted handle.</summary>
    /// <remarks>The handle value carries the int descriptor in its low bits; x64 and Arm64 pass it in a full register.</remarks>
    /// <param name="handle">Open file handle.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "fsync", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int FsyncHandle(SafeFileHandle handle);

    /// <summary>Calls close(2).</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "close", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Close(int descriptor);
}

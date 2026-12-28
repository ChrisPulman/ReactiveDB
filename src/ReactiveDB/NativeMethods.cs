// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Native AOT-compatible bindings to the POSIX C library and Windows kernel32 for stable-storage barriers.</summary>
/// <remarks>
/// Signatures are blittable, so <see cref="LibraryImportAttribute"/> forwards directly to the platform without a generated stub.
/// Each wrapper reads <see cref="Marshal.GetLastSystemError"/> immediately after the call, as a generated stub would.
/// Raw handles are owned by <see cref="StorageBarrier"/> for one barrier and are never exposed through a <c>SafeHandle</c>.
/// </remarks>
internal static unsafe partial class NativeMethods
{
    /// <summary>Darwin F_FULLFSYNC, which asks the drive to flush its write cache.</summary>
    private const int FullFileSync = 51;

    /// <summary>GENERIC_WRITE, required by FlushFileBuffers.</summary>
    private const uint GenericWrite = 0x40000000;

    /// <summary>FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE.</summary>
    private const uint ShareAll = 0x7;

    /// <summary>OPEN_EXISTING, which never creates the path.</summary>
    private const uint OpenExisting = 3;

    /// <summary>FILE_FLAG_BACKUP_SEMANTICS, required to open a directory and harmless for a file.</summary>
    private const uint BackupSemantics = 0x02000000;

    /// <summary>Opens an existing file or directory read-only with open(2).</summary>
    /// <param name="path">File or directory path.</param>
    /// <param name="flags">Additional open flags; O_RDONLY is zero.</param>
    /// <returns>The descriptor, or -1, and the captured errno.</returns>
    internal static (nint Handle, int Error) OpenPosix(string path, int flags)
    {
        var bytes = Encoding.UTF8.GetBytes($"{path}\0");
        fixed (byte* pointer = &bytes[0])
        {
            return (Open(pointer, flags), Marshal.GetLastSystemError());
        }
    }

    /// <summary>Opens an existing file or directory for writing with CreateFileW, as FlushFileBuffers requires.</summary>
    /// <param name="path">File or directory path.</param>
    /// <returns>The handle, or INVALID_HANDLE_VALUE (-1), and the captured Win32 error.</returns>
    internal static (nint Handle, int Error) OpenWindows(string path)
    {
        var nativePath = WindowsNativePath.FromFullPath(Path.GetFullPath(path));
        fixed (char* pointer = &nativePath.GetPinnableReference())
        {
            return (CreateFile(pointer, GenericWrite, ShareAll, 0, OpenExisting, BackupSemantics, 0), Marshal.GetLastSystemError());
        }
    }

    /// <summary>Calls fsync(2) once.</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Whether it succeeded, and the captured errno.</returns>
    internal static (bool Succeeded, int Error) SyncPosix(nint descriptor) => (Fsync((int)descriptor) == 0, Marshal.GetLastSystemError());

    /// <summary>Calls fcntl(F_FULLFSYNC) once.</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Whether it succeeded, and the captured errno.</returns>
    internal static (bool Succeeded, int Error) SyncDarwin(nint descriptor) => (Control((int)descriptor, FullFileSync) != -1, Marshal.GetLastSystemError());

    /// <summary>Calls FlushFileBuffers once.</summary>
    /// <param name="handle">Writable handle.</param>
    /// <returns>Whether it succeeded, and the captured Win32 error.</returns>
    internal static (bool Succeeded, int Error) SyncWindows(nint handle) => (FlushFileBuffers(handle) != 0, Marshal.GetLastSystemError());

    /// <summary>Calls close(2) once.</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Whether it succeeded, and the captured errno.</returns>
    internal static (bool Succeeded, int Error) ClosePosix(nint descriptor) => (Close((int)descriptor) == 0, Marshal.GetLastSystemError());

    /// <summary>Calls CloseHandle once.</summary>
    /// <param name="handle">Open handle.</param>
    /// <returns>Whether it succeeded, and the captured Win32 error.</returns>
    internal static (bool Succeeded, int Error) CloseWindows(nint handle) => (CloseHandle(handle) != 0, Marshal.GetLastSystemError());

    /// <summary>Calls open(2) without O_CREAT, so the variadic mode argument is never read.</summary>
    /// <param name="path">Null-terminated UTF-8 path.</param>
    /// <param name="flags">Open flags.</param>
    /// <returns>Descriptor, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "open")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Open(byte* path, int flags);

    /// <summary>Calls fsync(2).</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "fsync")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Fsync(int descriptor);

    /// <summary>Calls fcntl(2) with a command that takes no variadic argument.</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <param name="command">Command without an argument.</param>
    /// <returns>A non-negative value, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "fcntl")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Control(int descriptor, int command);

    /// <summary>Calls close(2).</summary>
    /// <param name="descriptor">Open descriptor.</param>
    /// <returns>Zero, or -1.</returns>
    [LibraryImport("libc", EntryPoint = "close")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Close(int descriptor);

    /// <summary>Calls CreateFileW.</summary>
    /// <param name="path">Null-terminated UTF-16 path.</param>
    /// <param name="access">Desired access.</param>
    /// <param name="shareMode">Sharing mode.</param>
    /// <param name="securityAttributes">Security attributes pointer.</param>
    /// <param name="creationDisposition">Creation disposition.</param>
    /// <param name="flagsAndAttributes">Flags and attributes.</param>
    /// <param name="templateFile">Template handle.</param>
    /// <returns>A handle, or INVALID_HANDLE_VALUE.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint CreateFile(char* path, uint access, uint shareMode, nint securityAttributes, uint creationDisposition, uint flagsAndAttributes, nint templateFile);

    /// <summary>Calls FlushFileBuffers.</summary>
    /// <param name="handle">Writable handle.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "FlushFileBuffers")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int FlushFileBuffers(nint handle);

    /// <summary>Calls CloseHandle.</summary>
    /// <param name="handle">Open handle.</param>
    /// <returns>Nonzero on success.</returns>
    [LibraryImport("kernel32.dll", EntryPoint = "CloseHandle")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial int CloseHandle(nint handle);
}

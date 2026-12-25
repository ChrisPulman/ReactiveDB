// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace ReactiveDB.UI.Platform;

/// <summary>Native AOT-compatible bindings to the Windows shell and macOS Launch Services.</summary>
internal static partial class NativeMethods
{
    /// <summary>The CoreFoundation framework.</summary>
    private const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";

    /// <summary>The framework that exports Launch Services.</summary>
    private const string CoreServices = "/System/Library/Frameworks/CoreServices.framework/CoreServices";

    /// <summary>Calls SHChangeNotify.</summary>
    /// <param name="eventId">The change.</param>
    /// <param name="flags">The meaning of the items.</param>
    /// <param name="firstItem">The first affected item, or zero.</param>
    /// <param name="secondItem">The other affected item, or zero.</param>
    [SupportedOSPlatform("windows")]
    [LibraryImport("shell32.dll", EntryPoint = "SHChangeNotify")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void NotifyShell(int eventId, uint flags, nint firstItem, nint secondItem);

    /// <summary>Calls AllowSetForegroundWindow.</summary>
    /// <param name="process">The process that may bring its window to the front, or -1 for every process.</param>
    /// <returns>Whether this process had the right to allow it.</returns>
    [SupportedOSPlatform("windows")]
    [LibraryImport("user32.dll", EntryPoint = "AllowSetForegroundWindow")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool AllowForeground(int process);

    /// <summary>Calls GlobalMemoryStatusEx.</summary>
    /// <param name="status">A MEMORYSTATUSEX, which starts with its own length.</param>
    /// <returns>Whether the memory was measured.</returns>
    [SupportedOSPlatform("windows")]
    [LibraryImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReadMemory(Span<ulong> status);

    /// <summary>Calls CredWriteW.</summary>
    /// <param name="credential">The CREDENTIALW structure as 64-bit words.</param>
    /// <param name="flags">Zero.</param>
    /// <returns>Whether the credential is stored.</returns>
    [SupportedOSPlatform("windows")]
    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool WriteCredential([In] long[] credential, uint flags);

    /// <summary>Calls CredReadW.</summary>
    /// <param name="target">The name.</param>
    /// <param name="type">The kind of credential.</param>
    /// <param name="flags">Zero.</param>
    /// <param name="credential">Receives an address that <see cref="FreeCredential"/> releases.</param>
    /// <returns>Whether the credential exists.</returns>
    [SupportedOSPlatform("windows")]
    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool ReadCredential(string target, uint type, uint flags, out nint credential);

    /// <summary>Calls CredDeleteW.</summary>
    /// <param name="target">The name.</param>
    /// <param name="type">The kind of credential.</param>
    /// <param name="flags">Zero.</param>
    /// <returns>Whether the credential existed.</returns>
    [SupportedOSPlatform("windows")]
    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", StringMarshalling = StringMarshalling.Utf16)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static partial bool DeleteCredential(string target, uint type, uint flags);

    /// <summary>Calls CredFree.</summary>
    /// <param name="credential">The address returned by <see cref="ReadCredential"/>.</param>
    [SupportedOSPlatform("windows")]
    [LibraryImport("advapi32.dll", EntryPoint = "CredFree")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    internal static partial void FreeCredential(nint credential);

    /// <summary>Calls CFStringCreateWithCString.</summary>
    /// <param name="allocator">Zero for the default allocator.</param>
    /// <param name="value">The text.</param>
    /// <param name="encoding">The text encoding.</param>
    /// <returns>An owned string, or zero.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreFoundation, EntryPoint = "CFStringCreateWithCString", StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CreateString(nint allocator, string value, uint encoding);

    /// <summary>Calls CFStringCompare.</summary>
    /// <param name="first">The first string.</param>
    /// <param name="second">The second string.</param>
    /// <param name="options">The comparison flags.</param>
    /// <returns>Zero when the strings are equal.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreFoundation, EntryPoint = "CFStringCompare")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CompareStrings(nint first, nint second, nuint options);

    /// <summary>Calls CFURLCreateFromFileSystemRepresentation.</summary>
    /// <param name="allocator">Zero for the default allocator.</param>
    /// <param name="path">The UTF-8 path.</param>
    /// <param name="length">The path length in bytes.</param>
    /// <param name="isDirectory">Nonzero for a directory.</param>
    /// <returns>An owned URL, or zero.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreFoundation, EntryPoint = "CFURLCreateFromFileSystemRepresentation")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CreateUrl(nint allocator, [In] byte[] path, nint length, byte isDirectory);

    /// <summary>Calls CFRelease, which aborts the process when given zero.</summary>
    /// <param name="value">An owned object.</param>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreFoundation, EntryPoint = "CFRelease")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial void Release(nint value);

    /// <summary>Calls LSRegisterURL.</summary>
    /// <param name="url">The bundle URL.</param>
    /// <param name="update">Nonzero to replace an existing record.</param>
    /// <returns>Zero, or an error.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreServices, EntryPoint = "LSRegisterURL")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int RegisterUrl(nint url, byte update);

    /// <summary>Calls LSSetDefaultRoleHandlerForContentType.</summary>
    /// <param name="contentType">The type identifier.</param>
    /// <param name="role">The roles to assign.</param>
    /// <param name="bundleIdentifier">The bundle identifier.</param>
    /// <returns>Zero, or an error.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreServices, EntryPoint = "LSSetDefaultRoleHandlerForContentType")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial int SetDefaultHandler(nint contentType, uint role, nint bundleIdentifier);

    /// <summary>Calls LSCopyDefaultRoleHandlerForContentType.</summary>
    /// <param name="contentType">The type identifier.</param>
    /// <param name="role">The roles to query.</param>
    /// <returns>An owned bundle identifier, or zero.</returns>
    [SupportedOSPlatform("macos")]
    [LibraryImport(CoreServices, EntryPoint = "LSCopyDefaultRoleHandlerForContentType")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    internal static partial nint CopyDefaultHandler(nint contentType, uint role);
}

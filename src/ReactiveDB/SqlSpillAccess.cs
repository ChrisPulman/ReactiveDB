// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.Versioning;

namespace ReactiveDB;

/// <summary>Creates spill directories and files that other users cannot read.</summary>
/// <param name="fileModes">Whether the host uses Unix file modes.</param>
/// <remarks>Windows files inherit the access rules of the configured directory. They are opened without sharing and are deleted when their handle closes.</remarks>
internal sealed class SqlSpillAccess(bool fileModes)
{
    /// <summary>Buffer of each open file, so that short rows do not need a system call each.</summary>
    private const int BufferBytes = 4096;

    /// <summary>Gets the access policy of the current operating system.</summary>
    internal static SqlSpillAccess Host { get; } = new(!OperatingSystem.IsWindows());

    /// <summary>Gets a value indicating whether the host uses Unix file modes.</summary>
    [UnsupportedOSPlatformGuard("windows")]
    private bool FileModes { get; } = fileModes;

    /// <summary>Creates a directory for the current user.</summary>
    /// <param name="path">Directory path.</param>
    internal void CreateDirectory(string path) => _ = FileModes
        ? Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)
        : Directory.CreateDirectory(path);

    /// <summary>Configures an exclusive temporary file with a small buffer.</summary>
    /// <returns>File options for the host.</returns>
    internal FileStreamOptions CreateOptions()
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            BufferSize = BufferBytes,
            Options = FileOptions.SequentialScan | FileOptions.DeleteOnClose,
        };
        if (FileModes)
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        return options;
    }
}

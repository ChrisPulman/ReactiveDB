// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Platform;

/// <summary>Lets one window at a time change the files of a profile. Several windows, and other processes of the same user, wait for each other.</summary>
internal static class ProfileLock
{
    /// <summary>Name of the file that is held during a change. It stays, because removing it would let two windows hold different files.</summary>
    internal const string FileName = "profile.lock";

    /// <summary>Error of Windows for a file that another process holds.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>Error of Linux for a lock that another process holds.</summary>
    private const int LinuxWouldBlock = 11;

    /// <summary>Error of macOS for a lock that another process holds.</summary>
    private const int MacWouldBlock = 35;

    /// <summary>Time between two attempts. A change needs a few milliseconds.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    /// <summary>Longest wait. A window that holds the file for longer does not respond any more.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    /// <summary>Waits until no other window changes a file of the folder.</summary>
    /// <param name="folder">Existing folder of the profile.</param>
    /// <returns>The held file. The next window continues when it is disposed, or when this process ends.</returns>
    /// <exception cref="IOException">Another window held the folder for too long.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be changed.</exception>
    internal static async Task<FileStream> EnterAsync(string folder)
    {
        var path = Path.Combine(folder, FileName);
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None, BufferSize = 0 };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        var started = TimeProvider.System.GetTimestamp();
        using var timer = new PeriodicTimer(Interval);
        while (true)
        {
            try
            {
                return new(path, options);
            }
            catch (IOException error) when (error.HResult is SharingViolation or LinuxWouldBlock or MacWouldBlock)
            {
                if (TimeProvider.System.GetElapsedTime(started) >= Patience)
                {
                    throw;
                }
            }

            _ = await timer.WaitForNextTickAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}

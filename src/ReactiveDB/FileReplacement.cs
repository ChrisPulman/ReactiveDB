// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Publishes staged paths and removes empty directories with bounded Windows filesystem retries.</summary>
internal static class FileReplacement
{
    /// <summary>HRESULT for Win32 ERROR_ACCESS_DENIED.</summary>
    private const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>HRESULT for Win32 ERROR_SHARING_VIOLATION.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

    /// <summary>HRESULT for Win32 ERROR_DIR_NOT_EMPTY, including delete-pending children.</summary>
    private const int DirectoryNotEmpty = unchecked((int)0x80070091);

    /// <summary>Initial delay in milliseconds before retrying a rename.</summary>
    private const int InitialDelayMilliseconds = 5;

    /// <summary>Maximum delay between attempts.</summary>
    private const int MaximumDelayMilliseconds = 100;

    /// <summary>Retry window after the initial Windows denial.</summary>
    private const int RetryBudgetMilliseconds = 1_500;

    /// <summary>Factor by which the delay grows after each denial.</summary>
    private const int DelayMultiplier = 2;

    /// <summary>Moves the staged file before any publication barrier or in-memory state change.</summary>
    /// <param name="staged">File already flushed to stable storage.</param>
    /// <param name="destination">Publication path.</param>
    /// <param name="overwrite">Whether an existing checkpoint may be replaced.</param>
    /// <param name="token">Cancels publication before a rename attempt.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Move(string staged, string destination, bool overwrite, CancellationToken token) =>
        Move(staged, destination, overwrite, OperatingSystem.IsWindows(), File.Move, token);

    /// <summary>Runs the rename with the selected platform policy and filesystem operation.</summary>
    /// <param name="staged">File already flushed to stable storage.</param>
    /// <param name="destination">Publication path.</param>
    /// <param name="overwrite">Whether an existing checkpoint may be replaced.</param>
    /// <param name="windows">Whether to enable the Windows rename policy.</param>
    /// <param name="move">Atomic filesystem rename.</param>
    /// <param name="token">Cancels publication before a rename attempt.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Move(string staged, string destination, bool overwrite, bool windows, Action<string, string, bool> move, CancellationToken token) =>
        Retry((staged, destination, overwrite, move), static state => state.move(state.staged, state.destination, state.overwrite), windows, false, token);

    /// <summary>Removes an empty directory after its delete-on-close handles have closed.</summary>
    /// <param name="path">Owned directory; foreign contents are never removed.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DeleteEmptyDirectory(string path) => DeleteEmptyDirectory(path, OperatingSystem.IsWindows(), Directory.Delete);

    /// <summary>Runs empty-directory deletion with the selected platform policy and filesystem operation.</summary>
    /// <param name="path">Owned directory.</param>
    /// <param name="windows">Whether to retry Windows delete-pending failures.</param>
    /// <param name="delete">Nonrecursive filesystem deletion.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DeleteEmptyDirectory(string path, bool windows, Action<string> delete) =>
        Retry((path, delete), static state => state.delete(state.path), windows, true, CancellationToken.None);

    /// <summary>Moves a closed directory to a vacant destination on the same volume.</summary>
    /// <param name="source">Directory to rename.</param>
    /// <param name="destination">Publication path.</param>
    /// <param name="token">Cancels publication before a rename attempt.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void MoveDirectory(string source, string destination, CancellationToken token) =>
        Move(source, destination, false, OperatingSystem.IsWindows(), static (from, to, _) => Directory.Move(from, to), token);

    /// <summary>Removes a staging file and preserves an earlier failure if cleanup also fails.</summary>
    /// <param name="staged">Staging path.</param>
    /// <param name="failure">Earlier publication failure, if any.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DeleteStaged(string staged, Exception? failure) => Discard(staged, failure, File.Delete);

    /// <summary>Removes a staging directory and preserves an earlier failure if cleanup also fails.</summary>
    /// <param name="staged">Staging directory.</param>
    /// <param name="failure">Earlier publication failure, if any.</param>
    internal static void DeleteStagedDirectory(string staged, Exception? failure)
    {
        if (Directory.Exists(staged))
        {
            Discard(staged, failure, static path => Directory.Delete(path, true));
        }
    }

    /// <summary>Runs a staging cleanup and attaches its filesystem error to an earlier failure.</summary>
    /// <param name="staged">Staging path.</param>
    /// <param name="failure">Earlier publication failure, if any.</param>
    /// <param name="delete">Filesystem deletion.</param>
    internal static void Discard(string staged, Exception? failure, Action<string> delete)
    {
        try
        {
            delete(staged);
        }
        catch (Exception cleanup) when (failure is not null && cleanup is IOException or UnauthorizedAccessException)
        {
            failure.Data["ReactiveDB.StagingCleanupFailure"] = cleanup;
        }
    }

    /// <summary>Retries transient Windows denials without allocating a closure for the filesystem operation.</summary>
    /// <typeparam name="TState">Type holding the arguments for each attempt.</typeparam>
    /// <param name="state">Filesystem operation arguments.</param>
    /// <param name="operation">Filesystem operation.</param>
    /// <param name="windows">Whether to use the Windows retry policy.</param>
    /// <param name="emptyDirectory">Whether delete-pending children may delay an empty-directory removal.</param>
    /// <param name="token">Cancellation before an operation attempt.</param>
    private static void Retry<TState>(TState state, Action<TState> operation, bool windows, bool emptyDirectory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            operation(state);
        }
        catch (Exception error) when (CanRetry(windows, error.HResult, emptyDirectory))
        {
            var started = Stopwatch.GetTimestamp();
            var delay = InitialDelayMilliseconds;
            while (true)
            {
                var remaining = RetryBudgetMilliseconds - (int)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (remaining <= 0)
                {
                    throw;
                }

                _ = token.WaitHandle.WaitOne(Math.Min(remaining, delay));
                token.ThrowIfCancellationRequested();
                try
                {
                    operation(state);
                    return;
                }
                catch (Exception retryError) when (CanRetry(windows, retryError.HResult, emptyDirectory))
                {
                    // Preserve the first filesystem exception if the denial persists.
                }

                delay = Math.Min(delay * DelayMultiplier, MaximumDelayMilliseconds);
            }
        }
    }

    /// <summary>Identifies Windows failures that can clear after a foreign handle closes.</summary>
    /// <param name="windows">Whether the operation ran on Windows.</param>
    /// <param name="result">HRESULT from the filesystem exception.</param>
    /// <param name="emptyDirectory">Whether delete-pending children may delay deletion.</param>
    /// <returns>Whether to retry the operation.</returns>
    private static bool CanRetry(bool windows, int result, bool emptyDirectory) =>
        windows && (result is AccessDenied or SharingViolation || (emptyDirectory && result == DirectoryNotEmpty));
}

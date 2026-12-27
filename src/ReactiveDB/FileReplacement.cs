// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Publishes staged files and directories with a bounded retry for Windows rename denials.</summary>
internal static class FileReplacement
{
    /// <summary>HRESULT for Win32 ERROR_ACCESS_DENIED.</summary>
    private const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>HRESULT for Win32 ERROR_SHARING_VIOLATION.</summary>
    private const int SharingViolation = unchecked((int)0x80070020);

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
    internal static void Move(string staged, string destination, bool overwrite, bool windows, Action<string, string, bool> move, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            move(staged, destination, overwrite);
        }
        catch (Exception error) when (CanRetry(windows, error.HResult))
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
                    move(staged, destination, overwrite);
                    return;
                }
                catch (Exception retryError) when (CanRetry(windows, retryError.HResult))
                {
                    // Preserve the first rename exception if the denial persists.
                }

                delay = Math.Min(delay * DelayMultiplier, MaximumDelayMilliseconds);
            }
        }
    }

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
    internal static void DeleteStaged(string staged, Exception? failure)
    {
        try
        {
            File.Delete(staged);
        }
        catch (Exception cleanup) when (failure is not null && cleanup is IOException or UnauthorizedAccessException)
        {
            failure.Data["ReactiveDB.StagingCleanupFailure"] = cleanup;
        }
    }

    /// <summary>Removes a staging directory and preserves an earlier failure if cleanup also fails.</summary>
    /// <param name="staged">Staging directory.</param>
    /// <param name="failure">Earlier publication failure, if any.</param>
    internal static void DeleteStagedDirectory(string staged, Exception? failure)
    {
        if (!Directory.Exists(staged))
        {
            return;
        }

        try
        {
            Directory.Delete(staged, true);
        }
        catch (Exception cleanup) when (failure is not null && cleanup is IOException or UnauthorizedAccessException)
        {
            failure.Data["ReactiveDB.StagingCleanupFailure"] = cleanup;
        }
    }

    /// <summary>Identifies the two Windows rename results that can clear on retry.</summary>
    /// <param name="windows">Whether the rename ran on Windows.</param>
    /// <param name="result">HRESULT from the rename exception.</param>
    /// <returns>Whether to retry the rename.</returns>
    private static bool CanRetry(bool windows, int result) => windows && result is AccessDenied or SharingViolation;
}

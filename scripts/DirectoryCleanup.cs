// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Verification;

/// <summary>Deletes owned temporary directories after child processes release their files.</summary>
internal static class DirectoryCleanup
{
    /// <summary>Retries cleanup while Windows closes or scans recently executed files.</summary>
    /// <param name="root">The owned temporary directory.</param>
    /// <returns>Completion of the deletion.</returns>
    /// <exception cref="IOException">The directory remains inaccessible after all retries.</exception>
    internal static async Task DeleteAsync(DirectoryInfo root)
    {
        const int Retries = 20;
        const int DelayMilliseconds = 500;
        for (var retry = 0; retry < Retries; retry++)
        {
            try
            {
                root.Delete(recursive: true);
                return;
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(DelayMilliseconds);
            }
        }

        root.Delete(recursive: true);
    }
}

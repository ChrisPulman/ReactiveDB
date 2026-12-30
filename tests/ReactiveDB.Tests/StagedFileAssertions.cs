// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recovery cleanup before tearing down a staged file's parent directory.</summary>
internal static class StagedFileAssertions
{
    /// <summary>Requires removal or a live Windows sharing violation on the exact staged file.</summary>
    /// <param name="path">The test's staged checkpoint or journal segment.</param>
    /// <returns>Completion after any pending Windows unlink.</returns>
    internal static async Task AssertDiscardedAsync(string path)
    {
        const int sharingViolation = unchecked((int)0x80070020);
        const int timeoutSeconds = 10;
        if (!OperatingSystem.IsWindows())
        {
            await Assert.That(File.Exists(path)).IsFalse();
            return;
        }

        // DeleteOnClose can leave a delete-pending directory entry that File.Exists cannot see.
        // Subscribe before enumeration so the last handle closing cannot race the check.
        var directory = Path.GetDirectoryName(path)!;
        var name = Path.GetFileName(path);
        var deleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var watcher = new FileSystemWatcher(directory, name) { NotifyFilter = NotifyFilters.FileName };
        watcher.Deleted += (_, _) => deleted.TrySetResult();
        watcher.Error += (_, error) => deleted.TrySetException(error.GetException());
        watcher.EnableRaisingEvents = true;
        if (Directory.GetFiles(directory, name).Length == 0)
        {
            return;
        }

        try
        {
            using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException error) when (error.HResult == sharingViolation)
        {
            // LeftoverFiles cannot take exclusive ownership while another handle is open.
            return;
        }
        catch (FileNotFoundException)
        {
            // The entry disappeared between enumeration and open.
        }
        catch (UnauthorizedAccessException)
        {
            // A delete-pending entry denies opens. Require actual deletion, never accept denial alone.
            await deleted.Task.WaitAsync(TimeSpan.FromSeconds(timeoutSeconds));
        }

        await Assert.That(Directory.GetFiles(directory, name)).IsEmpty();
    }
}

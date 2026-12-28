// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests;

/// <summary>A unique directory removed after a test. Files that stay open fail the test on Linux too, because Windows does not remove them.</summary>
internal sealed class TemporaryDirectory : IDisposable
{
    /// <summary>Files that are open in this process on Linux.</summary>
    private const string OpenFiles = "/proc/self/fd";

    /// <summary>Time in which work that was stopped has to close its files.</summary>
    private static readonly TimeSpan Limit = TestHangGuard.Duration;

    /// <summary>Gets the directory path.</summary>
    internal string Path { get; } = Directory.CreateTempSubdirectory("reactivedb-ui-").FullName;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!SpinWait.SpinUntil(TryDelete, Limit))
        {
            Delete();
        }
    }

    /// <summary>Creates a path inside the directory.</summary>
    /// <param name="name">File name.</param>
    /// <returns>The full path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string File(string name) => System.IO.Path.Combine(Path, name);

    /// <summary>Deletes the directory unless a file in it is open.</summary>
    /// <returns>Whether it was deleted.</returns>
    private bool TryDelete()
    {
        try
        {
            Delete();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>Deletes the directory.</summary>
    /// <exception cref="IOException">A file in it is open.</exception>
    private void Delete()
    {
        if (OperatingSystem.IsLinux())
        {
            // procfs reports the physical location even when TMPDIR contains links.
            var prefix = ReactiveDB.UI.Updates.Replacement.PhysicalPath(Path) + System.IO.Path.DirectorySeparatorChar;
            foreach (var entry in Directory.EnumerateFiles(OpenFiles))
            {
                if (new FileInfo(entry).LinkTarget is { } target && target.StartsWith(prefix, StringComparison.Ordinal))
                {
                    throw new IOException($"The file '{target}' is still open, so Windows would not delete it.");
                }
            }
        }

        Directory.Delete(Path, true);
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;

namespace ReactiveDB.UI.Platform;

/// <summary>Runs desktop cache tools found on the search path.</summary>
/// <param name="searchPath">The PATH value.</param>
internal sealed class LinuxDesktopTools(string? searchPath) : ILinuxDesktopTools
{
    /// <summary>How long one tool may run.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public async Task<bool> RefreshAsync(string tool, string directory, CancellationToken cancellationToken)
    {
        if (Find(tool) is not { } executable)
        {
            return true;
        }

        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add(directory);

        using var process = new Process { StartInfo = start };
        try
        {
            if (!process.Start())
            {
                return false;
            }
        }
        catch (Win32Exception)
        {
            return false;
        }

        // Draining both pipes keeps a tool with many warnings from blocking.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout);
        var output = process.StandardOutput.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
        var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
        try
        {
#if NET11_0_OR_GREATER
            var status = await process.WaitForExitStatusAsync(deadline.Token).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            return status is { ExitCode: 0, Signal: null, Canceled: false };
#else
            await process.WaitForExitAsync(deadline.Token).ConfigureAwait(false);
            return process.ExitCode == 0;
#endif
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            // The readers must stop before the process closes their pipes.
            await Task.WhenAll(output, errors).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    /// <summary>Finds a tool in the absolute search path entries, so the working directory is never searched.</summary>
    /// <param name="tool">The tool name.</param>
    /// <returns>The executable, or <see langword="null"/>.</returns>
    private string? Find(string tool)
    {
        foreach (var directory in (searchPath ?? string.Empty).Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(directory))
            {
                continue;
            }

            var candidate = Path.Combine(directory, tool);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}

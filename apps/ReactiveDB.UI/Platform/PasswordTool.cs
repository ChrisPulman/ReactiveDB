// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.ComponentModel;
using System.Diagnostics;

namespace ReactiveDB.UI.Platform;

/// <summary>Runs a tool that keeps passwords. Passwords pass through pipes, because other programs can read the arguments of a process.</summary>
internal static class PasswordTool
{
    /// <summary>How long the user can take to unlock the store.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    /// <summary>Runs a tool.</summary>
    /// <param name="path">Full path of the tool.</param>
    /// <param name="arguments">Arguments without secrets.</param>
    /// <param name="input">Text for its standard input.</param>
    /// <param name="cancellationToken">Stops the tool.</param>
    /// <returns>Its output, or null after a failure.</returns>
    internal static async Task<string?> RunAsync(string path, IReadOnlyList<string> arguments, string input, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Timeout);
        try
        {
            if (!process.Start())
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, deadline.Token);
            await process.StandardInput.WriteAsync(input.AsMemory(), deadline.Token).ConfigureAwait(false);
            process.StandardInput.Close();
            var isDone = await FinishAsync(process, deadline.Token).ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            var text = await output.ConfigureAwait(false);
            return isDone ? text : null;
        }
        catch (Exception error) when (error is Win32Exception or IOException || (error is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
        finally
        {
            Stop(process);
        }
    }

    /// <summary>Waits until a tool ends.</summary>
    /// <param name="process">Tool.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Whether it succeeded.</returns>
    private static async Task<bool> FinishAsync(Process process, CancellationToken cancellationToken)
    {
#if NET11_0_OR_GREATER
        var status = await process.WaitForExitStatusAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return status is { ExitCode: 0, Signal: null, Canceled: false };
#else
        await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
        return process.ExitCode == 0;
#endif
    }

    /// <summary>Ends a tool that still runs.</summary>
    /// <param name="process">Tool.</param>
    private static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // The tool was never started.
        }
    }
}

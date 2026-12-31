// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB;

namespace PlatformEngine;

/// <summary>Bounds the whole qualification, including synchronous file operations and asynchronous disposal.</summary>
/// <param name="deadline">Cancellation for operations that support it.</param>
internal sealed class Qualification(CancellationTokenSource deadline)
{
    /// <summary>Time allowed for an individual operation.</summary>
    private static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Current operation, also read by the deadline observer.</summary>
    private string _step = "starting qualification";

    /// <summary>Gets cancellation for the current qualification.</summary>
    internal CancellationToken Token { get; } = deadline.Token;

    /// <summary>Runs the body separately so a blocking call cannot prevent arming the deadline.</summary>
    /// <param name="body">Qualification including cleanup.</param>
    /// <param name="name">TUnit test name.</param>
    /// <returns>Completion of the qualification.</returns>
    /// <exception cref="TimeoutException">A step or the entire qualification exceeded its deadline.</exception>
    internal static async Task RunAsync(Func<Qualification, Task> body, [CallerMemberName] string name = "")
    {
        using var cancellation = new CancellationTokenSource(StepTimeout);
        var qualification = new Qualification(cancellation);
        var work = Task.Run(() => body(qualification), cancellation.Token);
        try
        {
            await work.WaitAsync(TestHangGuard.Duration, cancellation.Token);
        }
        catch (OperationCanceledException error) when (cancellation.IsCancellationRequested)
        {
            throw new TimeoutException($"{name} exceeded {StepTimeout} during {Volatile.Read(ref qualification._step)}.", error);
        }
        catch (TimeoutException error) when (!work.IsCompleted)
        {
            var step = Volatile.Read(ref qualification._step);
            _ = cancellation.CancelAsync();
            throw new TimeoutException($"{name} exceeded {TestHangGuard.Duration} during {step}.", error);
        }
    }

    /// <summary>Includes creation and removal of the database directory in the deadline.</summary>
    /// <param name="prefix">Temporary directory prefix.</param>
    /// <param name="body">Database qualification.</param>
    /// <param name="name">TUnit test name.</param>
    /// <returns>Completion including cleanup.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task RunInDirectoryAsync(string prefix, Func<Qualification, string, Task> body, [CallerMemberName] string name = "") =>
        RunAsync(
            async guard =>
            {
                guard.Step("creating temporary directory");
                var directory = Directory.CreateTempSubdirectory(prefix);
                try
                {
                    await body(guard, directory.FullName);
                }
                finally
                {
                    guard.Step("deleting temporary directory");
                    directory.Delete(recursive: true);
                }
            },
            name);

    /// <summary>Records the operation about to start.</summary>
    /// <param name="step">Description for timeout diagnostics.</param>
    internal void Step(string step)
    {
        // Preserve the stalled operation when cancellation unwinds through cleanup.
        if (Token.IsCancellationRequested)
        {
            return;
        }

        Volatile.Write(ref _step, step);
        deadline.CancelAfter(StepTimeout);
    }
}

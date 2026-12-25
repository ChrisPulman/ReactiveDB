// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB.UI.State;

/// <summary>One running operation.</summary>
/// <param name="request">Description.</param>
internal sealed class WorkItem(WorkRequest request) : IProgress<WorkProgress>, IDisposable
{
    /// <summary>Start time.</summary>
    private readonly long _started = Stopwatch.GetTimestamp();

    /// <summary>Stops the operation.</summary>
    private readonly CancellationTokenSource _canceling = new();

    /// <summary>Completes when the operation has ended.</summary>
    private readonly TaskCompletionSource _ending = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Latest progress, written by worker threads.</summary>
    private WorkProgress? _progress;

    /// <summary>Gets the description.</summary>
    internal string Text { get; } = request.Text;

    /// <summary>Gets the source reserved by the operation, or null.</summary>
    internal object? Exclusive { get; } = request.Exclusive;

    /// <summary>Gets the source that is read until the operation ends, or null.</summary>
    internal object? Uses { get; } = request.Uses;

    /// <summary>Gets what is lost when the operation stops, or null when nothing is.</summary>
    internal string? Loss { get; } = request.Loss;

    /// <summary>Gets the latest progress, or null before the first report.</summary>
    internal WorkProgress? Progress => Volatile.Read(ref _progress);

    /// <summary>Gets the time since the start.</summary>
    internal TimeSpan Elapsed => Stopwatch.GetElapsedTime(_started);

    /// <summary>Gets a value indicating whether cancellation was requested.</summary>
    internal bool IsCanceling { get; private set; }

    /// <summary>Gets the end of the operation, with or without a result.</summary>
    internal Task Ended => _ending.Task;

    /// <summary>Gets the token that stops the operation.</summary>
    internal CancellationToken Token => _canceling.Token;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Report(WorkProgress value) => Volatile.Write(ref _progress, value.Text is null ? value with { Text = Progress?.Text } : value);

    /// <inheritdoc/>
    public void Dispose()
    {
        _ending.SetResult();
        _canceling.Dispose();
    }

    /// <summary>Requests cancellation. Call from the interface thread.</summary>
    internal void Cancel()
    {
        if (_ending.Task.IsCompleted)
        {
            return;
        }

        IsCanceling = true;
        _ = _canceling.CancelAsync();
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>Runs operations on worker threads and publishes their progress and outcome.</summary>
internal sealed class WorkTracker : IDisposable
{
    /// <summary>Stops the current operation.</summary>
    private CancellationTokenSource? _canceling;

    /// <summary>Gets the running operation, or an empty string. Assigned on the interface thread.</summary>
    internal StateSignal<string> Activity { get; } = new(string.Empty);

    /// <summary>Gets the latest outcome.</summary>
    internal StateSignal<Notice> Latest { get; } = new(new(string.Empty, false));

    /// <inheritdoc/>
    public void Dispose()
    {
        _canceling?.Dispose();
        Activity.Dispose();
        Latest.Dispose();
    }

    /// <summary>Requests cancellation of the current operation.</summary>
    internal void Cancel() => _ = _canceling?.CancelAsync();

    /// <summary>Publishes an error.</summary>
    /// <param name="error">Failure.</param>
    internal void Report(Exception error) => Latest.Value = new(ErrorText.For(error), true);

    /// <summary>Publishes information.</summary>
    /// <param name="text">Message.</param>
    internal void Report(string text) => Latest.Value = new(text, false);

    /// <summary>Runs one operation. Call from the interface thread; results return there.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="work">Work for a worker thread.</param>
    /// <returns>Whether the work succeeded, and its result.</returns>
    internal async Task<(bool Succeeded, T? Result)> RunAsync<T>(string activity, Func<CancellationToken, Task<T>> work)
    {
        if (Activity.Value.Length != 0)
        {
            Report($"Wait until this finishes: {Activity.Value}");
            return default;
        }

        using var canceling = new CancellationTokenSource();
        _canceling = canceling;
        Activity.Value = activity;
        try
        {
            var result = await Task.Run(() => work(canceling.Token));
            return (true, result);
        }
        catch (Exception error)
        {
            Report(error);
            return default;
        }
        finally
        {
            _canceling = null;
            Activity.Value = string.Empty;
        }
    }
}

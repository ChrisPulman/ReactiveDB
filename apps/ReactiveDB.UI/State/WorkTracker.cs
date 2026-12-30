// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.State;

/// <summary>Runs operations on worker threads and publishes their progress and outcome. Call its members from the interface thread.</summary>
internal sealed class WorkTracker : IDisposable
{
    /// <summary>Gets the running operations, newest last.</summary>
    internal StateSignal<IReadOnlyList<WorkItem>> Items { get; } = new([]);

    /// <summary>Gets the latest outcome. Its text is empty when there is nothing to say.</summary>
    internal StateSignal<Notice> Latest { get; } = new(new(string.Empty, false));

    /// <inheritdoc/>
    public void Dispose()
    {
        Cancel();
        Items.Dispose();
        Latest.Dispose();
    }

    /// <summary>Runs a step of an operation whose other steps must run even when this one fails, such as closing.</summary>
    /// <param name="step">Step.</param>
    /// <returns>The failure, or null.</returns>
    internal static async Task<Exception?> TryAsync(Func<Task> step)
    {
        try
        {
            await step();
            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    /// <summary>Requests cancellation of every operation, and gives them time to remove what they left, such as incomplete files.</summary>
    /// <param name="limit">Longest wait.</param>
    /// <param name="others">Operations of dialogs, which are not in the list.</param>
    /// <returns>Completion of the operations, or of the wait.</returns>
    internal async Task EndAsync(TimeSpan limit, IReadOnlyList<WorkItem> others)
    {
        List<Task> ended = [];
        foreach (var item in (WorkItem[])[.. Items.Value, .. others])
        {
            item.Cancel();
            ended.Add(item.Ended);
        }

        await Task.WhenAll(ended)
            .WaitAsync(limit)
            .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
    }

    /// <summary>Requests cancellation of every operation.</summary>
    internal void Cancel()
    {
        foreach (var item in Items.Value)
        {
            item.Cancel();
        }
    }

    /// <summary>Publishes an error, which stays until it is dismissed or a later action succeeds.</summary>
    /// <param name="error">Failure.</param>
    internal void Report(Exception error) => Latest.Value = new(ErrorText.For(error), true);

    /// <summary>Publishes the result of a successful action, which replaces an earlier error.</summary>
    /// <param name="text">Message, or an empty string to clear the latest one.</param>
    internal void Report(string text) => Latest.Value = new(text, false);

    /// <summary>Publishes the text of an error, which stays like the other ones.</summary>
    /// <param name="text">Message.</param>
    internal void Fail(string text) => Latest.Value = new(text, true);

    /// <summary>Finds the operation that has reserved a source.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The operation, or null.</returns>
    internal WorkItem? Reserved(object source)
    {
        foreach (var item in Items.Value)
        {
            if (ReferenceEquals(item.Exclusive, source))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Finds an operation that needs a source until it ends, because it changes or reads the source.</summary>
    /// <param name="source">Source.</param>
    /// <returns>The operation, or null.</returns>
    internal WorkItem? Using(object source)
    {
        foreach (var item in Items.Value)
        {
            if (ReferenceEquals(item.Exclusive, source) || ReferenceEquals(item.Uses, source))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>Runs an operation beside all others. The result returns to the interface thread.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="activity">Present-tense description.</param>
    /// <param name="work">Work for a worker thread.</param>
    /// <returns>Whether the work succeeded, and its result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<(bool Succeeded, T? Result)> RunAsync<T>(string activity, Func<CancellationToken, Task<T>> work) =>
        RunAsync(new(activity), (_, token) => work(token));

    /// <summary>Runs an operation that can report progress and can reserve its source. The result returns to the interface thread.</summary>
    /// <typeparam name="T">Result type.</typeparam>
    /// <param name="request">Description and reserved source.</param>
    /// <param name="work">Work for a worker thread.</param>
    /// <returns>Whether the work succeeded, and its result. Failures are published.</returns>
    internal async Task<(bool Succeeded, T? Result)> RunAsync<T>(WorkRequest request, Func<IProgress<WorkProgress>, CancellationToken, Task<T>> work)
    {
        if (request.Exclusive is { } source && Reserved(source) is { } running)
        {
            Report(new InvalidOperationException($"Wait until this finishes, or cancel it: {running.Text}."));
            return default;
        }

        using var item = new WorkItem(request);
        var before = Latest.Value;
        Items.Value = [.. Items.Value, item];
        try
        {
            var result = await Task.Run(() => work(item, item.Token));

            // An error of another operation that ran at the same time has not been read yet.
            if (before.IsError && before == Latest.Value)
            {
                Report(string.Empty);
            }

            return (true, result);
        }
        catch (Exception error) when (item.IsCanceling && error is not UncertainCommandException)
        {
            Report($"Canceled: {request.Text}.");
            return default;
        }
        catch (Exception error)
        {
            Report(error);
            return default;
        }
        finally
        {
            Items.Value = Without(item);
        }
    }

    /// <summary>Removes a finished operation from the list.</summary>
    /// <param name="ended">Finished operation.</param>
    /// <returns>The remaining operations.</returns>
    private List<WorkItem> Without(WorkItem ended)
    {
        var remaining = new List<WorkItem>(Items.Value.Count);
        foreach (var item in Items.Value)
        {
            if (!ReferenceEquals(item, ended))
            {
                remaining.Add(item);
            }
        }

        return remaining;
    }
}

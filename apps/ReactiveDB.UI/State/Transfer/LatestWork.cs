// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Transfer;

/// <summary>Runs work for changing input. Newer work stops the earlier one, so that only the latest answer arrives.</summary>
internal sealed class LatestWork : IDisposable
{
    /// <summary>Stops the current work, or null when none has started.</summary>
    private CancellationTokenSource? _current;

    /// <summary>Whether no more work starts.</summary>
    private bool _isClosed;

    /// <inheritdoc/>
    public void Dispose()
    {
        _isClosed = true;
        Cancel();
    }

    /// <summary>Stops the current work, whose answer is no longer wanted.</summary>
    internal void Cancel()
    {
        _current?.Cancel();
        _current?.Dispose();
        _current = null;
    }

    /// <summary>Runs work on a worker thread. The caller is a view, so the answer arrives on its thread.</summary>
    /// <typeparam name="T">Type of the answer.</typeparam>
    /// <param name="work">Work.</param>
    /// <returns>Whether this is still the latest work, with its answer. Failures of outdated work are ignored.</returns>
    internal async Task<(bool IsLatest, T? Answer)> RunAsync<T>(Func<CancellationToken, Task<T>> work)
    {
        if (_isClosed)
        {
            return default;
        }

        var source = new CancellationTokenSource();
        var token = source.Token;
        var earlier = _current;
        _current = source;
        if (earlier is not null)
        {
            await earlier.CancelAsync();
            earlier.Dispose();
        }

        try
        {
            var answer = await Task.Run(() => work(token), token);
            return (!token.IsCancellationRequested, answer);
        }
        catch when (token.IsCancellationRequested)
        {
            return default;
        }
    }
}

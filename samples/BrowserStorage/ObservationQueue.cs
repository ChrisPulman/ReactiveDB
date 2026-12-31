// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace ReactiveDB.Browser;

/// <summary>Collects the results of one reactive query until the sample asks for them.</summary>
internal sealed class ObservationQueue : IObserver<QueryObservation>, IDisposable
{
    /// <summary>Observations in their order.</summary>
    private readonly Channel<QueryObservation> _results = Channel.CreateUnbounded<QueryObservation>();

    /// <summary>Active subscription.</summary>
    private readonly IDisposable _subscription;

    /// <summary>Initializes a new instance of the <see cref="ObservationQueue"/> class.</summary>
    /// <param name="source">Reactive query.</param>
    internal ObservationQueue(IObservable<QueryObservation> source) => _subscription = source.Subscribe(this);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnCompleted() => _results.Writer.TryComplete();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnError(Exception error) => _results.Writer.TryComplete(error);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void OnNext(QueryObservation value) => _results.Writer.TryWrite(value);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _subscription.Dispose();

    /// <summary>Waits for the first result that contains a text.</summary>
    /// <param name="column">Column to search.</param>
    /// <param name="text">Expected text.</param>
    /// <returns>All values of the column in this result.</returns>
    internal async Task<string> WaitForAsync(string column, string text)
    {
        while (true)
        {
            var observation = await _results.Reader.ReadAsync();
            var values = new List<string>(observation.Rows.Length);
            foreach (var row in observation.Rows)
            {
                values.Add(Convert.ToString(row[column], CultureInfo.InvariantCulture)!);
            }

            if (values.Contains(text))
            {
                return string.Join(", ", values);
            }
        }
    }
}

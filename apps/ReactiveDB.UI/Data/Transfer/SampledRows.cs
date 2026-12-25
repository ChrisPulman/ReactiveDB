// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>The first rows of a stream together with the rest of it, so that the types are known before the first row is moved.</summary>
internal sealed class SampledRows
{
    /// <summary>Starts reading from the first row.</summary>
    private readonly Func<CancellationToken, IAsyncEnumerable<object?[]>> _open;

    /// <summary>First rows.</summary>
    private readonly List<object?[]> _sample;

    /// <summary>The rest of the first pass, or null after it was used.</summary>
    private IAsyncEnumerator<object?[]>? _rest;

    /// <summary>Initializes a new instance of the <see cref="SampledRows"/> class.</summary>
    /// <param name="open">Starts reading from the first row.</param>
    /// <param name="sample">First rows.</param>
    /// <param name="rest">The rest of the first pass.</param>
    private SampledRows(Func<CancellationToken, IAsyncEnumerable<object?[]>> open, List<object?[]> sample, IAsyncEnumerator<object?[]> rest)
    {
        _open = open;
        _sample = sample;
        _rest = rest;
    }

    /// <summary>Reads the first rows.</summary>
    /// <param name="open">Starts reading from the first row.</param>
    /// <param name="cancellationToken">Stops the work, including the rest of the first pass.</param>
    /// <returns>Rows.</returns>
    internal static async Task<SampledRows> ReadAsync(Func<CancellationToken, IAsyncEnumerable<object?[]>> open, CancellationToken cancellationToken)
    {
        var cursor = open(cancellationToken).GetAsyncEnumerator(cancellationToken);
        var sample = new List<object?[]>();
        try
        {
            while (sample.Count < RowShape.SampleRows && await cursor.MoveNextAsync().ConfigureAwait(false))
            {
                sample.Add(cursor.Current);
            }
        }
        catch
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
            throw;
        }

        return new(open, sample, cursor);
    }

    /// <summary>Finds the form that holds every value of a column in the first rows.</summary>
    /// <param name="column">Position of the column.</param>
    /// <returns>Form, which is text for a column without values.</returns>
    internal ColumnFormat Format(int column)
    {
        ColumnFormat? found = null;
        foreach (var row in _sample)
        {
            if (column >= row.Length || row[column] is not { } value)
            {
                continue;
            }

            var format = StoredFormats.Of(value);
            found = found is null ? format : StoredFormats.Widen(found, format);
        }

        return found ?? StoredFormats.Text;
    }

    /// <summary>Continues the first pass, or starts another one after that.</summary>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Every row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<object?[]> Open(CancellationToken cancellationToken) =>
        Interlocked.Exchange(ref _rest, null) is { } rest ? ContinueAsync(rest, cancellationToken) : _open(cancellationToken);

    /// <summary>Repeats the first rows and reads the rest.</summary>
    /// <param name="rest">The rest of the first pass.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Every row.</returns>
    private async IAsyncEnumerable<object?[]> ContinueAsync(IAsyncEnumerator<object?[]> rest, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var closing = rest.ConfigureAwait(false);
        foreach (var row in _sample)
        {
            yield return row;
        }

        while (await rest.MoveNextAsync().ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            yield return rest.Current;
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>Reads the rows of one side of a comparison and checks that their keys are complete, unique and in order.</summary>
/// <param name="side">Relation.</param>
/// <param name="names">Names of the key columns.</param>
/// <param name="read">Extracts the key values of a row in the form in which they are ordered. A missing value is null.</param>
/// <param name="rows">Rows in the order of the key.</param>
internal sealed class KeyedRows(CompareSide side, IReadOnlyList<string> names, Func<object?[], object?[]> read, IAsyncEnumerator<object?[]> rows) : IAsyncDisposable
{
    /// <summary>Gets the current row, or null after the last one.</summary>
    internal object?[]? Row { get; private set; }

    /// <summary>Gets the key of the current row.</summary>
    internal object[] Key { get; private set; } = [];

    /// <summary>Gets the number of rows read so far.</summary>
    internal long Count { get; private set; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => rows.DisposeAsync();

    /// <summary>Orders two keys.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    internal static int Compare(object[] left, object[] right)
    {
        for (var index = 0; index < left.Length; index++)
        {
            var order = KeyValue.Compare(left[index], right[index]);
            if (order != 0)
            {
                return order;
            }
        }

        return 0;
    }

    /// <summary>Reads the next row.</summary>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="InvalidOperationException">The rows cannot be compared by this key.</exception>
    internal async ValueTask<bool> MoveNextAsync()
    {
        if (!await rows.MoveNextAsync().ConfigureAwait(false))
        {
            Row = null;
            return false;
        }

        var previous = Key;
        var key = read(rows.Current);
        var missing = Array.IndexOf(key, null);
        if (missing >= 0)
        {
            throw new InvalidOperationException($"A row in {side.Label} has no value in '{names[missing]}'. Choose columns that identify every row.");
        }

        Row = rows.Current;
        Key = Array.ConvertAll(key, static value => value!);
        Count++;
        var order = previous.Length == 0 ? -1 : Compare(previous, Key);
        return order switch
        {
            0 => throw new InvalidOperationException($"Several rows in {side.Label} have the key {Describe(Key)}. Choose columns that identify a single row."),
            > 0 => throw new InvalidOperationException(
                $"{side.Label} returned {Describe(Key)} after {Describe(previous)}, so its rows have no common order. Choose another key, or convert this key to text in a view."),
            _ => true,
        };
    }

    /// <summary>Formats a key for a message.</summary>
    /// <param name="key">Key.</param>
    /// <returns>Its values.</returns>
    private static string Describe(object[] key) => $"'{string.Join("', '", Array.ConvertAll(key, CellText.Format))}'";
}

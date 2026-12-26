// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Validates and snapshots batches returned by an application table reader.</summary>
internal static class SqlApplicationRows
{
    /// <summary>Invokes a reader once per enumeration and yields stable, schema-checked rows.</summary>
    /// <param name="function">Registered table function and output schema.</param>
    /// <param name="scan">Arguments and advisory scan hints.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Independent row arrays in reader order.</returns>
    /// <exception cref="InvalidOperationException">A batch or row is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IAsyncEnumerable<object?[]> Read(ApplicationTableFunction function, ApplicationTableScan scan, CancellationToken token) =>
        Read(function, scan, null, token);

    /// <summary>Invokes a reader once per enumeration and yields stable, schema-checked rows.</summary>
    /// <param name="function">Registered table function and output schema.</param>
    /// <param name="scan">Arguments and advisory scan hints.</param>
    /// <param name="dependent">Optional scan factory for the current outer row.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Independent row arrays in reader order.</returns>
    /// <exception cref="InvalidOperationException">A batch or row is invalid.</exception>
    internal static async IAsyncEnumerable<object?[]> Read(
        ApplicationTableFunction function,
        ApplicationTableScan scan,
        Func<ApplicationTableScan>? dependent,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var source = function.Reader(dependent?.Invoke() ?? scan, token) ?? throw new InvalidOperationException("Application table reader returned no sequence.");
        var cursor = source.GetAsyncEnumerator(token) ?? throw new InvalidOperationException("Application table reader returned no enumerator.");
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var available = await cursor.MoveNextAsync().ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (!available)
                {
                    break;
                }

                var batch = cursor.Current ?? throw new InvalidOperationException("Application table reader returned a null batch.");
                var count = BatchCount(batch);
                for (var index = 0; index < count; index++)
                {
                    token.ThrowIfCancellationRequested();
                    yield return Snapshot(batch[index], function, token);
                }
            }
        }
        finally
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Checks a batch's advertised size before reading any rows.</summary>
    /// <param name="batch">Application-supplied batch.</param>
    /// <returns>Validated row count.</returns>
    /// <exception cref="InvalidOperationException">The count exceeds the batch limit.</exception>
    private static int BatchCount(IReadOnlyList<object?[]> batch)
    {
        var count = batch.Count;
        return count < 0 || count > ApplicationTableFunction.MaximumBatchSize
            ? throw new InvalidOperationException("Application table batch exceeds the allowed size.")
            : count;
    }

    /// <summary>Copies one row and validates the declared width and exact value types.</summary>
    /// <param name="row">Application-owned row.</param>
    /// <param name="function">Declared schema.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>A stable independent row.</returns>
    /// <exception cref="InvalidOperationException">The row is null or violates the schema.</exception>
    private static object?[] Snapshot(object?[]? row, ApplicationTableFunction function, CancellationToken token)
    {
        if (row is null)
        {
            throw new InvalidOperationException("Application table reader returned a null row.");
        }

        if (row.Length != function.Columns.Count)
        {
            throw new InvalidOperationException("Application table row has an invalid width.");
        }

        var copy = (object?[])row.Clone();
        for (var column = 0; column < copy.Length; column++)
        {
            token.ThrowIfCancellationRequested();
            if (copy[column] is { } value && value.GetType() != function.Columns[column].Type)
            {
                throw new InvalidOperationException("Application table row has an invalid value type.");
            }
        }

        return copy;
    }
}

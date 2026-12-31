// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Runs the table readers of an extension under its host policy.</summary>
internal static class ExtensionTableGuard
{
    /// <summary>Wraps a reader. Each scan counts as one running operation.</summary>
    /// <param name="reader">Application reader.</param>
    /// <param name="context">Active extension.</param>
    /// <returns>Guarded reader.</returns>
    internal static ApplicationTableReader Create(ApplicationTableReader reader, ExtensionActivationContext context) =>
        (scan, token) => ReadAsync(reader, context, scan, token);

    /// <summary>Reads batches and replaces callback failures.</summary>
    /// <param name="reader">Application reader.</param>
    /// <param name="context">Active extension.</param>
    /// <param name="scan">Scan request.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Batches of the reader.</returns>
    /// <exception cref="ExtensionException">The host limit is exhausted or the reader failed.</exception>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ReadAsync(
        ApplicationTableReader reader,
        ExtensionActivationContext context,
        ApplicationTableScan scan,
        [EnumeratorCancellation] CancellationToken token)
    {
        using var work = context.BeginWork(0);
        IAsyncEnumerator<IReadOnlyList<object?[]>> cursor;
        try
        {
            cursor = reader(scan, token).GetAsyncEnumerator(token);
        }
        catch (Exception error)
        {
            throw Failure(error, context, token);
        }

        try
        {
            while (await AdvanceAsync(cursor, context, token).ConfigureAwait(false))
            {
                yield return cursor.Current;
            }
        }
        finally
        {
            await CloseAsync(cursor, context, token).ConfigureAwait(false);
        }
    }

    /// <summary>Reads the next batch.</summary>
    /// <param name="cursor">Application cursor.</param>
    /// <param name="context">Active extension.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Whether a batch is available.</returns>
    private static async ValueTask<bool> AdvanceAsync(IAsyncEnumerator<IReadOnlyList<object?[]>> cursor, ExtensionActivationContext context, CancellationToken token)
    {
        try
        {
            return await cursor.MoveNextAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Failure(error, context, token);
        }
    }

    /// <summary>Releases the application cursor.</summary>
    /// <param name="cursor">Application cursor.</param>
    /// <param name="context">Active extension.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Completion of the release.</returns>
    private static async ValueTask CloseAsync(IAsyncEnumerator<IReadOnlyList<object?[]>> cursor, ExtensionActivationContext context, CancellationToken token)
    {
        try
        {
            await cursor.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            throw Failure(error, context, token);
        }
    }

    /// <summary>Keeps a requested cancellation and removes the message of every other failure.</summary>
    /// <param name="error">Callback failure.</param>
    /// <param name="context">Active extension.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Failure without a sensitive message.</returns>
    private static ExtensionException Failure(Exception error, ExtensionActivationContext context, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return ExtensionException.Sanitize(error, context.ExtensionName, ExtensionPhase.Execution);
    }
}

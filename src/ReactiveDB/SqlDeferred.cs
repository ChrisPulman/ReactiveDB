// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Asynchronously discovers a relation's schema before binding its consumers.</summary>
/// <param name="resolve">Resolves one independent execution.</param>
/// <param name="token">Query cancellation.</param>
internal sealed class SqlDeferred(Func<CancellationToken, ValueTask<SqlResult>> resolve, CancellationToken token) : IAsyncEnumerable<Row>
{
    /// <summary>Gets the relation awaiting discovery.</summary>
    internal SqlResult Result => new([], this);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        Stream(token).GetAsyncEnumerator(cancellationToken);

    /// <summary>Resolves the complete schema before applying a dependent operation.</summary>
    /// <param name="bind">Consumer binding.</param>
    /// <returns>Another lazy relation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal SqlResult Then(Func<SqlResult, SqlResult> bind) =>
        new SqlDeferred(async cancellation => bind(await ResolveAsync(cancellation).ConfigureAwait(false)), token).Result;

    /// <summary>Follows any additional dependent plans.</summary>
    /// <param name="cancellation">Execution cancellation.</param>
    /// <returns>Bound relation.</returns>
    internal async ValueTask<SqlResult> ResolveAsync(CancellationToken cancellation)
    {
        var result = await resolve(cancellation).ConfigureAwait(false);
        while (result.Rows is SqlDeferred next)
        {
            result = await next.ResolveAsync(cancellation).ConfigureAwait(false);
        }

        return result;
    }

    /// <summary>Preserves cancellation while resolving and reading the result.</summary>
    /// <param name="cancellation">Combined cancellation.</param>
    /// <returns>Projected rows.</returns>
    private async IAsyncEnumerable<Row> Stream([EnumeratorCancellation] CancellationToken cancellation)
    {
        var result = await ResolveAsync(cancellation).ConfigureAwait(false);
        await using var cursor = result.Rows.GetAsyncEnumerator(cancellation);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            cancellation.ThrowIfCancellationRequested();
            yield return cursor.Current;
        }
    }
}

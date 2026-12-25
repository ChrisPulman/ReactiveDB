// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>Reads the rows of another source as soon as a test lets the requests pass.</summary>
/// <param name="inner">Reader that answers.</param>
/// <param name="pass">Waits while the requests are stopped.</param>
internal sealed class HeldReader(IRelationReader inner, Func<CancellationToken, Task> pass) : IRelationReader
{
    /// <inheritdoc/>
    public async ValueTask<object?[][]> ReadAsync(TableQuery query, long offset, int count, CancellationToken cancellationToken)
    {
        await pass(cancellationToken);
        return await inner.ReadAsync(query, offset, count, cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<long> CountAsync(TableQuery query, CancellationToken cancellationToken)
    {
        await pass(cancellationToken);
        return await inner.CountAsync(query, cancellationToken);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => inner.DisposeAsync();
}

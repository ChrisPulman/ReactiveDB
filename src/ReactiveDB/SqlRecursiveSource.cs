// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Connects a bound step to the current completed generation.</summary>
internal sealed class SqlRecursiveSource : IAsyncEnumerable<Row>
{
    /// <summary>Gets or sets the generation visible to step queries.</summary>
    internal IAsyncEnumerable<Row> Rows { get; set; } = AsyncEnumerable.Empty<Row>();

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
        Rows.GetAsyncEnumerator(cancellationToken);
}

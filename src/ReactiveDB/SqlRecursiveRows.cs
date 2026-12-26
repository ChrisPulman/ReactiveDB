// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Marks a changing recursive input whose contents are stable for one generation only.</summary>
/// <param name="rows">Rows retained by the recursive operator.</param>
/// <param name="mutual">Whether this input participates in a multi-member cycle.</param>
internal sealed class SqlRecursiveRows(IAsyncEnumerable<Row> rows, bool mutual = false) : IAsyncEnumerable<Row>
{
    /// <summary>Initializes a new instance of the <see cref="SqlRecursiveRows"/> class.</summary>
    /// <param name="rows">Mutable generation list.</param>
    /// <param name="mutual">Whether the source participates in a multi-member cycle.</param>
    internal SqlRecursiveRows(List<Row> rows, bool mutual = false)
        : this(rows.ToAsyncEnumerable(), mutual)
    {
    }

    /// <summary>Gets a value indicating whether arithmetic declarations must propagate between members.</summary>
    internal bool Mutual { get; } = mutual;

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) => rows.GetAsyncEnumerator(cancellationToken);
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Shared positional schema for a virtual metadata relation.</summary>
internal sealed class SqlMetadata
{
    /// <summary>Column readers shared across snapshots.</summary>
    private readonly Dictionary<string, Func<object?[], object?>> _columns = [];

    /// <summary>Initializes a new instance of the <see cref="SqlMetadata"/> class.</summary>
    /// <param name="fields">Space-separated field names in result order.</param>
    internal SqlMetadata(string fields)
    {
        foreach (var name in fields.Split(' '))
        {
            var position = _columns.Count;
            _columns.Add(name, row => row[position]);
        }
    }

    /// <summary>Binds normal query processing against metadata rows.</summary>
    /// <param name="rows">Snapshot-local source.</param>
    /// <param name="statement">Selection to apply.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Bound result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlResult Bind(IEnumerable<object?[]> rows, Match statement, CancellationToken token) =>
        SqlExtensions.Bind(rows.ToAsyncEnumerable(), statement, _columns, token);

    /// <summary>Binds metadata produced by asynchronous file inspection.</summary>
    /// <param name="rows">Storage observations.</param>
    /// <param name="statement">Selection to apply.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Bound result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlResult BindAsyncRows(IAsyncEnumerable<object?[]> rows, Match statement, CancellationToken token) =>
        SqlExtensions.Bind(rows, statement, _columns, token);
}

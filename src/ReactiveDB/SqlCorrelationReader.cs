// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Retains outer comparison metadata until the enclosing scope is bound.</summary>
/// <typeparam name="T">Inner row type.</typeparam>
/// <param name="source">Captured value reader.</param>
/// <param name="policy">Late-bound outer policy.</param>
internal sealed class SqlCorrelationReader<T>(Func<T, object?> source, Func<SqlCollation?> policy)
{
    /// <summary>Gets the reader of the current outer comparison policy.</summary>
    internal Func<SqlCollation?> Policy => policy;

    /// <summary>Reads the captured outer value.</summary>
    /// <param name="row">Current inner row.</param>
    /// <returns>Outer scalar value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object? Read(T row) => source(row);
}

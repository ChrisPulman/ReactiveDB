// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the clauses that limit the rows of a read.</summary>
internal static class SqlPaging
{
    /// <summary>Writes LIMIT and OFFSET.</summary>
    /// <param name="isOrdered">Whether the rows are ordered.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <returns>The clauses.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Limit(bool isOrdered, long offset, int count) => Write(offset, count, string.Empty);

    /// <summary>Creates a writer for sources that accept OFFSET only after LIMIT.</summary>
    /// <param name="all">Limit that returns every row.</param>
    /// <returns>The writer.</returns>
    internal static Func<bool, long, int, string> LimitFirst(string all) => (_, offset, count) => Write(offset, count, $" LIMIT {all}");

    /// <summary>Writes OFFSET and FETCH, which need an order.</summary>
    /// <param name="isOrdered">Whether the rows are ordered.</param>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <returns>The clauses.</returns>
    internal static string Fetch(bool isOrdered, long offset, int count)
    {
        var order = isOrdered ? string.Empty : " ORDER BY (SELECT NULL)";
        var fetch = count == 0 ? string.Empty : $" FETCH NEXT {Text(count)} ROWS ONLY";
        return $"{order} OFFSET {Text(offset)} ROWS{fetch}";
    }

    /// <summary>Writes LIMIT and OFFSET.</summary>
    /// <param name="offset">Rows to skip.</param>
    /// <param name="count">Rows to return, or zero for all.</param>
    /// <param name="all">Clause in place of a limit.</param>
    /// <returns>The clauses.</returns>
    private static string Write(long offset, int count, string all)
    {
        var limit = count == 0 ? all : $" LIMIT {Text(count)}";
        return offset == 0 ? limit : $"{limit} OFFSET {Text(offset)}";
    }

    /// <summary>Formats a number.</summary>
    /// <param name="number">Number.</param>
    /// <returns>Its digits.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(long number) => number.ToString(CultureInfo.InvariantCulture);
}

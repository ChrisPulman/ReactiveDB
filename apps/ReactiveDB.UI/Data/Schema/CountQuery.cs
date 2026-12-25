// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads statements that return one number.</summary>
internal static class CountQuery
{
    /// <summary>Reads the first value of a stream and stops the query.</summary>
    /// <param name="rows">Rows with the number in their first column.</param>
    /// <returns>The number, or zero when nothing was returned.</returns>
    internal static async ValueTask<long> ReadAsync(IAsyncEnumerable<object?[]> rows)
    {
        var enumerator = rows.GetAsyncEnumerator();
        await using (enumerator.ConfigureAwait(false))
        {
            return await enumerator.MoveNextAsync().ConfigureAwait(false) ? Number(enumerator.Current[0]) : 0;
        }
    }

    /// <summary>Converts a count.</summary>
    /// <param name="value">Any integer.</param>
    /// <returns>The number of rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long Number(object? value) => Convert.ToInt64(value, CultureInfo.InvariantCulture);
}

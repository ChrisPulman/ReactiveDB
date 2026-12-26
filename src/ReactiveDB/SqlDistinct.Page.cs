// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Bounds retained representatives for finite ordered pages.</summary>
internal sealed partial class SqlDistinct<T>
{
    /// <summary>Creates a page only when no peer outside its capacity can be required.</summary>
    /// <param name="page">Requested result range.</param>
    /// <param name="winners">Final sort input.</param>
    /// <returns>One active index for bounded or full retention.</returns>
    private (SqlIntegerSetSlots? Index, SqlWinnerPage<object?, Winner>? Page) CreateState((int Offset, int Limit, bool WithTies) page, List<Winner> winners)
    {
        var comparer = KeyComparer();
        var capacity = (long)page.Offset + page.Limit;
        return SqlVectorization.Enabled && order.Length != 0 && !page.WithTies && capacity < int.MaxValue
            ? (null, new((int)capacity, comparer, winners, Compare))
            : (new(keys.Length, comparer, SqlVectorization.Enabled), null);
    }

    /// <summary>Uses the collation attached to each bound key.</summary>
    /// <returns>The equality comparer shared by the distinct plans.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SqlKeyComparer KeyComparer() => SqlKeyComparer.WithCollations(Array.ConvertAll(_read, SqlCollatedReader<T>.Policy));
}

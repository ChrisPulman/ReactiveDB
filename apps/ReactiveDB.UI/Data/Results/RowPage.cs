// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Consecutive rows kept in memory.</summary>
/// <param name="rows">Values in column order.</param>
internal sealed class RowPage(object?[][] rows)
{
    /// <summary>Approximate size of a boxed value or an object header.</summary>
    private const int ObjectBytes = 24;

    /// <summary>Bytes of one array element or list entry.</summary>
    private const int SlotBytes = 8;

    /// <summary>Gets the rows.</summary>
    internal object?[][] Rows { get; } = rows;

    /// <summary>Gets the approximate memory used by the rows.</summary>
    internal long Bytes { get; } = Measure(rows);

    /// <summary>Gets or sets when the page was last shown, in steps of a counter.</summary>
    internal long Used { get; set; }

    /// <summary>Estimates the memory of rows.</summary>
    /// <param name="rows">Rows.</param>
    /// <returns>Approximate bytes.</returns>
    private static long Measure(object?[][] rows)
    {
        long bytes = 0;
        foreach (var row in rows)
        {
            bytes += ObjectBytes + (SlotBytes * (long)row.Length);
            foreach (var value in row)
            {
                bytes += value switch
                {
                    null => 0,
                    string text => ObjectBytes + (sizeof(char) * (long)text.Length),
                    byte[] binary => ObjectBytes + binary.Length,
                    Blob blob => ObjectBytes + blob.Bytes.Length,
                    ICollection items => ObjectBytes + (items.Count * (long)(ObjectBytes + SlotBytes)),
                    _ => ObjectBytes,
                };
            }
        }

        return bytes;
    }
}

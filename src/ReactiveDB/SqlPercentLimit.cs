// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Applies percentage pagination to completed query results.</summary>
internal static class SqlPercentLimit
{
    /// <summary>Percentage representing the entire result.</summary>
    private const int Whole = 100;

    /// <summary>Separates fixed pages from those needing the result cardinality.</summary>
    /// <param name="statement">Bound SELECT.</param>
    /// <returns>Fixed page and optional percentage page.</returns>
    /// <exception cref="FormatException">The requested percentage exceeds 100.</exception>
    internal static (int Limit, int Offset, decimal Percent, int PercentOffset) Resolve(Match statement)
    {
        var offset = statement.Groups["offset"];
        var skip = offset.Success ? int.Parse(offset.ValueSpan, CultureInfo.InvariantCulture) : 0;
        var limit = statement.Groups["limit"];
        var fetch = statement.Groups["fetch"];
        if (fetch.Success)
        {
            if (limit.Success)
            {
                throw new FormatException("FETCH cannot be combined with LIMIT.");
            }

            return (int.Parse(fetch.ValueSpan, CultureInfo.InvariantCulture), skip, 0, 0);
        }

        if (!limit.Success || limit.ValueSpan.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            return (int.MaxValue, skip, 0, 0);
        }

        if (!limit.ValueSpan.EndsWith("%", StringComparison.Ordinal))
        {
            return (int.Parse(limit.ValueSpan, CultureInfo.InvariantCulture), skip, 0, 0);
        }

        var percent = decimal.Parse(limit.ValueSpan[..^1].Trim(), CultureInfo.InvariantCulture);
        return percent switch
        {
            > Whole => throw new FormatException("LIMIT percentage must be between zero and 100."),
            Whole => (int.MaxValue, skip, 0, 0),
            0 => (0, skip, 0, 0),
            _ => (int.MaxValue, 0, percent, skip),
        };
    }

    /// <summary>Buffers the complete result before calculating the percentage count.</summary>
    /// <param name="source">Ordered projected results.</param>
    /// <param name="percent">Percentage between zero and 100.</param>
    /// <param name="offset">Number of rows to skip.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>The requested result page.</returns>
    internal static async IAsyncEnumerable<Row> Read(IAsyncEnumerable<Row> source, decimal percent, int offset, [EnumeratorCancellation] CancellationToken token)
    {
        var rows = new List<Row>();
        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        var count = (int)(rows.Count * percent / Whole);
        for (var index = offset; index < rows.Count && index - offset < count; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return rows[index];
        }
    }
}

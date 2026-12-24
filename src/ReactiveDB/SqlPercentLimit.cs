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
    /// <exception cref="FormatException">A count or percentage is outside the supported range.</exception>
    internal static (long Limit, int Offset, Percentage? Percent, int PercentOffset) Resolve(Match statement)
    {
        var offset = statement.Groups["offset"];
        var skip = offset.Success ? Count(offset) : 0;
        var limit = statement.Groups["limit"];
        var fetch = statement.Groups["fetch"];
        if (fetch.Success)
        {
            if (limit.Success)
            {
                throw new FormatException("FETCH cannot be combined with LIMIT.");
            }

            return (Count(fetch), skip, null, 0);
        }

        if (!limit.Success || limit.ValueSpan.Equals("ALL", StringComparison.OrdinalIgnoreCase))
        {
            return (long.MaxValue, skip, null, 0);
        }

        if (!limit.ValueSpan.EndsWith("%", StringComparison.Ordinal))
        {
            return (Count(limit), skip, null, 0);
        }

        var percent = Parse(limit.ValueSpan[..^1].Trim());
        if (percent.Units == Whole)
        {
            return (long.MaxValue, skip, null, 0);
        }

        return percent.Units == 0 && percent.Fraction.Length == 0
            ? (0, skip, null, 0)
            : (long.MaxValue, 0, percent, skip);
    }

    /// <summary>Counts every completed result and buffers only rows following the offset.</summary>
    /// <param name="source">Ordered projected results.</param>
    /// <param name="percent">Percentage between zero and 100.</param>
    /// <param name="offset">Number of rows to skip.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>The requested result page.</returns>
    internal static async IAsyncEnumerable<Row> Read(IAsyncEnumerable<Row> source, Percentage percent, int offset, [EnumeratorCancellation] CancellationToken token)
    {
        long total = 0;
        using var rows = new SqlPercentageBuffer<Row>();
        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            total = checked(total + 1);
            if (total > offset)
            {
                rows.Add(row);
            }
        }

        var count = (int)Math.Min(rows.Count, percent.Take(total));
        rows.KeepPrefix(count);
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return rows.Take(index, index);
        }
    }

    /// <summary>Validates and splits a decimal token without rounding it to a machine number.</summary>
    /// <param name="text">Grammar-matched digits and optional decimal point.</param>
    /// <returns>Integral percentage and significant fractional digits.</returns>
    /// <exception cref="FormatException">Invalid digits or a value greater than one hundred.</exception>
    private static Percentage Parse(ReadOnlySpan<char> text)
    {
        var point = text.IndexOf('.');
        var integral = point < 0 ? text : text[..point];
        var fraction = point < 0 ? default : text[(point + 1)..].TrimEnd('0');
        var units = 0;
        if ((!integral.IsEmpty && !int.TryParse(integral, NumberStyles.None, CultureInfo.InvariantCulture, out units))
            || fraction.ContainsAnyExceptInRange('0', '9'))
        {
            throw new FormatException("Invalid LIMIT percentage.");
        }

        if (units > Whole || (units == Whole && !fraction.IsEmpty))
        {
            throw new FormatException("LIMIT percentage must be between zero and 100.");
        }

        return new(units, fraction.ToString());
    }

    /// <summary>Reads a nonnegative row count within the supported range.</summary>
    /// <param name="group">Matched count.</param>
    /// <returns>Bounded count.</returns>
    /// <exception cref="FormatException">The count is outside the supported range.</exception>
    private static int Count(Group group) =>
        int.TryParse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            ? count
            : throw new FormatException("Row count exceeds the supported range.");

    /// <summary>Represents a validated decimal percentage without a precision limit.</summary>
    /// <param name="Units">Whole percentage points.</param>
    /// <param name="Fraction">Digits after the decimal point, without trailing zeros.</param>
    internal readonly record struct Percentage(int Units, string Fraction)
    {
        /// <summary>Multiplies from the least significant digit, keeping only the integer carry.</summary>
        /// <param name="total">Cardinality bounded by the sum of the offset and retained suffix, each at most Int32.MaxValue.</param>
        /// <returns>Number of rows rounded down to a whole row.</returns>
        internal long Take(long total)
        {
            const int radix = 10;
            long carry = 0;
            for (var index = Fraction.Length - 1; index >= 0; index--)
            {
                var digit = Fraction[index] - '0';
                carry = (carry + ((long)digit * total)) / radix;
            }

            return ((Units * total) + carry) / Whole;
        }
    }
}

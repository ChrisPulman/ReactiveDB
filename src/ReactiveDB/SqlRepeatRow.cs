// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Expands repeated constant rows into a streaming source projection.</summary>
internal static class SqlRepeatRow
{
    /// <summary>Quoted tokens and repeated row calls.</summary>
    private static readonly Regex Calls = new(
        "'(?:[^']|'')*'|\"(?:[^\"]|\"\")*\"|\\brepeat_row\\s*\\(",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>The required named cardinality.</summary>
    private static readonly Regex Count = new(
        @"\Anum_rows\s*(?::=|=)\s*(?<count>\+?\d+)\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Restricts calls to relation introducers.</summary>
    private static readonly Regex Source = new(@"\b(?:FROM|JOIN)\s*\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Rewrites calls while preserving surrounding aliases.</summary>
    /// <param name="sql">Statement text.</param>
    /// <returns>A statement using streaming derived relations.</returns>
    /// <exception cref="FormatException">Invalid fields or cardinality.</exception>
    internal static string Rewrite(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        StringBuilder? result = null;
        var offset = 0;
        foreach (var call in Calls.EnumerateMatches(sql))
        {
            if (sql[call.Index] is '\'' or '"')
            {
                continue;
            }

            if (!Source.IsMatch(sql[..call.Index]))
            {
                throw new FormatException("repeat_row must be an independent FROM or JOIN source.");
            }

            var close = SqlNesting.Close(sql, call.Index + call.Length);
            var arguments = SqlGrammar.Split(sql[(call.Index + call.Length)..close]);
            var length = Cardinality(arguments);

            result ??= new();
            _ = result.Append(sql, offset, call.Index - offset).Append("(WITH __repeat_fields AS MATERIALIZED (SELECT ");
            for (var index = 0; index < arguments.Length - 1; index++)
            {
                _ = SqlConstants.Parse($"SELECT {arguments[index]}", SqlSubqueries.Create(null, null, SqlClock.Bind(arguments[index], default)), CancellationToken.None);
                if (index != 0)
                {
                    _ = result.Append(", ");
                }

                _ = result.Append(arguments[index]).Append(" AS column").Append(index);
            }

            _ = result.Append(") SELECT __repeat_fields.* FROM range(").Append(length.ToString(CultureInfo.InvariantCulture)).Append(") CROSS JOIN __repeat_fields)");
            offset = close + 1;
        }

        return result is null ? sql : result.Append(sql.AsSpan(offset)).ToString();
    }

    /// <summary>Validates the named count without materializing rows.</summary>
    /// <param name="arguments">Fields and trailing count.</param>
    /// <returns>Nonnegative cardinality.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    private static long Cardinality(string[] arguments)
    {
        const int minimumArguments = 2;
        var count = Count.Match(arguments[^1]);
        if (arguments.Length < minimumArguments || !count.Success || !long.TryParse(count.Groups[nameof(count)].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var length))
        {
            throw new FormatException("repeat_row requires fields and a nonnegative BIGINT num_rows argument.");
        }

        return length;
    }
}

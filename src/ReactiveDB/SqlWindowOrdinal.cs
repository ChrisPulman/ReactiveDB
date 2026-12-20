// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds positive integral window ordinals for literals and row expressions.</summary>
internal static class SqlWindowOrdinal
{
    /// <summary>Recognizes numeric literals so invalid constants fail before rows are read.</summary>
    private static readonly Regex Number = new(
        @"\A[+-]?(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+-]?[0-9]+)?\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Binds an ordinal evaluated in the current row.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="text">Ordinal literal or scalar expression.</param>
    /// <param name="columns">Available source columns.</param>
    /// <param name="outer">Enclosing query correlation.</param>
    /// <returns>A reader producing a positive ordinal within Int32 range.</returns>
    /// <exception cref="FormatException">The ordinal is null, fractional, nonpositive or oversized.</exception>
    internal static Func<T, int> Bind<T>(string text, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        text = text.Trim();
        if (Number.IsMatch(text))
        {
            var ordinal = SqlGrammar.WindowNumber(text, 1);
            return _ => ordinal;
        }

        var read = new SqlExpression<T>(text, columns) { Outer = outer }.Bind();
        return row => SqlWindowOffset.Read(read(row)) is var ordinal && ordinal > 0
            ? ordinal
            : throw new FormatException("Window ordinal must be a positive integral value within Int32 range.");
    }
}

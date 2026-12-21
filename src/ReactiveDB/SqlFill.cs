// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Linear interpolation over partition samples.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal static class SqlFill<T>
{
    /// <summary>Binds the value and single coordinate expression.</summary>
    /// <param name="name">Output alias.</param>
    /// <param name="arguments">Call arguments.</param>
    /// <param name="order">Window ordering.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="outer">Outer scope.</param>
    /// <param name="declaration">Bound sample declaration preserved by interpolation.</param>
    /// <returns>Bound interpolation.</returns>
    /// <exception cref="FormatException">Invalid arity or ordering.</exception>
    internal static Func<CancellationToken, SqlWindowCall<T>> Bind(
        string name,
        string arguments,
        SqlOrderedValues<T>.Term[] order,
        Dictionary<string, Func<T, object?>> columns,
        SqlCorrelation? outer,
        out string? declaration)
    {
        var ordering = SqlGrammar.SplitOrdering(ref arguments);
        var terms = ordering is null ? order : SqlOrderedValues<T>.Bind(ordering, columns, string.Empty, false, outer: outer);
        if (terms.Length != 1 || SqlGrammar.Split(arguments).Length != 1)
        {
            throw new FormatException("FILL requires one value and one ordering key.");
        }

        var value = new SqlExpression<T>(arguments, columns) { Outer = outer }.Bind();
        declaration = SqlTypeInspection.Declaration(value);
        return token =>
        {
            var index = new SqlFillIndex<T>(value, terms[0].Read!, token);
            return new(name, frame => index.Evaluate(frame));
        };
    }
}

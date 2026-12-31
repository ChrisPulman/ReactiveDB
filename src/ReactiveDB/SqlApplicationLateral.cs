// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds registered table arguments against the preceding lateral scope.</summary>
internal static class SqlApplicationLateral
{
    /// <summary>Creates a declared source whose argument values are read for each scan.</summary>
    /// <param name="function">Captured registration.</param>
    /// <param name="statement">Source syntax.</param>
    /// <param name="projection">Projection syntax.</param>
    /// <param name="queries">Preceding row bindings.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>The projected source.</returns>
    /// <exception cref="FormatException">Invalid invocation or argument type.</exception>
    internal static SqlResult Bind(ApplicationTableFunction function, Match statement, Match projection, SqlSubqueries queries, CancellationToken token)
    {
        if (queries.Outer is not { } outer || statement.Groups["ordinality"].Success)
        {
            throw new FormatException("Application table expressions require a lateral scope and do not accept ordinality.");
        }

        if (function.HasDynamicSchema)
        {
            throw new FormatException($"Application table {function.Name} determines its columns from its arguments, so it requires literal arguments.");
        }

        var terms = SqlGrammar.Split(statement.Groups["args"].Value);
        if (terms.Length != function.ArgumentTypes.Count)
        {
            throw new FormatException("Application table argument count does not match its declaration.");
        }

        var readers = Array.ConvertAll(terms, term => new SqlExpression<int>(term, [], predicate: true) { Outer = outer }.Bind());
        var source = new SqlApplicationTableSource(function, new object?[readers.Length], Read);
        return source.Query(projection, default, token);

        object?[] Read()
        {
            var values = new object?[readers.Length];
            for (var index = 0; index < readers.Length; index++)
            {
                var value = readers[index](0);
                if (value is not null && value.GetType() != function.ArgumentTypes[index])
                {
                    throw new FormatException("Application table argument type does not match its declaration.");
                }

                values[index] = value;
            }

            return values;
        }
    }
}

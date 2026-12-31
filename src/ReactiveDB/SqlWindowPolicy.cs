// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Finds the collation of window functions that return an input value.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal static class SqlWindowPolicy<T>
{
    /// <summary>Reads the collation of the value and default arguments.</summary>
    /// <param name="function">Function identifier.</param>
    /// <param name="arguments">Function arguments with optional modifiers.</param>
    /// <param name="columns">Column bindings.</param>
    /// <param name="outer">Enclosing lexical scope.</param>
    /// <returns>Collation of the result, or none for a new value.</returns>
    internal static SqlTextPolicy Find(string function, string arguments, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        const int withDefault = 3;
        var kind = function.ToUpperInvariant();
        var offset = kind is "LAG" or "LEAD";
        if ((!offset && kind is not ("FIRST_VALUE" or "LAST_VALUE" or "NTH_VALUE")) || !Collated(arguments, columns))
        {
            return default;
        }

        var treatment = SqlWindowNullTreatment.Parse(arguments.AsSpan(), out _);
        if (treatment >= 0)
        {
            arguments = arguments[..treatment];
        }

        _ = SqlGrammar.SplitOrdering(ref arguments);
        var args = SqlGrammar.Split(arguments);
        var policy = Read(args[0]);
        return offset && args.Length == withDefault ? SqlTextPolicy.Combine(policy, Read(args[^1])) : policy;

        SqlTextPolicy Read(string argument) => SqlCollatedReader<T>.Of(new SqlExpression<T>(argument, columns) { Outer = outer }.Bind());
    }

    /// <summary>Checks for a collation before the arguments are bound a second time.</summary>
    /// <param name="arguments">Function arguments.</param>
    /// <param name="columns">Column bindings.</param>
    /// <returns>Whether an argument can have a collation.</returns>
    private static bool Collated(string arguments, Dictionary<string, Func<T, object?>> columns)
    {
        if (arguments.Contains("COLLATE", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var read in columns.Values)
        {
            if (SqlCollatedReader<T>.Of(read).IsDefined)
            {
                return true;
            }
        }

        return false;
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Binds array text conversion through the list string aggregate.</summary>
internal static class SqlArrayJoin
{
    /// <summary>Two arguments for an explicit separator.</summary>
    private const int Pair = 2;

    /// <summary>Identifies supported function names.</summary>
    /// <param name="name">Uppercase SQL function name.</param>
    /// <returns>Whether the name denotes array conversion.</returns>
    internal static bool Supports(string name) => name is "ARRAY_TO_STRING" or "ARRAY_TO_STRING_COMMA_DEFAULT";

    /// <summary>Validates the arguments and binds the equivalent reduction.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">SQL function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        var explicitSeparator = name == "ARRAY_TO_STRING";
        if (args.Count != (explicitSeparator ? Pair : 1))
        {
            throw new FormatException($"Invalid arguments for {name}.");
        }

        var reduction = new List<Func<T, object?>> { args[0], new SqlLiteralReader<T>("string_agg").Read };
        if (explicitSeparator)
        {
            reduction.Add(args[1]);
        }

        return SqlListAggregate.Bind("LIST_AGGREGATE", reduction)!;
    }
}

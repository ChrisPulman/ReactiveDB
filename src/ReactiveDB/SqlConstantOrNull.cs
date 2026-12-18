// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Returns a value only when all following expressions are non-null.</summary>
internal static class SqlConstantOrNull
{
    /// <summary>Binds the null-aware scalar and preserves its declared result type.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Normalized function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Result reader, or null for other functions.</returns>
    /// <exception cref="FormatException">Fewer than two arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "CONSTANT_OR_NULL")
        {
            return null;
        }

        const int minimumArguments = 2;
        if (args.Count < minimumArguments)
        {
            throw new FormatException("CONSTANT_OR_NULL requires at least two operands.");
        }

        var value = args[0](default!);
        var declaration = SqlCastReader<T>.TypeOf(args[0].Target) ?? new SqlLiteralReader<T>(value).Declaration();
        for (var index = 1; index < args.Count; index++)
        {
            if (args[index].Target is not SqlLiteralReader<T> { Value: null })
            {
                continue;
            }

            declaration = "NULL";
            break;
        }

        return SqlDeclaredReader<T>.Bind(row => Read(value, args, row), declaration);
    }

    /// <summary>Evaluates the null checks in order.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="value">Constant result value.</param>
    /// <param name="args">Argument readers.</param>
    /// <param name="row">Input row.</param>
    /// <returns>The first value, or null if any argument is null.</returns>
    private static object? Read<T>(object? value, List<Func<T, object?>> args, T row)
    {
        for (var index = 1; index < args.Count; index++)
        {
            if (args[index](row) is null)
            {
                return null;
            }
        }

        return value;
    }
}

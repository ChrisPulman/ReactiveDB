// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Isolates recoverable scalar failures to the current row.</summary>
internal static class SqlTryExpression
{
    /// <summary>Binds a tolerant scalar expression.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>A reader or null for another function.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "TRY")
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("TRY requires one expression.");
        }

        var input = args[0];
        return SqlCastReader<T>.TypeOf(input.Target) is { } type
            ? SqlDeclaredReader<T>.Bind(Read, type)
            : SqlStaticType.Attach<T>(Read, SqlStaticType.Of(input));

        object? Read(T row)
        {
            try
            {
                return input(row);
            }
            catch (Exception error) when (error is FormatException or ArithmeticException or ArgumentException)
            {
                return null;
            }
        }
    }
}

// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Binds application scalar calls to typed SQL row readers.</summary>
internal static class SqlApplicationScalar
{
    /// <summary>Maximum argument count stored without an argument array allocation.</summary>
    private const int InlineCapacity = 16;

    /// <summary>Binds immutable argument readers and declared result metadata.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="function">Registered scalar implementation.</param>
    /// <param name="args">Bound argument expressions.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>A reader invoking the function for each evaluated row.</returns>
    /// <exception cref="FormatException">Arity or the declared result type is unsupported.</exception>
    internal static Func<T, object?> Bind<T>(BoundScalarFunction function, List<Func<T, object?>> args, CancellationToken token)
    {
        if (args.Count != function.ArgumentTypes.Count)
        {
            throw new FormatException("Invalid scalar function arity.");
        }

        var declaration = Declaration(function.ReturnType);
        var readers = args.ToArray();
        return SqlDeclaredReader<T>.Bind(Read, declaration);

        object? Read(T row)
        {
            var cancellation = SqlQueryScope.Active?.Token ?? token;
            cancellation.ThrowIfCancellationRequested();
            if (readers.Length <= InlineCapacity)
            {
                Arguments values = default;
                for (var index = 0; index < readers.Length; index++)
                {
                    values[index] = readers[index](row);
                }

                return function.InvokeSpan(((ReadOnlySpan<object?>)values)[..readers.Length], cancellation);
            }

            var arguments = ArrayPool<object?>.Shared.Rent(readers.Length);
            try
            {
                for (var index = 0; index < readers.Length; index++)
                {
                    arguments[index] = readers[index](row);
                }

                return function.InvokeSpan(arguments.AsSpan(0, readers.Length), cancellation);
            }
            finally
            {
                ArrayPool<object?>.Shared.Return(arguments, clearArray: true);
            }
        }
    }

    /// <summary>Maps a portable callback result to its SQL declaration.</summary>
    /// <param name="result">CLR result type.</param>
    /// <returns>SQL type.</returns>
    /// <exception cref="FormatException">The result type is unsupported.</exception>
    internal static string Declaration(Type result) => result switch
        {
            var type when type == typeof(int) => "INTEGER",
            var type when type == typeof(long) => "BIGINT",
            var type when type == typeof(double) => "DOUBLE",
            var type when type == typeof(string) => "VARCHAR",
            var type when type == typeof(decimal) => "DECIMAL",
            var type when type == typeof(bool) => "BOOLEAN",
            _ => throw new FormatException("Unsupported scalar function return type."),
        };

    /// <summary>Per-invocation storage for short scalar signatures.</summary>
    [System.Runtime.CompilerServices.InlineArray(InlineCapacity)]
    private struct Arguments
    {
        /// <summary>First argument in the inline storage.</summary>
        private object? _first;
    }
}

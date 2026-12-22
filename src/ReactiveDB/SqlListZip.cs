// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Combines lists into ordered tuples.</summary>
internal static class SqlListZip
{
    /// <summary>Binds list readers and an optional final Boolean flag.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>List reader.</returns>
    /// <exception cref="FormatException">No list arguments.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count == 0)
        {
            throw new FormatException("List zip requires at least one list.");
        }

        var knownFlag = args[^1].Target is SqlCastReader<T> cast && cast.Declaration.ToUpperInvariant() is "BOOLEAN" or "BOOL" or "LOGICAL";
        var flag = knownFlag || args[^1].Target is SqlLiteralReader<T> { Value: bool };
        return SqlDeclaredReader<T>.Bind(row => Zip(args, row, knownFlag), Declaration(args, flag));
    }

    /// <summary>Builds a tuple list declaration when every list element type is known.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <param name="flag">The final argument is definitely the Boolean flag.</param>
    /// <returns>Tuple list declaration, or null for unknown operands.</returns>
    private static string? Declaration<T>(List<Func<T, object?>> args, bool flag)
    {
        var count = args.Count - (flag ? 1 : 0);
        if (count == 0)
        {
            return null;
        }

        var elements = new string[count];
        for (var index = 0; index < count; index++)
        {
            if (SqlCollectionDeclaration.Element(args[index]) is not { } element)
            {
                return null;
            }

            elements[index] = element;
        }

        return $"TUPLE({string.Join(", ", elements)})[]";
    }

    /// <summary>Copies one element from each list for every output position.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <param name="row">Current row.</param>
    /// <param name="knownFlag">The last argument is explicitly cast to Boolean.</param>
    /// <returns>Read-only list of tuples.</returns>
    /// <exception cref="FormatException">An argument is not a list.</exception>
    private static ReadOnlyCollection<object?> Zip<T>(List<Func<T, object?>> args, T row, bool knownFlag)
    {
        var input = new object?[args.Count];
        for (var i = 0; i < input.Length; i++)
        {
            input[i] = args[i](row);
        }

        var count = input.Length;
        var truncate = input[^1] is bool flag && flag;
        if (knownFlag || input[^1] is bool)
        {
            count--;
            if (count == 0)
            {
                throw new FormatException("List zip requires at least one list.");
            }
        }

        var lists = new IList?[count];
        for (var i = 0; i < count; i++)
        {
            lists[i] = input[i] is { } value ? SqlList.List(value) : null;
        }

        return Combine(lists, Length(lists, truncate));
    }

    /// <summary>Finds the longest or shortest input length.</summary>
    /// <param name="lists">Input lists or nulls.</param>
    /// <param name="truncate">Use the shortest length.</param>
    /// <returns>Output length.</returns>
    private static int Length(IList?[] lists, bool truncate)
    {
        var length = truncate ? int.MaxValue : 0;
        foreach (var list in lists)
        {
            var size = list?.Count ?? 0;
            length = truncate ? Math.Min(length, size) : Math.Max(length, size);
        }

        return length;
    }

    /// <summary>Materializes the aligned tuple values.</summary>
    /// <param name="lists">Input lists or nulls.</param>
    /// <param name="length">Output length.</param>
    /// <returns>Read-only result.</returns>
    private static ReadOnlyCollection<object?> Combine(IList?[] lists, int length)
    {
        var output = new object?[length];
        for (var i = 0; i < output.Length; i++)
        {
            var tuple = new object?[lists.Length];
            for (var j = 0; j < lists.Length; j++)
            {
                if (lists[j] is { } list && i < list.Count)
                {
                    tuple[j] = list[i];
                }
            }

            output[i] = new SqlTuple(tuple);
        }

        return Array.AsReadOnly(output);
    }
}
